using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Globalization;
using Olympus;

class ArchiveTests {
    static readonly DateTime Now=new DateTime(2026,5,20,14,0,0,DateTimeKind.Utc);
    static readonly long Start=(long)(Now.Date-new DateTime(1970,1,1)).TotalMilliseconds;

    static Row[] Batch(int first,int n,int days=0){
        return Enumerable.Range(first,n).Select(i=>new Row{
            host="ARCHIVE-PRIVATE-Հ",account="LAB\\secret-example",kind="process",code=4688,
            channel="Security",record=i.ToString(),detail="C:\\тест\\ցույց.exe",
            time=Now.Date.AddDays(days).AddSeconds(i).ToString("yyyy-MM-ddTHH:mm:ss.fffZ",CultureInfo.InvariantCulture)
        }).ToArray();
    }
    static void Check(bool ok,string name){
        if(!ok)throw new Exception("Archive check failed: "+name);
    }
    // Advance the supplied UTC clock, not the Windows system clock. Late
    // records cross midnight and must expire by event day, not delivery day.
    static void Calendar(string file){
        var epoch=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
        var origin=new DateTime(2028,2,15,0,0,0,DateTimeKind.Utc);
        Func<int,long> start=d=>(long)(origin.AddDays(d)-epoch).TotalMilliseconds;
        var archive=new EventArchive(file);
        Row[] pending=new Row[0];
        try {
            for(int day=0;day<35;day++){
                var now=origin.AddDays(day).AddHours(22);
                var rows=Enumerable.Range(0,4000).Select(i=>new Row{
                    host="SYNTH-"+(i%100),record=(day*4000+i).ToString(CultureInfo.InvariantCulture),
                    kind="process",code=4688,channel="Security",detail="synthetic",
                    time=now.Date.AddSeconds(i).ToString("yyyy-MM-ddTHH:mm:ss.fffZ",CultureInfo.InvariantCulture)
                }).ToArray();
                archive=new EventArchive(file);
                // One host reports yesterday's events after a restart.
                var late=day<34?rows.Where((r,i)=>i%100==99).ToArray():new Row[0];
                var onTime=rows.Except(late).Reverse().ToArray();
                archive.Update(now,day==0?30:0,onTime);
                if(pending.Length!=0)archive.Update(now,0,pending);
                var status=archive.Update(now,0,onTime.Take(100).ToArray());
                Check(!status.trimmed&&status.rows==Math.Min(day+1,30)*4000-late.Length,"daily total");
                if(day>0){
                    var window=archive.Read(now,start(day-1),1440);
                    Check(!window.wide&&window.rows.Count==4000&&
                        window.rows.GroupBy(r=>r.host).Count(g=>g.Count()==40)==100&&
                        window.rows.Select(r=>Int32.Parse(r.record,CultureInfo.InvariantCulture)).OrderBy(i=>i)
                        .SequenceEqual(Enumerable.Range((day-1)*4000,4000)),"recovered identities");
                }
                if(day>=30)Check(archive.Read(now,start(day-30),1440).rows.Count==0,"expired day");
                pending=late;
            }
            var last=origin.AddDays(34).AddHours(23);
            Check(archive.Update(last,7).rows==28000&&archive.Update(last,1).rows==4000,"shorter policies");
            Check(archive.Update(last,30).rows==4000,"longer policy cannot recover expired events");
            Check(archive.Update(last.AddDays(30)).rows==0,"expiry after idle period");
            Console.WriteLine("Archive calendar OK: 35 simulated UTC days, 100 labels, 140000 unique events, delayed batches, leap day, retries and 30/7/1 retention.");
        }finally{archive.Erase();}
    }
    static void Main(){
        var folder=Path.Combine(Path.GetTempPath(),"BlindSpot-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string file=Path.Combine(folder,"archive.db");
        var a=new EventArchive(file);
        try {
            Calendar(Path.Combine(folder,"calendar.db"));
            Check(a.Update(Now).days==0&&!File.Exists(file),"off by default");
            Check(a.Update(Now,7,Batch(0,500,-2)).rows==500,"initial");
            for(int i=0;i<36;i++)a.Update(Now,0,Batch(i*1000,1000));
            a=new EventArchive(file);
            var status=a.Update(Now,0,Batch(0,1000));
            Check(status.days==7&&status.rows==36500&&!status.trimmed,"reopen and deduplicate");
            Check(a.Read(Now,Start,1440).wide,"reject overwide result");
            var first=a.Read(Now,Start,5);
            Check(first.rows.Count==300&&first.rows.Last().record=="299"&&first.rows[0].host=="ARCHIVE-PRIVATE-Հ","range and unicode");
            Check(a.Read(Now,Start-2*86400000,60).rows.Count==500,"older than live buffer");
            var data=File.ReadAllBytes(file);
            Check(!Encoding.UTF8.GetString(data).Contains("ARCHIVE-PRIVATE")&&!Encoding.Unicode.GetString(data).Contains("secret-example"),"no plaintext");
            Check(a.Update(Now,1).rows==36000,"shorten");
            Check(a.Update(Now,0,Batch(0,30,-1)).rows==36000,"no resurrection");
            bool rejected=false;
            try{a.Update(Now,0,new[]{new Row()});}catch(InvalidDataException){rejected=true;}
            Check(rejected&&a.Update(Now).rows==36000,"rollback");
            Check(a.Update(Now.AddDays(1)).rows==0,"expiry");
            a=new EventArchive(file,300);
            var small=a.Update(Now,7,Batch(0,512));
            Check(small.rows==256&&small.trimmed,"row bound");
            using(var db=new ArchiveDb(file))db.Run("UPDATE pages SET body=X'0102'");
            bool corrupt=false;
            try{a.Read(Now,Start,60);}catch(System.Security.Cryptography.CryptographicException){corrupt=true;}
            Check(corrupt,"damaged content");
            a.Erase();
            Check(!File.Exists(file),"erase");
            var overlap=new EventArchive(file);
            var interleaved=Batch(0,6);
            overlap.Update(Now,7,interleaved.Where((r,i)=>i%2==0).ToArray());
            overlap.Update(Now,0,interleaved.Where((r,i)=>i%2==1).ToArray());
            Check(overlap.Read(Now,Start,1).rows.Select(r=>r.record).SequenceEqual(interleaved.Select(r=>r.record)),
                "overlapping page times are returned in event order");
            overlap.Erase();
            a=new EventArchive(file,10000,1);
            Check(a.Update(Now,30,Batch(1,1)).rows==0,"byte bound");
            Console.WriteLine("Archive OK: 36500 unique rows, retries, restart, UTC, expiry, limits, corruption, erase.");
        }finally{a.Erase();Directory.Delete(folder);}
    }
}
