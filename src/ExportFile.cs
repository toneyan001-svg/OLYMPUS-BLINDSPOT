using System;
using System.IO;
using System.Text;

namespace Olympus {
    // Finish the private export before making it visible at its final name.
    internal static class ExportFile {
        internal static void Save(string destination,string text,bool replace) {
            string path=Path.GetFullPath(destination);
            string pending=Path.Combine(Path.GetDirectoryName(path),
                ".blindspot-"+Guid.NewGuid().ToString("N")+".partial");
            bool created=false;
            try {
                using(var file=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    created=true;
                    using(var writer=new StreamWriter(file,new UTF8Encoding(false,true),8192,true))
                        writer.Write(text);
                    file.Flush(true);
                }
                if(replace)File.Replace(pending,path,null);
                else File.Move(pending,path);
                created=false;
            } finally {
                if(created) {
                    try {File.Delete(pending);}
                    catch(IOException) {}
                    catch(UnauthorizedAccessException) {}
                }
            }
        }
    }
}
