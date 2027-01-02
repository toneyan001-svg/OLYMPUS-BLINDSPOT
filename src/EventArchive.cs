using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Olympus {
    // Secondary archive, independent of the fast checkpoint and delivery ACK.
    // Private fields exist only inside DPAPI blobs. The UTC range, counts and
    // length of each page are visible. Keyed row identifiers suppress retries.
    internal sealed class EventArchive {
        readonly string path;
        readonly long maxRows,maxBytes;
        static readonly byte[] Context=Encoding.UTF8.GetBytes("OLYMPUS/Archive/v1");
        static readonly DateTime Epoch=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
        internal EventArchive(string file,long rows=500000,long bytes=192*1024*1024){
            path=file;maxRows=rows;maxBytes=bytes;
        }
        internal sealed class Status {
            public string type="archive",first,last;
            public int days;
            public long rows,bytes;
            public bool trimmed;
        }
        internal sealed class Window {
            public string type="archiveWindow";
            public List<Row> rows=new List<Row>();
            public bool trimmed,wide;
            public long start,end;
        }
        static byte[] Seal(byte[] b){return ProtectedData.Protect(b,Context,DataProtectionScope.CurrentUser);}
        static byte[] Open(byte[] b){return ProtectedData.Unprotect(b,Context,DataProtectionScope.CurrentUser);}
        static string Time(long ms){return Epoch.AddMilliseconds(ms).ToString("yyyy-MM-ddTHH:mm:ss.fffZ",CultureInfo.InvariantCulture);}
        static readonly string[] Formats={"yyyy-MM-ddTHH:mm:ss.fffZ","yyyy-MM-ddTHH:mm:ss.fffffffZ"};
        static long Millis(Row row){
            DateTime parsed;
            if(row==null||String.IsNullOrWhiteSpace(row.host)||!DateTime.TryParseExact(row.time,
                Formats,CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out parsed))
                throw new InvalidDataException();
            return (parsed.Ticks-Epoch.Ticks)/TimeSpan.TicksPerMillisecond;
        }
        static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=24*1024*1024,RecursionLimit=10};}
        static void Initialize(ArchiveDb db,int days){
            if(days!=1&&days!=7&&days!=30)throw new InvalidDataException();
            db.Run("CREATE TABLE IF NOT EXISTS policy(id INTEGER PRIMARY KEY CHECK(id=1),days INTEGER NOT NULL,secret BLOB NOT NULL,trimmed INTEGER NOT NULL)");
            db.Run("CREATE TABLE IF NOT EXISTS pages(id INTEGER PRIMARY KEY,lo INTEGER NOT NULL,hi INTEGER NOT NULL,n INTEGER NOT NULL,body BLOB NOT NULL)");
            db.Run("CREATE INDEX IF NOT EXISTS byTime ON pages(hi)");
            db.Run("CREATE TABLE IF NOT EXISTS seen(k BLOB PRIMARY KEY,p INTEGER NOT NULL REFERENCES pages(id) ON DELETE CASCADE) WITHOUT ROWID");
            db.Run("CREATE INDEX IF NOT EXISTS byPage ON seen(p)");
            if(db.Scalar("SELECT count(*) FROM policy")==0){
                byte[] secret=new byte[32];
                using(var rng=RandomNumberGenerator.Create())rng.GetBytes(secret);
                db.Run("INSERT INTO policy VALUES(1,?,?,0)",days,Seal(secret));
                Array.Clear(secret,0,secret.Length);
            }else db.Run("UPDATE policy SET days=? WHERE id=1",days);
        }
        static int Prune(ArchiveDb db,DateTime now,out long cutoff){
            int days=checked((int)db.Scalar("SELECT days FROM policy WHERE id=1"));
            if(days!=1&&days!=7&&days!=30)throw new InvalidDataException();
            cutoff=(long)(now.ToUniversalTime().Date.AddDays(1-days)-Epoch).TotalMilliseconds;
            db.Run("DELETE FROM pages WHERE hi<?",cutoff);
            return days;
        }
        static void Insert(ArchiveDb db,Row[] rows,long cutoff,DateTime now){
            var json=Json();
            if(rows==null||rows.Length>4000)throw new InvalidDataException();
            long future=(long)(now.ToUniversalTime().AddMinutes(5)-Epoch).TotalMilliseconds;
            var sorted=rows.Select(r=>new {row=r,at=Millis(r)}).OrderBy(x=>x.at).ToArray();
            if(sorted.Any(x=>x.at>future))db.Run("UPDATE policy SET trimmed=1");
            byte[] secret;
            using(var s=db.Prepare("SELECT secret FROM policy WHERE id=1")){
                if(!s.Next())throw new InvalidDataException();
                secret=Open(s.Blob(0));
            }
            using(var mac=new HMACSHA256(secret))
            using(var add=db.Prepare("INSERT OR IGNORE INTO seen VALUES(?,?)")){
                Array.Clear(secret,0,secret.Length);
                // No page crosses UTC midnight, so expiry removes whole pages.
                foreach(var group in sorted.Where(x=>x.at>=cutoff&&x.at<=future).GroupBy(x=>x.at/86400000)){
                    long id=0,lo=0,hi=0;
                    var page=new List<Row>();
                    Action flush=()=>{
                        if(page.Count==0)return;
                        var bytes=Encoding.UTF8.GetBytes(json.Serialize(page));
                        if(bytes.Length>7*1024*1024)throw new InvalidDataException();
                        db.Run("UPDATE pages SET lo=?,hi=?,n=?,body=? WHERE id=?",lo,hi,page.Count,Seal(bytes),id);
                        id=0;page.Clear();
                    };
                    foreach(var item in group){
                        if(id==0){
                            db.Run("INSERT INTO pages(lo,hi,n,body) VALUES(0,0,0,X'00')");
                            id=db.Scalar("SELECT last_insert_rowid()");
                        }
                        var k=mac.ComputeHash(Encoding.UTF8.GetBytes(json.Serialize(item.row)));
                        if(add.Execute(k,id)==0)continue;
                        if(page.Count==0)lo=item.at;
                        hi=item.at;page.Add(item.row);
                        if(page.Count==256)flush();
                    }
                    flush();
                    if(id!=0)db.Run("DELETE FROM pages WHERE id=?",id);
                }
            }
        }
        void Bound(ArchiveDb db){
            long count,bytes;
            using(var s=db.Prepare("SELECT sum(n),sum(length(body)) FROM pages")){
                s.Next();count=s.Number();bytes=s.Number(1);
            }
            if(count<=maxRows&&bytes<=maxBytes)return;
            var evict=new List<long>();
            using(var s=db.Prepare("SELECT id,n,length(body) FROM pages ORDER BY hi,id")){
                while((count>maxRows||bytes>maxBytes)&&s.Next()){
                    evict.Add(s.Number());count-=s.Number(1);bytes-=s.Number(2);
                }
            }
            using(var drop=db.Prepare("DELETE FROM pages WHERE id=?"))
                foreach(var page in evict)drop.Execute(page);
            db.Run("UPDATE policy SET trimmed=1");
        }
        internal Status Update(DateTime now,int days=0,Row[] batch=null){
            if(days==0&&!File.Exists(path)){
                if(batch!=null)throw new FileNotFoundException();
                return new Status();
            }
            using(var db=new ArchiveDb(path)){
                db.Run("BEGIN IMMEDIATE");
                if(days!=0)Initialize(db,days);
                long cutoff;
                int retention=Prune(db,now,out cutoff);
                if(batch!=null){Insert(db,batch,cutoff,now);Bound(db);}
                var status=new Status{days=retention,trimmed=db.Scalar("SELECT trimmed FROM policy")!=0};
                using(var s=db.Prepare("SELECT sum(n),sum(length(body)),min(lo),max(hi) FROM pages")){
                    s.Next();status.rows=s.Number();status.bytes=s.Number(1);
                    if(status.rows>0){status.first=Time(s.Number(2));status.last=Time(s.Number(3));}
                }
                db.Run("COMMIT");
                return status;
            }
        }
        internal Window Read(DateTime now,long start,int minutes){
            if(start<0||start>253402214400000L||minutes<1||minutes>1440||!File.Exists(path))
                throw new InvalidDataException();
            var result=new Window{start=start,end=start+minutes*60000L};
            var json=Json();
            using(var db=new ArchiveDb(path)){
                long cutoff;
                Prune(db,now,out cutoff);
                result.trimmed=db.Scalar("SELECT trimmed FROM policy")!=0;
                int used=0;
                using(var q=db.Prepare("SELECT body FROM pages WHERE hi>=? AND lo<? ORDER BY hi")){
                    q.Bind(start,result.end);
                    while(q.Next()){
                        var page=json.Deserialize<Row[]>(Encoding.UTF8.GetString(Open(q.Blob(0))));
                        foreach(var row in page){
                            var at=Millis(row);
                            if(at<start||at>=result.end)continue;
                            used+=Encoding.UTF8.GetByteCount(json.Serialize(json.Serialize(row)))+1;
                            if(used>19*1024*1024||result.rows.Count>=35000){
                                result.rows.Clear();result.wide=true;return result;
                            }
                            result.rows.Add(row);
                        }
                    }
                }
            }
            // A late batch can overlap earlier page ranges. Ordering pages by
            // their final timestamp alone does not put their rows in order.
            result.rows=result.rows.OrderBy(Millis).ToList();
            return result;
        }
        internal void Erase(){
            // No open handles: the worker drains before removal.
            foreach(string suffix in new[]{"-journal","-wal","-shm",""})File.Delete(path+suffix);
        }
    }
}
