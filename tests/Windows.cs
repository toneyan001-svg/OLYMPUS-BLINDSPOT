using System;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.IO;
using System.Net;
using System.Text;
using System.Linq;
using Microsoft.Web.WebView2.WinForms;
using Olympus;

// This partial is compiled into the CI smoke test only. No test command or
// listener can be activated through a production invitation or the renderer.
namespace Olympus {
    sealed partial class Desktop {
        internal async Task<bool> TestDelivery(Snapshot sample) {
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
            return visible=="true" && restored.Contains("SYNTH-01") && !restored.Contains(invitation.key) &&
                seen.ContainsKey("SYNTH-01");
        }
    }
}

class WindowsTest {
    [STAThread]
    static int Main(){
        var snap=Collector.Scan(1);
        if(snap.checks.Count!=11) return 1;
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
                if(!await app.TestDelivery(TeamTest.Sample(snap))) throw new InvalidDataException();
                Console.WriteLine("TLS to WebView2 and DPAPI before acknowledgement verified.");
            } catch(Exception ex) {
                Console.WriteLine("End-to-end delivery failed: "+ex.GetType().Name);
                code=5;app.Close();return;
            }
            string result=await view.CoreWebView2.ExecuteScriptAsync(
              "document.getElementById('switch').click(); document.querySelector('#mode.demo')!==null && document.querySelectorAll('.lead').length===2");
            code=result=="true"?0:4;
            Console.WriteLine("Simulation "+result);
            app.Close();
        };
        poll.Start();
        try { Application.Run(app); }
        finally {if(Directory.Exists(root))Directory.Delete(root,true);}
        return code;
    }
}
