using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows.Forms;

namespace Olympus {
    sealed partial class Desktop {
        // Keep only aggregate values for the last confirmed batch. A pending
        // upload or a failed disk write must never turn a device green.
        sealed class AuditStats {
            public string scanned,retriedAt;
            public RetryInfo retry;
            internal void Confirm(AuditStats previous) {
                if(retry!=null)retriedAt=DateTime.UtcNow.ToString("o",System.Globalization.CultureInfo.InvariantCulture);
                else if(previous!=null) {
                    retry=previous.retry;retriedAt=previous.retriedAt;
                }
            }
            public int rows,limited,unavailable,empty;
            public bool gap;
            internal AuditStats(Snapshot snapshot) {
                scanned=snapshot.at;rows=snapshot.rows.Count;gap=snapshot.gap;retry=snapshot.retry;
                foreach(var c in snapshot.checks) {
                    if(c.status=="missing"||c.status=="denied"||c.status=="error")unavailable++;
                    else if(c.status=="limited"||c.skipped>0)limited++;
                    else if(c.count==0)empty++;
                }
            }
        }
        readonly Dictionary<string,AuditStats> stats=new Dictionary<string,AuditStats>();
        readonly LocalStore privateStore;
        readonly Dictionary<string,string> seen=new Dictionary<string,string>();
        readonly Timer addressTimer=new Timer{Interval=15000};
        string[] previousIPs=new string[0];
        readonly Timer batchTimer=new Timer{Interval=100};
        readonly Dictionary<string,string> batch=new Dictionary<string,string>();
        int chars;
        readonly Timer commitTimer=new Timer{Interval=2500};
        readonly NotifyIcon tray=new NotifyIcon();
        Hub hub;
        string address="";
        Receipts receipts;
        ReceiptHistory confirmed;
        bool stateDirty;
        bool closing;

        readonly DeliveryWatch watch=new DeliveryWatch();
        bool sharingCounts;
        bool CountRequest(string request){
            if(!request.StartsWith("counts:",StringComparison.Ordinal))return false;
            try{
                if(request=="counts:off"&&sharingCounts){
                    sharingCounts=false;
                    File.Delete(privateStore.CountFile);
                }else{
                    var fields=request.Split(':');
                    int high,critical;
                    if(fields.Length!=4||!Int32.TryParse(fields[2],out high)||!Int32.TryParse(fields[3],out critical)||
                       high<0||high>35000||critical<0||critical>35000||
                       !(fields[1]=="on"||(fields[1]=="update"&&sharingCounts)))throw new InvalidDataException();
                    privateStore.PublishCounts(high,critical);
                    sharingCounts=true;
                }
                Send(new{type="counts",enabled=sharingCounts});
            }catch(Exception){
                sharingCounts=false;
                Send(new{type="counts",enabled=false,failed=true});
            }
            return true;
        }
        bool notifyInTray;
        int trayLanguage;
        void UpdateTray() {
            if(!tray.Visible||closing)return;
            bool warning=watch.Refresh(seen,DateTime.UtcNow);
            int total=hub==null?0:hub.Labels.Length;
            var online=new[]{"На связи","Online","Կապված"}[trayLanguage];
            var stale=new[]{"Нет связи","Stale","Կապ չկա"}[trayLanguage];
            string title="BLINDSPOT · "+online+" "+watch.Online+"/"+total+" · "+stale+" "+watch.Stale;
            tray.Text=title.Length>63?title.Substring(0,63):title;
            if(warning&&notifyInTray) {
                var text=new[]{
                    "Более 95 секунд без подтверждения или ошибка часов. Проверьте раздел «Агенты».",
                    "No recent receipt for 95 seconds, or the clock changed. Check Agents.",
                    "95 վայրկյան հաստատում չկա կամ ժամացույցը փոխվել է։ Ստուգեք գործակալներին։"
                }[trayLanguage];
                try {tray.ShowBalloonTip(5000,"BLINDSPOT",stale+" · "+watch.Stale+". "+text,ToolTipIcon.Warning);}
                catch(System.ComponentModel.Win32Exception) {
                    // Shell notifications are optional. The Agents table remains available.
                }
            }
        }
        void RestoreWindow() {
            Show();WindowState=FormWindowState.Normal;Activate();tray.Visible=false;
            notifyInTray=false;
        }
        void SetupTeam() {
            SetupArchive();
            confirmed=new ReceiptHistory(privateStore);
            receipts=new Receipts(
                payload=>privateStore.Write("history",Encoding.UTF8.GetBytes(payload)),
                label=>{
                    string at=DateTime.UtcNow.ToString("o",System.Globalization.CultureInfo.InvariantCulture);
                    seen[label]=at;stateDirty=true;
                    if(receipts.Enabled&&hub!=null)confirmed.Confirm(hub.ReceiptBinding(label),at);
                });
            tray.Icon=Icon;
            tray.Text="BLINDSPOT";
            tray.Click+=(s,e)=>RestoreWindow();
            tray.BalloonTipClicked+=(s,e)=>RestoreWindow();
            addressTimer.Tick+=(s,e)=>{
                if(hub==null||closing)return;
                var current=LocalAddresses();
                if(!previousIPs.SequenceEqual(current))TeamState(current);
                else UpdateTray();
            };
            batchTimer.Tick+=(s,e)=>DispatchBatch();
            commitTimer.Tick+=(s,e)=>CommitHistory();
        }
        void CloseTeam() {
            closing=true;
            try{if(sharingCounts)File.Delete(privateStore.CountFile);}catch(IOException){}catch(UnauthorizedAccessException){}
            pruneTimer.Dispose();
            archiveTail.GetAwaiter().GetResult();
            Disconnect();
            tray.Dispose();
            CommitHistory();
            commitTimer.Dispose();
            batchTimer.Dispose();
            addressTimer.Dispose();
        }
        void ScheduleCommit(bool network) {
            if(!receipts.Enabled||receipts.Blocked)return;
            int delay=network?300:2500;
            if(commitTimer.Enabled&&commitTimer.Interval<=delay)return;
            commitTimer.Interval=delay;
            commitTimer.Start();
        }
        bool FlushHistory() {
            if(!receipts.Flush())return false;
            if(receipts.Enabled&&!receipts.Blocked) {
                var failed=confirmed.Failed;
                confirmed.Save();
                if(failed!=confirmed.Failed)stateDirty=true;
            }
            return true;
        }
        void CommitHistory() {
            commitTimer.Stop();
            if(!FlushHistory()) {
                if(!closing)Send(new{type="historyFailure"});
                else MessageBox.Show("Could not save history / Не удалось сохранить историю",Title);
            } else if(!closing&&stateDirty) TeamState();
        }
        // A burst of connected PCs should cross the WebView bridge as one
        // merge and one checkpoint. The native timer also runs in the tray.
        void DispatchBatch() {
            batchTimer.Stop();
            var valid=batch.Where(p=>receipts.Waiting(p.Key)).ToArray();
            batch.Clear();chars=0;
            if(valid.Length==0)return;
            try {
                // Each element was encoded by the native JSON serializer.
                var frames=String.Join(",",valid.Select(p=>p.Value));
                view.CoreWebView2.PostWebMessageAsJson("{\"type\":\"remote\",\"batch\":["+frames+"]}");
            } catch(Exception) {
                foreach(var item in valid)receipts.Reject(item.Key);
            }
        }
        void QueueBatch(Snapshot snapshot,string receipt) {
            var frame=json.Serialize(new{snapshot,receipt});
            if(chars+frame.Length>8*1024*1024)DispatchBatch();
            chars+=frame.Length;
            batch.Add(receipt,frame);
            if(!batchTimer.Enabled)batchTimer.Start();
        }
        void Disconnect() {
            addressTimer.Stop();
            batchTimer.Stop();batch.Clear();chars=0;
            receipts.Cancel(null);
            seen.Clear();stats.Clear();watch.Reset();
            var old=hub;
            hub=null;address="";
            if(old!=null)old.Dispose();
        }
        static string[] LocalAddresses() {
            try {return Lan.Addresses().OrderBy(ip=>ip,StringComparer.Ordinal).ToArray();}
            catch(System.Net.NetworkInformation.NetworkInformationException) {return new string[0];}
        }
        void TeamState(string[] addresses=null) {
            stateDirty=false;
            previousIPs=addresses??LocalAddresses();
            UpdateTray();
            Send(new{type="team",address,ips=previousIPs,keep=receipts.Enabled,blocked=receipts.Blocked,
                pin=hub==null?"":hub.Pin,timesFailed=receipts.Enabled&&confirmed.Failed,
                devices=hub==null?new object[0]:hub.Labels.Select(label=>(object)new {
                    label,last=seen.ContainsKey(label)?seen[label]:"",
                    previous=receipts.Enabled&&!receipts.Blocked&&!seen.ContainsKey(label)?
                        confirmed.Previous(hub.ReceiptBinding(label)):"",
                    audit=stats.ContainsKey(label)?stats[label]:null
                }).ToArray()});
        }
        void Listen(string ip) {
            if(hub!=null||!Lan.Addresses().Contains(ip))throw new InvalidOperationException();
            StartReceiver(IPAddress.Parse(ip),Lan.Port);
        }
        void StartReceiver(IPAddress ip,int port) {
            Hub active=null;
            active=new Hub(privateStore,(snapshot,reply)=>{
                if(closing){ reply.TrySetResult(false);return; }
                var enrolled=active.StillEnrolled(snapshot.host);
                BeginInvoke(new Action(()=>{
                    if(closing||hub!=active||!enrolled()){
                        reply.TrySetResult(false);return;
                    }
                    var label=snapshot.host;
                    var summary=new AuditStats(snapshot);
                    var receipt=receipts.Expect(label,reply,()=>{
                        AuditStats previous;
                        stats.TryGetValue(label,out previous);
                        summary.Confirm(previous);
                        stats[label]=summary;
                        ArchiveRows(snapshot.rows);
                    });
                    if(receipt==null)return;
                    try {QueueBatch(snapshot,receipt);}
                    catch(Exception) {receipts.Reject(receipt);}
                }));
            });
            try {active.Start(ip,port);}
            catch {active.Dispose();throw;}
            address=ip.ToString();hub=active;addressTimer.Start();
        }
        void WriteCard(string name) {
            if(hub==null || !LocalAddresses().Contains(address) || !Lan.Label(name) || name.Equals(Environment.MachineName,StringComparison.OrdinalIgnoreCase) ||
               hub.Labels.Any(n=>n.Equals(name,StringComparison.OrdinalIgnoreCase))) throw new InvalidDataException();
            using(var picker=new SaveFileDialog {FileName="BlindSpot-"+name+".blindspot",
                Filter="BLINDSPOT|*.blindspot",DefaultExt="blindspot",RestoreDirectory=true}) {
                if(picker.ShowDialog(this)!=DialogResult.OK)return;
                if(!Path.GetExtension(picker.FileName).Equals(".blindspot",StringComparison.OrdinalIgnoreCase)||
                    hub==null||!LocalAddresses().Contains(address))throw new InvalidDataException();
                using(var output=new FileStream(picker.FileName,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    var invite=hub.Invite(name,address);
                    try {
                        var bytes=Lan.Encode(invite);
                        output.Write(bytes,0,bytes.Length);output.Flush(true);
                    } catch {hub.Revoke(name);throw;}
                }
                Send(new{type="saved"});
            }
        }
        bool TeamRequest(string request) {
            if(request.StartsWith("store:",StringComparison.Ordinal)) {
                receipts.Local(request.Substring(6));
                ScheduleCommit(false);return true;
            }
            if(request.StartsWith("receipt:",StringComparison.Ordinal)) {
                var parts=request.Split(new[]{':'},3);
                if(parts.Length==3) {
                    foreach(string id in parts[1].Split(','))
                        if(receipts.Applied(id,parts[2]))ScheduleCommit(true);
                }
                if(stateDirty)TeamState();
                return true;
            }
            if(request.StartsWith("reject:",StringComparison.Ordinal)) {
                receipts.Reject(request.Substring(7));return true;
            }
            if(!request.StartsWith("team:",StringComparison.Ordinal))return false;
            try {
                if(request=="team:init") {
                    try {
                        var bytes=privateStore.Read("history");
                        if(bytes!=null) {
                            receipts.Configure(true);
                            confirmed.Load();
                            archiving=File.Exists(privateStore.ArchivePath);
                            if(archiving)QueueArchive(()=>archive.Update(DateTime.UtcNow));
                            Send(new{type="restore",payload=Encoding.UTF8.GetString(bytes)});
                        }
                    } catch {receipts.Configure(true);receipts.Block();Send(new{type="historyFailure"});}
                } else if(request=="team:invalid") {
                    receipts.Block();Send(new{type="historyFailure"});
                } else if(request=="team:remember")receipts.Configure(true);
                else if(request=="team:retry") {
                    if(!receipts.Blocked&&FlushHistory())Send(new{type="historyResumed"});
                    else Send(new{type="historyFailure"});
                } else if(request=="team:forget") {
                    EraseArchive();
                    confirmed.Forget();
                    privateStore.Delete("history");
                    receipts.Configure(false);commitTimer.Stop();
                } else if(request=="team:hide"||request=="team:hide:en"||request=="team:hide:hy"||
                    request=="team:watch:ru"||request=="team:watch:en"||request=="team:watch:hy") {
                    trayLanguage=request.EndsWith(":en",StringComparison.Ordinal)?1:
                        request.EndsWith(":hy",StringComparison.Ordinal)?2:0;
                    notifyInTray=hub!=null&&request.StartsWith("team:watch:",StringComparison.Ordinal);
                    tray.Visible=true;Hide();UpdateTray();return true;
                } else if(request=="team:off")Disconnect();
                else if(request.StartsWith("team:on:",StringComparison.Ordinal))Listen(request.Substring(8));
                else if(request.StartsWith("team:add:",StringComparison.Ordinal))WriteCard(request.Substring(9));
                else if(request.StartsWith("team:remove:",StringComparison.Ordinal)&&hub!=null) {
                    string name=request.Substring(12);
                    var binding=hub.ReceiptBinding(name);
                    hub.Revoke(name);receipts.Cancel(name);seen.Remove(name);stats.Remove(name);
                    confirmed.Remove(binding);confirmed.Save();
                }
                TeamState();
            } catch(Exception) {Send(new{type="teamFailure"});}
            return true;
        }
    }
}
