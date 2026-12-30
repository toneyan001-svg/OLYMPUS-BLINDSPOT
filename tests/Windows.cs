using System;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;
using Olympus;

class WindowsTest {
    [STAThread]
    static int Main(){
        var snap=Collector.Scan(1);
        if(snap.checks.Count!=11) return 1;
        OutboxTest.Run();
        TeamTest.Run(snap);
        foreach(var c in snap.checks){
            // Never print host names, accounts or raw logs to CI.
            Console.WriteLine("{0} {1}",c.group,c.status);
            if(c.status=="error" || (c.channel=="System" && c.status!="ok" && c.status!="limited")) return 2;
        }
        Application.EnableVisualStyles();
        Console.WriteLine("WebView2 "+Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString());
        var app=new Desktop();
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
            string result=await view.CoreWebView2.ExecuteScriptAsync(
              "document.getElementById('switch').click(); document.querySelector('#mode.demo')!==null && document.querySelectorAll('.lead').length===2");
            code=result=="true"?0:4;
            Console.WriteLine("Simulation "+result);
            app.Close();
        };
        poll.Start();
        Application.Run(app);
        return code;
    }
}
