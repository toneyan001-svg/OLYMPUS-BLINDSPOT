using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.ServiceProcess;
using System.Text.RegularExpressions;
using System.Windows.Forms;

[assembly: AssemblyTitle("BLINDSPOT Audit Service")]
[assembly: AssemblyCompany("OLYMPUS.AM")]
[assembly: AssemblyVersion("0.3.0.3")]

namespace Olympus {
    internal static class ServiceTool {
        const string Title="BLINDSPOT Audit • OLYMPUS.AM • Beta 3";
        static string T(string ru,string en,string hy) {
            string lang=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            return lang=="ru"?ru:lang=="hy"?hy:en;
        }
        static void Info(string message) {
            MessageBox.Show(message,Title,MessageBoxButtons.OK,MessageBoxIcon.Information);
        }
        static bool Ask(string message) {
            return MessageBox.Show(message,Title,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2)==DialogResult.Yes;
        }
        static string Details(Invitation card) {
            return card.label+"  →  "+card.address+":"+Lan.Port+"\r\nSHA-256\r\n"+card.pin;
        }
        static void Manage() {
            if(!ServiceSetup.IsAdmin()){
                Info(T("Запустите отдельный инструмент службы от имени администратора.",
                    "Run the separate service tool as administrator.",
                    "Ծառայության առանձին գործիքը բացեք ադմինիստրատորի իրավունքներով։"));
                return;
            }
            if(ServiceSetup.RegisteredImage()!=null) {
                if(!ServiceSetup.Owned()||String.Equals(Application.ExecutablePath,ServiceSetup.Installed,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException();
                string state;
                using(var controller=new ServiceController(ServiceSetup.Name))state=controller.Status.ToString();
                try {
                    if(File.Exists(ServiceSetup.StatusFile)&&
                       (File.GetAttributes(ServiceSetup.StatusFile)&FileAttributes.ReparsePoint)==0) {
                        using(var fs=File.OpenRead(ServiceSetup.StatusFile))
                        using(var reader=new StreamReader(fs)) {
                            if(fs.Length<=128) {
                                var line=reader.ReadToEnd();
                                if(Regex.IsMatch(line,@"\A[0-9T:Z.\-]{28} (received|queued|storage-or-scan-error|retry)( gap)?\z"))
                                    state+=" · "+line;
                            }
                        }
                    }
                } catch(IOException) {} catch(UnauthorizedAccessException) {}
                if(ServiceSetup.Remove(()=>Ask(ServiceSetup.Name+" · "+state+"\r\n\r\n"+T(
                    "Удалить службу, разрешение и неотправленные события? Отзовите приглашение на главном ПК. Для отмены выберите «Нет».",
                    "Remove the service, approval and unsent queue? Revoke the invitation on the main PC. Choose No to keep the service.",
                    "Ջնջե՞լ ծառայությունը, թույլտվությունը և չուղարկված հերթը։ Հետ կանչեք հրավերը գլխավոր սարքում։ Պահելու համար ընտրեք «Ոչ»։"))))
                    Info(T("Служба удалена.","Service removed.","Ծառայությունը ջնջված է։"));
                return;
            }
            using(var picker=new OpenFileDialog{Filter="BLINDSPOT|*.blindspot",RestoreDirectory=true}) {
                picker.Title=T("Отдельное приглашение для службы","Choose a dedicated service invitation","Ընտրեք ծառայության առանձին հրավերը");
                if(picker.ShowDialog()!=DialogResult.OK)return;
                if(new Uri(picker.FileName).IsUnc||new DriveInfo(Path.GetPathRoot(picker.FileName)).DriveType==DriveType.Network)
                    throw new InvalidOperationException();
                Invitation card;
                using(var input=File.OpenRead(picker.FileName)) {
                    if(input.Length>4096)throw new InvalidDataException();
                    using(var reader=new BinaryReader(input))card=Lan.Decode<Invitation>(reader.ReadBytes((int)input.Length));
                }
                if(ServiceSetup.Install(card,()=>Ask(Details(card)+"\r\n\r\n"+T(
                    "Сверьте весь отпечаток с главным ПК. Установить службу BlindSpotAudit и разрешить отправку событий Windows до входа пользователей и после выхода? Раз в 30 с передаются имена, адреса и пути. Используйте отдельное приглашение. Для удаления повторно откройте этот инструмент.",
                    "Verify the full fingerprint with the main PC. Install BlindSpotAudit and send Windows events before sign-in and after sign-out? Names, addresses and paths are sent every 30 seconds. Use a separate invitation. Reopen this tool to uninstall.",
                    "Ստուգեք ամբողջ մատնահետքը գլխավոր սարքի հետ։ Տեղադրե՞լ BlindSpotAudit ծառայությունը և ուղարկել դեպքերը նաև մուտքից առաջ ու ելքից հետո։ Ամեն 30 վրկ ուղարկվում են անուններ, հասցեներ և ուղիներ։ Օգտագործեք առանձին հրավեր։ Ջնջելու համար կրկին բացեք գործիքը։"))))
                    Info(T("Служба запущена. Проверьте доставку и доступные журналы в разделе «Агенты».",
                      "Service started. Verify delivery and available logs in Agents.",
                      "Ծառայությունը գործարկված է։ Ստուգեք առաքումն ու մատյանները գործակալների բաժնում։"));
            }
        }
        [STAThread]
        static int Main(string[] args) {
            if(args.Length==1&&args[0]=="--service"&&!Environment.UserInteractive){
                ServiceBase.Run(new AuditService(()=>Collector.Scan(1),Lan.Upload));
                return 0;
            }
            if(args.Length!=0||!Environment.UserInteractive)return 2;
            Application.EnableVisualStyles();
            try {Manage();return 0;}
            catch(Exception) {
                Info(T("Операция не завершена. Проверьте приглашение, службу BlindSpotAudit и защищённую папку в Program Files. Не удаляйте очередь вручную.",
                    "Operation incomplete. Check the invitation, BlindSpotAudit service and protected folder in Program Files. Preserve the queue.",
                    "Գործողությունը չի ավարտվել։ Ստուգեք հրավերը, BlindSpotAudit ծառայությունը և պաշտպանված պանակը։ Պահպանեք հերթը։"));
                return 1;
            }
        }
    }
}
