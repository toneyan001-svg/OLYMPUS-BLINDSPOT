using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;
using Olympus;

// Compiled into Smoke.exe only. Keep this independent of the short smoke
// test and its startup deadline. No real invitations, routes or device logs.
static class ContinuityTest {
    internal static int Run() {
        if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true"||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")!="github-hosted")return 91;
        Application.EnableVisualStyles();
        var root=Path.Combine(Path.GetTempPath(),"BlindSpotContinuity-"+Guid.NewGuid().ToString("N"));
        var app=new Desktop(new LocalStore(root));
        var view=(WebView2)app.Controls[0];
        int code=92;
        var deadline=new Timer{Interval=210000};
        var poll=new Timer{Interval=750};
        deadline.Tick+=(s,e)=>{deadline.Stop();app.Close();};
        poll.Tick+=async (s,e)=>{
            if(view.CoreWebView2==null)return;
            poll.Stop();
            try {
                if(await view.CoreWebView2.ExecuteScriptAsync(
                    "!!document.querySelector('#mode.real') && !document.getElementById('scan').disabled")!="true"){
                    poll.Start();return;
                }
                await app.TestContinuity();
                code=0;
            } catch(Exception ex) {
                // Suppress exception text, redirected input and computer details.
                Console.WriteLine("Continuity failed: "+ex.GetType().Name);
            }
            app.Close();
        };
        deadline.Start();poll.Start();
        try {Application.Run(app);}
        finally {if(Directory.Exists(root))Directory.Delete(root,true);}
        return code;
    }
}

namespace Olympus {
    sealed partial class Desktop {
        static async Task ReadRound(List<Process> clients,int cycle) {
            var all=Task.WhenAll(clients.Select(p=>p.StandardOutput.ReadLineAsync()));
            if(await Task.WhenAny(all,Task.Delay(25000))!=all)throw new TimeoutException();
            var replies=await all;
            for(int i=0;i<replies.Length;i++) {
                string expected=cycle<0?"ready":i==9&&cycle>=1&&cycle<=4?"queued":"received";
                if(replies[i]!=expected) {
                    Console.WriteLine("Missing synthetic reply at round {0}, slot {1}.",cycle,i+1);
                    throw new InvalidDataException();
                }
            }
        }
        async Task AssertView(string condition,int cycle) {
            if(await view.CoreWebView2.ExecuteScriptAsync(condition)!="true") {
                Console.WriteLine("Continuity view mismatch at round "+cycle);
                throw new InvalidDataException();
            }
        }
        internal async Task TestContinuity() {
            var clients=new List<Process>();
            var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ProcessAgent.exe");
            await view.CoreWebView2.ExecuteScriptAsync("sessions.local=empty();render();true");
            StartReceiver(IPAddress.Loopback,0);
            TeamRequest("team:hide");
            try {
                // A bound, non-listening test port ensures a real connection
                // failure without sending to an arbitrary listener or the LAN.
                using(var outage=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp)) {
                    outage.ExclusiveAddressUse=true;
                    outage.Bind(new IPEndPoint(IPAddress.Loopback,0));
                    int closed=((IPEndPoint)outage.LocalEndPoint).Port;
                    for(int i=1;i<=10;i++) {
                        var card=hub.Invite("LIVE-"+i.ToString("00",CultureInfo.InvariantCulture),"192.168.0.10");
                        var child=Process.Start(new ProcessStartInfo(path) {
                            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
                            RedirectStandardOutput=true,RedirectStandardError=true
                        });
                        clients.Add(child);
                        child.StandardInput.WriteLine(hub.ActivePort.ToString(CultureInfo.InvariantCulture));
                        child.StandardInput.WriteLine(Convert.ToBase64String(Lan.Encode(card)));
                        child.StandardInput.WriteLine("continuity");
                        child.StandardInput.Flush();
                    }
                    TeamRequest("team:remember");
                    await ReadRound(clients,-1);
                    var clock=Stopwatch.StartNew();
                    for(int cycle=0;cycle<6;cycle++) {
                        int wait=cycle*30000-(int)clock.ElapsedMilliseconds;
                        if(wait>0)await Task.Delay(wait);
                        if(Visible||!tray.Visible)throw new InvalidOperationException();
                        long start=clock.ElapsedMilliseconds;
                        for(int i=0;i<10;i++){
                            int port=i==9&&cycle>=1&&cycle<=4?closed:hub.ActivePort;
                            clients[i].StandardInput.WriteLine(port.ToString(CultureInfo.InvariantCulture));
                            clients[i].StandardInput.Flush();
                        }
                        await ReadRound(clients,cycle);
                        long elapsed=clock.ElapsedMilliseconds-start;
                        int retained=cycle==5?7500:2500+900*cycle;
                        string status=cycle==4?"team.devices.filter(d=>agentStatus(d)==='stale').length===1 && "+
                            "team.devices.some(d=>d.label==='LIVE-10' && agentStatus(d)==='stale')":
                            "team.devices.every(d=>agentStatus(d)==='online')";
                        await AssertView("!historyProblem && !sessions.local.gap && team.devices.length===10 && "+
                            "sessions.local.rows.length==="+retained+" && "+status,cycle);
                        using(var process=Process.GetCurrentProcess()) {
                            Console.WriteLine("Continuity round {0}: {1} records, responses ms {2}, console working set MiB {3}.",
                                cycle,retained,elapsed,process.WorkingSet64/1048576);
                        }
                        if(cycle==4) {
                            UpdateTray();
                            if(watch.Online!=9||watch.Stale!=1||!tray.Text.Contains("9/10")||notifyInTray)
                                throw new InvalidDataException();
                            Disconnect();
                            StartReceiver(IPAddress.Loopback,0);TeamState();
                            await AssertView("team.devices.length===10 && team.devices.every(d=>"+
                                "agentStatus(d)==='waiting' && !d.last && !!d.previous && !d.audit)",cycle);
                        }
                    }
                }
                foreach(var child in clients)
                    if(!child.WaitForExit(5000)||child.ExitCode!=0)throw new InvalidOperationException();
                const string complete="!historyProblem && !sessions.local.gap && sessions.local.rows.length===7500 && "+
                    "team.devices.length===10 && team.devices.every(d=>{"+
                    "const rows=sessions.local.rows.filter(r=>r.host===d.label);"+
                    "const ids=new Set(rows.map(r=>r.record));"+
                    "return rows.length===750 && ids.size===750 && Array.from({length:750},(_,i)=>ids.has(String(i))).every(Boolean) && "+
                    "agentStatus(d)==='online' && (d.label==='LIVE-10'?d.audit.rows===650 && "+
                    "d.audit.retry.prior===550 && d.audit.retry.included===550:d.audit.rows===250&&!d.audit.retry)})";
                await AssertView(complete,6);
                UpdateTray();
                if(watch.Stale!=0||watch.Online!=10||!tray.Text.Contains("10/10"))throw new InvalidDataException();
                await view.CoreWebView2.ExecuteScriptAsync("sessions.local=empty();render();true");
                TeamRequest("team:init");
                await AssertView(complete,7);
                Console.WriteLine("Continuity verified: six rounds, ten processes, four connection failures, stale state, restart and 7500 unique restored rows.");
            } finally {
                foreach(var child in clients) {
                    if(!child.HasExited)child.Kill();
                    child.Dispose();
                }
                Show();tray.Visible=false;
            }
        }
    }
}
