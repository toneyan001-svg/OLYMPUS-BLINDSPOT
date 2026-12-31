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
    static void Main(){
        var folder=Path.Combine(Path.GetTempPath(),"BlindSpot-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string file=Path.Combine(folder,"archive.db");
        var a=new EventArchive(file);
        try {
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
            a=new EventArchive(file,10000,1);
            Check(a.Update(Now,30,Batch(1,1)).rows==0,"byte bound");
            Console.WriteLine("Archive OK: 36500 unique rows, retries, restart, UTC, expiry, limits, corruption, erase.");
        }finally{a.Erase();Directory.Delete(folder);}
    }
}
