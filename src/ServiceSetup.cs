using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using Microsoft.Win32;

namespace Olympus {
    // Only called from the separate, interactive administrator tool. The
    // desktop setup and the regular agent have no reference to this assembly.
    internal static class ServiceSetup {
        internal const string Name="BlindSpotAudit";
        internal static readonly string Root=Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.ProgramFiles),"OLYMPUS.AM BLINDSPOT Service");
        internal static readonly string State=Path.Combine(Root,"State");
        internal static readonly string StatusFile=Path.Combine(State,"status.txt");
        internal static readonly string Installed=Path.Combine(Root,"BlindSpotService.exe");
        internal static readonly string Grant=Path.Combine(Root,"approval.bin");
        static readonly string Image="\""+Installed+"\" --service";
        static readonly byte[] Context=Encoding.UTF8.GetBytes("OLYMPUS.AM/BlindSpotAudit/1");
        static readonly TimeSpan Timeout=TimeSpan.FromSeconds(25);

        internal static bool IsAdmin() {
            using(var user=WindowsIdentity.GetCurrent())
                return Environment.Is64BitProcess&&new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator);
        }
        internal static SecurityIdentifier ServiceSid() {
            return (SecurityIdentifier)new NTAccount("NT SERVICE",Name).Translate(typeof(SecurityIdentifier));
        }
        static DirectorySecurity Permissions(SecurityIdentifier sid,FileSystemRights rights) {
            var acl=new DirectorySecurity();
            acl.SetAccessRuleProtection(true,false);
            Action<SecurityIdentifier,FileSystemRights> add=(owner,access)=>
                acl.AddAccessRule(new FileSystemAccessRule(owner,access,
                    InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,AccessControlType.Allow));
            add(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null),FileSystemRights.FullControl);
            add(new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null),FileSystemRights.FullControl);
            if(sid!=null)add(sid,rights);
            return acl;
        }
        static void Control(string arguments) {
            // Fixed local SCM operations. No invitation or user-supplied input
            // appears in the command line or is interpreted by a shell.
            using(var child=Process.Start(new ProcessStartInfo(
                    Path.Combine(Environment.SystemDirectory,"sc.exe"),arguments) {
                    UseShellExecute=false,CreateNoWindow=true
                })) {
                if(!child.WaitForExit(15000)||child.ExitCode!=0)throw new InvalidOperationException("SCM");
            }
        }
        internal static string RegisteredImage() {
            using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\"+Name))
                return key==null?null:Convert.ToString(key.GetValue("ImagePath",null,RegistryValueOptions.DoNotExpandEnvironmentNames));
        }
        internal static bool Owned() {
            return String.Equals(RegisteredImage(),Image,StringComparison.OrdinalIgnoreCase);
        }
        internal static Invitation Approved() {
            var bytes=File.ReadAllBytes(Grant);
            if(bytes.Length>16384)throw new InvalidDataException();
            var card=Lan.Decode<Invitation>(ProtectedData.Unprotect(bytes,Context,DataProtectionScope.LocalMachine));
            card.Validate();
            return card;
        }
        static void CheckFolder(string dir) {
            if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException();
        }
        static FileStream LockSetup() {
            return new FileStream(Root+".setup.lock",FileMode.CreateNew,FileAccess.ReadWrite,
                FileShare.None,4096,FileOptions.DeleteOnClose);
        }
        internal static bool Install(Invitation card,Func<bool> approve) {
            if(!IsAdmin())throw new UnauthorizedAccessException();
            using(LockSetup())return InstallExclusive(card,approve);
        }
        static bool InstallExclusive(Invitation card,Func<bool> approve) {
            card.Validate();
            if(RegisteredImage()!=null||Directory.Exists(Root)||File.Exists(Root))
                throw new InvalidOperationException("Existing installation");
            if(!approve())return false;
            // Create a protected, fixed binary directory under Program Files.
            // Keep the approval read-only to the service even after reboot.
            var initial=Permissions(null,0);
            Directory.CreateDirectory(Root,initial);
            bool created=false;
            try {
                CheckFolder(Root);
                using(var input=File.OpenRead(Assembly.GetExecutingAssembly().Location))
                using(var output=new FileStream(Installed,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    input.CopyTo(output);
                Control("create "+Name+" binPath= \"\\\""+Installed+"\\\" --service\" start= demand "+
                    "obj= \"NT AUTHORITY\\LocalService\" DisplayName= \"BLINDSPOT Audit (OLYMPUS.AM)\"");
                created=true;
                if(!Owned())throw new InvalidDataException();
                Control("sidtype "+Name+" unrestricted");
                Control("privs "+Name+" SeChangeNotifyPrivilege");
                Control("description "+Name+" \"Sends selected Windows audit events to the approved BLINDSPOT receiver before user sign-in.\"");
                var sid=ServiceSid();
                Directory.SetAccessControl(Root,Permissions(sid,FileSystemRights.ReadAndExecute));
                Directory.CreateDirectory(State,Permissions(sid,FileSystemRights.Modify));
                // Explicit read/execute permission on the binary. Neither the
                // approved destination nor the executable may be service-writable.
                var exe=new FileSecurity();
                exe.SetAccessRuleProtection(true,false);
                foreach(var id in new[]{WellKnownSidType.BuiltinAdministratorsSid,WellKnownSidType.LocalSystemSid})
                    exe.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(id,null),
                        FileSystemRights.FullControl,AccessControlType.Allow));
                exe.AddAccessRule(new FileSystemAccessRule(sid,FileSystemRights.ReadAndExecute,AccessControlType.Allow));
                File.SetAccessControl(Installed,exe);
                File.WriteAllBytes(Grant,ProtectedData.Protect(Lan.Encode(card),Context,DataProtectionScope.LocalMachine));
                using(var service=new ServiceController(Name)) {
                    service.Start();
                    service.WaitForStatus(ServiceControllerStatus.Running,Timeout);
                }
                Control("config "+Name+" start= auto");
                return true;
            } catch {
                if(created&&Owned())StopAndDelete();
                if(RegisteredImage()==null&&!Directory.Exists(State)) {
                    File.Delete(Installed);
                    Directory.Delete(Root);
                }
                // A queue created during a partial startup may contain audit
                // records. Leave the protected folder for manual recovery.
                throw;
            }
        }
        static void StopAndDelete() {
            if(!Owned())throw new InvalidOperationException();
            Control("config "+Name+" start= disabled");
            using(var svc=new ServiceController(Name)) {
                if(svc.Status!=ServiceControllerStatus.Stopped) {
                    if(svc.Status!=ServiceControllerStatus.StopPending)svc.Stop();
                    svc.WaitForStatus(ServiceControllerStatus.Stopped,Timeout);
                }
            }
            Control("delete "+Name);
        }
        internal static bool Remove(Func<bool> approve) {
            if(!IsAdmin())throw new UnauthorizedAccessException();
            using(LockSetup())return RemoveExclusive(approve);
        }
        static bool RemoveExclusive(Func<bool> approve) {
            if(!Owned())throw new InvalidOperationException();
            CheckFolder(Root);
            CheckFolder(State);
            if(!approve())return false;
            StopAndDelete();
            // Remove only known files. Never follow a junction or recursively
            // wipe a directory writable by a service.
            CheckFolder(State);
            foreach(string file in new[]{"sender.lock","queue","agent-last","status.txt"})
                File.Delete(Path.Combine(State,file));
            File.Delete(Grant);
            File.Delete(Installed);
            Directory.Delete(State);
            Directory.Delete(Root);
            return true;
        }
    }
}
