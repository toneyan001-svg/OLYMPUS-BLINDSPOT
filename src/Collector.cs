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

    // Optional v1 metadata. These counts describe overlap with the last
    // protected queue, not the number of new rows inserted by the receiver.
    public sealed class RetryInfo {
        internal const int Capacity=3200;
        public int prior,included;
    }
    public sealed class Snapshot {
        public RetryInfo retry;
        public string host=Environment.MachineName, at;
        public bool gap;
        public List<Check> checks=new List<Check>();
        public List<Row> rows=new List<Row>();
    }

    public static class Collector {
        const string Sysmon="Microsoft-Windows-Sysmon/Operational";
        const string Defender="Microsoft-Windows-Windows Defender/Operational";
        internal const int Cap=250;

        // The collector and receiver share the same source catalogue. In
        // particular, Security and Sysmon have separate process queries.
        internal sealed class Query {
            internal readonly string Group,Channel,Condition;
            readonly Dictionary<int,string[]> kinds;
            internal Query(string group,string channel,Dictionary<int,string[]> events,string condition=null) {
                Group=group;Channel=channel;kinds=events;
                Condition=condition??String.Join(" or ",events.Keys.Select(n=>
                    "EventID="+n.ToString(CultureInfo.InvariantCulture)));
            }
            internal bool Accepts(Row row) {
                string[] names;
                return Channel==row.channel&&kinds.TryGetValue(row.code,out names)&&
                    Array.IndexOf(names,row.kind)>=0;
            }
        }
        static Query One(string group,string channel,int id,params string[] kinds) {
            return new Query(group,channel,new Dictionary<int,string[]>{{id,kinds}});
        }
        internal static readonly Query[] Queries={
            One("login","Security",4624,"login","remote","networkLogin"),
            One("failed","Security",4625,"failed"),
            new Query("account","Security",new Dictionary<int,string[]> {
                {4720,new[]{"account"}},{4722,new[]{"account"}},{4726,new[]{"account"}},
                {4728,new[]{"account"}},{4732,new[]{"account"}},{4756,new[]{"account"}},{1102,new[]{"cleared"}}
            }),
            One("process","Security",4688,"process"),
            One("access","Security",4663,"access"),
            One("usb","Security",6416,"usb"),
            new Query("protection",Defender,new Dictionary<int,string[]> {
                {5000,new[]{"restored"}},{5001,new[]{"protection"}},
                {1116,new[]{"threat"}},{1117,new[]{"action"}}
            }),
            new Query("start","System",new Dictionary<int,string[]> {
                {6005,new[]{"start"}},{6006,new[]{"stop"}},{7045,new[]{"service"}}
            },"(Provider[@Name='EventLog'] and (EventID=6005 or EventID=6006)) or (Provider[@Name='Service Control Manager'] and EventID=7045)"),
            One("process",Sysmon,1,"process"),
            One("connection",Sysmon,3,"connection"),
            One("file",Sysmon,11,"file")
        };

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
            foreach(var query in Queries)
                Read(s,dates,days,query.Group,query.Channel,query.Condition);
            s.at=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture);
            return s;
        }
    }
}
