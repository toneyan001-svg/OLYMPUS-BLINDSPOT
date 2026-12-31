using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Olympus;

static class TeamTest {
    static void Check(bool value) { if(!value)throw new Exception("Network assertion failed"); }
    static void Reject(Action f) {
        try { f(); }
        catch(Exception) { return; }
        throw new Exception("Unexpected success");
    }
    static void ExpectStage(DeliveryStage stage,Action upload,Refusal reason=Refusal.None) {
        try {upload();}
        catch(DeliveryException error) {Check(error.Stage==stage&&error.Reason==reason);return;}
        throw new Exception("Expected delivery to stop at "+stage);
    }
    internal static Snapshot Sample(Snapshot example) {
        var sample=new Snapshot{host="spoof",at=DateTime.UtcNow.ToString("o")};
        foreach(var c in example.checks)
            sample.checks.Add(new Check {group=c.group,channel=c.channel,count=c.group=="login"?1:0});
        sample.rows.Add(new Row{kind="remote",channel="Security",time=sample.at,host="spoof",record="12",code=4624});
        return sample;
    }
    internal static void Run(Snapshot example) {
        string root=Path.Combine(Path.GetTempPath(),"Olympus-"+Guid.NewGuid().ToString("N"));
        var dir=new LocalStore(root);
        try {
            var secret=Encoding.UTF8.GetBytes("test snapshot record");
            dir.Write("history",secret);
            Check(!File.ReadAllBytes(Path.Combine(root,"history")).SequenceEqual(secret));
            Check(new LocalStore(root).Read("history").SequenceEqual(secret));
            dir.Write("history",new byte[]{11,22,33});
            Check(dir.Read("history").SequenceEqual(new byte[]{11,22,33}));
            var raw=File.ReadAllBytes(Path.Combine(root,"history"));
            raw[raw.Length-1]^=1;File.WriteAllBytes(Path.Combine(root,"history"),raw);
            Reject(()=>dir.Read("history"));
            dir.Delete("history");Check(dir.Read("history")==null);
            // A directory in place of the state file is not a fresh profile.
            Directory.CreateDirectory(Path.Combine(root,"history"));
            Reject(()=>dir.Read("history"));Reject(()=>dir.Delete("history"));
            Directory.Delete(Path.Combine(root,"history"));
            Console.WriteLine("DPAPI restore, replace, corruption and removal passed.");
            var arrivals=new ConcurrentBag<Snapshot>();
            Invitation[] cards;
            var loop=IPAddress.Loopback;
            var token=CancellationToken.None;
            var sample=Sample(example);
            using(var hub=new Hub(dir,(snapshot,reply)=>{arrivals.Add(snapshot);reply.SetResult(true);})){
                hub.Start(loop,0);
                cards=Enumerable.Range(1,10).Select(i=>hub.Invite("PC-"+i,"192.168.0.10")).ToArray();
                Reject(()=>hub.Invite("pc-1","192.168.0.10"));
                Reject(()=>hub.Invite("bad","203.0.113.8"));
                var bad=Lan.Decode<Invitation>(Lan.Encode(cards[0]));
                bad.pin=Lan.NewKey();
                ExpectStage(DeliveryStage.Trust,()=>Lan.UploadTo(loop,hub.ActivePort,bad,sample,token));
                bad.pin=hub.Pin;bad.key=Lan.NewKey();
                ExpectStage(DeliveryStage.Admission,()=>Lan.UploadTo(loop,hub.ActivePort,bad,sample,token));
                Check(arrivals.Count==0);
                Console.WriteLine("Unauthorized token and wrong receiver pin rejected.");
                using(var start=new Barrier(cards.Length)) {
                    var senders=cards.Select(card=>Task.Factory.StartNew(()=>{
                        if(!start.SignalAndWait(TimeSpan.FromSeconds(15)))throw new TimeoutException();
                        Lan.UploadTo(loop,hub.ActivePort,card,sample,token);
                    },token,TaskCreationOptions.LongRunning,TaskScheduler.Default)).ToArray();
                    Task.WaitAll(senders);
                }
                Check(arrivals.Count==10 && arrivals.Select(a=>a.host).Distinct().Count()==10);
                Check(arrivals.All(s=>s.host==s.rows[0].host&&s.host!="spoof"));
                hub.Revoke(cards[0].label);
                Console.WriteLine("Ten concurrent simulated senders passed through TLS on loopback.");
            }
            // The receiver is offline. Stage a new event, then simulate reopening both processes.
            var pending=new Outbox(dir,cards[1]);
            var retry=pending.Transfer(sample,token,(a,b,c)=>{throw new IOException("Offline");});
            Check(!retry.delivered && pending.Pending().rows.Count==1);
            // The receiver validates the frame but declines to confirm delivery.
            int declined=0;
            using(var hub=new Hub(dir,(snapshot,reply)=>{Interlocked.Increment(ref declined);reply.SetResult(false);})) {
                hub.Start(loop,0);
                var refused=pending.Transfer(sample,token,(a,b,c)=>Lan.UploadTo(loop,hub.ActivePort,a,b,c));
                Check(declined==1&&!refused.delivered&&pending.Pending().rows.Count==1);
                Check(refused.problem==DeliveryStage.Confirmation&&refused.reason==Refusal.NotApplied&&pending.Last()=="");
            }
            Console.WriteLine("Receiver refusal preserves the retry queue.");
            // A changed LAN address must not let a new receiver obtain an audit.
            var foreign=new LocalStore(Path.Combine(root,"different-receiver"));
            int unexpected=0;
            using(var other=new Hub(foreign,(s,reply)=>{Interlocked.Increment(ref unexpected);reply.SetResult(true);})) {
                other.Start(loop,0);
                var moved=cards[1].AtAddress("172.16.7.4");
                var refused=new Outbox(dir,moved).Transfer(sample,token,(a,b,c)=>Lan.UploadTo(loop,other.ActivePort,a,b,c));
                Check(refused.problem==DeliveryStage.Trust&&!refused.delivered&&unexpected==0&&pending.Pending().rows.Count==1);
            }
            Console.WriteLine("Address change preserved the queue and refused a different receiver certificate.");
            using(var hub=new Hub(dir,(snapshot,reply)=>{arrivals.Add(snapshot);reply.SetResult(true);})){
                hub.Start(loop,0);
                Check(hub.Pin==cards[1].pin && hub.Labels.Length==9);
                ExpectStage(DeliveryStage.Admission,()=>Lan.UploadTo(loop,hub.ActivePort,cards[0],sample,token));
                var delta=new Snapshot {at=sample.at,host="spoof",checks=sample.checks};
                delta.rows.Add(new Row {kind="failed",channel="Security",time=delta.at,host="spoof",record="13",code=4625});
                var migrated=cards[1].AtAddress("172.16.7.4");
                var resumed=new Outbox(new LocalStore(root),migrated);
                var sent=resumed.Transfer(delta,token,(a,b,c)=>Lan.UploadTo(loop,hub.ActivePort,a,b,c));
                Check(sent.delivered && resumed.Pending()==null && arrivals.Count==11);
                Check(sent.at==new Outbox(new LocalStore(root),cards[1]).Last());
                Check(arrivals.Count(s=>s.host==cards[1].label && s.rows.Count==2)==1);
            }
            Console.WriteLine("Saved identity and revocation verified after restart.");
            var staged=new TaskCompletionSource<TaskCompletionSource<bool>>(TaskCreationOptions.RunContinuationsAsynchronously);
            using(var hub=new Hub(dir,(snapshot,reply)=>staged.TrySetResult(reply))){
                hub.Start(loop,0);
                var malformed=Lan.Decode<Snapshot>(Lan.Encode(sample));
                malformed.checks[0]=malformed.checks[1];
                ExpectStage(DeliveryStage.Confirmation,()=>Lan.UploadTo(loop,hub.ActivePort,cards[3],malformed,token),Refusal.InvalidAudit);
                var ahead=Lan.Decode<Snapshot>(Lan.Encode(sample));
                ahead.at=DateTime.UtcNow.AddMinutes(15).ToString("o");
                ExpectStage(DeliveryStage.Confirmation,()=>Lan.UploadTo(loop,hub.ActivePort,cards[4],ahead,token),Refusal.FutureTime);
                Console.WriteLine("Pinned receiver distinguishes invalid audits from future timestamps.");
                Check(!staged.Task.IsCompleted);
                var enrolled=hub.StillEnrolled(cards[2].label);
                var originalBinding=hub.ReceiptBinding(cards[2].label);
                Check(originalBinding!=cards[2].key&&originalBinding!=Lan.KeyHash(cards[2].key));
                var flight=Task.Factory.StartNew(()=>ExpectStage(DeliveryStage.Confirmation,
                    ()=>Lan.UploadTo(loop,hub.ActivePort,cards[2],sample,token)),token,
                    TaskCreationOptions.LongRunning,TaskScheduler.Default);
                Check(staged.Task.Wait(TimeSpan.FromSeconds(10))&&enrolled());
                hub.Revoke(cards[2].label);
                var replacement=hub.Invite(cards[2].label,"192.168.0.10");
                Check(!enrolled()&&hub.StillEnrolled(replacement.label)());
                Check(originalBinding!=hub.ReceiptBinding(replacement.label));
                Check(staged.Task.Result.TrySetResult(true));
                Check(flight.Wait(TimeSpan.FromSeconds(8)));
            }
            Console.WriteLine("Invalid coverage and late receipt after same-label re-enrollment rejected.");
        } finally {
            if(Directory.Exists(root))Directory.Delete(root,true);
        }
    }
}
