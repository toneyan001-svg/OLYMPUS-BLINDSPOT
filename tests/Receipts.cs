using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Olympus;

static class ReceiptsTest {
    static void Check(bool value,string name) {
        if(!value)throw new Exception("Receipt assertion failed: "+name);
    }
    static TaskCompletionSource<bool> Request() {
        return new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    static void Main(){ Run(); }
    internal static void Run() {
        var watch=new DeliveryWatch();
        var start=new DateTime(2026,1,1,0,0,0,DateTimeKind.Utc);
        var last=new Dictionary<string,string>();
        Check(!watch.Refresh(last,start)&&watch.Online==0&&watch.Stale==0,"no alarm for unconfirmed slots");
        for(int i=1;i<=10;i++)last.Add("PC"+i,start.ToString("o"));
        Check(!watch.Refresh(last,start.AddSeconds(94.9))&&watch.Online==10,"fresh receipts");
        last["PC1"]=start.AddSeconds(90).ToString("o");
        Check(watch.Refresh(last,start.AddSeconds(95))&&watch.Online==1&&watch.Stale==9,"coalesced threshold");
        Check(!watch.Refresh(last,start.AddSeconds(120)),"one alert per interruption");
        last.Remove("PC2");
        Check(!watch.Refresh(last,start.AddSeconds(121))&&watch.Stale==8,"revocation");
        last["PC3"]=start.AddSeconds(122).ToString("o");
        Check(!watch.Refresh(last,start.AddSeconds(122))&&watch.Online==2,"recovered");
        last["PC1"]=start.AddSeconds(200).ToString("o");
        Check(watch.Refresh(last,start.AddSeconds(217))&&watch.Stale==8,"new outage after recovery");
        watch.Reset();last.Clear();
        Check(!watch.Refresh(last,start)&&watch.Stale==0&&watch.Online==0,"restart clears status");
        Console.WriteLine("Tray delivery thresholds, recovery, grouped warnings and restart verified.");
        var saved=new List<string>();
        var arrived=new List<string>();
        bool diskFull=false;
        var book=new Receipts(data=>{
            if(diskFull)throw new IOException("Synthetic storage error");
            saved.Add(data);
        },arrived.Add);
        var memory=Request();
        var id=book.Expect("PC-01",memory);
        Check(book.Waiting(id)&&!memory.Task.IsCompleted,"registration is not acceptance");
        book.Applied("bad-id","");
        Check(!memory.Task.IsCompleted,"wrong ID cannot acknowledge");
        book.Applied(id,"");
        Check(!book.Waiting(id)&&memory.Task.IsCompleted&&memory.Task.Result&&saved.Count==0,"memory-only delivery");
        book.Configure(true);
        var docs=Enumerable.Range(1,10).Select(i=>Request()).ToArray();
        for(int i=0;i<docs.Length;i++) {
            string next=book.Expect("Data-"+i,docs[i]);
            Check(book.Applied(next,"up to "+i)&&!book.Waiting(next),"staged");
        }
        Check(!docs.Any(t=>t.Task.IsCompleted),"no early receipt");
        Check(book.Flush()&&docs.All(t=>t.Task.IsCompleted&&t.Task.Result),"durable acceptance");
        Check(saved.SequenceEqual(new[]{"up to 9"})&&arrived.Count==11,"one combined write");
        var bad=Request();
        bool published=false;
        id=book.Expect("PC-02",bad,()=>published=true);
        book.Applied(id,"save me");
        diskFull=true;
        Check(!book.Flush()&&bad.Task.IsCompleted&&!bad.Task.Result,"disk failure");
        Check(!published&&arrived.Count==11,"failure does not mark agent online or publish stats");
        diskFull=false;
        Check(book.Flush()&&saved.Last()=="save me","retry writes the checkpoint");
        var revoked=Request();
        id=book.Expect("PC-03",revoked);
        book.Cancel("PC-03");
        book.Applied(id,"must not replace");
        Check(revoked.Task.IsCompleted&&!revoked.Task.Result&&book.Flush()&&saved.Count==2,"revocation");
        var rejected=Request();
        book.Reject(book.Expect("invalid",rejected));
        Check(rejected.Task.IsCompleted&&!rejected.Task.Result,"UI validation failure");
        var stale=Request();
        id=book.Expect("stale",stale);
        book.Applied(id,"");
        Check(stale.Task.IsCompleted&&!stale.Task.Result,"memory-only response after enabling disk history");
        var timeout=Request();
        id=book.Expect("PC-06",timeout,()=>published=true);
        book.Applied(id,"timed out");
        timeout.TrySetResult(false);
        Check(book.Flush()&&!published&&!timeout.Task.Result&&!arrived.Contains("PC-06"),"expired delivery never publishes");
        int written=saved.Count;
        var closing=Request();
        id=book.Expect("PC-04",closing);
        book.Applied(id,"new");
        book.Configure(false);
        Check(closing.Task.IsCompleted&&!closing.Task.Result&&book.Flush()&&saved.Count==written,"disable cancels staged writes");
        book.Configure(true);book.Block();book.Local("no overwrite");
        var locked=Request();
        Check(book.Expect("PC-05",locked)==null&&locked.Task.IsCompleted&&!locked.Task.Result&&
            book.Flush()&&saved.Count==written,"unreadable history is not replaced");
        Console.WriteLine("Receipts: UI merge, ten-way batching, storage error, retry and cancellation passed.");
    }
}
