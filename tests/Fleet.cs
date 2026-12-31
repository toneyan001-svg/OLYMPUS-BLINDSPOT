using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Olympus;

// Isolated CI. Ten concurrent workers exercise distinct approved profiles.
// A synthetic receipt here checks transport. WebView receipts and storage
// failures are covered independently by the continuity and desktop suites.
static class FleetTest {
    static Snapshot Scan(int device,int start) {
        var s=new Snapshot{host="LAB",at=DateTime.UtcNow.ToString("o")};
        foreach(var q in Collector.Queries)
            s.checks.Add(new Check{channel=q.Channel,group=q.Group,count=q.Group=="failed"?150:0});
        var epoch=new DateTime(2026,1,1,0,0,0,DateTimeKind.Utc);
        for(int i=start;i<start+150;i++)
            s.rows.Add(new Row{host="LAB",time=epoch.AddSeconds(i).ToString("o"),record=i.ToString(),
                channel="Security",code=4625,kind="failed",detail="synthetic-"+device});
        return s;
    }
    static void Require(bool ok){if(!ok)throw new InvalidDataException();}
    static void Exercise(string root,int size) {
        var arrivals=new ConcurrentDictionary<string,Snapshot>();
        var receiver=new LocalStore(Path.Combine(root,"receiver"));
        var cards=new Invitation[size];
        using(var hub=new Hub(receiver,(s,receipt)=>{receipt.TrySetResult(false);})) {
            for(int i=0;i<size;i++) {
                var card=cards[i]=hub.Invite("NODE-"+i,"192.168.0.10");
                var dir=new LocalStore(Path.Combine(root,card.label));
                using(dir.Acquire(true)) {
                    Require(!Outbox.Enroll(dir,card,()=>false)&&dir.Read("agent")==null);
                    Require(Outbox.Enroll(dir,card,()=>true));
                    var outbox=new Outbox(dir,card);
                    Require(!outbox.Transfer(Scan(i,0),CancellationToken.None,(a,b,c)=>{throw new IOException();}).delivered);
                    Require(outbox.Pending().rows.Count==150);
                }
            }
        }
        using(var hub=new Hub(receiver,(s,receipt)=>receipt.TrySetResult(arrivals.TryAdd(s.host,s)))) {
            hub.Start(IPAddress.Loopback,0);
            Require(hub.Labels.Length==size);
            var timer=Stopwatch.StartNew();
            var jobs=Enumerable.Range(0,10).Select(k=>Task.Factory.StartNew(()=>{
                for(int i=k;i<size;i+=10) {
                    var dir=new LocalStore(Path.Combine(root,cards[i].label));
                    using(dir.Acquire(true)) {
                        var card=Lan.Decode<Invitation>(dir.Read("agent"));
                        var box=new Outbox(dir,card);
                        var result=box.Transfer(Scan(i,100),CancellationToken.None,
                            (a,b,c)=>Lan.UploadTo(IPAddress.Loopback,hub.ActivePort,a,b,c));
                        Require(result.delivered&&result.count==250&&box.Pending()==null&&box.Last()==result.at);
                    }
                }
            },CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default)).ToArray();
            Task.WaitAll(jobs);
            Require(arrivals.Count==size);
            for(int i=0;i<size;i++){
                var s=arrivals[cards[i].label];
                Require(s.retry!=null&&s.retry.prior==150&&s.retry.included==150&&!s.gap&&s.checks.Count==11);
                Require(s.rows.Count==250&&s.rows.All(r=>r.host==s.host&&r.detail=="synthetic-"+i));
                Require(s.rows.Select(r=>Int32.Parse(r.record)).OrderBy(n=>n).SequenceEqual(Enumerable.Range(0,250)));
            }
            Console.WriteLine("Fleet verified: {0} approved profiles, {1} unique rows, 10 TLS workers, elapsed ms {2}.",
                size,size*250,timer.ElapsedMilliseconds);
        }
    }
    internal static int Run(){
        if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true"||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")!="github-hosted")return 91;
        var root=Path.Combine(Path.GetTempPath(),"BlindSpotFleet-"+Guid.NewGuid().ToString("N"));
        try {
            foreach(int count in new[]{10,50,100})Exercise(Path.Combine(root,count.ToString()),count);
            return 0;
        } catch(Exception ex){Console.WriteLine("Fleet failed: "+ex.GetBaseException().GetType().Name);return 92;}
        finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}
