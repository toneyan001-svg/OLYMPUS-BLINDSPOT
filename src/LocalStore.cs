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
        internal byte[] Read(string name) {
            string file=Path.Combine(root,name);
            if(!File.Exists(file)) return null;
            if(new FileInfo(file).Length>72*1024*1024) throw new InvalidDataException();
            return ProtectedData.Unprotect(File.ReadAllBytes(file),Encoding.UTF8.GetBytes(name),DataProtectionScope.CurrentUser);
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
            if(File.Exists(file)) File.Delete(file);
        }
    }
}
