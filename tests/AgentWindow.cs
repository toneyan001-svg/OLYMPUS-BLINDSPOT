using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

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
        static void Inspect(LocalStore dir,Action<Agent> verify) {
            using(var form=new Agent(dir)) {
                form.Show();
                Application.DoEvents();
                try {
                    Require(form.Visible&&!form.busy&&form.running==null&&!form.tick.Enabled,1);
                    verify(form);
                    Require(form.running==null&&!form.tick.Enabled,2);
                } finally {form.Close();}
            }
        }
        internal static int CheckWindows() {
            if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true"||
                Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")!="github-hosted")return 91;
            var root=Path.Combine(Path.GetTempPath(),"BlindSpotAgentWindow-"+Guid.NewGuid().ToString("N"));
            try {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var dir=new LocalStore(root);
                var card=new Invitation {label=new string('W',32),address="192.168.250.200",
                    version=1,key=Lan.NewKey(),pin=Lan.NewKey()};
                using(dir.Acquire(true)) {
                    Inspect(dir,w=>Require(w.pair.Enabled&&!w.toggle.Enabled&&!w.forget.Enabled&&
                        !w.move.Enabled&&!w.target.TabStop&&w.ReceiverDetails()=="",3));
                    Require(Outbox.Enroll(dir,card,()=>true),4);
                    var scan=new Snapshot {host="SYNTH",at=DateTime.UtcNow.ToString("o")};
                    foreach(var q in Collector.Queries)scan.checks.Add(new Check{channel=q.Channel,group=q.Group});
                    var result=new Outbox(dir,card).Transfer(scan,CancellationToken.None,
                        (a,b,c)=>{throw new IOException();});
                    Require(!result.delivered,5);
                    Inspect(dir,w=>{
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
                    var queue=dir.Read("queue");
                    // The invitation decoded but its queue is unreadable. Never
                    // offer a second pairing or start a transfer in recovery.
                    dir.Write("queue",new byte[]{0,1,2,3});
                    Inspect(dir,w=>Require(w.recovery&&w.current!=null&&w.forget.Enabled&&
                        !w.pair.Enabled&&!w.toggle.Enabled&&!w.move.Enabled,40));
                    Require(dir.Read("queue").SequenceEqual(new byte[]{0,1,2,3}),41);
                    dir.Write("queue",queue);
                    dir.Delete("agent");
                    Inspect(dir,w=>Require(w.recovery&&w.current==null&&w.forget.Enabled&&
                        !w.pair.Enabled&&!w.toggle.Enabled&&!w.move.Enabled,42));
                    Require(dir.Read("queue").SequenceEqual(queue),43);
                }
                Console.WriteLine("Agent window verified: idle startup, full fingerprint, three languages, retry hints and recovery interlocks.");
                return 0;
            } catch(Exception ex) {Console.WriteLine("Agent window failed: "+ex.GetType().Name);return 90;}
            finally {if(Directory.Exists(root))Directory.Delete(root,true);}
        }
    }
}
