using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.Serialization.Json;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Olympus {
    public sealed class Invitation {
        public string address,label,pin,key;
        public int version;
        // Only the address can change. Reuse the pinned identity rather than
        // accepting a different certificate or sending the queue to a new key.
        internal Invitation AtAddress(string ip) {
            Validate();
            var next=new Invitation{version=version,address=ip,pin=pin,label=label,key=key};
            next.Validate();
            return next;
        }
        internal IPAddress Validate() {
            IPAddress ip;
            if(version!=1 || !Lan.Label(label) || !IPAddress.TryParse(address,out ip) ||
               address!=ip.ToString() || !Lan.Private(ip) || !Lan.Hex(pin) || !Lan.Hex(key))
                throw new InvalidDataException();
            return ip;
        }
    }
    public sealed class Membership {
        public string label,hash;
    }

    // Tell the user which step stopped without surfacing payloads, credentials,
    // peer messages or local file paths from an exception.
    internal enum DeliveryStage { Unknown, Connect, Trust, Admission, Confirmation }
    // Wire v1 still uses 1 for admission and 2 as the only positive receipt.
    // Old senders treat the new negative replies exactly like a lost receipt.
    internal enum Refusal:byte { None=0, InvalidAudit=3, FutureTime=4, NotApplied=5, Busy=6 }
    internal sealed class DeliveryException:IOException {
        internal readonly DeliveryStage Stage;
        internal readonly Refusal Reason;
        internal DeliveryException(DeliveryStage stage,Refusal reason=Refusal.None):base("Delivery interrupted") {
            Stage=stage;Reason=reason;
        }
    }

    internal static class Lan {
        internal const int Port=47731;
        internal const int Max=6*1024*1024;
        internal static bool Label(string v) {
            return v!=null && Regex.IsMatch(v,@"\A[A-Za-z0-9][A-Za-z0-9_-]{0,31}\z");
        }
        internal static bool Hex(string v) {
            return v!=null && Regex.IsMatch(v,@"\A[A-F0-9]{64}\z");
        }
        internal static bool Private(IPAddress ip) {
            var b=ip.GetAddressBytes();
            return b.Length==4 && (b[0]==10 || (b[0]==192 && b[1]==168) ||
                (b[0]==172 && b[1]>=16 && b[1]<=31));
        }
        internal static string[] Addresses() {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n=>n.OperationalStatus==OperationalStatus.Up)
                .SelectMany(n=>n.GetIPProperties().UnicastAddresses)
                .Select(a=>a.Address).Where(Private).Select(a=>a.ToString()).Distinct().ToArray();
        }
        internal static byte[] Encode<T>(T value) {
            using(var s=new MemoryStream()) {
                new DataContractJsonSerializer(typeof(T)).WriteObject(s,value);
                return s.ToArray();
            }
        }
        internal static T Decode<T>(byte[] bytes) {
            using(var s=new MemoryStream(bytes,false))
                return (T)new DataContractJsonSerializer(typeof(T),new DataContractJsonSerializerSettings{
                    MaxItemsInObjectGraph=60000
                }).ReadObject(s);
        }
        internal static string Digest(byte[] data) {
            using(var hash=SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(data)).Replace("-","");
        }
        internal static string NewKey() {
            byte[] b=new byte[32];
            using(var rng=RandomNumberGenerator.Create()) rng.GetBytes(b);
            return BitConverter.ToString(b).Replace("-","");
        }
        internal static string KeyHash(string key) {return Digest(Encoding.ASCII.GetBytes(key));}
        // One read can complete with fewer bytes than requested. Await each
        // fragment without occupying a pool worker while a paired PC is slow.
        static async Task<byte[]> ExactAsync(Stream stream,int size) {
            byte[] data=new byte[size];
            for(int at=0;at<size;) {
                int n=await stream.ReadAsync(data,at,size-at).ConfigureAwait(false);
                if(n==0)throw new EndOfStreamException();
                at+=n;
            }
            return data;
        }
        internal static async Task<byte[]> FrameAsync(Stream stream) {
            var header=await ExactAsync(stream,4).ConfigureAwait(false);
            int n=IPAddress.NetworkToHostOrder(BitConverter.ToInt32(header,0));
            if(n<=0||n>Max)throw new InvalidDataException();
            return await ExactAsync(stream,n).ConfigureAwait(false);
        }
        internal static async Task<string> ReadHashAsync(Stream stream) {
            var bytes=await ExactAsync(stream,64).ConfigureAwait(false);
            string key=Encoding.ASCII.GetString(bytes);
            if(!Hex(key))throw new InvalidDataException();
            return KeyHash(key);
        }
        static readonly string[] UtcFormats={"yyyy-MM-ddTHH:mm:ss.fff'Z'","yyyy-MM-ddTHH:mm:ss.fffffff'Z'"};
        static bool ValidTime(string text,DateTime latest,ref Refusal issue) {
            DateTime time;
            if(!DateTime.TryParseExact(text,UtcFormats,CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out time))return false;
            if(time<=latest)return true;
            issue=Refusal.FutureTime;
            return false;
        }
        // The authorized slot determines the name. A client cannot choose another device's name.
        internal static Snapshot Validate(Snapshot s,string label) {
            Refusal issue;
            return Validate(s,label,out issue);
        }
        internal static Snapshot Validate(Snapshot s,string label,out Refusal issue) {
            issue=Refusal.InvalidAudit;
            var latest=DateTime.UtcNow.AddMinutes(5);
            if(!Label(label)||s==null||!ValidTime(s.at,latest,ref issue)||s.rows==null||s.rows.Count>3262||
                s.checks==null||s.checks.Count!=Collector.Queries.Length)throw new InvalidDataException();
            var retry=s.retry;
            if(retry!=null&&(retry.prior<0||retry.prior>RetryInfo.Capacity||retry.included<0||
                retry.included>retry.prior||retry.included>s.rows.Count||
                (retry.included<retry.prior&&!s.gap)))throw new InvalidDataException();
            s.host=label;
            var required=new HashSet<Collector.Query>(Collector.Queries);
            foreach(var c in s.checks) {
                if(c==null||!required.Remove(Collector.Queries.FirstOrDefault(q=>q.Group==c.group&&q.Channel==c.channel))||
                    !new[]{"ok","limited","missing","denied","error"}.Contains(c.status)||
                    c.count<0||c.skipped<0||c.count>Collector.Cap||c.skipped>Collector.Cap-c.count||
                    (c.oldest!=""&&!ValidTime(c.oldest,latest,ref issue))) throw new InvalidDataException();
            }
            foreach(var r in s.rows) {
                if(r==null||!Collector.Queries.Any(q=>q.Accepts(r))||!ValidTime(r.time,latest,ref issue)||
                    new[]{r.channel,r.account,r.source,r.dest,r.record,r.detail}.Any(v=>v==null||v.Length>384))
                    throw new InvalidDataException();
                // The three optional fields were absent in earlier v1 queues.
                if((!String.IsNullOrEmpty(r.logon)&&
                        (Events.Logon(r.logon)!=r.logon||(r.code!=4624&&r.code!=4688&&r.code!=4663)))||
                    (!String.IsNullOrEmpty(r.sourcePort)&&
                        (Events.Port(r.sourcePort)!=r.sourcePort||(r.code!=3&&r.code!=4624)))||
                    (r.outboundTcp&&r.code!=3))throw new InvalidDataException();
                r.host=label;
            }
            issue=Refusal.None;
            return s;
        }
        internal static void CheckAdmission(int code) {
            if(code!=1)throw new DeliveryException(DeliveryStage.Admission,
                code==(int)Refusal.Busy?Refusal.Busy:Refusal.None);
        }
        internal static void CheckReceipt(int code) {
            if(code==2)return;
            // A closed socket, unknown reply or admission byte is never success.
            switch(code) {
                case (int)Refusal.InvalidAudit:
                case (int)Refusal.FutureTime:
                case (int)Refusal.NotApplied:
                    throw new DeliveryException(DeliveryStage.Confirmation,(Refusal)code);
                default:throw new DeliveryException(DeliveryStage.Confirmation);
            }
        }
        internal static void Upload(Invitation invite,Snapshot s,CancellationToken token) {
            UploadTo(invite.Validate(),Port,invite,s,token);
        }
        // Explicit destination overload is used by loopback integration tests only.
        internal static void UploadTo(IPAddress ip,int port,Invitation invite,Snapshot s,CancellationToken token) {
            token.ThrowIfCancellationRequested();
            byte[] data=Encode(s);
            if(data.Length>Max)throw new InvalidDataException();
            var stage=DeliveryStage.Connect;
            try {
                using(var tcp=new TcpClient(AddressFamily.InterNetwork))
                using(token.Register(tcp.Close))
                using(var timeout=new Timer(_=>tcp.Close(),null,18000,Timeout.Infinite)) {
                    tcp.Connect(ip,port);
                    stage=DeliveryStage.Trust;
                    using(var tls=new SslStream(tcp.GetStream(),false,(sender,cert,chain,errors)=>{
                        if(cert==null||Digest(cert.GetRawCertData())!=invite.pin)return false;
                        using(var remote=new X509Certificate2(cert)) {
                            return remote.NotBefore.ToUniversalTime()<=DateTime.UtcNow &&
                                remote.NotAfter.ToUniversalTime()>DateTime.UtcNow;
                        }
                    })) {
                        tls.AuthenticateAsClient("olympus.local",null,SslProtocols.Tls12,false);
                        token.ThrowIfCancellationRequested();
                        stage=DeliveryStage.Admission;
                        tls.Write(Encoding.ASCII.GetBytes(invite.key),0,64);
                        CheckAdmission(tls.ReadByte());
                        stage=DeliveryStage.Confirmation;
                        tls.Write(BitConverter.GetBytes(IPAddress.HostToNetworkOrder(data.Length)),0,4);
                        tls.Write(data,0,data.Length);
                        CheckReceipt(tls.ReadByte());
                    }
                }
            } catch(DeliveryException) {
                token.ThrowIfCancellationRequested();
                throw;
            } catch(Exception) {
                token.ThrowIfCancellationRequested();
                throw new DeliveryException(stage);
            }
        }
    }

    // The membership lock serializes these transitions. A slow confirmation
    // can outlive the 10-second rate limit. Never admit a second upload for
    // that enrollment until the first has fully left Dispatch.
    internal sealed class AdmissionWindow {
        readonly Dictionary<string,long> accepted=new Dictionary<string,long>();
        readonly HashSet<string> active=new HashSet<string>();
        internal bool TryStart(string id,long now) {
            long last;
            if(active.Contains(id)||(accepted.TryGetValue(id,out last)&&now-last<10000))return false;
            active.Add(id);accepted[id]=now;
            return true;
        }
        internal void Finish(string id) {active.Remove(id);}
        internal void Revoke(string id) {accepted.Remove(id);}
    }

    internal sealed class Hub:IDisposable {
        readonly LocalStore store;
        readonly object gate=new object();
        readonly List<Membership> members;
        readonly SemaphoreSlim slots=new SemaphoreSlim(12,12);
        readonly AdmissionWindow admission=new AdmissionWindow();
        readonly System.Diagnostics.Stopwatch elapsed=System.Diagnostics.Stopwatch.StartNew();
        readonly CancellationTokenSource stopped=new CancellationTokenSource();
        readonly X509Certificate2 identity;
        readonly Action<Snapshot,TaskCompletionSource<bool>> receive;
        TcpListener listener;
        internal string Pin {get {return Lan.Digest(identity.RawData);} }
        internal int ActivePort {get {return ((IPEndPoint)listener.LocalEndpoint).Port;}}
        internal string[] Labels {get{lock(gate)return members.Select(m=>m.label).ToArray();}}
        // Stable across IP changes, unrelated to a replacement invitation even
        // when the administrator reuses a label. Never send this tag to the UI.
        internal string ReceiptBinding(string label) {
            lock(gate) {
                var owner=members.Single(m=>m.label==label);
                return Lan.Digest(Encoding.ASCII.GetBytes("BLINDSPOT/receipt/"+owner.hash));
            }
        }
        // Capture a reference under the membership lock. Reusing a label after
        // revocation must not make an old callback valid for the new enrollment.
        internal Func<bool> StillEnrolled(string label) {
            lock(gate) {
                var owner=members.Single(m=>m.label==label);
                return ()=>{lock(gate)return members.Contains(owner);};
            }
        }
        internal Hub(LocalStore store,Action<Snapshot,TaskCompletionSource<bool>> receive) {
            this.store=store; this.receive=receive;
            var existing=store.Read("members");
            members=existing==null?new List<Membership>():Lan.Decode<List<Membership>>(existing);
            byte[] pfx=store.Read("identity");
            if(pfx==null) {
                using(var rsa=new RSACng(2048)) {
                    var request=new CertificateRequest("CN=olympus.local",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
                    request.CertificateExtensions.Add(new X509KeyUsageExtension(
                        X509KeyUsageFlags.DigitalSignature|X509KeyUsageFlags.KeyEncipherment,true));
                    using(var cert=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),DateTimeOffset.UtcNow.AddYears(2)))
                        pfx=cert.Export(X509ContentType.Pfx);
                }
                store.Write("identity",pfx);
            }
            identity=new X509Certificate2(pfx,"",X509KeyStorageFlags.UserKeySet);
            Array.Clear(pfx,0,pfx.Length);
            if(identity.NotAfter<=DateTime.Now)throw new InvalidOperationException("Expired identity");
        }
        internal Invitation Invite(string label,string address) {
            var inv=new Invitation{version=1,address=address,label=label,key=Lan.NewKey(),pin=Pin};
            inv.Validate();
            lock(gate) {
                if(members.Any(m=>String.Equals(m.label,label,StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException();
                var member=new Membership{label=label,hash=Lan.KeyHash(inv.key)};
                members.Add(member);
                try { store.Write("members",Lan.Encode(members)); }
                catch { members.Remove(member);throw; }
            }
            return inv;
        }
        internal void Revoke(string label) {
            lock(gate) {
                var old=members.Single(m=>m.label==label);
                members.Remove(old);
                try {store.Write("members",Lan.Encode(members));}
                catch {members.Add(old);throw;}
                admission.Revoke(old.hash);
            }
        }
        internal void Start(IPAddress ip,int port) {
            if(!Lan.Private(ip)&&!IPAddress.IsLoopback(ip)) throw new InvalidDataException();
            listener=new TcpListener(ip,port);
            listener.ExclusiveAddressUse=true;
            listener.Start(16);
            Task.Run((Func<Task>)Accept);
        }
        async Task Accept() {
            while(!stopped.IsCancellationRequested) {
                TcpClient tcp=null;
                try {
                    tcp=await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                    var remote=((IPEndPoint)tcp.Client.RemoteEndPoint).Address;
                    if((!Lan.Private(remote)&&!IPAddress.IsLoopback(remote))||!slots.Wait(0))continue;
                    try { Dispatch(tcp); }
                    catch { slots.Release(); throw; }
                    tcp=null; // Dispatch now owns this connection and its slot.
                    continue;
                } catch(Exception) {
                    if(stopped.IsCancellationRequested)return;
                } finally {
                    if(tcp!=null)tcp.Close();
                }
                // The Framework compiler ships with C# 5. Await outside catch.
                await Task.Delay(500).ConfigureAwait(false);
            }
        }
        void Dispatch(TcpClient client) {
            Task.Run(async ()=>{
                string admitted=null;
                try {
                    using(client)
                    using(stopped.Token.Register(client.Close))
                    using(var timeout=new Timer(_=>client.Close(),null,15000,Timeout.Infinite))
                    using(var tls=new SslStream(client.GetStream(),false)) {
                        await tls.AuthenticateAsServerAsync(identity,false,SslProtocols.Tls12,false).ConfigureAwait(false);
                        string hash=await Lan.ReadHashAsync(tls).ConfigureAwait(false);
                        Membership member;
                        lock(gate) {
                            member=members.FirstOrDefault(m=>m.hash==hash);
                            if(member==null)return;
                            if(admission.TryStart(hash,elapsed.ElapsedMilliseconds))admitted=hash;
                        }
                        // Only an authenticated member receives this hint.
                        // Never write to the network under the membership lock.
                        if(admitted==null){tls.WriteByte((byte)Refusal.Busy);return;}
                        tls.WriteByte(1);
                        var body=await Lan.FrameAsync(tls).ConfigureAwait(false);
                        Snapshot snap;
                        var issue=Refusal.InvalidAudit;
                        try {snap=Lan.Validate(Lan.Decode<Snapshot>(body),member.label,out issue);}
                        catch(InvalidDataException) {tls.WriteByte((byte)issue);return;}
                        catch(System.Runtime.Serialization.SerializationException) {
                            tls.WriteByte((byte)Refusal.InvalidAudit);return;
                        }
                        var receipt=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                        using(var deadline=new Timer(_=>receipt.TrySetResult(false),null,11000,Timeout.Infinite))
                        using(stopped.Token.Register(()=>receipt.TrySetResult(false))) {
                            lock(gate) {
                                if(stopped.IsCancellationRequested||!members.Contains(member))return;
                                // The callback posts to the UI without waiting for it.
                                receive(snap,receipt);
                            }
                            bool applied=await receipt.Task.ConfigureAwait(false);
                            lock(gate) {
                                if(stopped.IsCancellationRequested||!members.Contains(member))return;
                            }
                            tls.WriteByte(applied?(byte)2:(byte)Refusal.NotApplied);
                        }
                    }
                } catch(Exception) { /* A malformed or interrupted connection affects this peer only. */ }
                finally {
                    if(admitted!=null)lock(gate)admission.Finish(admitted);
                    slots.Release();
                }
            });
        }
        public void Dispose() {
            stopped.Cancel();
            if(listener!=null)listener.Stop();
            identity.Dispose();
        }
    }
}
