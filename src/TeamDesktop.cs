using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows.Forms;

namespace Olympus {
    sealed partial class Desktop {
        readonly LocalStore privateStore=LocalStore.Profile();
        readonly Dictionary<string,string> seen=new Dictionary<string,string>();
        readonly Timer commitTimer=new Timer{Interval=2500};
        readonly NotifyIcon tray=new NotifyIcon();
        Hub hub;
        string address="", pendingHistory;
        bool keep,closing;

        void SetupTeam() {
            tray.Icon=Icon;
            tray.Text="BLINDSPOT";
            tray.Click+=(s,e)=>{Show();WindowState=FormWindowState.Normal;Activate();tray.Visible=false;};
            commitTimer.Tick+=(s,e)=>CommitHistory();
        }
        void CloseTeam() {
            closing=true;
            Disconnect();
            tray.Dispose();
            CommitHistory();
            commitTimer.Dispose();
        }
        void CommitHistory() {
            commitTimer.Stop();
            if(!keep||pendingHistory==null)return;
            try {privateStore.Write("history",Encoding.UTF8.GetBytes(pendingHistory)); pendingHistory=null;}
            catch(Exception) {
                if(!closing)Send(new{type="historyFailure"});
                else MessageBox.Show("Could not save history / Не удалось сохранить историю",Title);
            }
        }
        void Disconnect() {
            var old=hub;
            hub=null;address="";
            if(old!=null)old.Dispose();
        }
        void TeamState() {
            Send(new{type="team",address,ips=Lan.Addresses(),keep,
                pin=hub==null?"":hub.Pin,
                devices=hub==null?new object[0]:hub.Labels.Select(label=>(object)new {
                    label,last=seen.ContainsKey(label)?seen[label]:""
                }).ToArray()});
        }
        void Listen(string ip) {
            if(hub!=null||!Lan.Addresses().Contains(ip))throw new InvalidOperationException();
            Hub active=null;
            active=new Hub(privateStore,snapshot=>{
                if(closing)return;
                BeginInvoke(new Action(()=>{
                    if(closing||hub!=active||!hub.Labels.Contains(snapshot.host))return;
                    seen[snapshot.host]=DateTime.UtcNow.ToString("o");
                    Send(new{type="remote",snapshot});
                    TeamState();
                }));
            });
            try {active.Start(IPAddress.Parse(ip),Lan.Port);}
            catch {active.Dispose();throw;}
            address=ip;hub=active;
        }
        void WriteCard(string name) {
            if(hub==null || !Lan.Label(name) || name.Equals(Environment.MachineName,StringComparison.OrdinalIgnoreCase) ||
               hub.Labels.Any(n=>n.Equals(name,StringComparison.OrdinalIgnoreCase))) throw new InvalidDataException();
            using(var picker=new SaveFileDialog {FileName="BlindSpot-"+name+".blindspot",
                Filter="BLINDSPOT|*.blindspot",DefaultExt="blindspot",RestoreDirectory=true}) {
                if(picker.ShowDialog(this)!=DialogResult.OK)return;
                if(!Path.GetExtension(picker.FileName).Equals(".blindspot",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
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
                if(keep) {
                    pendingHistory=request.Substring(6);
                    if(!commitTimer.Enabled)commitTimer.Start();
                }
                return true;
            }
            if(!request.StartsWith("team:",StringComparison.Ordinal))return false;
            try {
                if(request=="team:init") {
                    try {
                        var bytes=privateStore.Read("history");
                        if(bytes!=null) {
                            keep=true;Send(new{type="restore",payload=Encoding.UTF8.GetString(bytes)});
                        }
                    } catch {keep=false;Send(new{type="historyFailure"});}
                } else if(request=="team:remember")keep=true;
                else if(request=="team:forget") {
                    privateStore.Delete("history");
                    keep=false;pendingHistory=null;commitTimer.Stop();
                } else if(request=="team:hide") {
                    tray.Visible=true;Hide();return true;
                } else if(request=="team:off")Disconnect();
                else if(request.StartsWith("team:on:",StringComparison.Ordinal))Listen(request.Substring(8));
                else if(request.StartsWith("team:add:",StringComparison.Ordinal))WriteCard(request.Substring(9));
                else if(request.StartsWith("team:remove:",StringComparison.Ordinal)&&hub!=null) {
                    string name=request.Substring(12);hub.Revoke(name);seen.Remove(name);
                }
                TeamState();
            } catch(Exception) {Send(new{type="teamFailure"});}
            return true;
        }
    }
}
