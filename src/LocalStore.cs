using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Olympus {
    // All names are compile-time constants. Never use a remote label as a path.
    internal sealed class LocalStore {
        readonly string root;
        internal string CountFile {get{return Path.Combine(root,"review-counts.json");}}
        internal void PublishCounts(int high,int critical){
            if(high<0||critical<0||high+critical>35000)throw new InvalidDataException();
            string file=CountFile,temp=file+"."+Guid.NewGuid().ToString("N");
            try{
                var value=String.Format(CultureInfo.InvariantCulture,
                    "{{\"high\":{0},\"critical\":{1}}}",high,critical);
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    byte[] bytes=Encoding.ASCII.GetBytes(value);
                    stream.Write(bytes,0,bytes.Length);
                }
                if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        internal string ArchivePath {get{return Path.Combine(root,"event-archive.db");}}
        internal LocalStore(string directory) {root=directory;}
        internal static LocalStore Profile() {
            return new LocalStore(Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),"OlympusBlindSpot","Private"));
        }
        // The same Windows account may have more than one interactive session.
        // One writer per profile and role prevents two consoles replacing each
        // other's snapshots. A stale, empty lock file is harmless after a crash.
        internal FileStream Acquire(bool agent) {
            Directory.CreateDirectory(root);
            return new FileStream(Path.Combine(root,agent?"sender.lock":"receiver.lock"),
                FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        }
        internal byte[] Read(string name) {
            string file=Path.Combine(root,name);
            // Only a missing path means the profile has no saved state. Access
            // errors must surface instead of silently looking like a new profile.
            try {
                using(var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                    if(input.Length>72*1024*1024)throw new InvalidDataException();
                    using(var reader=new BinaryReader(input))
                        return ProtectedData.Unprotect(reader.ReadBytes((int)input.Length),
                            Encoding.UTF8.GetBytes(name),DataProtectionScope.CurrentUser);
                }
            } catch(FileNotFoundException) {return null;}
              catch(DirectoryNotFoundException) {return null;}
        }
        internal void Write(string name,byte[] bytes) {
            if(bytes.Length>68*1024*1024)throw new InvalidDataException();
            Directory.CreateDirectory(root);
            string file=Path.Combine(root,name), temp=file+"."+Guid.NewGuid().ToString("N");
            try {
                byte[] encrypted=ProtectedData.Protect(bytes,Encoding.UTF8.GetBytes(name),DataProtectionScope.CurrentUser);
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    stream.Write(encrypted,0,encrypted.Length); stream.Flush(true);
                }
                if(File.Exists(file)) File.Replace(temp,file,null);
                else File.Move(temp,file);
            } finally { if(File.Exists(temp)) File.Delete(temp); }
        }
        internal void Delete(string name) {
            string file=Path.Combine(root,name);
            try {File.Delete(file);} catch(DirectoryNotFoundException) {}
        }
    }

    // A timestamp is historical evidence only. It cannot make a device live.
    // Never write a timestamp until the UI accepted the rows, the history was
    // saved and the receiver completed its acknowledgement successfully.
    internal sealed class ReceiptHistory {
        const string FileName="receiver-times";
        readonly LocalStore store;
        Dictionary<string,string> stamps=new Dictionary<string,string>();
        bool dirty,unreadable;
        internal bool Failed {get;private set;}
        internal ReceiptHistory(LocalStore store) {this.store=store;}

        internal void Load() {
            try {
                var bytes=store.Read(FileName);
                var saved=bytes==null?new Dictionary<string,string>():Lan.Decode<Dictionary<string,string>>(bytes);
                if(saved==null)throw new InvalidDataException();
                foreach(var pair in saved) {
                    DateTime parsed;
                    if(!Lan.Hex(pair.Key)||!DateTime.TryParseExact(pair.Value,"o",CultureInfo.InvariantCulture,
                        DateTimeStyles.RoundtripKind,out parsed)||parsed.Kind!=DateTimeKind.Utc)throw new InvalidDataException();
                }
                stamps=saved;
                dirty=unreadable=Failed=false;
            } catch(Exception) {
                // This cache is optional. Do not overwrite it or obstruct
                // delivery of audit records if it cannot be decrypted.
                stamps.Clear();
                dirty=false;unreadable=Failed=true;
            }
        }
        internal string Previous(string binding) {
            string at;
            return stamps.TryGetValue(binding,out at)?at:"";
        }
        internal void Confirm(string binding,string at) {
            if(unreadable)return;
            stamps[binding]=at;
            dirty=true;
        }
        internal void Remove(string binding) {
            if(stamps.Remove(binding))dirty=true;
        }
        internal void Save() {
            if(!dirty||unreadable)return;
            try {
                if(stamps.Count==0)store.Delete(FileName);
                else store.Write(FileName,Lan.Encode(stamps));
                dirty=Failed=false;
            } catch(Exception) { Failed=true; }
        }
        internal void Forget() {
            store.Delete(FileName);
            stamps.Clear();
            dirty=unreadable=Failed=false;
        }
    }
}
