using System;
using System.IO;
using System.Text;
using Olympus;

class ExportTest {
    static void Main() {
        var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"BlindSpot-export-"+Guid.NewGuid().ToString("N")));
        var path=Path.Combine(dir.FullName,"Сводка-Փորձ.html");
        try {
            ExportFile.Save(path,"first",false);
            try {ExportFile.Save(path,"second",false);throw new Exception("Snapshot overwrite");}
            catch(IOException) {}
            try {ExportFile.Save(path,new string('x',16000)+"\ud800",true);throw new Exception("Invalid text accepted");}
            catch(EncoderFallbackException) {}
            using(var held=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                try {ExportFile.Save(path,"locked",true);throw new Exception("Replaced a locked file");}
                catch(IOException) {}
                catch(UnauthorizedAccessException) {}
            }
            if(File.ReadAllText(path)!="first"||dir.GetFiles().Length!=1)throw new Exception("Data changed after failure");
            ExportFile.Save(path,"Вход · Մուտք",true);
            if(File.ReadAllText(path)!="Вход · Մուտք"||dir.GetFiles().Length!=1)throw new Exception("Replacement failed");
            Console.WriteLine("Export OK: new only, invalid text, locked output and complete Unicode replacement.");
        } finally {dir.Delete(true);}
    }
}
