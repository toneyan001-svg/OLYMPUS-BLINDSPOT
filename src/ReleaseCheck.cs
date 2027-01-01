using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Olympus {
    // The native console has one optional release query. The viewer cannot
    // supply URLs, request headers, credentials or event data.
    internal static class ReleaseCheck {
        const string Feed = "https://api.github.com/repos/toneyan001-svg/OLYMPUS-BLINDSPOT/releases?per_page=20";
        const int MaxBytes = 1024 * 1024;
        static readonly Regex Tag = new Regex(@"\Av(0|[1-9][0-9]{0,5})\.(0|[1-9][0-9]{0,5})\.(0|[1-9][0-9]{0,5})(?:-beta\.([1-9][0-9]{0,5}))?\z");
        internal sealed class Release {
            public string tag_name {get;set;}
            public bool? draft {get;set;}
            public bool? prerelease {get;set;}
            public Asset[] assets {get;set;}
        }
        internal sealed class Asset { public string name {get;set;} public string state {get;set;} }

        static Version Parse(string tag) {
            var match=Tag.Match(tag??"");
            if(!match.Success) return null;
            var g=match.Groups;
            return new Version(int.Parse(g[1].Value),int.Parse(g[2].Value),int.Parse(g[3].Value),
                g[4].Success?int.Parse(g[4].Value):int.MaxValue);
        }

        internal static string Compare(string body,string installed) {
            var current=Parse(installed);
            if(current==null||body==null||body.Length>MaxBytes) throw new InvalidDataException();
            var releases=new JavaScriptSerializer{MaxJsonLength=MaxBytes,RecursionLimit=20}.Deserialize<Release[]>(body);
            if(releases==null||releases.Length>20) throw new InvalidDataException();
            Version highest=null;
            string tag=null;
            foreach(var item in releases) {
                if(item==null||item.draft!=false||item.assets==null) continue;
                var candidate=Parse(item.tag_name);
                if(candidate==null) continue;
                bool beta=candidate.Revision!=int.MaxValue;
                if(item.prerelease!=beta||(beta&&current.Revision==int.MaxValue)) continue;
                string setup="BlindSpot-"+candidate.ToString(3)+"-Setup.exe";
                if(!Array.Exists(item.assets,a=>a!=null&&a.name==setup&&a.state=="uploaded")) continue;
                if(highest==null||candidate>highest){highest=candidate;tag=item.tag_name;}
            }
            if(highest==null) throw new InvalidDataException();
            return highest>current?tag:"";
        }

        internal static async Task<string> Read(HttpMessageHandler handler,string installed) {
            using(var client=new HttpClient(handler)) {
                client.Timeout=TimeSpan.FromSeconds(10);
                client.MaxResponseContentBufferSize=MaxBytes;
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Olympus-BlindSpot");
                client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                using(var response=await client.GetAsync(Feed).ConfigureAwait(false)) {
                    if((int)response.StatusCode!=200) throw new InvalidDataException();
                    var bytes=await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    if(bytes.Length>MaxBytes) throw new InvalidDataException();
                    return Compare(new UTF8Encoding(false,true).GetString(bytes),installed);
                }
            }
        }
        internal static Task<string> Check(string installed) {
            return Read(new HttpClientHandler{
                AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false,
                SslProtocols=System.Security.Authentication.SslProtocols.Tls12
            },installed);
        }
    }
}
