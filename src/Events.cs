using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Olympus {
    // Only these normalized fields leave the native collector.
    public sealed class Row {
        public string time, host, kind, channel, record, account="", source="", dest="", detail="";
        public int code;
    }

    public static class Events {
        public static string Limit(string s) {
            s=(s??"").Trim();
            if(s=="-") return "";
            if(s.Length<=384) return s;
            return s.Substring(0,Char.IsHighSurrogate(s[383]) ? 383 : 384);
        }

        public static Row Parse(string text, string channel, string host) {
            XElement root;
            using(var reader=XmlReader.Create(new StringReader(text),new XmlReaderSettings {
                DtdProcessing=DtdProcessing.Prohibit, XmlResolver=null, MaxCharactersInDocument=1048576
            })) root=XElement.Load(reader);
            XNamespace ns=root.Name.Namespace;
            var sys=root.Element(ns+"System");
            var fields=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(var d in root.Elements(ns+"EventData").Elements(ns+"Data"))
                fields[(string)d.Attribute("Name")??""]=Limit(d.Value);
            Func<string,string> get=k=>fields.ContainsKey(k)?fields[k]:"";
            var r=new Row {
                channel=channel, host=host, code=(int)sys.Element(ns+"EventID"),
                record=(string)sys.Element(ns+"EventRecordID")??"",
                time=DateTimeOffset.Parse((string)sys.Element(ns+"TimeCreated").Attribute("SystemTime"),
                    CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal)
                    .UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ",CultureInfo.InvariantCulture)
            };
            Func<string,string> user=prefix=>{
                string name=get(prefix+"UserName"), domain=get(prefix+"DomainName");
                return name==""||domain==""?name:domain+"\\"+name;
            };
            r.account=user("Target");
            switch(r.code) {
                case 4624:
                case 4625:
                    string lt=get("LogonType");
                    if(r.code==4624 && lt!="10" && lt!="2" && lt!="3" && lt!="11") return null;
                    r.kind=r.code==4625?"failed":lt=="10"?"remote":lt=="3"?"networkLogin":"login";
                    r.source=get("IpAddress"); r.detail="LogonType "+lt; break;
                case 4688: r.kind="process"; r.account=user("Subject"); r.detail=get("NewProcessName"); break;
                case 4663:
                    if(get("ObjectType")!="File") return null;
                    r.kind="access"; r.account=user("Subject"); r.detail=get("ObjectName"); break;
                case 6416:
                    if(!get("DeviceId").StartsWith("USB",StringComparison.OrdinalIgnoreCase)) return null;
                    r.kind="usb"; r.detail=get("DeviceDescription")+" "+get("DeviceId"); break;
                case 4720: case 4722: case 4726: case 4732: case 4728: case 4756:
                    r.kind="account"; r.detail=r.account+" "+get("MemberSid"); r.account=user("Subject"); break;
                case 1102: r.kind="cleared";
                    r.account=Limit((string)root.Descendants().FirstOrDefault(x=>x.Name.LocalName=="SubjectUserName")); break;
                case 5001: r.kind="protection"; break;
                case 5000: r.kind="restored"; break;
                case 1116: r.kind="threat"; r.detail=get("Threat Name"); break;
                case 1117: r.kind="action"; r.detail=get("Threat Name"); break;
                case 1: r.kind="process"; r.detail=get("Image"); r.account=get("User"); break;
                case 3:
                    r.kind="connection"; r.account=get("User");
                    r.source=get("SourceIp"); r.dest=get("DestinationIp");
                    r.detail=get("Image")+" · "+get("Protocol")+" "+get("DestinationPort"); break;
                case 11: r.kind="file"; r.account=get("User"); r.detail=get("TargetFilename"); break;
                case 6005: r.kind="start"; break;
                case 6006: r.kind="stop"; break;
                case 7045: r.kind="service"; r.detail=get("ServiceName"); break;
                default: return null;
            }
            r.detail=Limit(r.detail); r.account=Limit(r.account);
            return r;
        }
    }
}
