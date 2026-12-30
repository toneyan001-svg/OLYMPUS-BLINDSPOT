using System;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;
using Olympus;

class WindowsTest {
    [STAThread]
    static int Main(){
        var snap=Collector.Scan(1);
        if(snap.checks.Count!=11) return 1;
        foreach(var c in snap.checks){
            // Never print host names, accounts or raw logs to CI.
            Console.WriteLine("{0} {1}",c.group,c.status);
            if(c.status=="error" || (c.channel=="System" && c.status!="ok" && c.status!="limited")) return 2;
        }
        Application.EnableVisualStyles();
        var app=new Desktop();
        int code=3;
        var timeout=new Timer{Interval=90000};
        timeout.Tick+=(s,e)=>{timeout.Stop();app.Close();};
        timeout.Start();
        var poll=new Timer{Interval=750};
        var view=(WebView2)app.Controls[0];
        poll.Tick+=async (s,e)=>{
            if(view.CoreWebView2==null) return;
            poll.Stop();
            string ready=await view.CoreWebView2.ExecuteScriptAsync(
              "typeof sessions!=='undefined' && sessions.local.hosts.length===1 && !scan && document.querySelectorAll('#stats button').length===4");
            if(ready!="true"){poll.Start();return;}
            string result=await view.CoreWebView2.ExecuteScriptAsync(
              "document.getElementById('switch').click(); mode==='demo' && leads.length===2");
            code=result=="true"?0:4;
            app.Close();
        };
        poll.Start();
        Application.Run(app);
        return code;
    }
}
