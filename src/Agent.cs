using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("BLINDSPOT Agent")]
[assembly: AssemblyCompany("OLYMPUS.AM")]
[assembly: AssemblyVersion("0.2.0.0")]

namespace Olympus {
    internal sealed class Agent:Form {
        readonly LocalStore store=LocalStore.Profile();
        readonly NotifyIcon tray=new NotifyIcon();
        readonly System.Windows.Forms.Timer tick=new System.Windows.Forms.Timer{Interval=30000};
        readonly Label target=new Label(),state=new Label(),hint=new Label();
        readonly Button pair=new Button(),toggle=new Button(),forget=new Button();
        readonly ComboBox locale=new ComboBox();
        readonly Color mint=Color.FromArgb(98,233,205);
        readonly Color muted=Color.FromArgb(174,193,215);
        Invitation current;
        CancellationTokenSource running;
        bool busy,closing;
        string status="idle",last="";
        int count;
        [STAThread]
        static void Main() {
            bool first;
            using(var mutex=new Mutex(true,@"Local\BlindSpotAgent_02",out first)) {
                if(!first){MessageBox.Show("BLINDSPOT Agent is running. / Агент уже запущен.");return;}
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new Agent());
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
        internal Agent() {
            Text="BLINDSPOT Agent   •   OLYMPUS.AM";StartPosition=FormStartPosition.CenterScreen;
            FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
            BackColor=Color.FromArgb(10,16,25);ClientSize=new Size(590,397);
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Place(new Label{Text="BLINDSPOT  /  AGENT"},24,20,374,38,18,mint);
            Place(new Label{Text="OLYMPUS.AM     •     0.2.0     /     WINDOWS"},26,59,480,23,9,muted);
            Place(locale,428,23,134,30,10,Color.White);
            locale.DropDownStyle=ComboBoxStyle.DropDownList;locale.BackColor=Color.FromArgb(27,42,58);
            locale.Items.AddRange(new object[]{"Русский","English","Հայերեն"});locale.SelectedIndex=0;
            locale.SelectedIndexChanged+=(s,e)=>DrawState();
            Place(target,26,102,540,60,12,Color.White);
            Place(state,26,173,540,67,10,mint);
            Place(pair,26,250,224,43,10,BackColor);pair.BackColor=mint;
            Place(toggle,260,250,141,43,10,Color.White);
            Place(forget,411,250,151,43,10,Color.White);
            Place(hint,26,309,540,82,10,muted);
            pair.Click+=(s,e)=>Connect();
            toggle.Click+=(s,e)=>{if(running!=null)Stop();else StartAgent();};
            forget.Click+=(s,e)=>{
                if(MessageBox.Show(T("Отключить этот ПК и удалить сохранённый ключ?","Disconnect and forget pairing?","Անջատե՞լ և ջնջե՞լ բանալին։"),Text,MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                Stop();
                try {store.Delete("agent");store.Delete("queue");current=null;last="";status="idle";}
                catch {status="failed";}DrawState();
            };
            tray.Icon=Icon;tray.Text="BLINDSPOT Agent";tray.Click+=(s,e)=>{
                Show();WindowState=FormWindowState.Normal;Activate();tray.Visible=false;
            };
            Resize+=(s,e)=>{if(WindowState==FormWindowState.Minimized){tray.Visible=true;Hide();}};
            FormClosing+=(s,e)=>{closing=true;Stop();tray.Dispose();};
            tick.Tick+=(s,e)=>SendAudit();
            Shown+=(s,e)=>{
                try {
                    var saved=store.Read("agent");
                    if(saved!=null) {
                        var card=Lan.Decode<Invitation>(saved);card.Validate();
                        current=card;
                    }
                } catch {status="failed";}
                DrawState();
            };
            DrawState();
        }
        void DrawState() {
            if(closing)return;
            bool active=running!=null;
            target.Text=current==null?T("Нет подключения. Откройте приглашение с главного ПК.","Open an invitation from the administrator PC.","Բացեք գլխավոր համակարգչի հրավերը։"):
                current.label+"   →   "+current.address+":"+Lan.Port+"\r\nTLS   •   "+current.pin.Substring(0,16);
            string line=status=="idle"?T("Передача выключена","Not sending","Փոխանցումն անջատված է"):
                status=="sending"?T("Проверяю журналы…","Reading logs…","Մատյանների ստուգում…"):
                status=="sent"?T("Получено главным ПК","Received by main PC","Ստացվել է գլխավոր համակարգչում")+"   ·   "+count:
                status=="retry"?T("Нет подтверждения. Повтор через 30 с.","No acknowledgement. Retrying in 30s.","Հաստատում չկա։ Կրկին 30 վրկ-ից։"):
                T("Ошибка чтения или сохранения. Проверьте доступ.","Could not read or save. Check access.","Կարդալու կամ պահպանելու սխալ։");
            state.Text=line+(last==""?"":"\r\n"+T("Последняя доставка","Last delivered","Վերջին փոխանցումը")+"   "+last+" UTC");
            state.ForeColor=status=="retry"||status=="failed"?Color.Orange:mint;
            pair.Text=T("Открыть приглашение","Open invitation","Բացել հրավերը");
            pair.Enabled=!active&&!busy;
            toggle.Text=active?T("Остановить","Stop","Կանգնեցնել"):T("Запустить","Start","Սկսել");
            toggle.Enabled=current!=null&&(active||!busy);
            forget.Text=T("Отвязать","Unpair","Անջատել");
            forget.Enabled=current!=null&&!busy;
            hint.Text=T("Каждые 30 с отправляются выбранные события Windows, включая имена, адреса и пути. Сверните окно для работы в трее. Закрытие прекращает передачу.",
                "Selected Windows records, including names, addresses and paths, are sent every 30s. Minimize to tray. Closing stops transfers.",
                "Ամեն 30 վրկ ուղարկվում են Windows-ի ընտրված դեպքերը, անունները, հասցեները և ուղիները։ Փոքրացրեք պատուհանը։ Փակելը դադարեցնում է փոխանցումը։");
            tray.Text="BLINDSPOT Agent · "+status;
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
                    if(MessageBox.Show(this,prompt+"\r\n\r\n"+card.label+" → "+card.address+":"+Lan.Port+
                        "\r\nSHA-256\r\n"+card.pin,Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                    store.Delete("queue");
                    store.Write("agent",bytes);current=card;last="";
                    StartAgent();
                } catch {status="failed";DrawState();}
            }
        }
        void StartAgent(){
            if(current==null||busy||running!=null)return;
            running=new CancellationTokenSource();tick.Start();SendAudit();
        }
        void Stop(){
            tick.Stop();
            if(running!=null)running.Cancel();
            running=null;status="idle";DrawState();
        }
        internal static Snapshot Combine(Snapshot now,Snapshot previous) {
            if(previous==null)return now;
            var seen=new HashSet<string>();
            var rows=now.rows.Concat(previous.rows)
                .Where(r=>seen.Add(r.channel+"|"+r.record+"|"+r.time))
                .OrderByDescending(r=>r.time,StringComparer.Ordinal).ToList();
            now.gap=previous.gap||rows.Count>3200;
            now.rows=rows.Take(3200).ToList();
            return now;
        }
        async void SendAudit(){
            if(busy||running==null)return;
            var token=running.Token;var invite=current;
            busy=true;status="sending";DrawState();
            try {
                count=await Task.Run(()=>{
                    var saved=store.Read("queue");
                    var pending=saved==null?null:Lan.Decode<Snapshot>(saved);
                    var audit=Combine(Collector.Scan(1),pending);
                    token.ThrowIfCancellationRequested();
                    try {Lan.Upload(invite,audit,token);}
                    catch {
                        store.Write("queue",Lan.Encode(audit));
                        throw;
                    }
                    store.Delete("queue");
                    return audit.rows.Count;
                });
                last=DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture);
                if(!token.IsCancellationRequested)status="sent";
            } catch(Exception) {if(!token.IsCancellationRequested)status="retry";}
            finally {busy=false;DrawState();}
        }
    }
}
