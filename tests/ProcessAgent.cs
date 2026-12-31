using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Threading;
using System.Text;
using Olympus;

// CI-only entry point compiled separately with the same agent sources.
// Invitations arrive over redirected stdin. Never use CLI arguments, log
// credentials, query a local Windows log or contact the invitation's LAN IP.
internal static class ProcessAgent {
    // Only the CI executable reads a test clock tick over an inherited pipe.
    // Every round uses the ordinary outbox, real TLS and a fixed loopback IP.
    static int Continuity(StreamReader input,LocalStore store,Invitation card) {
        var epoch=new DateTime(2025,1,1,0,0,0,DateTimeKind.Utc);
        Console.WriteLine("ready");Console.Out.Flush();
        for(int cycle=0;cycle<6;cycle++) {
            var line=input.ReadLine();
            if(line==null)return 51;
            int port=Int32.Parse(line,CultureInfo.InvariantCulture);
            bool disconnected=card.label=="LIVE-10"&&cycle>=1&&cycle<=4;
            var audit=new Snapshot {host="SYNTHETIC",at=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture)};
            foreach(var q in Collector.Queries)
                audit.checks.Add(new Check{channel=q.Channel,group=q.Group,count=q.Group=="failed"?250:0});
            for(int n=cycle*100;n<cycle*100+250;n++)
                audit.rows.Add(new Row {host=audit.host,kind="failed",code=4625,channel="Security",
                    record=n.ToString(CultureInfo.InvariantCulture),time=epoch.AddSeconds(n).ToString("o",CultureInfo.InvariantCulture)});
            var result=new Outbox(store,card).Transfer(audit,CancellationToken.None,
                (a,s,c)=>Lan.UploadTo(IPAddress.Loopback,port,a,s,c));
            var disk=new Outbox(store,card);
            var saved=disk.Pending();
            if(disconnected) {
                if(result.delivered||result.problem!=DeliveryStage.Connect||saved==null||
                    saved.rows.Count!=150+100*cycle||saved.gap||disk.Last()=="")return 52;
            } else {
                int expected=card.label=="LIVE-10"&&cycle==5?650:250;
                if(!result.delivered||saved!=null||result.count!=expected||result.gap||result.at!=disk.Last())return 53;
            }
            Console.WriteLine(disconnected?"queued":"received");Console.Out.Flush();
        }
        return 0;
    }
    [STAThread]
    static int Main(string[] args) {
        if(args.Length==1&&args[0]=="--window")return Agent.CheckWindows();
        string root=Path.Combine(Path.GetTempPath(),"BlindSpotProcess-"+Guid.NewGuid().ToString("N"));
        int phase=1;
        try {
            // The Framework parent uses Console.InputEncoding for its pipe
            // writer. Consume its optional Unicode preamble even when this
            // windowless child has no console or has another code page.
            var input=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8,true);
            int port=Int32.Parse(input.ReadLine(),CultureInfo.InvariantCulture);
            phase=2;
            var card=Lan.Decode<Invitation>(Convert.FromBase64String(input.ReadLine()));
            var mode=input.ReadLine();
            bool burst=mode=="burst",full=mode=="full";
            if(!burst&&!full&&mode!="single"&&mode!="continuity")return 10;
            int expected=full?Outbox.Capacity:burst?251:1;
            phase=3;
            var store=new LocalStore(root);
            using(store.Acquire(true)) {
                phase=4;
                if(Outbox.Enroll(store,card,()=>false)||store.Read("agent")!=null||store.Read("queue")!=null)return 11;
                phase=5;
                if(!Outbox.Enroll(store,card,()=>true))return 12;
                phase=6;
                if(mode=="continuity")return Continuity(input,store,card);
                var audit=new Snapshot{host="SYNTHETIC",at=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture)};
                foreach(var q in Collector.Queries)
                    audit.checks.Add(new Check{channel=q.Channel,group=q.Group,
                        count=q.Group=="login"?1:full&&q.Group=="failed"?249:
                            burst&&q.Channel=="Security"&&q.Group=="process"?250:0});
                audit.rows.Add(new Row{host=audit.host,time=audit.at,kind="remote",channel="Security",
                    code=4624,record=burst?"71002":"71001",account="LAB\\synthetic",source="192.0.2.10",logon="0xc01"});
                if(full) {
                    // Prior queued rows cover multiple scans. Each scan's
                    // source summary only describes its own latest matches.
                    var now=DateTime.UtcNow;
                    for(int i=1;i<Outbox.Capacity;i++)audit.rows.Add(new Row {
                        host=audit.host,time=now.AddSeconds(-i).ToString("o",CultureInfo.InvariantCulture),
                        kind="failed",channel="Security",code=4625,account="LAB\\test",
                        record=(90000+i).ToString(CultureInfo.InvariantCulture)
                    });
                }
                if(burst) {
                    string path="C:\\Lab\\Թեստ-"+new String('界',290)+"-пример.exe";
                    for(int i=0;i<250;i++)audit.rows.Add(new Row {
                        host=audit.host,time=audit.at,kind="process",channel="Security",code=4688,
                        account="LAB\\synthetic",logon="0xc01",detail=path,
                        record=(75000+i).ToString(CultureInfo.InvariantCulture)
                    });
                }
                var offline=new Outbox(store,card).Transfer(audit,CancellationToken.None,
                    (a,s,c)=>{throw new IOException("Simulated offline");});
                if(offline.delivered)return 13;
            }
            // Reopen from the protected pairing and queue, as the agent does
            // after a restart. A fresh scan overlapping all or part of the
            // queue must preserve the exact count.
            phase=7;
            store=new LocalStore(root);
            using(store.Acquire(true)) {
                var saved=Lan.Decode<Invitation>(store.Read("agent"));
                var box=new Outbox(store,saved);
                phase=8;
                var audit=box.Pending();
                if(audit==null||audit.rows.Count!=expected||box.Last()!="")return 14;
                if(full)audit.rows=audit.rows.GetRange(0,250);
                phase=9;
                var sent=box.Transfer(audit,CancellationToken.None,
                    (a,s,c)=>Lan.UploadTo(IPAddress.Loopback,port,a,s,c));
                if(!sent.delivered)return 20+(int)sent.problem;
                if(sent.count!=expected||sent.gap||box.Pending()!=null||box.Last()!=sent.at)return 15;
            }
            return 0;
        } catch(Exception ex) {
            // Never print the exception message or process inputs.
            Console.Error.WriteLine("ProcessAgent phase "+phase+" "+ex.GetType().Name);
            return 30+phase;
        }
        finally {if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}
