using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Olympus {
    // All names are compile-time constants. Never use a remote label as a path.
    internal sealed class LocalStore {
        readonly string root;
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
}
