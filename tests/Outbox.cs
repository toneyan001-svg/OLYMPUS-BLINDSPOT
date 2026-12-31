using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus;

static class OutboxTest {
    static void Check(bool condition,string name) {
        if(!condition)throw new Exception("Outbox check failed: "+name);
    }
    static Snapshot Sample(int start,int count) {
        var s=new Snapshot{host="SYNTH",at="2025-01-02T00:00:00.000Z"};
        var epoch=new DateTime(2025,1,1,0,0,0,DateTimeKind.Utc);
        for(int i=start;i<start+count;i++)s.rows.Add(new Row {
            time=epoch.AddSeconds(i).ToString("yyyy-MM-ddTHH:mm:ss.fffZ",System.Globalization.CultureInfo.InvariantCulture),
            host=s.host,channel="Security",kind="failed",record=i.ToString(),code=4625
        });
        return s;
    }
    // Deliberately fragment both the header and the payload. A synchronous
    // read is a test failure, including in the invitation stage.
    sealed class Fragments:MemoryStream {
        internal Fragments(byte[] bytes):base(bytes,false){}
        public override int Read(byte[] buffer,int offset,int count) {
            throw new InvalidOperationException("Unexpected blocking read");
        }
        public override async Task<int> ReadAsync(byte[] buffer,int offset,int count,CancellationToken token) {
            await Task.Yield();
            token.ThrowIfCancellationRequested();
            return base.Read(buffer,offset,Math.Min(2,count));
        }
    }
    static byte[] Header(int n) {
        return BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder(n));
    }
    static async Task TestFragments() {
        var secret=Lan.NewKey();
        var credential=System.Text.Encoding.ASCII.GetBytes(secret);
        var payload=Lan.Encode(Sample(0,2));
        using(var wire=new Fragments(credential.Concat(Header(payload.Length)).Concat(payload).Concat(new byte[]{42}).ToArray())) {
            Check(await Lan.ReadHashAsync(wire)==Lan.KeyHash(secret),"partial authentication reads");
            Check((await Lan.FrameAsync(wire)).SequenceEqual(payload)&&wire.Position==wire.Length-1,"read exactly one frame");
        }
        foreach(int n in new[]{0,-1,Lan.Max+1,Int32.MaxValue}) {
            using(var wire=new Fragments(Header(n))) {
                try {await Lan.FrameAsync(wire);throw new Exception("Frame length accepted");}
                catch(InvalidDataException){Check(wire.Position==4,"reject length before body");}
            }
        }
        foreach(byte[] cut in new[]{new byte[0],Header(1).Take(3).ToArray(),Header(4).Concat(new byte[]{1,2,3}).ToArray()}) {
            using(var wire=new Fragments(cut)) {
                try {await Lan.FrameAsync(wire);throw new Exception("Truncated frame accepted");}
                catch(EndOfStreamException){}
            }
        }
        using(var wire=new Fragments(credential.Take(63).ToArray())) {
            try {await Lan.ReadHashAsync(wire);throw new Exception("Truncated credential accepted");}
            catch(EndOfStreamException){}
        }
        Console.WriteLine("Asynchronous fragmented invitation, frame length, payload and EOF checks passed.");
    }
    static void TestSchema() {
        var source=Sample(1,1);
        foreach(var query in Collector.Queries)
            source.checks.Add(new Check {group=query.Group,channel=query.Channel,count=query.Group=="failed"?1:0});
        source.checks.Reverse();
        source.checks.First().status="denied";
        Check(source.checks.Count==11&&source.checks.Count(c=>c.group=="process")==2,"eleven distinct sources");
        Check(Lan.Validate(source,"PC-01").rows[0].host=="PC-01","slot rebind, order independent, denied channel");
        foreach(var mutate in new Action<Snapshot>[] {
            s=>s.checks[0]=s.checks[1],
            s=>s.checks[0].channel="Security",
            s=>s.checks[2].channel="Security",
            s=>s.checks[0].group="unknown",
            s=>s.checks[0].status="success",
            s=>{s.checks[0].count=250;s.checks[0].skipped=1;},
            s=>s.checks.RemoveAt(0),
            s=>s.rows[0].channel="FileSystemWatcher",
            s=>s.rows[0].code=4624,
            s=>s.rows[0].kind="remote",
            s=>s.rows[0].detail=null,
            s=>s.rows[0].logon="0x123",
            s=>s.rows[0].sourcePort="70000",
            s=>s.rows[0].outboundTcp=true,
            s=>s.retry=new RetryInfo{prior=-1},
            s=>s.retry=new RetryInfo{prior=1,included=-1},
            s=>s.retry=new RetryInfo{prior=2,included=2},
            s=>s.retry=new RetryInfo{prior=0,included=1},
            s=>s.retry=new RetryInfo{prior=1,included=0},
            s=>{s.retry=new RetryInfo{prior=3201,included=0};s.gap=true;},
            s=>s.at=DateTime.UtcNow.AddMinutes(10).ToString("o")
        }) {
            var invalid=Lan.Decode<Snapshot>(Lan.Encode(source));
            mutate(invalid);
            bool refused=false;
            try {Lan.Validate(invalid,"PC-01");}
            catch(InvalidDataException){refused=true;}
            Check(refused,"inconsistent audit rejected");
        }
        foreach(var change in new Action<Snapshot,string>[] {
            (s,v)=>s.at=v,(s,v)=>s.checks[0].oldest=v,(s,v)=>s.rows[0].time=v
        }) {
            foreach(var future in new[]{true,false}) {
                var invalid=Lan.Decode<Snapshot>(Lan.Encode(source));
                change(invalid,future?DateTime.UtcNow.AddMinutes(10).ToString("o"):"not UTC");
                Refusal reason=Refusal.None;
                try {Lan.Validate(invalid,"PC-01",out reason); throw new Exception("Invalid timestamp accepted");}
                catch(InvalidDataException) {
                    Check(reason==(future?Refusal.FutureTime:Refusal.InvalidAudit),"clock vs format refusal");
                }
            }
        }
        for(int i=-1;i<=255;i++) {
            try {Lan.CheckAdmission(i);Check(i==1,"admission byte");}
            catch(DeliveryException ex) {
                Check(i!=1&&ex.Stage==DeliveryStage.Admission,"failed admission");
                Check(ex.Reason==(i==6?Refusal.Busy:Refusal.None),"busy only during admission");
            }
            try {Lan.CheckReceipt(i);Check(i==2,"unrecognized receipt accepted");}
            catch(DeliveryException ex) {
                Check(i!=2&&ex.Stage==DeliveryStage.Confirmation,"failed receipt");
                Check(ex.Reason==(i>=3&&i<=5?(Refusal)i:Refusal.None),"receipt reason");
            }
        }
        Console.WriteLine("Verified all reply bytes and EOF. Only 2 is success.");
        Console.WriteLine("Audit contract: order-independent checks, duplicate sources, counts, event kinds and future times verified.");
    }
    static void ReceiptHistoryTest(LocalStore dir,string root) {
        const string at="2026-01-02T01:02:03.0000000Z";
        const string newer="2026-01-03T01:02:03.0000000Z";
        string first=Lan.NewKey(),second=Lan.NewKey();
        var log=new ReceiptHistory(dir);
        log.Load();
        Check(!log.Failed&&log.Previous(first)==""&&dir.Read("receiver-times")==null,"fresh history has no times");
        log.Confirm(first,at);
        log.Confirm(second,newer);
        log.Save();
        string path=Path.Combine(root,"receiver-times");
        Check(!System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains(at),"timestamps protected on disk");
        var again=new ReceiptHistory(new LocalStore(root));
        again.Load();
        Check(!again.Failed&&again.Previous(first)==at&&again.Previous(second)==newer,"recover per-invitation times");
        Check(again.Previous(Lan.NewKey())=="","fresh identity cannot inherit a time");
        again.Remove(second);again.Save();log.Load();
        Check(log.Previous(first)==at&&log.Previous(second)=="","remove only revoked timestamp");
        log.Forget();
        Check(!File.Exists(path)&&log.Previous(first)=="","erase receipt cache");
        Directory.CreateDirectory(path);
        log.Confirm(first,newer);log.Save();
        Check(log.Failed,"surface an unavailable cache");
        Directory.Delete(path);log.Save();again.Load();
        Check(!log.Failed&&again.Previous(first)==newer,"retry after transient write error");
        var damaged=File.ReadAllBytes(path);damaged[damaged.Length/2]^=1;File.WriteAllBytes(path,damaged);
        log.Load();log.Confirm(first,at);log.Save();
        Check(log.Failed&&log.Previous(first)==""&&File.ReadAllBytes(path).SequenceEqual(damaged),"never overwrite unreadable status data");
        log.Forget();
        Check(!log.Failed&&!File.Exists(path),"explicit removal after damage");
        Console.WriteLine("Protected receipt times, membership isolation, retry, removal and corruption verified.");
    }
    static void Main(){ Run(); }
    internal static void Run() {
        TestFragments().GetAwaiter().GetResult();
        TestSchema();
        var window=new AdmissionWindow();
        Check(window.TryStart("one",0)&&window.TryStart("two",0),"independent senders");
        window.Finish("two");
        Check(!window.TryStart("two",9999)&&window.TryStart("two",10000),"rate limit boundary");
        Check(!window.TryStart("one",11001),"active transfer outlives rate limit");
        window.Finish("one");
        Check(window.TryStart("one",11002),"retry after previous completion");
        window.Revoke("one");
        Check(!window.TryStart("one",11003),"old in-flight owner retained until cleanup");
        window.Finish("one");
        Check(window.TryStart("one",11004),"retired state cleaned");
        Console.WriteLine("One in-flight audit per invitation across the rate limit verified.");
        var root=Path.Combine(Path.GetTempPath(),"BlindSpotOutbox-"+Guid.NewGuid().ToString("N"));
        var dir=new LocalStore(root);
        var invite=new Invitation{address="192.168.0.10",version=1,label="SYNTH",key=Lan.NewKey(),pin=Lan.NewKey()};
        try {
            ReceiptHistoryTest(dir,root);
            using(dir.Acquire(false))
            using(dir.Acquire(true)) {
                foreach(var role in new[]{false,true}) {
                    bool exclusive=false;
                    try {using(new LocalStore(root).Acquire(role)){}}
                    catch(IOException){exclusive=true;}
                    Check(exclusive,"only one writer per profile and role");
                }
            }
            using(new LocalStore(root).Acquire(false)){}
            using(new LocalStore(root).Acquire(true)){}
            Console.WriteLine("Independent console and agent profile locks released and reacquired.");
            bool prompted=false;
            Check(!Outbox.Enroll(dir,invite,()=>{prompted=true;return false;})&&prompted&&
                dir.Read("agent")==null&&dir.Read("queue")==null,"declining approval leaves no pairing or queue");
            Check(Outbox.Enroll(dir,invite,()=>true),"explicit consent stores pairing");
            bool duplicate=false;
            try {Outbox.Enroll(dir,invite,()=>true);}catch(InvalidOperationException){duplicate=true;}
            Check(duplicate&&Lan.Decode<Invitation>(dir.Read("agent")).key==invite.key,"existing pairing not replaced");
            dir.Delete("agent");
            var box=new Outbox(dir,invite);
            bool checkpoint=false;
            var result=box.Transfer(Sample(1,5),CancellationToken.None,(receiver,rows,token)=>{
                checkpoint=new Outbox(new LocalStore(root),receiver).Pending().rows.Count==5;
                throw new IOException("Simulated outage");
            });
            Check(checkpoint&&!result.delivered&&result.count==5,"write before attempted upload");
            Check(box.Pending().retry==null,"initial attempt is not a retry");
            var fresh=new Outbox(new LocalStore(root),invite);
            var moved=invite.AtAddress("10.20.30.40");
            Check(moved.key==invite.key&&moved.pin==invite.pin&&moved.label==invite.label&&
                moved.address=="10.20.30.40"&&invite.address=="192.168.0.10","only the address may change");
            Check(new Outbox(dir,moved).Pending().rows.Count==5,"new address reuses queued events");
            foreach(var invalid in new[]{"127.0.0.1","192.0.2.2","example.test","192.168.0.1:47731","10.1","::1","172.32.0.1"}) {
                bool refused=false;
                try {invite.AtAddress(invalid);}
                catch(InvalidDataException){refused=true;}
                Check(refused,"reject non-private or ambiguous destination");
            }
            var other=Lan.Decode<Invitation>(Lan.Encode(invite));
            other.key=Lan.NewKey();
            bool blocked=false;
            try {new Outbox(dir,other).Pending();}
            catch(InvalidDataException){blocked=true;}
            Check(blocked,"mismatched pairing");
            bool sent=false;
            try {
                fresh.Transfer(Sample(4,4),new CancellationToken(true),(a,b,c)=>{sent=true;});
                throw new Exception("Cancelled job returned normally");
            }catch(OperationCanceledException){}
            Check(!sent&&fresh.Pending().rows.Count==7,"cancellation checkpoints newer rows");
            Check(fresh.Pending().retry.prior==5&&fresh.Pending().retry.included==5,"previous queue including overlaps");
            var overlap=Sample(6,4);
            overlap.rows.Add(new Row{channel="System",code=6005,kind="start",record="6",time=overlap.rows[0].time,host="SYNTH"});
            result=fresh.Transfer(overlap,CancellationToken.None,(a,b,c)=>{
                Check(b.rows.Count==10,"same ID in two channels");
                throw new IOException("Dropped acknowledgement");
            });
            Check(!result.delivered&&fresh.Pending().rows.Count==10,"lost receipt");
            result=fresh.Transfer(overlap,CancellationToken.None,(a,b,c)=>{
                Check(b.rows.Count==10,"duplicate retry");
                Check(b.retry.prior==10&&b.retry.included==10,"retry reports last queue only");
            });
            Check(result.delivered&&fresh.Pending()==null,"clear only on receipt");
            Check(result.at.Length==19&&new Outbox(new LocalStore(root),invite).Last()==result.at,"last receipt survives restart");
            Check(new Outbox(dir,other).Last()=="","another pairing has no prior receipt");
            var at=result.at;
            result=fresh.Transfer(Sample(0,0),CancellationToken.None,(a,b,c)=>{throw new DeliveryException(DeliveryStage.Connect);});
            Check(result.problem==DeliveryStage.Connect&&!result.delivered&&fresh.Last()==at&&
                fresh.Pending()!=null&&fresh.Pending().rows.Count==0,"zero-event audit remains pending and does not advance last success");
            var capped=Outbox.Combine(Sample(2500,1000),Sample(0,2600));
            Check(capped.gap&&capped.rows.Count==3200&&capped.rows.First().record=="3499"&&
                 capped.rows.Last().record=="300","keep newest rows with a gap warning");
            Check(capped.retry.prior==2600&&capped.retry.included==2300,"row cap counts overlap once");
            Check(Outbox.Combine(Sample(3498,2),capped).gap,"preserve gap until receipt");
            var large=Sample(0,2900);
            foreach(var row in large.rows) row.detail=row.account=row.source=new String('\u754c',384);
            var bounded=Outbox.Combine(large,null);
            Check(bounded.gap&&bounded.rows.Count>0&&bounded.rows.Count<2900&&Lan.Encode(bounded).Length<=Lan.Max,
                "UTF-8 byte cap");
            var fromLarge=Outbox.Combine(Sample(0,0),large);
            Check(fromLarge.gap&&fromLarge.retry.included==fromLarge.rows.Count&&
                fromLarge.retry.prior==2900&&Lan.Encode(fromLarge).Length<=Lan.Max,"byte cap includes counters");
            var pending=Sample(0,Outbox.Capacity);
            result=fresh.Transfer(pending,CancellationToken.None,(a,b,c)=>{throw new IOException();});
            Check(fresh.Pending().rows.Count==Outbox.Capacity,"full queue round trip");
            Check(fresh.Pending().retry.prior==0&&fresh.Pending().retry.included==0,"checks-only retry");
            Console.WriteLine("Queue counters verified for overlap, empty scans and both capacity limits.");
            var bad=File.ReadAllBytes(Path.Combine(root,"queue"));bad[bad.Length/2]^=1;
            File.WriteAllBytes(Path.Combine(root,"queue"),bad);
            bool rejected=false;
            try {fresh.Transfer(Sample(1,1),CancellationToken.None,(a,b,c)=>{sent=true;});}
            catch(System.Security.Cryptography.CryptographicException) {rejected=true;}
            Check(rejected&&!sent&&bad.SequenceEqual(File.ReadAllBytes(Path.Combine(root,"queue"))),
                "never silently overwrite an unreadable queue");
            Console.WriteLine("Outbox: restart, cancellation, deduplication, binding, size and corruption tests passed.");
        } finally { if(Directory.Exists(root))Directory.Delete(root,true); }
    }
}
