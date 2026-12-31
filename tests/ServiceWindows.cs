using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.ComponentModel;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Olympus;

// Separate test entry point. The installed copy only ever sees generated
// records and an offline transport stub. Never packaged or run on a user PC.
static class ServiceWindows {
    static void Require(bool ok,string step) {
        if(!ok)throw new InvalidDataException(step);
    }
    static Snapshot Example() {
        var sample=new Snapshot{host="LAB",at=DateTime.UtcNow.ToString("o")};
        foreach(var q in Collector.Queries)sample.checks.Add(new Check{channel=q.Channel,group=q.Group});
        sample.rows.Add(new Row{kind="failed",host=sample.host,code=4625,channel="Security",
            record="100",time="2026-01-01T00:01:00.000Z",detail="synthetic-file-token"});
        return sample;
    }
    static void Offline(Invitation card,Snapshot batch,CancellationToken token) {
        if(!File.Exists(Path.Combine(ServiceSetup.State,"simulate-receipt")))throw new IOException();
        Require(card.label=="SVC-LAB"&&batch.checks.Count==11&&batch.rows.Count==1&&
            batch.retry!=null&&batch.retry.prior==1&&batch.retry.included==1,"retry");
    }
    static void WaitFor(string status){
        var clock=Stopwatch.StartNew();
        while(clock.ElapsedMilliseconds<18000) {
            try {
                if(File.ReadAllText(ServiceSetup.StatusFile).EndsWith(" "+status,StringComparison.Ordinal))return;
            } catch(IOException){}
            Thread.Sleep(100);
        }
        throw new System.TimeoutException();
    }
    static void VerifyAcl(string path,bool writable) {
        var acl=File.GetAccessControl(path);
        var sid=ServiceSetup.ServiceSid();
        bool found=false;
        foreach(FileSystemAccessRule grant in acl.GetAccessRules(true,true,typeof(SecurityIdentifier))){
            if(grant.AccessControlType!=AccessControlType.Allow)continue;
            var who=(SecurityIdentifier)grant.IdentityReference;
            if(who.IsWellKnown(WellKnownSidType.LocalSystemSid)||who.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid))continue;
            Require(who.Equals(sid),"unexpected ACL principal");
            if(!writable)Require((grant.FileSystemRights&(FileSystemRights.Write|FileSystemRights.Delete|
                FileSystemRights.ChangePermissions|FileSystemRights.TakeOwnership))==0,"protected ACL");
            found=true;
        }
        Require(found,"no service SID");
    }
    static int Main(string[] args) {
        if(args.Length==1&&args[0]=="--service") {
            ServiceBase.Run(new AuditService(Example,Offline));
            return 0;
        }
        if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true"||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")!="github-hosted")return 93;
        if(!ServiceSetup.IsAdmin()||ServiceSetup.RegisteredImage()!=null||Directory.Exists(ServiceSetup.Root))return 94;
        var card=new Invitation{label="SVC-LAB",address="192.168.0.10",version=1,key=Lan.NewKey(),pin=Lan.NewKey()};
        string stage="decline";
        try {
            Require(!ServiceSetup.Install(card,()=>false)&&!Directory.Exists(ServiceSetup.Root)&&
                ServiceSetup.RegisteredImage()==null,"decline");
            stage="approved setup";
            Require(ServiceSetup.Install(card,()=>true)&&ServiceSetup.Owned(),"approval");
            stage="inspection";
            Require(ServiceSetup.Approved().key==card.key,"protected destination");
            Require(!Encoding.UTF8.GetString(File.ReadAllBytes(ServiceSetup.Grant)).Contains(card.key),"protected key");
            VerifyAcl(ServiceSetup.Grant,false);
            VerifyAcl(ServiceSetup.Installed,false);
            using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\"+ServiceSetup.Name)){
                Require((int)key.GetValue("Start")==2,"automatic start");
                Require(String.Equals((string)key.GetValue("ObjectName"),@"NT AUTHORITY\LocalService",StringComparison.OrdinalIgnoreCase),"account");
                Require((int)key.GetValue("ServiceSidType")==1,"SID");
                Require(((string[])key.GetValue("RequiredPrivileges")).SequenceEqual(new[]{"SeChangeNotifyPrivilege"}),"privileges");
            }
            bool guarded=false;
            try{ServiceSetup.Install(card,()=>true);}catch(InvalidOperationException){guarded=true;}
            Require(guarded&&!ServiceSetup.Remove(()=>false)&&ServiceSetup.Owned(),"existing service protected");
            stage="offline checkpoint";
            WaitFor("queued");
            var queue=Path.Combine(ServiceSetup.State,"queue");
            VerifyAcl(queue,true);
            Require(!Encoding.UTF8.GetString(File.ReadAllBytes(queue)).Contains("synthetic-file-token"),"protected queue");
            using(var service=new ServiceController(ServiceSetup.Name)) {
                stage="stop";
                service.Stop();
                service.WaitForStatus(ServiceControllerStatus.Stopped,TimeSpan.FromSeconds(25));
                Require(File.Exists(queue),"retained queue");
                stage="resume";
                var marker=Path.Combine(ServiceSetup.State,"simulate-receipt");
                File.WriteAllText(marker,"test");
                service.Start();
                service.WaitForStatus(ServiceControllerStatus.Running,TimeSpan.FromSeconds(25));
                WaitFor("received");
                File.Delete(marker);
                Require(!File.Exists(queue)&&File.Exists(Path.Combine(ServiceSetup.State,"agent-last")),"receipt");
            }
            stage="remove";
            Require(ServiceSetup.Remove(()=>true)&&!Directory.Exists(ServiceSetup.Root),"removal");
            Require(ServiceSetup.RegisteredImage()==null,"removed registration");
            Console.WriteLine("Service verified: declined install, LocalService identity, service SID, ACLs, protected queue, restart, receipt and removal.");
            return 0;
        } catch(Exception ex) {
            Console.WriteLine("Service check failed at "+stage+" / "+ex.GetBaseException().GetType().Name);
            if(ex is InvalidDataException)Console.WriteLine("Service invariant: "+ex.Message);
            var win=ex.GetBaseException() as Win32Exception;
            if(win!=null)Console.WriteLine("SCM error code "+win.NativeErrorCode);
            return 95;
        } finally {
            if(ServiceSetup.Owned())ServiceSetup.Remove(()=>true);
        }
    }
}
