using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Olympus {
    // Refresh on the UI timer even while the WebView is hidden. Only labels
    // confirmed in this listener session may be reported as overdue.
    internal sealed class DeliveryWatch {
        HashSet<string> overdue=new HashSet<string>();
        internal int Online {get;private set;}
        internal int Stale {get{return overdue.Count;}}
        internal void Reset() {overdue.Clear();Online=0;}
        internal bool Refresh(IDictionary<string,string> seen,DateTime now) {
            var next=new HashSet<string>();
            foreach(var item in seen) {
                DateTime time;
                if(!DateTime.TryParseExact(item.Value,"o",System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.RoundtripKind,out time)||
                    time.Kind!=DateTimeKind.Utc||time>now||(now-time).TotalSeconds>=95)
                    next.Add(item.Key);
            }
            bool changed=next.Any(label=>!overdue.Contains(label));
            overdue=next;
            Online=seen.Count-Stale;
            return changed;
        }
    }

    // Only the UI thread mutates these collections. Socket tasks wait for the
    // associated completion, never for a lock held by a form or file dialog.
    internal sealed class Receipts {
        sealed class Entry {
            internal string label;
            internal TaskCompletionSource<bool> reply;
            internal bool staged;
            internal Action accepted;
        }
        readonly Dictionary<string,Entry> entries=new Dictionary<string,Entry>();
        readonly Action<string> write;
        readonly Action<string> received;
        string pending;
        internal bool Enabled {get;private set;}
        internal bool Blocked {get;private set;}
        internal Receipts(Action<string> write,Action<string> received) {
            this.write=write;this.received=received;
        }
        internal void Configure(bool enable) {
            if(Enabled==enable)return;
            Cancel(null);
            pending=null;
            Enabled=enable;
            Blocked=false;
        }
        internal void Block() {
            Blocked=true;
            pending=null;
            Cancel(null);
        }
        internal void Cancel(string label) {
            var ids=entries.Where(p=>label==null||p.Value.label==label).Select(p=>p.Key).ToArray();
            foreach(var id in ids)Finish(id,false);
        }
        internal string Expect(string label,TaskCompletionSource<bool> reply,Action accepted=null) {
            if(Blocked || reply.Task.IsCompleted) {
                reply.TrySetResult(false);
                return null;
            }
            foreach(var id in entries.Where(p=>p.Value.reply.Task.IsCompleted).Select(p=>p.Key).ToArray())
                entries.Remove(id);
            var key=Guid.NewGuid().ToString("N");
            entries.Add(key,new Entry{label=label,reply=reply,accepted=accepted});
            return key;
        }
        internal bool Waiting(string id) {
            Entry entry;
            return entries.TryGetValue(id,out entry)&&!entry.reply.Task.IsCompleted&&!entry.staged;
        }
        void Finish(string id,bool ok) {
            Entry entry;
            if(!entries.TryGetValue(id,out entry))return;
            entries.Remove(id);
            if(entry.reply.TrySetResult(ok)&&ok) {
                if(entry.accepted!=null)entry.accepted();
                received(entry.label);
            }
        }
        internal void Reject(string id) {Finish(id,false);}
        internal void Local(string history) {
            if(Enabled&&!Blocked)pending=history;
        }
        // Called only after the UI has parsed, validated and merged the records.
        internal bool Applied(string id,string history) {
            Entry entry;
            if(!entries.TryGetValue(id,out entry)||entry.staged)return false;
            if(Blocked||Enabled!=(!String.IsNullOrEmpty(history))) {
                Finish(id,false);return false;
            }
            if(!Enabled) {
                Finish(id,true);return false;
            }
            entry.staged=true;
            pending=history;
            return true;
        }
        internal bool Flush() {
            if(pending==null || Blocked || !Enabled)return true;
            var ids=entries.Where(p=>p.Value.staged).Select(p=>p.Key).ToArray();
            try { write(pending); }
            catch(Exception) {
                foreach(var id in ids)Finish(id,false);
                // Retain the latest checkpoint in memory for an explicit retry.
                return false;
            }
            pending=null;
            foreach(var id in ids)Finish(id,true);
            return true;
        }
    }
}
