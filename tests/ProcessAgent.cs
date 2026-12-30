using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Threading;
using Olympus;

// CI-only entry point compiled separately with the same agent sources.
// Invitations arrive over redirected stdin. Never use CLI arguments, log
// credentials, query a local Windows log or contact the invitation's LAN IP.
internal static class ProcessAgent {
    static int Main() {
        string root=Path.Combine(Path.GetTempPath(),"BlindSpotProcess-"+Guid.NewGuid().ToString("N"));
        try {
            int port=Int32.Parse(Console.ReadLine(),CultureInfo.InvariantCulture);
            var card=Lan.Decode<Invitation>(Convert.FromBase64String(Console.ReadLine()));
            var store=new LocalStore(root);
            using(store.Acquire(true)) {
                if(Outbox.Enroll(store,card,()=>false)||store.Read("agent")!=null||store.Read("queue")!=null)return 11;
                if(!Outbox.Enroll(store,card,()=>true))return 12;
                var audit=new Snapshot{host="SYNTHETIC",at=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture)};
                foreach(var q in Collector.Queries)
                    audit.checks.Add(new Check{channel=q.Channel,group=q.Group,count=q.Group=="login"?1:0});
                audit.rows.Add(new Row{host=audit.host,time=audit.at,kind="remote",channel="Security",
                    code=4624,record="71001",account="LAB\\synthetic",source="192.0.2.10",logon="0xc01"});
                var offline=new Outbox(store,card).Transfer(audit,CancellationToken.None,
                    (a,s,c)=>{throw new IOException("Simulated offline");});
                if(offline.delivered)return 13;
            }
            // Reopen from the protected pairing and queue, as the agent does
            // after a restart. A second identical scan must deliver one row.
            store=new LocalStore(root);
            using(store.Acquire(true)) {
                var saved=Lan.Decode<Invitation>(store.Read("agent"));
                var box=new Outbox(store,saved);
                var audit=box.Pending();
                if(audit==null||audit.rows.Count!=1||box.Last()!="")return 14;
                var sent=box.Transfer(audit,CancellationToken.None,
                    (a,s,c)=>Lan.UploadTo(IPAddress.Loopback,port,a,s,c));
                if(!sent.delivered)return 20+(int)sent.problem;
                if(sent.count!=1||box.Pending()!=null||box.Last()!=sent.at)return 15;
            }
            return 0;
        } catch(Exception) {return 30;}
        finally {if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}
