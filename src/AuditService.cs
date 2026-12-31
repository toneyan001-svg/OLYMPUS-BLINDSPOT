using System;
using System.IO;
using System.Security.Principal;
using System.ServiceProcess;
using System.Threading;

namespace Olympus {
    // Dedicated installation. It never opens a desktop user's LocalStore.
    // No inbound listener, remote commands, personal credentials or UI session.
    internal sealed class AuditService : ServiceBase {
        readonly Func<Snapshot> collect;
        readonly Action<Invitation,Snapshot,CancellationToken> send;
        readonly CancellationTokenSource stop=new CancellationTokenSource();
        Thread worker;
        FileStream lease;

        internal AuditService(Func<Snapshot> collect,Action<Invitation,Snapshot,CancellationToken> send) {
            this.collect=collect;
            this.send=send;
            ServiceName=ServiceSetup.Name;
            CanStop=CanShutdown=true;
            AutoLog=false;
        }

        protected override void OnStart(string[] args) {
            if(args.Length!=0)throw new InvalidOperationException();
            using(var current=WindowsIdentity.GetCurrent()) {
                if(!current.User.IsWellKnown(WellKnownSidType.LocalServiceSid)||
                   !new WindowsPrincipal(current).IsInRole(ServiceSetup.ServiceSid()))
                    throw new UnauthorizedAccessException();
            }
            Invitation card=ServiceSetup.Approved();
            var store=new LocalStore(ServiceSetup.State);
            lease=store.Acquire(true);
            try {
                var box=new Outbox(store,card);
                // Refuse to replace an unreadable queue or one bound to another key.
                box.Pending();
                box.Last();
                worker=new Thread(()=>RunLoop(box));
                worker.IsBackground=true;
                worker.Start();
            } catch {
                lease.Dispose();
                throw;
            }
        }

        void RunLoop(Outbox box) {
            var token=stop.Token;
            while(!token.IsCancellationRequested) {
                string status;
                try {
                    var result=box.Transfer(collect(),token,send);
                    status=result.delivered?"received":"queued";
                    if(result.gap)status+=" gap";
                } catch(OperationCanceledException) {
                    if(token.IsCancellationRequested)break;
                    status="retry";
                } catch(Exception) {
                    // No raw exception, event text, names or addresses in status.
                    status="storage-or-scan-error";
                }
                try {
                    File.WriteAllText(ServiceSetup.StatusFile,DateTime.UtcNow.ToString("o")+" "+status);
                } catch(IOException) {} catch(UnauthorizedAccessException) {}
                if(token.WaitHandle.WaitOne(30000))break;
            }
        }

        protected override void OnStop() {
            stop.Cancel();
            if(worker!=null&&!worker.Join(20000))throw new System.TimeoutException();
            if(lease!=null)lease.Dispose();
        }
        protected override void OnShutdown(){OnStop();}
    }
}
