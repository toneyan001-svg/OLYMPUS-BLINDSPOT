using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Olympus {
    // CI-only partial. Opening the form must not press Start or collect logs.
    internal sealed partial class Agent {
        static void Require(bool condition,int check) {
            if(condition)return;
            Console.WriteLine("Agent window check "+check+" failed.");
            throw new InvalidDataException();
        }
        static bool Fits(Label field) {
            var size=TextRenderer.MeasureText(field.Text,field.Font,new Size(field.ClientSize.Width,4096),
                TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix);
            return size.Height<=field.ClientSize.Height&&size.Width<=field.ClientSize.Width;
        }
        static void Inspect(LocalStore dir,RegistryKey sandbox,Action<Agent> verify,bool signInLaunch=false) {
            using(var form=new Agent(dir,sandbox,signInLaunch,()=>{throw new InvalidOperationException();},
                    (a,b,c)=>{throw new InvalidOperationException();})) {
                form.Show();
                Application.DoEvents();
                try {
                    Require(form.Visible&&!form.busy&&form.running==null&&!form.tick.Enabled,1);
                    verify(form);
                    Require(form.running==null&&!form.tick.Enabled,2);
                } finally {form.Close();}
            }
        }
        static void InspectApproved(LocalStore dir,RegistryKey sandbox,Invitation card,Snapshot sample) {
            int scans=0,sends=0;
            using(var form=new Agent(dir,sandbox,true,
                ()=>{Interlocked.Increment(ref scans);return sample;},
                (a,b,c)=>{
                    if(a.pin!=card.pin||a.key!=card.key||b.retry==null||b.checks.Count!=11)
                        throw new InvalidDataException();
                    Interlocked.Increment(ref sends);
                    throw new IOException("Simulated offline");
                })) {
                form.Show();
                try {
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    do {
                        Application.DoEvents();
                        Thread.Sleep(10);
                    } while((form.busy||form.running==null)&&clock.ElapsedMilliseconds<5000);
                    Require(form.Visible&&!form.busy&&form.running!=null&&form.tick.Enabled,70);
                    Require(form.atLogin.Checked&&form.status=="retry"&&scans==1&&sends==1,71);
                    Require(new Outbox(dir,card).Pending()!=null,72);
                    form.toggle.PerformClick();
                    Require(!form.tick.Enabled&&form.running==null&&form.atLogin.Checked,73);
                    form.ChangeSignIn();
                    Require(!form.atLogin.Checked&&!form.signIn.Enabled(card),74);
                } finally {form.Close();}
            }
        }
        internal static int CheckWindows() {
            if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true"||
                Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")!="github-hosted")return 91;
            var root=Path.Combine(Path.GetTempPath(),"BlindSpotAgentWindow-"+Guid.NewGuid().ToString("N"));
            var keyPath=@"Software\BLINDSPOT-Tests-"+Guid.NewGuid().ToString("N");
            try {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var dir=new LocalStore(root);
                var card=new Invitation {label=new string('W',32),address="192.168.250.200",
                    version=1,key=Lan.NewKey(),pin=Lan.NewKey()};
                using(var sandbox=Registry.CurrentUser.CreateSubKey(keyPath))
                using(dir.Acquire(true)) {
                    Inspect(dir,sandbox,w=>Require(w.pair.Enabled&&!w.toggle.Enabled&&!w.forget.Enabled&&
                        !w.move.Enabled&&!w.atLogin.Enabled&&!w.atLogin.Checked&&!w.target.TabStop&&w.ReceiverDetails()=="",3),true);
                    Require(Outbox.Enroll(dir,card,()=>true),4);
                    var scan=new Snapshot {host="SYNTH",at=DateTime.UtcNow.ToString("o")};
                    foreach(var q in Collector.Queries)scan.checks.Add(new Check{channel=q.Channel,group=q.Group});
                    var result=new Outbox(dir,card).Transfer(scan,CancellationToken.None,
                        (a,b,c)=>{throw new IOException();});
                    Require(!result.delivered,5);
                    Inspect(dir,sandbox,w=>{
                        Require(w.hasQueue&&w.queued==0&&w.current!=null&&w.toggle.Enabled&&w.move.Enabled&&
                            w.forget.Enabled&&!w.pair.Enabled&&!w.recovery,6);
                        for(int i=0;i<3;i++) {
                            w.locale.SelectedIndex=i;
                            string details=w.ReceiverDetails();
                            Require(w.target.TabStop&&w.target.Links.Count==1&&details.Contains(card.pin)&&
                                details.Contains(card.address+":"+Lan.Port)&&details.Contains(card.label),7);
                            Require(!details.Contains(card.key)&&!w.Controls.Cast<Control>().Any(c=>c.Text.Contains(card.key)),8);
                            w.status="retry";w.gap=true;w.queued=3200;w.last="2025-01-01 12:34:56";
                            foreach(var issue in new[]{Refusal.Busy,Refusal.FutureTime,Refusal.InvalidAudit,Refusal.NotApplied}) {
                                w.reason=issue;w.DrawState();
                                Require(w.state.Text.Contains("3200")&&w.state.Text.Contains(w.last),9);
                                Require(Fits(w.state),10+i);
                                Require(Fits(w.hint),20+i);
                                Require(Fits(w.target),30+i);
                            }
                        }
                    });
                    var login=new SignIn(dir,sandbox);
                    Require(!login.Enabled(card)&&!login.Enable(card,()=>false)&&dir.Read(SignIn.GrantFile)==null,50);
                    Inspect(dir,sandbox,w=>Require(w.atLogin.Enabled&&!w.atLogin.Checked,51),true);
                    Require(login.Enable(card,()=>true)&&login.Enabled(card),52);
                    Require(login.Resume(card,true,false)&&!login.Resume(card,false,false)&&!login.Resume(card,true,true),53);
                    Require(!login.Resume(card.AtAddress("192.168.250.201"),true,false),54);
                    var replacement=Lan.Decode<Invitation>(Lan.Encode(card));
                    replacement.key=Lan.NewKey();
                    Require(!login.Resume(replacement,true,false),55);
                    replacement.key=card.key;replacement.pin=Lan.NewKey();
                    Require(!login.Resume(replacement,true,false),56);
                    using(var run=sandbox.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run",true)) {
                        var value=(string)run.GetValue(SignIn.ValueName);
                        Require(value==SignIn.Command&&!value.Contains(card.address)&&!value.Contains(card.key)&&!value.Contains(card.pin),57);
                        Inspect(dir,sandbox,w=>{
                            Require(w.atLogin.Checked&&w.atLogin.Enabled,58);
                            for(int i=0;i<3;i++) {
                                w.locale.SelectedIndex=i;
                                var size=TextRenderer.MeasureText(w.atLogin.Text,w.atLogin.Font,
                                    new Size(w.atLogin.Width-24,4096),TextFormatFlags.WordBreak);
                                Require(size.Height<=w.atLogin.Height,59);
                            }
                        });
                        run.SetValue(SignIn.ValueName,"unrelated-test-value");
                        Require(!login.Resume(card,true,false),60);
                        bool guarded=false;
                        try {login.Enable(card,()=>true);} catch(InvalidOperationException){guarded=true;}
                        login.Disable();
                        Require(guarded&&(string)run.GetValue(SignIn.ValueName)=="unrelated-test-value",61);
                        run.DeleteValue(SignIn.ValueName);
                        Require(login.Enable(card,()=>true),62);
                        dir.Delete(SignIn.GrantFile);
                        Inspect(dir,sandbox,w=>Require(!w.atLogin.Checked,63),true);
                        login.Disable();
                        Require(run.GetValue(SignIn.ValueName)==null&&!login.Enabled(card),64);
                    }
                    Require(login.Enable(card,()=>true),65);
                    InspectApproved(dir,sandbox,card,scan);
                    Require(login.Enable(card,()=>true),67);
                    var queue=dir.Read("queue");
                    // The invitation decoded but its queue is unreadable. Never
                    // offer a second pairing or start a transfer in recovery.
                    dir.Write("queue",new byte[]{0,1,2,3});
                    Inspect(dir,sandbox,w=>Require(w.recovery&&w.current!=null&&w.forget.Enabled&&
                        !w.pair.Enabled&&!w.toggle.Enabled&&!w.move.Enabled,40),true);
                    Require(dir.Read("queue").SequenceEqual(new byte[]{0,1,2,3}),41);
                    login.Disable();
                    Require(dir.Read(SignIn.GrantFile)==null&&!login.Enabled(card),66);
                    Console.WriteLine("Startup consent verified: opt-in only, pairing binding, reset, isolated registration and manual idle launch.");
                    dir.Write("queue",queue);
                    dir.Delete("agent");
                    Inspect(dir,sandbox,w=>Require(w.recovery&&w.current==null&&w.forget.Enabled&&
                        !w.pair.Enabled&&!w.toggle.Enabled&&!w.move.Enabled,42));
                    Require(dir.Read("queue").SequenceEqual(queue),43);
                }
                Console.WriteLine("Agent window verified: idle startup, full fingerprint, three languages, retry hints and recovery interlocks.");
                return 0;
            } catch(Exception ex) {Console.WriteLine("Agent window failed: "+ex.GetType().Name);return 90;}
            finally {
                Registry.CurrentUser.DeleteSubKeyTree(keyPath,false);
                if(Directory.Exists(root))Directory.Delete(root,true);
            }
        }
    }
}
