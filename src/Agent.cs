using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("BLINDSPOT Agent")]
[assembly: AssemblyCompany("OLYMPUS.AM")]
[assembly: AssemblyVersion("0.3.0.3")]

namespace Olympus {
    internal sealed partial class Agent:Form {
        readonly LocalStore store;
        readonly SignIn signIn;
        readonly Func<Snapshot> scan;
        readonly Action<Invitation,Snapshot,CancellationToken> upload;
        readonly CheckBox atLogin=new CheckBox{AutoCheck=false,UseMnemonic=false};
        bool startupError;
        readonly NotifyIcon tray=new NotifyIcon();
        readonly System.Windows.Forms.Timer tick=new System.Windows.Forms.Timer{Interval=30000};
        readonly LinkLabel target=new LinkLabel{UseMnemonic=false};
        readonly Label state=new Label(),hint=new Label();
        readonly Button pair=new Button(),toggle=new Button(),forget=new Button(),move=new Button();
        readonly ComboBox locale=new ComboBox();
        readonly Color mint=Color.FromArgb(98,233,205);
        readonly Color muted=Color.FromArgb(174,193,215);
        Invitation current;
        CancellationTokenSource running;
        bool busy,closing,closeRequested,gap,hasQueue,recovery;
        DeliveryStage problem;
        Refusal reason;
        string status="idle",last="";
        int count,queued;
        [STAThread]
        static void Main(string[] args) {
            bool first;
            using(var mutex=new Mutex(true,@"Local\BlindSpotAgent_02",out first)) {
                if(!first){MessageBox.Show("BLINDSPOT Agent is running. / Агент уже запущен.");return;}
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                FileStream lease;
                try {lease=LocalStore.Profile().Acquire(true);}
                catch(Exception) {
                    MessageBox.Show("Agent already running or local storage unavailable.\r\n"+
                        "Агент запущен или нет доступа к локальному хранилищу.\r\n"+
                        "Գործակալն արդեն աշխատում է կամ տեղային պահոցն անհասանելի է։","BLINDSPOT Agent");
                    return;
                }
                using(lease)Application.Run(new Agent(LocalStore.Profile(),Microsoft.Win32.Registry.CurrentUser,
                    args.Length==1&&args[0]==SignIn.Flag));
            }
        }
        string T(string ru,string en,string hy) {
            return locale.SelectedIndex==2?hy:locale.SelectedIndex==1?en:ru;
        }
        void Place(Control c,int x,int y,int w,int h,float size,Color color) {
            c.SetBounds(x,y,w,h);c.Font=new Font("Segoe UI",size);c.ForeColor=color;
            if(c is Button) {
                var b=(Button)c;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;
                b.BackColor=Color.FromArgb(31,48,67);b.Cursor=Cursors.Hand;
            }
            Controls.Add(c);
        }
        internal Agent(LocalStore profile,Microsoft.Win32.RegistryKey hive,bool signInLaunch)
            :this(profile,hive,signInLaunch,()=>Collector.Scan(1),Lan.Upload) {}
        Agent(LocalStore profile,Microsoft.Win32.RegistryKey hive,bool signInLaunch,
              Func<Snapshot> collect,Action<Invitation,Snapshot,CancellationToken> send) {
            scan=collect;upload=send;
            store=profile;
            signIn=new SignIn(profile,hive);
            Text="BLINDSPOT Agent 0.3.0 Beta 3   •   OLYMPUS.AM";StartPosition=FormStartPosition.CenterScreen;
            FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
            BackColor=Color.FromArgb(10,16,25);ClientSize=new Size(590,502);
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Place(new Label{Text="BLINDSPOT  /  AGENT"},24,20,374,38,18,mint);
            Place(new Label{Text="OLYMPUS.AM     •     0.3.0 BETA 3     /     WINDOWS"},26,59,480,23,9,muted);
            Place(locale,428,23,134,30,10,Color.White);
            locale.DropDownStyle=ComboBoxStyle.DropDownList;locale.BackColor=Color.FromArgb(27,42,58);
            locale.Items.AddRange(new object[]{"Русский","English","Հայերեն"});locale.SelectedIndex=0;
            locale.SelectedIndexChanged+=(s,e)=>DrawState();
            Place(target,26,102,540,60,12,Color.White);
            target.LinkColor=mint;target.ActiveLinkColor=Color.White;
            target.LinkClicked+=(s,e)=>{
                if(current!=null)MessageBox.Show(this,ReceiverDetails(),Text,MessageBoxButtons.OK,MessageBoxIcon.Information);
            };
            Place(state,26,173,540,67,10,mint);
            Place(pair,26,250,224,43,10,BackColor);pair.BackColor=mint;
            Place(toggle,260,250,141,43,10,Color.White);
            Place(forget,411,250,151,43,10,Color.White);
            Place(move,26,306,536,39,10,Color.White);
            Place(atLogin,26,349,540,49,10,Color.White);
            Place(hint,26,405,540,85,10,muted);
            atLogin.Click+=(s,e)=>ChangeSignIn();
            move.Click+=(s,e)=>ChangeAddress();
            pair.Click+=(s,e)=>Connect();
            toggle.Click+=(s,e)=>{if(running!=null)Stop();else StartAgent();};
            forget.Click+=(s,e)=>{
                if(MessageBox.Show(this,T("Удалить ключ и все неотправленные записи с этого ПК?",
                    "Remove the key and all unsent records from this PC?",
                    "Ջնջե՞լ բանալին և բոլոր չուղարկված գրառումները։"),
                    Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                Stop();
                try {
                    ClearSignIn();
                    store.Delete("queue");store.Delete("agent-last");store.Delete("agent");
                    current=null;last="";status="idle";gap=hasQueue=recovery=false;queued=0;
                }
                catch {status="failed";}DrawState();
            };
            tray.Icon=Icon;tray.Text="BLINDSPOT Agent";tray.Click+=(s,e)=>{
                Show();WindowState=FormWindowState.Normal;Activate();tray.Visible=false;
            };
            Resize+=(s,e)=>{if(WindowState==FormWindowState.Minimized){tray.Visible=true;Hide();}};
            FormClosing+=(s,e)=>{
                if(busy&&e.CloseReason==CloseReason.UserClosing) {
                    // Keep the process alive until the in-flight batch has a checkpoint.
                    closeRequested=true;e.Cancel=true;Stop();return;
                }
                closing=true;Stop();tray.Dispose();
            };
            tick.Tick+=(s,e)=>SendAudit();
            Shown+=(s,e)=>{
                try {
                    var saved=store.Read("agent");
                    if(saved!=null) {
                        var card=Lan.Decode<Invitation>(saved);card.Validate();
                        current=card;
                        ReadQueue();
                        last=new Outbox(store,current).Last();
                    } else if(store.Read("queue")!=null) {
                        recovery=true;status="failed";
                    }
                } catch {recovery=true;status="failed";}
                bool resume=false;
                try {
                    atLogin.Checked=signIn.Enabled(current);
                    resume=signIn.Resume(current,signInLaunch,recovery);
                } catch {startupError=true;}
                DrawState();
                if(resume)StartAgent();
            };
            DrawState();
        }
        void ClearSignIn() {
            signIn.Disable();atLogin.Checked=false;startupError=false;
        }
        void ChangeSignIn() {
            if(closing||(current==null||recovery)&&!atLogin.Checked&&!startupError)return;
            try {
                if(atLogin.Checked||startupError)ClearSignIn();
                else atLogin.Checked=signIn.Enable(current,()=>{
                    var consent=T(
                        "При каждом входе в Windows открывать агент и отправлять аудит на этот ПК? Включены имена, адреса и пути. Снимите флажок для отмены. Остановка действует до следующего входа.",
                        "Open the agent and send audit data to this PC each time you sign in to Windows? This includes names, addresses and paths. Uncheck to cancel. Stop applies to this session.",
                        "Windows մուտք գործելիս բացե՞լ գործակալը և ուղարկե՞լ աուդիտը այս սարքին։ Ներառում է անուններ, հասցեներ և ուղիներ։ Անջատելու համար հանեք նշումը։");
                    return MessageBox.Show(this,consent+"\r\n\r\n"+ReceiverDetails(),Text,
                        MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
                });
            } catch {startupError=true;}
            DrawState();
        }
        void ReadQueue() {
            var pending=new Outbox(store,current).Pending();
            hasQueue=pending!=null;
            queued=hasQueue?pending.rows.Count:0;
            gap=pending!=null&&pending.gap;
        }
        string RetryHint() {
            if(reason==Refusal.Busy)return T(
                "Для этого ПК уже есть отправка или она только завершилась. Дождитесь повтора. При повторной ошибке проверьте, что у каждого ПК своё приглашение.",
                "This PC already has an active or recent upload. Wait for retry. If it persists, check that each PC has its own invitation.",
                "Այս սարքն արդեն ուղարկում է կամ նոր է ավարտել։ Սպասեք հաջորդ փորձին։ Կրկնվելու դեպքում ստուգեք, որ յուրաքանչյուր սարք ունի իր հրավերը։");
            if(reason==Refusal.FutureTime)return T(
                "Время отчёта или события опережает часы главного ПК более чем на 5 минут. Проверьте часы обоих ПК. Очередь сохранена.",
                "An audit timestamp is over 5 minutes ahead of the receiver. Check both clocks. The queue is retained.",
                "Գրանցման ժամը ավելի քան 5 րոպե առաջ է ընդունիչից։ Ստուգեք երկու ժամացույցները։ Հերթը պահպանված է։");
            if(reason==Refusal.InvalidAudit)return T(
                "Главный ПК отклонил формат отчёта. Проверьте версии обеих программ. Сохраните очередь.",
                "The receiver rejected the audit format. Check both app versions. Keep the queue.",
                "Ընդունիչը մերժել է հաշվետվության ձևաչափը։ Ստուգեք երկու ծրագրերի տարբերակները։ Պահպանեք հերթը։");
            if(reason==Refusal.NotApplied)return T(
                "Главный ПК не подтвердил обработку. Проверьте его окно, доступ к истории и свободное место. Очередь сохранена.",
                "The receiver could not finish processing. Check its window, history access and free space. The queue is retained.",
                "Ընդունիչը չի ավարտել մշակումը։ Ստուգեք պատուհանը, պատմության հասանելիությունն ու ազատ տարածքը։ Հերթը պահպանված է։");
            switch(problem) {
                case DeliveryStage.Connect:
                    return T("Проверьте IP главного ПК, включён ли приём и доступен ли TCP 47731.",
                        "Check the main PC address, receiver and TCP port 47731.",
                        "Ստուգեք գլխավոր սարքի IP-ն, ընդունումը և TCP 47731 պորտը։");
                case DeliveryStage.Trust:
                    return T("Не удалось установить TLS. Проверьте часы и сверьте отпечаток с главным ПК.",
                        "TLS failed. Check the clocks and compare the fingerprint with the main PC.",
                        "TLS-ի սխալ։ Ստուգեք ժամացույցներն ու գլխավոր սարքի մատնահետքը։");
                case DeliveryStage.Admission:
                    return T("Приём не разрешён. Подождите следующей попытки и проверьте, не отозван ли ключ.",
                        "Admission failed. Wait for the next attempt and check whether the key was revoked.",
                        "Մուտքը մերժվել է։ Սպասեք հաջորդ փորձին և ստուգեք բանալին։");
                case DeliveryStage.Confirmation:
                    return T("Доставка не подтверждена. Проверьте связь и историю на главном ПК.",
                        "No delivery receipt. Check connectivity and history on the main PC.",
                        "Հաստատում չկա։ Ստուգեք կապը և գլխավոր սարքի պատմությունը։");
                default:
                    return T("Проверьте связь с главным ПК.","Check the connection to the main PC.",
                        "Ստուգեք կապը գլխավոր սարքի հետ։");
            }
        }
        string ReceiverDetails() {
            if(current==null)return "";
            return current.label+"   →   "+current.address+":"+Lan.Port+"\r\n\r\nTLS   •   SHA-256\r\n"+
                current.pin+"\r\n\r\n"+T("Сверьте весь отпечаток с главным ПК.",
                    "Compare the full fingerprint with the main PC.",
                    "Համեմատեք ամբողջ մատնահետքը գլխավոր սարքի հետ։");
        }
        void DrawState() {
            if(closing)return;
            bool active=running!=null;
            var verify=T("Сверить SHA-256","Verify SHA-256","Ստուգել SHA-256");
            target.Links.Clear();
            target.Text=current==null?T("Нет подключения. Откройте приглашение с главного ПК.","Open an invitation from the main PC.","Բացեք գլխավոր սարքի հրավերը։"):
                current.label+"\r\n"+current.address+":"+Lan.Port+"   •   TLS   •   "+verify;
            if(current!=null)target.Links.Add(target.Text.Length-verify.Length,verify.Length);
            target.TabStop=current!=null;
            string line=status=="idle"?T("Передача выключена","Not sending","Փոխանցումն անջատված է"):
                status=="sending"?T("Проверяю журналы…","Reading logs…","Մատյանների ստուգում…"):
                status=="sent"?T("Получено главным ПК","Received by main PC","Ստացվել է գլխավոր համակարգչում")+"   ·   "+count:
                status=="retry"?T("Нет подтверждения. Повтор через 30 с.","No acknowledgement. Retrying in 30s.","Հաստատում չկա։ Կրկին 30 վրկ-ից։"):
                T("Ошибка чтения или сохранения. Проверьте доступ.","Could not read or save. Check access.","Կարդալու կամ պահպանելու սխալ։");
            if(hasQueue)line+="  ·  "+T("В очереди","Queued","Հերթում")+" "+queued;
            if(gap)line+="  ·  "+T("Есть пропуски","Gaps","Բացեր");
            state.Text=line+(last==""?"":"\r\n"+T("Последняя доставка","Last delivered","Վերջին փոխանցումը")+"   "+last+" UTC");
            state.ForeColor=gap||status=="retry"||status=="failed"?Color.Orange:mint;
            pair.Text=T("Открыть приглашение","Open invitation","Բացել հրավերը");
            pair.Enabled=current==null&&!busy&&!recovery;
            atLogin.Text=startupError?T("Сбросить настройку запуска при входе","Reset the sign-in setting","Վերակայել մուտքի կարգավորումը"):
                T("При входе в Windows открывать агент и отправлять аудит",
                  "Open the agent and send audits when I sign in to Windows",
                  "Windows մուտք գործելիս բացել գործակալը և ուղարկել աուդիտը");
            atLogin.Enabled=!closing&&(atLogin.Checked||startupError||current!=null&&!recovery);
            toggle.Text=active?T("Остановить","Stop","Կանգնեցնել"):T("Запустить","Start","Սկսել");
            toggle.Enabled=current!=null&&(active||(!busy&&!recovery));
            forget.Text=T("Отвязать","Unpair","Անջատել");
            forget.Enabled=(current!=null||recovery)&&!busy;
            move.Enabled=current!=null&&!active&&!busy&&!recovery;
            move.Text=active?T("Для изменения IP остановите передачу","Stop sending to change the main PC IP",
                "IP-ն փոխելու համար դադարեցրեք փոխանցումը"):
                T("Изменить IP главного ПК","Change main PC IP","Փոխել գլխավոր սարքի IP-ն");
            hint.Text=T("Каждые 30 с отправляются выбранные события Windows, включая имена, адреса и пути. Сверните окно для работы в трее. Закрытие прекращает передачу.",
                "Selected Windows records, including names, addresses and paths, are sent every 30s. Minimize to tray. Closing stops transfers.",
                "Ամեն 30 վրկ ուղարկվում են Windows-ի ընտրված դեպքերը, անունները, հասցեները և ուղիները։ Փոքրացրեք պատուհանը։ Փակելը դադարեցնում է փոխանցումը։");
            if(status=="retry")hint.Text=RetryHint();
            if(startupError)hint.Text=T(
                "Не удалось проверить автозапуск. Сбросьте настройку и проверьте приложения автозагрузки Windows.",
                "Cannot verify sign-in startup. Reset this option and check Windows Startup Apps.",
                "Չհաջողվեց ստուգել ավտոմեկնարկը։ Վերակայեք կարգավորումը և ստուգեք Windows-ի ավտոմեկնարկը։");
            if(recovery&&status=="failed")hint.Text=T(
                "Локальные данные не открылись. Сохраните копию перед сбросом. Отвязка удалит ключ и очередь.",
                "Cannot open local data. Back up before resetting. Unpair erases the key and queue.",
                "Տվյալները չբացվեցին։ Մինչև անջատելը պատճենեք տվյալները։ Բանալին և հերթը կջնջվեն։");
            tray.Text="BLINDSPOT Agent · "+status;
        }
        void ChangeAddress() {
            if(current==null||recovery||busy||running!=null)return;
            using(var editor=new Form {
                Text=move.Text,StartPosition=FormStartPosition.CenterParent,
                FormBorderStyle=FormBorderStyle.FixedDialog,ShowInTaskbar=false,MaximizeBox=false,
                MinimizeBox=false,ClientSize=new Size(480,177),Font=new Font("Segoe UI",10),
                BackColor=BackColor,ForeColor=Color.White
            }) {
                var caption=new Label{Left=20,Top=15,Width=440,Height=46,Text=T(
                    "Новый локальный IPv4 того же главного ПК. Ключ и очередь сохранятся.",
                    "New private IPv4 of the same main PC. Keep the current key and queue.",
                    "Նույն գլխավոր սարքի նոր տեղային IPv4 հասցեն։ Բանալին և հերթը կպահպանվեն։")};
                var input=new TextBox{Left=20,Top=62,Width=440,MaxLength=15,Text=current.address,
                    BackColor=Color.FromArgb(27,42,58),ForeColor=Color.White};
                var ok=new Button{Left=20,Top=112,Width=210,Height=42,Text=T("Продолжить","Continue","Շարունակել"),
                    DialogResult=DialogResult.OK,BackColor=mint,ForeColor=BackColor,FlatStyle=FlatStyle.Flat};
                var cancel=new Button{Left=246,Top=112,Width=214,Height=42,Text=T("Отмена","Cancel","Չեղարկել"),
                    DialogResult=DialogResult.Cancel,BackColor=Color.FromArgb(31,48,67),FlatStyle=FlatStyle.Flat};
                editor.Controls.AddRange(new Control[]{caption,input,ok,cancel});
                editor.AcceptButton=ok;editor.CancelButton=cancel;
                if(editor.ShowDialog(this)!=DialogResult.OK||input.Text.Trim()==current.address)return;
                try {
                    var next=current.AtAddress(input.Text.Trim());
                    var prompt=T("Сверьте полный отпечаток с главным ПК по новому адресу. Сохранить IP? Передача и автозапуск будут выключены.",
                        "Compare the full fingerprint with the main PC at the new address. Save this IP? Sending and sign-in startup will be off.",
                        "Համեմատեք նոր հասցեի սարքի ամբողջ մատնահետքը։ Պահպանե՞լ IP-ն։ Փոխանցումը և ավտոմեկնարկը կանջատվեն։");
                    if(MessageBox.Show(this,prompt+"\r\n\r\n"+current.label+"   "+current.address+" → "+next.address+
                        ":"+Lan.Port+"\r\nSHA-256\r\n"+next.pin,Text,MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                    ClearSignIn();
                    store.Write("agent",Lan.Encode(next));
                    current=next;status="idle";
                } catch(InvalidDataException) {
                    MessageBox.Show(this,T("Укажите локальный IPv4 без порта. Адрес не изменён.",
                        "Enter a private IPv4 without a port. Nothing was changed.",
                        "Նշեք տեղային IPv4 հասցե՝ առանց պորտի։ Հասցեն չի փոխվել։"),Text);
                } catch(Exception) {status="failed";}
                DrawState();
            }
        }
        void Connect() {
            using(var dlg=new OpenFileDialog{Filter="BLINDSPOT|*.blindspot",RestoreDirectory=true}) {
                if(dlg.ShowDialog(this)!=DialogResult.OK)return;
                try {
                    byte[] bytes;
                    using(var f=File.OpenRead(dlg.FileName)) {
                        if(f.Length>4096)throw new InvalidDataException();
                        using(var reader=new BinaryReader(f))bytes=reader.ReadBytes((int)f.Length);
                    }
                    var card=Lan.Decode<Invitation>(bytes);card.Validate();
                    var prompt=T("Сверьте отпечаток с главным ПК. Передавать на него результаты аудита Windows каждые 30 секунд?",
                        "Compare the fingerprint with the main PC. Send Windows audit results every 30 seconds?",
                        "Համեմատեք մատնահետքը գլխավոր համակարգչի հետ։ Ուղարկե՞լ աուդիտի տվյալներն ամեն 30 վրկ։");
                    if(!Outbox.Enroll(store,card,()=>MessageBox.Show(this,prompt+"\r\n\r\n"+card.label+" → "+card.address+":"+Lan.Port+
                        "\r\nSHA-256\r\n"+card.pin,Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes))return;
                    current=card;last="";ReadQueue();
                    StartAgent();
                } catch {status="failed";DrawState();}
            }
        }
        void StartAgent(){
            if(current==null||recovery||busy||running!=null)return;
            running=new CancellationTokenSource();tick.Start();SendAudit();
        }
        void Stop(){
            tick.Stop();
            if(running!=null){running.Cancel();if(!busy)running.Dispose();}
            running=null;status="idle";DrawState();
        }
        async void SendAudit(){
            if(busy||running==null)return;
            var cycle=running;var token=cycle.Token;var invite=current;
            busy=true;status="sending";DrawState();
            try {
                var result=await Task.Run(()=>new Outbox(store,invite).Transfer(scan(),token,upload));
                count=result.count;gap=result.gap;
                hasQueue=!result.delivered;queued=hasQueue?result.count:0;
                problem=result.problem;reason=result.reason;
                if(result.delivered){last=result.at;recovery=false;}
                if(!token.IsCancellationRequested)status=result.delivered?"sent":"retry";
            } catch(Exception) {
                if(!token.IsCancellationRequested)status="failed";
                else {
                    try {ReadQueue();} catch(Exception) {status="failed";}
                }
            } finally {
                if(running!=cycle)cycle.Dispose();
                busy=false;DrawState();
                if(closeRequested&&!closing)BeginInvoke(new Action(Close));
            }
        }
    }
}
