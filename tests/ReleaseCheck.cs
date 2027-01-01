using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Olympus;

class CheckReleases {
    const string Current="v0.3.0-beta.6";
    static void Require(bool ok) { if(!ok)throw new Exception("Unexpected release result"); }
    static string Entry(string tag,string setup,bool beta) {
        return "{\"tag_name\":\""+tag+"\",\"draft\":false,\"prerelease\":"+(beta?"true":"false")+
            ",\"assets\":[{\"name\":\"BlindSpot-"+setup+"-Setup.exe\",\"state\":\"uploaded\"}]}";
    }
    sealed class Fixture:HttpMessageHandler {
        internal string body;
        internal HttpStatusCode status=HttpStatusCode.OK;
        internal int count;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel) {
            Require(req.RequestUri.AbsoluteUri=="https://api.github.com/repos/toneyan001-svg/OLYMPUS-BLINDSPOT/releases?per_page=20");
            Require(req.Method==HttpMethod.Get&&req.Content==null&&req.Headers.Authorization==null&&!req.Headers.Contains("Cookie"));
            count++;
            return Task.FromResult(new HttpResponseMessage(status){Content=new StringContent(body)});
        }
    }
    static void Reject(string body,HttpStatusCode code=HttpStatusCode.OK) {
        var fixture=new Fixture{body=body,status=code};
        try { ReleaseCheck.Read(fixture,Current).GetAwaiter().GetResult(); }
        catch(InvalidDataException) {Require(fixture.count==1);return;}
        catch(HttpRequestException) {Require(fixture.count==1);return;}
        throw new Exception("Invalid feed accepted");
    }
    public static void Main(string[] args) {
        string beta=Entry("v0.3.0-beta.10","0.3.0",true),stable=Entry("v0.3.0","0.3.0",false);
        var fixture=new Fixture{body="["+Entry(Current,"0.3.0",true)+","+beta+"]"};
        Require(ReleaseCheck.Read(fixture,Current).GetAwaiter().GetResult()=="v0.3.0-beta.10"&&fixture.count==1);
        Require(ReleaseCheck.Compare("["+beta+","+stable+"]",Current)=="v0.3.0");
        Require(ReleaseCheck.Compare("["+stable+","+Entry("v2.0.0-beta.1","2.0.0",true)+"]","v1.0.0")=="");
        Require(ReleaseCheck.Compare("["+Entry("v1.10.0","1.10.0",false)+"]","v1.9.0")=="v1.10.0");
        Require(ReleaseCheck.Compare("["+Entry(Current,"0.3.0",true)+"]",Current)=="");
        Reject("["+beta.Replace("false","true")+"]");
        Reject("["+beta.Replace("uploaded","pending")+"]");
        Reject("["+beta.Replace("beta.10","beta.10/next")+"]");
        Reject("["+beta.Replace("0.3.0-Setup","0.4.0-Setup")+"]");
        Reject("["+beta.Replace("true","false")+"]");
        Reject("[]"); Reject("[null]"); Reject(new string('x',1024*1024+1));
        Reject("["+stable+"]",HttpStatusCode.Redirect);
        Reject("["+stable+"]",HttpStatusCode.Forbidden);
        Console.WriteLine("Release checks passed: beta, stable, drafts, limits, HTTP errors, fixed request and no downgrade");
        if(args.Length==1&&args[0]=="--live") {
            string result=ReleaseCheck.Check(Current).GetAwaiter().GetResult();
            Console.WriteLine(result==""?"No newer public build":"Published version "+result);
        }
    }
}
