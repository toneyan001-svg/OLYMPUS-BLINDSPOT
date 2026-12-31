using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyVersion("0.3.0.2")]
[assembly: System.Reflection.AssemblyTitle("BLINDSPOT Snapshot")]
[assembly: System.Reflection.AssemblyCompany("OLYMPUS.AM")]

namespace Olympus {
    // Local, read-only collection for machines without WebView2. No network listener.
    class SnapshotTool {
        public static string Export(Snapshot s) {
            var json=new JavaScriptSerializer {MaxJsonLength=32*1024*1024};
            var payload=json.Serialize(new {
                format="olympus-v1", demo=false, created=s.at, gap=false,
                rows=s.rows, hosts=new[]{new {host=s.host,at=s.at,checks=s.checks}}
            });
            using(var hash=SHA256.Create()) {
                string digest=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(payload)))
                    .Replace("-","").ToLowerInvariant();
                return json.Serialize(new {sha256=digest,payload});
            }
        }

        [STAThread]
        public static int Main(string[] args) {
            try {
                string path;
                int days=1;
                if(args.Length==0) {
                    Application.EnableVisualStyles();
                    using(var save=new SaveFileDialog {
                        Title="BLINDSPOT • Save private log snapshot / Сохранить снимок журналов",
                        FileName="BlindSpot-"+Environment.MachineName+"-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+".json",
                        Filter="JSON|*.json",DefaultExt="json",RestoreDirectory=true
                    }) {
                        if(save.ShowDialog()!=DialogResult.OK) return 0;
                        path=save.FileName;
                    }
                } else {
                    if(args.Length>2||!args[0].EndsWith(".json",StringComparison.OrdinalIgnoreCase)||
                        (args.Length==2 && args[1]!="1" && args[1]!="7")) {
                        Console.Error.WriteLine("Usage: Snapshot.exe NEW-FILE.json [1|7]"); return 2;
                    }
                    path=args[0]; if(args.Length==2&&args[1]=="7")days=7;
                }
                if(!String.Equals(Path.GetExtension(path),".json",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                var data=Export(Collector.Scan(days));
                using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(stream,new UTF8Encoding(false))) writer.Write(data);
                if(args.Length==0)MessageBox.Show("JSON saved / Снимок сохранён","BLINDSPOT");
                return 0;
            } catch(Exception) {
                const string message="Cannot save. Choose a new file in a writable folder. / Укажите новое имя файла в доступной папке.";
                if(args.Length==0)MessageBox.Show(message,"BLINDSPOT");
                else Console.Error.WriteLine(message);
                return 1;
            }
        }
    }
}
