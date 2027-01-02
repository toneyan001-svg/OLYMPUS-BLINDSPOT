using System;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Linq;
using Microsoft.Web.WebView2.WinForms;
using Olympus;

// This partial is compiled into the CI smoke test only. No test command or
// listener can be activated through a production invitation or the renderer.
namespace Olympus {
    sealed partial class Desktop {
        static void RunClients(Invitation[] cards,int port,string mode="single") {
            var clients=new List<Process>();
            var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ProcessAgent.exe");
            try {
                foreach(var card in cards) {
                    var child=Process.Start(new ProcessStartInfo(path) {
                        UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardError=true
                    });
                    clients.Add(child);
                }
                for(int n=0;n<clients.Count;n++) {
                    using(var pipe=clients[n].StandardInput) {
                        pipe.WriteLine(port.ToString(CultureInfo.InvariantCulture));
                        pipe.WriteLine(Convert.ToBase64String(Lan.Encode(cards[n])));
                        pipe.WriteLine(mode);
                    }
                }
                var deadline=Stopwatch.StartNew();
                foreach(var child in clients) {
                    if(!child.WaitForExit(Math.Max(1,25000-(int)deadline.ElapsedMilliseconds)))throw new TimeoutException();
                    if(child.ExitCode!=0) {
                        Console.WriteLine("Test client stopped at check "+child.ExitCode);
                        var detail=child.StandardError.ReadToEnd().Trim();
                        if(System.Text.RegularExpressions.Regex.IsMatch(detail,@"\AProcessAgent phase [0-9] [A-Za-z]{1,64}\z"))
                            Console.WriteLine(detail);
                        throw new InvalidOperationException();
                    }
                }
            } finally {
                foreach(var child in clients){
                    if(!child.HasExited)child.Kill();
                    child.Dispose();
                }
            }
        }
        // The preceding opt-out removed the old checkpoint. Keep the console
        // in the tray and start a clean synthetic session for the capacity test.
        async Task<bool> TestFullQueues(Invitation[] cards,string root) {
            Disconnect();
            await view.CoreWebView2.ExecuteScriptAsync("sessions.local=empty();render();true");
            StartReceiver(IPAddress.Loopback,0);
            TeamRequest("team:remember");
            int port=hub.ActivePort;
            var clock=Stopwatch.StartNew();
            await Task.Run(()=>RunClients(cards,port,"full"));
            var elapsed=clock.ElapsedMilliseconds;
            if(Visible||!tray.Visible||seen.Count!=10||stats.Count!=10)return false;
            const string exact="sessions.local.hosts.length===10 && sessions.local.rows.length===32000 && "+
                "!sessions.local.gap && team.devices.length===10 && team.devices.every(d=>{"+
                "const rows=sessions.local.rows.filter(r=>r.host===d.label);"+
                "const ids=new Set(rows.map(r=>r.record));"+
                "return agentStatus(d)==='online' && !d.audit.gap && d.audit.rows===3200 && "+
                "d.audit.retry?.included===3200 && d.audit.retry.prior===3200 && "+
                "rows.length===3200 && ids.size===3200 && ids.has('71001') && ids.has('90001') && ids.has('93199')})";
            if(await view.CoreWebView2.ExecuteScriptAsync(exact)!="true")return false;
            var bytes=new LocalStore(root).Read("history");
            if(bytes==null||bytes.Length==0)return false;
            await view.CoreWebView2.ExecuteScriptAsync("sessions.local=empty();render();true");
            TeamRequest("team:init");
            if(await view.CoreWebView2.ExecuteScriptAsync(exact)!="true")return false;
            using(var process=Process.GetCurrentProcess()) {
                Console.WriteLine("Full queues verified: ten test processes, 32000 rows, tray delivery ms {0}, checkpoint bytes {1}, console peak working set MiB {2}.",
                    elapsed,bytes.Length,process.PeakWorkingSet64/1048576);
            }
            TeamRequest("team:forget");
            return privateStore.Read("history")==null&&privateStore.Read("receiver-times")==null;
        }
        internal void PendingAtExit() {
            TeamRequest("team:remember");
            archive.Update(DateTime.UtcNow,7);
            archiving=true;
            pending.Add(new Row {host=Environment.MachineName,channel="FileSystemWatcher",
                detail="last-write-test.txt",record="exit-check",kind="changed",
                time=DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ",CultureInfo.InvariantCulture)});
        }
        internal async Task<bool> TestDelivery(Snapshot sample,string root) {
            StartReceiver(IPAddress.Loopback,0);
            var invitation=hub.Invite("SYNTH-01","192.168.0.10");
            var port=hub.ActivePort;
            TeamRequest("team:remember");
            await Task.Run(()=>Lan.UploadTo(IPAddress.Loopback,port,invitation,sample,
                System.Threading.CancellationToken.None));
            // At the time the client sees success, the encrypted history must
            // already be readable by a fresh reader and the UI must show it.
            var restored=Encoding.UTF8.GetString(privateStore.Read("history"));
            var visible=await view.CoreWebView2.ExecuteScriptAsync(
                "sessions.local.rows.filter(r=>r.host==='SYNTH-01'&&r.record==='12').length===1");
            if(visible!="true" || !restored.Contains("SYNTH-01") || restored.Contains(invitation.key) ||
                !seen.ContainsKey("SYNTH-01") || stats["SYNTH-01"].rows!=1 ||
                stats["SYNTH-01"].retry!=null || stats["SYNTH-01"].empty!=10 || stats["SYNTH-01"].gap)return false;
            var fresh=new ReceiptHistory(new LocalStore(root));fresh.Load();
            var last=seen[invitation.label];
            if(fresh.Failed||fresh.Previous(hub.ReceiptBinding(invitation.label))!=last)return false;
            Console.WriteLine("TLS to WebView2 and DPAPI before acknowledgement verified.");
            var cards=new[]{invitation}.Concat(Enumerable.Range(2,9).Select(i=>
                hub.Invite("SYNTH-"+i.ToString("00"),"192.168.0.10"))).ToArray();
            TeamState();
            // Lock the receiver history so File.Replace fails after a valid UI merge.
            // Another workstation should retain its queue and have no last success.
            var token=System.Threading.CancellationToken.None;
            Func<Invitation,Outbox> agent=card=>new Outbox(new LocalStore(Path.Combine(root,card.label)),card);
            using(var locked=File.Open(Path.Combine(root,"history"),FileMode.Open,FileAccess.Read,FileShare.None)) {
                var refused=await Task.Run(()=>agent(cards[1]).Transfer(sample,token,
                    (a,b,c)=>Lan.UploadTo(IPAddress.Loopback,port,a,b,c)));
                if(refused.delivered||refused.problem!=DeliveryStage.Confirmation||refused.reason!=Refusal.NotApplied||
                    agent(cards[1]).Pending()==null||seen.ContainsKey(cards[1].label))return false;
            }
            if(await view.CoreWebView2.ExecuteScriptAsync("historyProblem")!="true")return false;
            TeamRequest("team:retry");
            Console.WriteLine("Locked receiver history withheld confirmation and preserved the agent queue.");
            Disconnect();
            StartReceiver(IPAddress.Loopback,0);
            TeamState();
            port=hub.ActivePort;
            var prior=await view.CoreWebView2.ExecuteScriptAsync(
                "team.devices.every(d=>agentStatus(d)==='waiting'&&!d.last&&!d.audit) && "+
                "team.devices.filter(d=>d.previous).length===1 && team.devices.find(d=>d.label==='SYNTH-01').previous==='"+last+"'");
            if(prior!="true"||seen.Count!=0||stats.Count!=0)return false;
            if(confirmed.Previous(hub.ReceiptBinding(cards[1].label))!="")return false;
            Console.WriteLine("Listener restart shows only the saved receipt, never a live state or a refused upload.");
            // Ten separately bound queues reconnect together, including both
            // an already confirmed duplicate and the failed disk checkpoint.
            var reconnect=Lan.Decode<Snapshot>(Lan.Encode(sample));
            reconnect.checks.Single(c=>c.group=="failed").count=179;
            for(int i=0;i<179;i++)reconnect.rows.Add(new Row{kind="failed",channel="Security",code=4625,
                time=sample.at,host=sample.host,record=(1000+i).ToString()});
            using(var start=new System.Threading.Barrier(cards.Length)) {
                var senders=cards.Select(card=>Task.Factory.StartNew(()=>{
                    if(!start.SignalAndWait(TimeSpan.FromSeconds(15)))throw new TimeoutException();
                    var sent=agent(card).Transfer(reconnect,token,(a,b,c)=>Lan.UploadTo(IPAddress.Loopback,port,a,b,c));
                    if(!sent.delivered||agent(card).Pending()!=null||agent(card).Last()!=sent.at)
                        throw new InvalidOperationException("Retry failed at "+sent.problem);
                },token,TaskCreationOptions.LongRunning,TaskScheduler.Default)).ToArray();
                await Task.WhenAll(senders);
            }
            var actual=await view.CoreWebView2.ExecuteScriptAsync(
                "!historyProblem && sessions.local.rows.filter(r=>r.host.startsWith('SYNTH-')).length===1800 && "+
                "team.devices.length===10 && team.devices.every(d=>d.audit?.rows===180 && agentStatus(d)==='online')");
            restored=Encoding.UTF8.GetString(new LocalStore(root).Read("history"));
            if(actual!="true" || seen.Count!=10 || cards.Any(c=>!restored.Contains(c.label)||restored.Contains(c.key)))return false;
            if(stats.Values.Count(a=>a.retry!=null)!=1||stats[cards[1].label].retry.included!=1||
                stats[cards[1].label].retry.prior!=1||String.IsNullOrEmpty(stats[cards[1].label].retriedAt))return false;
            var nextStats=new AuditStats(sample);
            nextStats.Confirm(stats[cards[1].label]);
            if(nextStats.retry==null||nextStats.retriedAt!=stats[cards[1].label].retriedAt)return false;
            Console.WriteLine("The single previously unconfirmed queue is identified among ten devices.");
            // Discard volatile rows, then use the normal startup restoration path.
            await view.CoreWebView2.ExecuteScriptAsync("sessions.local=empty();render();true");
            TeamRequest("team:init");
            var replay=await view.CoreWebView2.ExecuteScriptAsync(
                "sessions.local.hosts.filter(h=>h.host.startsWith('SYNTH-')).length===10 && "+
                "sessions.local.rows.filter(r=>r.host.startsWith('SYNTH-')).length===1800");
            if(replay!="true")return false;
            Console.WriteLine("Ten independent queues, 1800 records, receiver restart, deduplication, restore and online statuses verified.");
            Disconnect();
            StartReceiver(IPAddress.Loopback,0);
            TeamState();
            int testPort=hub.ActivePort;
            await Task.Run(()=>RunClients(cards,testPort));
            var result=await view.CoreWebView2.ExecuteScriptAsync(
                "team.devices.length===10 && team.devices.every(d=>d.audit?.rows===1 && "+
                "d.audit.retry?.prior===1 && d.audit.retry.included===1 && !!d.audit.retriedAt && "+
                "sessions.local.rows.filter(r=>r.host===d.label&&r.record==='71001').length===1)");
            if(result!="true")return false;
            Console.WriteLine("Ten agent test processes, consent, protected retry and independent UI receipts verified.");
            // A hidden WebView must still confirm a burst within the ordinary
            // transport deadlines. Do not relax timers for a headless runner.
            Disconnect();
            StartReceiver(IPAddress.Loopback,0);
            TeamState();
            testPort=hub.ActivePort;
            var clock=Stopwatch.StartNew();
            TeamRequest("team:hide");
            ArchiveRequest("archive:keep:7");
            await archiveTail;
            await Task.Delay(100);
            if(!archiving)return false;
            try {
                if(Visible||!tray.Visible)return false;
                await Task.Run(()=>RunClients(cards,testPort,"burst"));
                var complete=await view.CoreWebView2.ExecuteScriptAsync(
                    "!historyProblem && team.devices.length===10 && team.devices.every(d=>d.audit?.rows===251 && "+
                    "d.audit.retry?.prior===251 && d.audit.retry.included===251 && !!d.audit.retriedAt && "+
                    "sessions.local.rows.filter(r=>r.host===d.label&&r.record==='71002').length===1 && "+
                    "sessions.local.rows.filter(r=>r.host===d.label&&r.kind==='process'&&r.detail.endsWith('пример.exe')).length===250)");
                if(complete!="true")return false;
                var history=new LocalStore(root).Read("history");
                if(!Encoding.UTF8.GetString(history).Contains("Թեստ-"+new String('界',290)+"-пример.exe"))return false;
                await archiveTail;
                var savedArchive=archive.Update(DateTime.UtcNow);
                if(savedArchive.days!=7||savedArchive.rows!=2510)return false;
                Console.WriteLine("Protected SQLite archive verified for 2510 agent rows.");
                if(!CountRequest("counts:on:1:2")||!File.Exists(privateStore.CountFile)||
                   !CountRequest("counts:off")||File.Exists(privateStore.CountFile))return false;
                var retired=hub.ReceiptBinding(cards[0].label);
                TeamRequest("team:remove:"+cards[0].label);
                var next=hub.Invite(cards[0].label,"192.168.0.10");
                TeamState();
                fresh.Load();
                if(fresh.Previous(retired)!=""||fresh.Previous(hub.ReceiptBinding(next.label))!=""||
                    fresh.Previous(hub.ReceiptBinding(cards[1].label))=="")return false;
                if(await view.CoreWebView2.ExecuteScriptAsync(
                    "team.devices.some(d=>d.label==='SYNTH-01'&&!d.previous&&!d.last&&!d.audit&&agentStatus(d)==='waiting')")!="true")return false;
                TeamRequest("team:forget");
                if(privateStore.Read("receiver-times")!=null||privateStore.Read("history")!=null||File.Exists(privateStore.ArchivePath))return false;
                Console.WriteLine("Revocation, recycled label isolation and opt-out cleanup verified.");
                Console.WriteLine("Tray burst verified: ten processes, 2510 rows, elapsed ms {0}, checkpoint bytes {1}.",
                    clock.ElapsedMilliseconds,history.Length);
                cards[0]=next;
                return await TestFullQueues(cards,root);
            } finally {Show();tray.Visible=false;}

        }
    }
}

class WindowsTest {
    [STAThread]
    static int Main(string[] args){
        if(args.Length==1&&args[0]=="--fleet")return FleetTest.Run();
        if(args.Length==1&&args[0]=="--continuity")return ContinuityTest.Run();
        var snap=Collector.Scan(1);
        if(snap.checks.Count!=11) return 1;
        // Check wire compatibility with the disposable runner's collector.
        // No Windows records leave this process or appear in CI output.
        Lan.Validate(Lan.Decode<Snapshot>(Lan.Encode(snap)),"RUNNER");
        OutboxTest.Run();
        ReceiptsTest.Run();
        TeamTest.Run(snap);
        foreach(var c in snap.checks){
            // Never print host names, accounts or raw logs to CI.
            Console.WriteLine("{0} {1}",c.group,c.status);
            if(c.status=="error" || (c.channel=="System" && c.status!="ok" && c.status!="limited")) return 2;
        }
        Application.EnableVisualStyles();
        Console.WriteLine("WebView2 "+Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString());
        var root=Path.Combine(Path.GetTempPath(),"BlindSpotSmoke-"+Guid.NewGuid().ToString("N"));
        var app=new Desktop(new LocalStore(root));
        app.Diagnostic=Console.WriteLine;
        int code=3;
        var timeout=new Timer{Interval=45000};
        timeout.Tick+=(s,e)=>{timeout.Stop();app.Close();};
        timeout.Start();
        var poll=new Timer{Interval=750};
        var view=(WebView2)app.Controls[0];
        poll.Tick+=async (s,e)=>{
            if(view.CoreWebView2==null) return;
            poll.Stop();
            string state=await view.CoreWebView2.ExecuteScriptAsync(
                "[document.readyState,typeof window.chrome?.webview,document.querySelectorAll('#stats button').length,document.getElementById('mode')?.className,document.querySelector('#stats strong')?.textContent]");
            Console.WriteLine("UI "+state);
            string ready=await view.CoreWebView2.ExecuteScriptAsync(
              "document.querySelector('#mode.real')!==null && document.querySelector('#stats strong')?.textContent==='1' && !document.getElementById('scan').disabled");
            if(ready!="true"){poll.Start();return;}
            try {
                if(!await app.TestDelivery(TeamTest.Sample(snap),root)) throw new InvalidDataException();
                Console.WriteLine("All delivery checks passed.");
            } catch(Exception ex) {
                Console.WriteLine("End-to-end delivery failed: "+ex.GetType().Name);
                code=5;app.Close();return;
            }
            string result=await view.CoreWebView2.ExecuteScriptAsync(
              "document.getElementById('switch').click(); document.querySelector('#mode.demo')!==null && document.querySelectorAll('.lead').length===2");
            code=result=="true"?0:4;
            Console.WriteLine("Simulation "+result);
            if(code==0) {
                string follow=await view.CoreWebView2.ExecuteScriptAsync(
                    "document.querySelectorAll('.lead')[1].click();"+
                    "document.querySelector('[data-action=follow]').click();"+
                    "document.querySelectorAll('dialog .trace-step').length===6 && "+
                    "document.querySelectorAll('dialog .trace-step .amber').length===2 && "+
                    "document.querySelector('dialog').textContent.includes('0xb05')");
                if(follow!="true")code=6;
                Console.WriteLine("Sign-in review "+follow);
                string map=await view.CoreWebView2.ExecuteScriptAsync(
                    "(()=>{if(document.querySelectorAll('dialog .answers article').length!==5)return false;"+
                    "document.querySelector('dialog [data-action=close]').click();"+
                    "document.querySelector('nav [data-action=map]').click();"+
                    "if(document.querySelectorAll('.route-node').length!==3)return false;"+
                    "document.querySelector('[data-pair]').click();"+
                    "return document.querySelectorAll('dialog .entry').length===2;})()");
                if(map!="true")code=7;
                Console.WriteLine("Interactive case map and five answers "+map);
            }
            if(code==0)app.PendingAtExit();
            app.Close();
        };
        poll.Start();
        try {
            Application.Run(app);
            if(code==0){
                var profile=new LocalStore(root);
                var checkpoint=profile.Read("history");
                if(checkpoint==null||!Encoding.UTF8.GetString(checkpoint).Contains("last-write-test.txt")||
                    new EventArchive(profile.ArchivePath).Update(DateTime.UtcNow).rows!=1)
                    throw new InvalidDataException("Last watcher update lost during exit");
                Console.WriteLine("Last pending file event reached history and the archive before shutdown.");
            }
        }
        finally {if(Directory.Exists(root))Directory.Delete(root,true);}
        return code;
    }
}
