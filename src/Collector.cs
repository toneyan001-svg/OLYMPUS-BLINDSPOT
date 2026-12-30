using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Linq;
using System.Globalization;
using System.Security;

namespace Olympus {
    public sealed class Check {
        public string group, channel, status="ok", oldest="";
        public int count, skipped;
    }

    public sealed class Snapshot {
        public string host=Environment.MachineName, at;
        public bool gap;
        public List<Check> checks=new List<Check>();
        public List<Row> rows=new List<Row>();
    }

    public static class Collector {
        const string Sysmon="Microsoft-Windows-Sysmon/Operational";
        const string Defender="Microsoft-Windows-Windows Defender/Operational";
        const int Cap=250;

        static string Oldest(string channel) {
            try {
                using(var reader=new EventLogReader(new EventLogQuery(channel,PathType.LogName,"*")))
                using(var e=reader.ReadEvent()) {
                    if(e!=null && e.TimeCreated.HasValue)
                        return e.TimeCreated.Value.ToUniversalTime().ToString("o",CultureInfo.InvariantCulture);
                }
            } catch(EventLogException) {} catch(UnauthorizedAccessException) {} catch(SecurityException) {}
            return "";
        }

        static void Read(Snapshot snapshot, Dictionary<string,string> oldest, int days,
                         string group, string channel, string condition) {
            var check=new Check{group=group,channel=channel};
            snapshot.checks.Add(check);
            string xpath="*[System[("+condition+") and TimeCreated[timediff(@SystemTime) <= "+
                (days*86400000).ToString(CultureInfo.InvariantCulture)+"]]]";
            try {
                using(var query=new EventLogReader(new EventLogQuery(channel,PathType.LogName,xpath) {
                    ReverseDirection=true
                })) {
                    if(!oldest.ContainsKey(channel)) oldest[channel]=Oldest(channel);
                    check.oldest=oldest[channel];
                    for(int n=0;n<=Cap;n++) {
                        using(var e=query.ReadEvent()) {
                            if(e==null) break;
                            if(n==Cap) { check.status="limited"; break; }
                            try {
                                Row row=Events.Parse(e.ToXml(),channel,snapshot.host);
                                if(row!=null) { snapshot.rows.Add(row); check.count++; }
                            } catch(Exception) { check.skipped++; }
                        }
                    }
                }
            } catch(EventLogNotFoundException) { check.status="missing"; }
              catch(UnauthorizedAccessException) { check.status="denied"; }
              catch(SecurityException) { check.status="denied"; }
              catch(Exception) { check.status="error"; }
        }

        public static Snapshot Scan(int days) {
            var s=new Snapshot();
            var dates=new Dictionary<string,string>();
            Read(s,dates,days,"login","Security","EventID=4624");
            Read(s,dates,days,"failed","Security","EventID=4625");
            Read(s,dates,days,"account","Security","EventID=4720 or EventID=4722 or EventID=4726 or EventID=4728 or EventID=4732 or EventID=4756 or EventID=1102");
            Read(s,dates,days,"process","Security","EventID=4688");
            Read(s,dates,days,"access","Security","EventID=4663");
            Read(s,dates,days,"usb","Security","EventID=6416");
            Read(s,dates,days,"protection",Defender,"EventID=5000 or EventID=5001 or EventID=1116 or EventID=1117");
            Read(s,dates,days,"start","System","(Provider[@Name='EventLog'] and (EventID=6005 or EventID=6006)) or (Provider[@Name='Service Control Manager'] and EventID=7045)");
            Read(s,dates,days,"process",Sysmon,"EventID=1");
            Read(s,dates,days,"connection",Sysmon,"EventID=3");
            Read(s,dates,days,"file",Sysmon,"EventID=11");
            s.at=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture);
            return s;
        }
    }
}
