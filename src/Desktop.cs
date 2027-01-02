using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("BLINDSPOT")]
[assembly: AssemblyCompany("OLYMPUS")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace Olympus {
    sealed partial class Desktop:Form {
        readonly WebView2 view=new WebView2{Dock=DockStyle.Fill,DefaultBackgroundColor=Color.FromArgb(12,17,26)};
        readonly Timer flush=new Timer{Interval=1200};
        readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=32*1024*1024};
        readonly List<Row> pending=new List<Row>();
        readonly object gate=new object();
        FileSystemWatcher watcher;
        bool dropped, scanning, dialog;
        long sequence;
        const string Ui="https://olympus.invalid/index.html";
        internal Action<string> Diagnostic=delegate {};
        const string Title="BLINDSPOT 1.0.0";
        [STAThread]
        static void Main() {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var profile=LocalStore.Profile();
            FileStream lease;
            try {lease=profile.Acquire(false);}
            catch(Exception) {
                MessageBox.Show("BLINDSPOT is already running or local storage is unavailable.\r\n"+
                    "BLINDSPOT уже запущен или нет доступа к локальному хранилищу.\r\n"+
                    "BLINDSPOT-ն արդեն աշխատում է կամ տեղային պահոցն անհասանելի է։",Title);
                return;
            }
            using(lease)Application.Run(new Desktop(profile));
        }
        internal Desktop(LocalStore profile) {
            privateStore=profile;
            Text=Title; ClientSize=new Size(1350,840); MinimumSize=new Size(900,630);
            StartPosition=FormStartPosition.CenterScreen;
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Controls.Add(view);
            Shown+=Initialize;
            flush.Tick+=(s,e)=>Flush();
            SetupTeam();
            FormClosing+=BeforeClose;
        }

        // The watcher queues up to 1.2 s of events. Post its tail before a
        // barrier on the same WebView, so the final store message arrives
        // before CloseTeam commits history and drains the archive worker.
        readonly Timer closeTimer=new Timer{Interval=8000};
        bool draining,drained;
        void BeforeClose(object sender,FormClosingEventArgs e) {
            if(e.Cancel||closing)return;
            flush.Stop();
            StopWatcher();
            if(!drained&&e.CloseReason==CloseReason.UserClosing&&
                receipts.Enabled&&!receipts.Blocked&&view.CoreWebView2!=null) {
                e.Cancel=true;
                if(draining)return;
                draining=true;
                closeTimer.Tick+=(s,t)=>FinishDrain();
                closeTimer.Start();
                try {
                    Flush();
                    Send(new {type="finishHistory"});
                } catch(Exception) { BeginInvoke(new Action(FinishDrain)); }
                return;
            }
            closeTimer.Dispose();
            CloseTeam();
        }
        void FinishDrain() {
            if(!draining||drained||closing||IsDisposed)return;
            drained=true;
            closeTimer.Stop();
            Close();
        }

        async void Initialize(object sender,EventArgs e) {
            try {
                string profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "OlympusBlindSpot","WebView2");
                var env=await CoreWebView2Environment.CreateAsync(null,profile);
                await view.EnsureCoreWebView2Async(env);
                var web=view.CoreWebView2;
                web.Settings.AreDevToolsEnabled=false;
                web.Settings.AreBrowserAcceleratorKeysEnabled=false;
                web.Settings.AreDefaultContextMenusEnabled=false;
                web.Settings.AreHostObjectsAllowed=false;
                web.Settings.IsStatusBarEnabled=false;
                web.Settings.IsWebMessageEnabled=true;
                // Intercept the virtual origin in memory. No web listener or network fetch.
                web.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
                web.WebResourceRequested+=(s,q)=>{
                    if(q.Request.Uri==Ui && q.ResourceContext==CoreWebView2WebResourceContext.Document)
                        q.Response=env.CreateWebResourceResponse(
                            Assembly.GetExecutingAssembly().GetManifestResourceStream("index.html"),
                            200,"OK","Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
                    else q.Response=env.CreateWebResourceResponse(null,403,"Forbidden","");
                };
                web.NavigationStarting+=(s,n)=>{ if(n.Uri!=Ui) n.Cancel=true; };
                web.NavigationCompleted+=(s,n)=>Diagnostic("Navigation "+n.IsSuccess+" "+n.WebErrorStatus);
                web.NewWindowRequested+=(s,n)=>n.Handled=true;
                web.PermissionRequested+=(s,p)=>p.State=CoreWebView2PermissionState.Deny;
                web.DownloadStarting+=(s,d)=>d.Cancel=true;
                web.WebMessageReceived+=(s,m)=>{
                    if(m.Source!=Ui || IsDisposed) return;
                    Diagnostic("Received UI request");
                    string request=m.TryGetWebMessageAsString();
                    // Native dialogs must run after the WebView2 callback returns.
                    BeginInvoke(new Action(()=>Receive(request)));
                };
                web.Navigate(Ui);
                flush.Start();
            } catch(Exception ex) {
                Diagnostic("Initialization error "+ex.GetType().Name);
                MessageBox.Show("Cannot start BLINDSPOT. Check Microsoft Edge WebView2 Runtime (x64).\r\n"+
                    "Проверьте наличие Microsoft Edge WebView2 Runtime.\r\n"+ex.Message,Title);
                Close();
            }
        }

        void Send(object payload) {
            if(!IsDisposed && !Disposing && view.CoreWebView2!=null)
                view.CoreWebView2.PostWebMessageAsJson(json.Serialize(payload));
        }

        async void Receive(string message) {
            if(IsDisposed||Disposing||closing||message==null) return;
            if(message=="history:finished"){FinishDrain();return;}
            if(draining&&!message.StartsWith("store:",StringComparison.Ordinal)&&
                !message.StartsWith("receipt:",StringComparison.Ordinal)&&
                !message.StartsWith("reject:",StringComparison.Ordinal))return;
            try {
                if(CountRequest(message)||ArchiveRequest(message)||TeamRequest(message)) return;
                if(message=="scan1"||message=="scan7") {
                    if(scanning) return;
                    scanning=true;
                    try {
                        var snapshot=await Task.Run(()=>Collector.Scan(message=="scan7"?7:1));
                        if(draining||closing||IsDisposed)return;
                        Send(new {type="scan",snapshot});
                        ArchiveRows(snapshot.rows);
                        Diagnostic("Snapshot sent");
                    } finally { scanning=false; }
                    return;
                }
                if(message.StartsWith("hash:",StringComparison.Ordinal)) {
                    var parts=message.Split(new[]{':'},3);
                    int id=Int32.Parse(parts[1],CultureInfo.InvariantCulture);
                    if(parts[2].Length>32*1024*1024)throw new InvalidDataException();
                    using(var hash=SHA256.Create()) {
                        var value=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(parts[2])))
                            .Replace("-","").ToLowerInvariant();
                        Send(new {type="hash",id,value});
                    }
                    return;
                }
                if(dialog) return;
                dialog=true;
                try {
                    if(message=="watch") Watch();
                    else if(message=="stop") { StopWatcher(); Flush(); Send(new {type="folder",path=""}); }
                    else if(message=="print") view.CoreWebView2.ShowPrintUI();
                    else if(message.StartsWith("json:",StringComparison.Ordinal)||message.StartsWith("html:",StringComparison.Ordinal)||
                        message.StartsWith("brief:",StringComparison.Ordinal)) {
                        if(message.Length>32*1024*1024) throw new InvalidDataException();
                        bool summary=message.StartsWith("brief:",StringComparison.Ordinal);
                        string ext=summary?"html":message.Substring(0,4);
                        string prefix=summary?"BlindSpot-Summary-":ext=="html"?"BlindSpot-Technical-":"BlindSpot-";
                        using(var save=new SaveFileDialog{FileName=prefix+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"."+ext,
                            Filter=ext.ToUpperInvariant()+"|*."+ext, AddExtension=true,DefaultExt=ext,RestoreDirectory=true}) {
                            if(save.ShowDialog(this)!=DialogResult.OK) return;
                            if(!String.Equals(Path.GetExtension(save.FileName),"."+ext,StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException();
                            ExportFile.Save(save.FileName,message.Substring(summary?6:5),File.Exists(save.FileName));
                            Send(new {type="saved"});
                        }
                    }
                } finally {dialog=false;}
            } catch(Exception) { Send(new {type="error"}); }
        }

        void Watch() {
            using(var picker=new FolderBrowserDialog{Description="BLINDSPOT • Local folder / Локальная папка",ShowNewFolderButton=false}) {
                if(picker.ShowDialog(this)!=DialogResult.OK) return;
                var path=picker.SelectedPath;
                if(path.StartsWith(@"\\")||new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Network)
                    throw new InvalidOperationException();
                StopWatcher();
                watcher=new FileSystemWatcher(path) {
                    Filter="*", IncludeSubdirectories=true,
                    NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size
                };
                watcher.Created+=Change; watcher.Changed+=Change; watcher.Deleted+=Change;
                watcher.Renamed+=Change;
                watcher.Error+=(s,e)=>{lock(gate) if(s==watcher)dropped=true;};
                watcher.EnableRaisingEvents=true;
                Send(new {type="folder",path});
            }
        }
        void StopWatcher() {
            FileSystemWatcher old;
            lock(gate){old=watcher;watcher=null;}
            if(old!=null)old.Dispose();
        }
        void Change(object sender,FileSystemEventArgs e) {
            lock(gate) {
                if(sender!=watcher) return;
                if(pending.Count>=512) {dropped=true;return;}
                pending.Add(new Row {
                    kind=e.ChangeType.ToString().ToLowerInvariant(),
                    channel="FileSystemWatcher",host=Environment.MachineName,
                    time=DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ",CultureInfo.InvariantCulture),
                    record=(++sequence).ToString(CultureInfo.InvariantCulture), detail=Olympus.Events.Limit(e.FullPath)
                });
            }
        }
        void Flush() {
            Row[] rows;
            bool gap;
            lock(gate) {
                if(pending.Count==0&&!dropped) return;
                rows=pending.ToArray(); pending.Clear(); gap=dropped; dropped=false;
            }
            ArchiveRows(rows);
            Send(new {type="files",host=Environment.MachineName,rows,gap});
        }
    }
}
