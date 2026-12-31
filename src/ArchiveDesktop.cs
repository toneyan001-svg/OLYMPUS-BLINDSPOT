using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Olympus {
    sealed partial class Desktop {
        EventArchive archive;
        Task archiveTail=Task.FromResult(true);
        int queuedRows;
        int archiveEpoch;
        bool archiving;
        readonly System.Windows.Forms.Timer pruneTimer=new System.Windows.Forms.Timer{Interval=3600000};
        void SetupArchive(){
            archive=new EventArchive(privateStore.ArchivePath);
            pruneTimer.Tick+=(s,e)=>{if(archiving)QueueArchive(()=>archive.Update(DateTime.UtcNow));};
            pruneTimer.Start();
        }
        // Only the UI thread enqueues work. The worker never waits for the UI.
        // A slow disk cannot stall the collector, receipt path or tray timer.
        void QueueArchive(Func<object> command,int count=0){
            if(closing)return;
            int epoch=archiveEpoch;
            if(Interlocked.Add(ref queuedRows,count)>64000){
                Interlocked.Add(ref queuedRows,-count);
                Send(new{type="archiveError"});return;
            }
            archiveTail=archiveTail.ContinueWith(previous=>{
                object result;
                try {result=command();}
                catch(Exception){result=new{type="archiveError"};}
                finally {Interlocked.Add(ref queuedRows,-count);}
                try{
                    BeginInvoke(new Action(()=>{
                        if(closing||epoch!=archiveEpoch)return;
                        var status=result as EventArchive.Status;
                        if(status!=null)archiving=status.days>0&&receipts.Enabled&&!receipts.Blocked;
                        try{Send(result);}catch(Exception){Send(new{type="archiveError"});}
                    }));
                }catch(InvalidOperationException){}
            },CancellationToken.None,TaskContinuationOptions.None,TaskScheduler.Default);
        }
        void ArchiveRows(IEnumerable<Row> records){
            if(!archiving||!receipts.Enabled||receipts.Blocked||closing)return;
            var rows=records.ToArray();
            if(rows.Length>0)QueueArchive(()=>archive.Update(DateTime.UtcNow,0,rows),rows.Length);
        }
        void EraseArchive(){
            archiving=false;archiveEpoch++;
            archiveTail.GetAwaiter().GetResult();
            archive.Erase();
            Send(new EventArchive.Status());
        }
        bool ArchiveRequest(string request){
            if(!request.StartsWith("archive:",StringComparison.Ordinal))return false;
            try{
                if(request=="archive:erase"){EraseArchive();return true;}
                if(!receipts.Enabled||receipts.Blocked)throw new InvalidOperationException();
                var parts=request.Split(':');
                int days,minutes;
                long start;
                if(parts.Length==3&&parts[1]=="keep"&&Int32.TryParse(parts[2],out days)&&
                    (days==1||days==7||days==30)){
                    QueueArchive(()=>archive.Update(DateTime.UtcNow,days));
                }else if(parts.Length==4&&parts[1]=="read"&&Int64.TryParse(parts[2],out start)&&
                         Int32.TryParse(parts[3],out minutes)&&archiving){
                    QueueArchive(()=>archive.Read(DateTime.UtcNow,start,minutes));
                }else if(request=="archive:status")QueueArchive(()=>archive.Update(DateTime.UtcNow));
                else throw new InvalidDataException();
            }catch(Exception){Send(new{type="archiveError"});}
            return true;
        }
    }
}
