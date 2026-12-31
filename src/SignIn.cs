using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Olympus {
    // Profile and registry must independently agree. A command-line switch
    // alone must never start collection. Manual launch always stays idle.
    internal sealed class SignIn {
        internal const string ValueName="OLYMPUS.AM BLINDSPOT Agent";
        internal const string Flag="--sign-in";
        internal const string GrantFile="agent-sign-in";
        internal static readonly string Command="\""+Application.ExecutablePath+"\" "+Flag;
        readonly LocalStore store;
        readonly RegistryKey hive;
        const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";

        internal SignIn(LocalStore store,RegistryKey hive) {
            this.store=store;this.hive=hive;
        }
        object Registered() {
            using(var key=hive.OpenSubKey(Run))
                return key==null?null:key.GetValue(ValueName,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
        }
        static bool Owned(object value) {
            return String.Equals(value as string,Command,StringComparison.OrdinalIgnoreCase);
        }
        static byte[] Binding(Invitation card) {
            card.Validate();
            string context=String.Join("\n",new[]{"BLINDSPOT sign-in v1",Command.ToUpperInvariant(),
                card.address,card.pin,card.label,Lan.KeyHash(card.key)});
            return Encoding.ASCII.GetBytes(Lan.Digest(Encoding.UTF8.GetBytes(context)));
        }
        internal bool Enabled(Invitation card) {
            if(card==null||!Owned(Registered()))return false;
            var grant=store.Read(GrantFile);
            return grant!=null&&grant.SequenceEqual(Binding(card));
        }
        internal bool Enable(Invitation card,Func<bool> approve) {
            var binding=Binding(card);
            if(!approve())return false;
            if(Command.Length>260||new Uri(Application.ExecutablePath).IsUnc)
                throw new InvalidOperationException();
            var previous=Registered();
            if(previous!=null&&!Owned(previous))throw new InvalidOperationException();
            // Store no secrets, invitation or receiver address in Windows startup.
            store.Delete(GrantFile);
            using(var key=hive.CreateSubKey(Run))key.SetValue(ValueName,Command,RegistryValueKind.String);
            try {
                store.Write(GrantFile,binding);
                if(!Enabled(card))throw new IOException();
                return true;
            } catch { Disable();throw; }
        }
        internal void Disable() {
            store.Delete(GrantFile);
            if(!Owned(Registered()))return;
            using(var key=hive.OpenSubKey(Run,true)) {
                if(key!=null&&Owned(key.GetValue(ValueName,null,RegistryValueOptions.DoNotExpandEnvironmentNames)))
                    key.DeleteValue(ValueName,false);
            }
        }
        internal bool Resume(Invitation card,bool signIn,bool recovery) {
            return signIn&&!recovery&&Enabled(card);
        }
    }
}
