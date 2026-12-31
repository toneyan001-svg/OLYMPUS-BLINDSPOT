using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Olympus {
    // This DTO is stored only in the user's protected profile. Invitation keys
    // never travel inside the audit payload or the display layer.
    public sealed class PendingAudit {
        public string pin, keyHash, label;
        public Snapshot snapshot;
    }

    public sealed class LastDelivery {
        public string keyHash,at;
    }

    internal sealed class DeliveryResult {
        internal DeliveryStage problem;
        internal Refusal reason;
        internal string at;
        internal bool delivered;
        internal int count;
        internal bool gap;
    }

    internal sealed class Outbox {
        internal const int Capacity=RetryInfo.Capacity;
        readonly LocalStore store;
        readonly Invitation pairing;

        internal Outbox(LocalStore store,Invitation pairing) {
            this.store=store;
            this.pairing=pairing;
            pairing.Validate();
        }

        internal static bool Enroll(LocalStore store,Invitation card,Func<bool> approve) {
            card.Validate();
            if(!approve())return false;
            if(store.Read("agent")!=null)throw new InvalidOperationException("Already paired");
            // Refuse any orphaned queue that belongs to another pairing.
            new Outbox(store,card).Pending();
            store.Write("agent",Lan.Encode(card));
            return true;
        }

        internal string Last() {
            var bytes=store.Read("agent-last");
            if(bytes==null)return "";
            var last=Lan.Decode<LastDelivery>(bytes);
            return last!=null&&last.keyHash==Lan.KeyHash(pairing.key)?last.at:"";
        }

        internal Snapshot Pending() {
            var bytes=store.Read("queue");
            if(bytes==null)return null;
            var saved=Lan.Decode<PendingAudit>(bytes);
            if(saved==null||saved.snapshot==null||saved.snapshot.rows==null||
               saved.pin!=pairing.pin||saved.keyHash!=Lan.KeyHash(pairing.key)||saved.label!=pairing.label)
                throw new InvalidDataException("Queue does not belong to this pairing.");
            return saved.snapshot;
        }

        internal static Snapshot Combine(Snapshot scan,Snapshot previous) {
            var saved=previous==null?Enumerable.Empty<Row>():previous.rows;
            var prior=new HashSet<Row>(saved);
            var ordered=scan.rows.Concat(saved).GroupBy(r=>new {r.channel,r.record,r.time,r.code})
                .Select(g=>new {row=g.First(),wasQueued=g.Any(prior.Contains)})
                .OrderByDescending(x=>x.row.time,StringComparer.Ordinal).ToList();
            var result=new Snapshot {
                host=scan.host,at=scan.at,checks=scan.checks,
                gap=scan.gap||(previous!=null&&previous.gap)||ordered.Count>Capacity
            };
            // Include the retry counters in every size probe. Even the final
            // digit count matters when a batch is right at the byte limit.
            Action<int> take=n=>{
                result.rows=ordered.Take(n).Select(x=>x.row).ToList();
                if(previous!=null)result.retry=new RetryInfo {
                    prior=previous.rows.Count,included=ordered.Take(n).Count(x=>x.wasQueued)
                };
            };
            take(Capacity);
            // An unusually large path or Unicode data can reach the byte cap
            // before the row cap. Only trim if needed, and always flag the gap.
            if(Lan.Encode(result).Length>Lan.Max) {
                result.gap=true;
                int lo=0,hi=result.rows.Count;
                while(lo<hi) {
                    int n=(lo+hi+1)/2;
                    take(n);
                    if(Lan.Encode(result).Length<=Lan.Max)lo=n;
                    else hi=n-1;
                }
                if(lo==0)throw new InvalidDataException("Record too large.");
                take(lo);
            }
            return result;
        }

        // There is one writer per agent. Commit before contacting the receiver:
        // a process exit, cancellation or dropped reply must leave retriable data.
        internal DeliveryResult Transfer(Snapshot scan,CancellationToken token,
            Action<Invitation,Snapshot,CancellationToken> send) {
            var batch=Combine(scan,Pending());
            var state=new PendingAudit{pin=pairing.pin,keyHash=Lan.KeyHash(pairing.key),
                label=pairing.label,snapshot=batch};
            store.Write("queue",Lan.Encode(state));
            var result=new DeliveryResult{count=batch.rows.Count,gap=batch.gap};
            token.ThrowIfCancellationRequested();
            try {
                send(pairing,batch,token);
            } catch(OperationCanceledException) { throw; }
            catch(DeliveryException e) {result.problem=e.Stage;result.reason=e.Reason;return result;}
            catch(Exception) { return result; }
            result.at=DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
            store.Write("agent-last",Lan.Encode(new LastDelivery{at=result.at,keyHash=state.keyHash}));
            // An interrupted delete may cause a harmless duplicate on retry.
            store.Delete("queue");
            result.delivered=true;
            return result;
        }
    }
}
