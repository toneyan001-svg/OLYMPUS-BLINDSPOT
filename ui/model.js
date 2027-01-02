'use strict';
const Model = (() => {
  const kinds = new Set(('failed remote networkLogin login process access usb account cleared protection restored threat action connection file start stop service created changed deleted renamed').split(' '));
  const groups = new Set(('login failed account process access usb protection start connection file').split(' '));
  const statuses = new Set(['ok','limited','error','denied','missing']);
  // A full ten-agent reconnect plus one local scan can carry 34,750 rows.
  // Also budget for the escaped UTF-8 records inside the exported envelope.
  const limit=35000, byteLimit=20*1024*1024;
  const encoder=new TextEncoder(), indexed=new WeakMap();
  function index(row){
    const known=indexed.get(row);
    if(known)return known;
    const key=JSON.stringify(row);
    const item={row,key,bytes:encoder.encode(JSON.stringify(key)).length+1};
    if(Object.isFrozen(row))indexed.set(row,item);
    return item;
  }
  function assert(ok){ if (!ok) throw new Error('Invalid snapshot'); }
  function string(s,n=384){
    assert(typeof s==='string' && s.length<=n);
    return s.replace(/[\x00-\x1f\u202a-\u202e\u2066-\u2069]/g,' ');
  }
  function iso(t){
    assert(typeof t==='string' && /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(\.\d{1,7})?Z$/.test(t) && Number.isFinite(Date.parse(t)));
    const canonical=new Date(t).toISOString();
    // Date.parse rolls 29 February in non-leap years into March and accepts
    // 24:00. Neither is a valid recorded instant in our UTC export format.
    assert(canonical.slice(0,19)===t.slice(0,19));
    return canonical;
  }
  function normalize(e) {
    assert(e && kinds.has(e.kind) && Number.isInteger(e.code) && e.code>=0 && e.code<65536);
    const r={time:iso(e.time),kind:e.kind,code:e.code};
    for (const k of ['host','channel','record','account','source','dest','detail']) r[k]=string(e[k]);
    assert(r.host.trim() && r.channel.trim());
    // Omitted by early v1 snapshots. Never fabricate correlation fields.
    if(e.logon!=null&&e.logon!==''){
      assert(typeof e.logon==='string'&&/^0x[1-9a-f][0-9a-f]{0,15}$/.test(e.logon)&&[4624,4688,4663].includes(e.code));
      r.logon=e.logon;
    }
    if(e.sourcePort!=null&&e.sourcePort!==''){
      assert(typeof e.sourcePort==='string'&&/^[1-9]\d{0,4}$/.test(e.sourcePort)&&
        Number(e.sourcePort)<=65535&&[3,4624].includes(e.code));
      r.sourcePort=e.sourcePort;
    }
    if(e.outboundTcp!=null)assert(typeof e.outboundTcp==='boolean');
    if(e.outboundTcp){assert(e.code===3);r.outboundTcp=true;}
    return Object.freeze(r);
  }
  function snapshot(s){
    assert(s && Array.isArray(s.checks) && s.checks.length<=32);
    const checks=s.checks.map(c=>{
      assert(groups.has(c.group) && statuses.has(c.status) && [c.count,c.skipped].every(n=>Number.isInteger(n)&&n>=0&&n<=limit));
      return {group:c.group,status:c.status,channel:string(c.channel),count:c.count,skipped:c.skipped,oldest:c.oldest?iso(c.oldest):''};
    });
    const host=string(s.host);
    assert(host.trim());
    const result={host,at:iso(s.at),checks};
    // These fields are optional in v1. Never infer the affected computer
    // solely from a legacy session-wide flag.
    for(const k of ['queueGap','watchGap']){
      if(s[k]!==undefined)assert(typeof s[k]==='boolean');
      if(s[k])result[k]=true;
    }
    for(const k of ['rowLimitAt','byteLimitAt'])if(s[k]!==undefined)result[k]=iso(s[k]);
    return result;
  }
  function hasLoss(h){return !!(h.queueGap||h.watchGap||h.rowLimitAt||h.byteLimitAt);}
  function combineHost(old,next,importing=false){
    if(!old)return next;
    assert(old.host===next.host);
    // A delayed batch can add events and gaps but must not roll coverage back.
    const result={...(old.at>next.at||(importing&&old.at===next.at)?old:next)};
    for(const k of ['queueGap','watchGap'])if(old[k]||next[k])result[k]=true;
    for(const k of ['rowLimitAt','byteLimitAt']){
      const latest=[old[k],next[k]].filter(Boolean).sort().pop();
      if(latest)result[k]=latest;
    }
    return result;
  }
  function markEvictions(hosts,result){
    if(!result.gap)return;
    for(const h of hosts){
      const at=result.evicted.get(h.host);
      if(at&&(!h[result.budget]||at>h[result.budget]))h[result.budget]=at;
    }
  }
  function parse(data){
    assert(data && data.format==='olympus-v1' && data.demo===false && Array.isArray(data.rows) &&
      data.rows.length<=limit && Array.isArray(data.hosts) && data.hosts.length<=1000 && data.hosts.length>0);
    const hosts=data.hosts.map(snapshot),rows=data.rows.map(normalize);
    const names=new Set(hosts.map(h=>h.host));
    assert(names.size===hosts.length && rows.every(r=>names.has(r.host)));
    const ordered=merge([],rows);
    markEvictions(hosts,ordered);
    return {hosts,rows:ordered.rows,gap:!!data.gap||ordered.gap||hosts.some(hasLoss)};
  }
  function merge(old,added){
    const seen=new Map();
    for(const row of old.concat(added)){
      const item=index(row);
      if(!seen.has(item.key))seen.set(item.key,item);
    }
    // Deterministic tie-breaking keeps replayed equal-time rows from
    // displacing a different set at the retention boundary on each retry.
    const ordered=[...seen.values()].sort((a,b)=>a.row.time<b.row.time?-1:a.row.time>b.row.time?1:
      a.key<b.key?-1:a.key>b.key?1:0);
    const rows=[];
    let used=0;
    for(let i=ordered.length-1;i>=0&&rows.length<limit;i--){
      used+=ordered[i].bytes;
      if(used>byteLimit)break;
      rows.push(ordered[i].row);
    }
    const excluded=ordered.length-rows.length,evicted=new Map();
    // Record the latest excluded timestamp per host. Counting evicted
    // rows cumulatively would count repeated uploads of the same row.
    for(let i=0;i<excluded;i++){
      const {host,time}=ordered[i].row;
      evicted.set(host,time);
    }
    return {rows:rows.reverse(),gap:excluded>0,evicted,
      budget:excluded===0?null:rows.length===limit?'rowLimitAt':'byteLimitAt'};
  }
  // Only compare literal IPv4 addresses. No DNS, no active network queries.
  function ip(value){
    const parts=value.replace(/^::ffff:/i,'').split('.');
    if(parts.length!==4||!parts.every(p=>/^(0|[1-9]\d{0,2})$/.test(p)&&Number(p)<256))return '';
    if(parts[0]==='0'||parts[0]==='127'||Number(parts[0])>=224)return '';
    return parts.join('.');
  }
  function sourceKey(value){
    if(!value.includes(':'))return ip(value);
    // Parse a literal locally. Never resolve names, permit URL suffixes or
    // compare unspecified, loopback or multicast addresses as remote sources.
    if(!/^[a-f0-9:.]+$/i.test(value))return '';
    try{
      const address=new URL('http://['+value+']/').hostname.slice(1,-1);
      if(address==='::'||address==='::1'||/^ff[0-9a-f]{2}:/.test(address))return '';
      if(address.startsWith('::ffff:')){
        const pair=address.slice(7).split(':');
        if(pair.length!==2)return '';
        return ip(pair.flatMap(word=>[parseInt(word,16)>>8,parseInt(word,16)&255]).join('.'));
      }
      return address;
    }catch{return '';}
  }
  const boundary=r=>r.channel==='System'&&((r.kind==='start'&&r.code===6005)||(r.kind==='stop'&&r.code===6006));
  const accountKey=r=>{
    // Native collection caps strings at 384 UTF-16 units (383 before a
    // surrogate pair). Two different identities can share this prefix.
    if(r.account.length>=383)return '';
    const name=r.account.trim().toLowerCase();
    const user=name.slice(name.lastIndexOf('\\')+1).trim();
    return !user||user==='-'?'':name;
  };
  // A bare local name can be meaningful with an ID on one PC. Even if
  // another PC uses that same name, there is no shared account scope.
  function hasScope(account){
    const parts=account.split('\\');
    const domain=parts.length===2?parts[0]:parts.length===1&&/^[^@\s]+@[^@\s]+$/.test(account)?
      account.split('@')[1]:'';
    return !!domain&&domain===domain.trim()&&!['.','-','localhost'].includes(domain);
  }
  const signIn=r=>r.code===4624&&r.channel==='Security'&&
    (r.kind==='remote'||r.kind==='networkLogin'||r.kind==='login');
  const defenderEvent=r=>r.channel==='Microsoft-Windows-Windows Defender/Operational'&&
    ((r.kind==='protection'&&r.code===5001)||(r.kind==='restored'&&r.code===5000)||
     (r.kind==='threat'&&r.code===1116));
  // A filename is weak evidence. Require several document types and folders
  // with the same added suffix. Never read a document or trust one note name.
  const documentTypes=new Set('doc docx xls xlsx ppt pptx pdf odt ods rtf csv txt jpg jpeg png'.split(' '));
  const commonSuffix=new Set(('bak backup bkp old new save saved tmp temp orig copy partial part crdownload '+
    'sync synced cache lock swp download zip gz bz2 xz rar 7z tar zst gpg pgp aes enc '+
    'md5 sha1 sha224 sha256 sha384 sha512 md5sum sha1sum sha224sum sha256sum sha384sum sha512sum '+
    'sha3-224 sha3-256 sha3-384 sha3-512 blake3 b3sum minisig sig asc p7s filepart icloud').split(' '));
  function renamedDocument(r){
    const watcher=r.channel==='FileSystemWatcher'&&r.kind==='renamed'&&r.code===0;
    const sysmon=r.channel==='Microsoft-Windows-Sysmon/Operational'&&r.kind==='file'&&r.code===11;
    if(!(watcher||sysmon)||!r.detail||r.detail.length>=383)return;
    const path=r.detail.toLowerCase().replaceAll('/','\\');
    const split=path.lastIndexOf('\\');
    if(split<1)return;
    const match=path.slice(split+1).match(/^(.+)\.([a-z0-9]+)\.([a-z][a-z0-9_-]{2,23})$/);
    if(!match||!documentTypes.has(match[2])||commonSuffix.has(match[3])||documentTypes.has(match[3]))return;
    return {r,path,folder:path.slice(0,split),type:match[2],suffix:match[3]};
  }
  function filenameSignal(state,item,time){
    const {q,paths,folders,types}=state;
    const count=(map,k,n)=>{
      const total=(map.get(k)||0)+n;
      if(total)map.set(k,total);else map.delete(k);
    };
    while(state.head<q.length&&time-q[state.head].time>30000){
      const old=q[state.head++];
      if(paths.get(old.path)!==old)continue;
      paths.delete(old.path);
      count(folders,old.folder,-1);count(types,old.type,-1);
    }
    item.time=time;
    q.push(item);
    if(!paths.has(item.path)){
      count(folders,item.folder,1);count(types,item.type,1);
    }
    paths.set(item.path,item);
    if(paths.size<20||folders.size<2||types.size<2||time-state.last<=30000)return;
    state.last=time;
    // Preserve examples of both kinds of diversity even in a very large burst.
    const values=Array.from(paths.values());
    const sample=new Set([item,values.find(v=>v.folder!==item.folder),values.find(v=>v.type!==item.type)]);
    for(const v of values){if(sample.size>=20)break;sample.add(v);}
    // Freeze the counts at the trigger. Only the sampled rows are retained
    // as examples. A later rename must not change the earlier explanation.
    return {evidence:[...sample].sort((a,b)=>a.time-b.time).map(v=>v.r),
      window:{paths:paths.size,folders:folders.size,types:types.size,suffix:item.suffix}};
  }
  // Review priority, not a probability. Use only observations already
  // visible at the replay cutoff. Never raise priority for a possible hop.
  function priority(rule,failures=0,unfamiliar=false){
    const base={burst:25,newSource:40,protection:60,cleared:70,threat:75,suffix:85,ransom:95};
    const points=rule==='sequence'?
      failures>=20?85:failures>=10?70:failures>=5?55:failures>=2?35:15
      :base[rule]||0;
    const bonus=rule==='sequence'&&unfamiliar?10:0;
    const score=points+bonus;
    return {points,bonus,score,band:score>=85?'critical':score>=60?'high':score>=30?'medium':'low'};
  }
  // Compare with this account's preceding seven days on this host.
  // A partial local sample cannot establish that the address is globally new.
  function observeLogin(profiles,r,account,source,time){
    if(!profiles.has(r.host))profiles.set(r.host,new Map());
    const users=profiles.get(r.host);
    if(!users.has(account))users.set(account,{queue:[],head:0,ready:0,sources:new Map(),days:new Map()});
    const p=users.get(account);
    function bump(map,key,delta){
      const n=(map.get(key)||0)+delta;
      if(n)map.set(key,n);else map.delete(key);
    }
    // A sort key is not evidence of which sign-in happened first. Promote
    // an equal-time batch to the history only at the next distinct instant.
    while(p.ready<p.queue.length&&p.queue[p.ready].time<time){
      const next=p.queue[p.ready++];
      bump(p.sources,next.source,1);bump(p.days,next.day,1);
    }
    while(p.head<p.ready&&time-p.queue[p.head].time>7*86400000){
      const old=p.queue[p.head++];
      bump(p.sources,old.source,-1);bump(p.days,old.day,-1);
    }
    const count=p.ready-p.head;
    const unusual=count>=3&&p.days.size>=2&&!p.sources.has(source);
    const history=unusual?{count,days:p.days.size,examples:p.queue.slice(p.ready-3,p.ready).map(x=>x.r)}:null;
    const day=r.time.slice(0,10);
    p.queue.push({r,time,day,source});
    return history;
  }
  function bands(leads){
    const counts={critical:0,high:0,medium:0,low:0};
    for(const lead of leads)counts[lead.priority.band]++;
    return counts;
  }
  // Rules operate on structured, ordered fields only. Never infer identity from a label.
  function investigate(rows) {
    const alerts=[], failed=new Map(), files=new Map(), last=new Map(), sequences=new Map();
    const profiles=new Map();
    // Two channels can share a timestamp. Import order cannot establish
    // which side of the local log-service boundary an event belongs to.
    const breaks=new Map();
    for(const r of rows)if(boundary(r)){
      if(!breaks.has(r.host))breaks.set(r.host,new Set());
      breaks.get(r.host).add(Date.parse(r.time));
    }
    function alert(rule,r,evidence,history=null,fileWindow=null) {
      const failures=rule==='sequence'?evidence.length-1:0;
      const lead={rule,r,evidence,history,priority:priority(rule,failures,!!history)};
      if(fileWindow)lead.fileWindow=fileWindow;
      alerts.push(lead);
    }
    for (const r of rows) {
      const t=Date.parse(r.time);
      const defender=defenderEvent(r);
      if(r.kind==='threat'&&defender&&r.code===1116){
        alert(/^Ransom(?:ware)?:[a-z0-9._-]+\/\S+/i.test(r.detail)?'ransom':'threat',r,[r]);
      }
      if((r.kind==='protection'&&defender&&r.code===5001)||
         (r.kind==='cleared'&&r.channel==='Security'&&r.code===1102))alert(r.kind,r,[r]);
      if(boundary(r)){
        profiles.delete(r.host);sequences.delete(r.host);failed.delete(r.host);files.delete(r.host);last.delete(r.host);
        continue;
      }
      if(breaks.get(r.host)?.has(t))continue;
      if (r.channel==='Security'&&((r.kind==='failed'&&r.code===4625)||(r.kind==='remote'&&r.code===4624))) {
        const source=sourceKey(r.source),account=accountKey(r);
        if(!source||!account)continue;
        if(!failed.has(r.host))failed.set(r.host,new Map());
        const hostAttempts=failed.get(r.host),key=JSON.stringify([source,account]);
        const state=hostAttempts.get(key)||{attempts:[],successAt:null};
        if (r.kind==='failed') {
          // A failure tied with success belongs to neither ordered chain.
          if(state.successAt===t)continue;
          state.attempts.push(r);
          hostAttempts.set(key,state);
        } else {
          const history=observeLogin(profiles,r,account,source,t);
          const evidence=state.attempts.filter(f=>t>Date.parse(f.time)&&t-Date.parse(f.time)<=600000);
          if(evidence.length)alert('sequence',r,[...evidence,r],history);
          else if(history)alert('newSource',r,[r],history);
          hostAttempts.set(key,{attempts:[],successAt:t});
        }
      }
      const item=renamedDocument(r);
      if(item){
        if(!sequences.has(r.host))sequences.set(r.host,new Map());
        const buckets=sequences.get(r.host),key=r.channel+'|'+item.suffix;
        if(!buckets.has(key))buckets.set(key,{q:[],head:0,last:-Infinity,paths:new Map(),folders:new Map(),types:new Map()});
        const signal=filenameSignal(buckets.get(key),item,t);
        if(signal)alert('suffix',r,signal.evidence,null,signal.window);
      }
      if (['changed','renamed','created'].includes(r.kind) && r.channel==='FileSystemWatcher' &&
          r.code===0 && r.detail.trim()) {
        if(!files.has(r.host)) files.set(r.host,{q:[],paths:new Map(),head:0});
        const state=files.get(r.host);
        const path=r.detail.toLowerCase().replaceAll('/','\\');
        // Move updated entries to the end so the newest 20 examples always
        // contain the record that actually triggered this alert.
        state.q.push([path,t,r]); state.paths.delete(path);state.paths.set(path,r);
        while(t-state.q[state.head][1]>30000) {
          const [p,,old]=state.q[state.head++];
          if (state.paths.get(p)===old) state.paths.delete(p);
        }
        if (state.paths.size>=20 && (!last.has(r.host)||t-last.get(r.host)>30000)) {
          alert('burst',r,[...state.paths.values()].slice(-20),null,{paths:state.paths.size});
          last.set(r.host,t);
        }
      }
    }
    return alerts.reverse();
  }
  // A local logon identifier is meaningful only on its own machine.
  // A connection and a login on another host are always a hypothesis.
  function follow(rows,lead,cutoff=null){
    if(!lead||!['sequence','newSource','manual'].includes(lead.rule)||!rows.includes(lead.r))return null;
    const anchor=lead.r,from=Date.parse(anchor.time);
    const end=Math.min(from+30*60000,cutoff??Infinity);
    if(end<from||anchor.kind!=='remote'||anchor.code!==4624||anchor.channel!=='Security')return null;
    const account=accountKey(anchor);
    const scoped=hasScope(account);
    const sameUser=r=>!!account&&accountKey(r)===account;
    const sysmon='Microsoft-Windows-Sysmon/Operational';
    const during=rows.filter(r=>Date.parse(r.time)>from&&Date.parse(r.time)<=end);
    const steps=[{r:anchor,basis:'loginFact'}],outgoing=new Map(),incoming=new Map();
    const stops=new Map(),sessions=new Map();
    const hops=[];
    let reusedAt=Infinity;
    let uncertainLink=false;
    const remember=(map,key,value)=>{
      if(!map.has(key))map.set(key,[]);
      map.get(key).push({r:value,ms:Date.parse(value.time)});
    };
    // Rows are in replay order. A busy PC may reuse a source port minutes
    // later. Only competing observations in the same five seconds matter.
    function unique(list,from,to){
      if(!list)return;
      let lo=0,hi=list.length;
      while(lo<hi){
        const mid=(lo+hi)>>>1;
        if(list[mid].ms<from)lo=mid+1;
        else hi=mid;
      }
      if(lo===list.length||list[lo].ms>to)return;
      if(lo+1<list.length&&list[lo+1].ms<=to){
        uncertainLink=true;
        return;
      }
      return list[lo].r;
    }
    function sessionKey(r){return JSON.stringify([r.host,r.logon]);}
    if(anchor.logon)sessions.set(sessionKey(anchor),anchor);
    for(const r of rows){
      const time=Date.parse(r.time);
      if(time>end||time<from-5000)continue;
      if(time>=from&&boundary(r)&&!stops.has(r.host))stops.set(r.host,time);
      if(time>=from&&r!==anchor&&anchor.logon&&r.host===anchor.host&&r.logon===anchor.logon&&signIn(r))
        reusedAt=Math.min(reusedAt,time);
      if(!scoped||!sameUser(r)||!r.sourcePort||!ip(r.source))continue;
      const key=ip(r.source)+':'+r.sourcePort;
      // A competing outbound observation just before sign-in can explain
      // the same incoming port. It can disqualify a pair but never start one.
      if(r.channel===sysmon&&r.code===3&&r.kind==='connection'&&r.outboundTcp&&
          ip(r.dest)&&ip(r.source)!==ip(r.dest))remember(outgoing,key,r);
      if(time>from&&r.kind==='networkLogin'&&r.channel==='Security'&&r.code===4624)
        remember(incoming,key,r);
    }
    const active=r=>!stops.has(r.host)||Date.parse(r.time)<stops.get(r.host);
    for(const [key,links] of outgoing){
      for(const {r:link,ms} of links){
        // Later connections must not reopen a local ID whose owner is now
        // ambiguous. They may still disqualify a competing earlier pair.
        if(ms<=from||ms>=reusedAt||link.host!==anchor.host||!active(link))continue;
        const login=unique(incoming.get(key),ms,ms+5000);
        if(!login||login.host===anchor.host||!active(login))continue;
        const at=Date.parse(login.time);
        if(unique(links,at-5000,at)!==link)continue;
        hops.push({link,login});
        steps.push({r:link,basis:'outboundFact'},{r:login,basis:'possibleHop'});
        if(login.logon){
          const id=sessionKey(login),previous=sessions.get(id);
          if(!previous||previous.time>login.time)sessions.set(id,login);
        }
      }
    }
    // A second successful sign-in can reuse the same local ID. Keep earlier
    // evidence but stop assigning later activity, even for the same account.
    const ambiguous=new Map();
    for(const r of rows){
      if(!r.logon||!signIn(r)||!active(r)||Date.parse(r.time)>end)continue;
      const key=sessionKey(r),login=sessions.get(key);
      if(login&&login!==r&&r.time>=login.time&&!ambiguous.has(key))ambiguous.set(key,r.time);
    }
    for(const r of during){
      if(!active(r))continue;
      if(r.host===anchor.host&&(defenderEvent(r)||
          (r.channel==='Security'&&r.code===1102&&r.kind==='cleared'))){
        steps.push({r,basis:'timeOnly'});
      }
      if(!r.logon||!sameUser(r)||r.channel!=='Security'||
          !((r.kind==='process'&&r.code===4688)||(r.kind==='access'&&r.code===4663)))continue;
      const key=sessionKey(r),login=sessions.get(key);
      if(login&&login.time<r.time&&(!ambiguous.has(key)||r.time<ambiguous.get(key)))
        steps.push({r,basis:'sameSession'});
    }
    steps.sort((a,b)=>a.r.time.localeCompare(b.r.time));
    return {anchor,lead,steps,hops,candidates:hops.length,uncertainLink,failed:lead.evidence.length-1,first:lead.evidence[0],
      interrupted:stops.has(anchor.host),peerInterrupted:hops.some(h=>stops.has(h.login.host)),
      missingAccount:!account,unscopedAccount:!!account&&!scoped,anchorReused:ambiguous.has(sessionKey(anchor)),
      ambiguous:ambiguous.size>0,end:new Date(end).toISOString()};
  }
  function findings(review){
    const {anchor,steps,hops}=review;
    const peers=[...new Set(hops.map(h=>h.login.host))];
    const actions=steps.filter(s=>s.basis==='sameSession');
    const local=actions.filter(s=>s.r.host===anchor.host);
    const other=actions.filter(s=>s.r.host!==anchor.host);
    const nearby=steps.filter(s=>s.basis==='timeOnly');
    return {peers,local,other,nearby};
  }
  // This is a new, deliberately narrow output, never a redaction pass over
  // the technical report. No field text from a row or host leaves this method.
  function brief(hosts,rows,leads){
    const result={machines:hosts.length,events:rows.length,leads:leads.length,
      flagged:new Set(leads.map(l=>l.r.host)).size,unavailable:0,limited:0,empty:0,
      missingChecks:0,affectedByGaps:hosts.filter(hasLoss).length,bands:bands(leads),rules:[]};
    for(const h of hosts){
      if(!h.checks.length)result.missingChecks++;
      for(const c of h.checks){
        if(c.status==='denied'||c.status==='error'||c.status==='missing')result.unavailable++;
        else if(c.status==='limited'||c.skipped)result.limited++;
        else if(!c.count)result.empty++;
      }
    }
    for(const rule of ['ransom','suffix','threat','protection','cleared','sequence','newSource','burst']){
      const matching=leads.filter(l=>l.rule===rule);
      if(matching.length)result.rules.push({rule,count:matching.length,hosts:new Set(matching.map(l=>l.r.host)).size});
    }
    return result;
  }
  function links(rows){
    const map=new Map();
    for(const r of rows) {
      let a,b;
      if(r.kind==='connection'){a=r.source;b=r.dest;}
      else if(['remote','networkLogin'].includes(r.kind)){a=r.source;b=r.host;}
      if(!a||!b||a===b)continue;
      const key=JSON.stringify([r.host,a,b]);
      const v=map.get(key)||{a,b,count:0}; v.count++; v.r=r; map.set(key,v);
    }
    return [...map.values()].sort((a,b)=>b.count-a.count);
  }

  // Two isolated runs of the same operation. Only the ending changes.
  function fileDemo(){
    const host='LAB-01',rows=[];
    for(const [minute,suffix] of ['sha256sum','locked'].entries()){
      for(let i=0;i<20;i++){
        const name='C:\\Lab\\'+['Reports','Plans','Notes'][i%3]+'\\item-'+String(i+1).padStart(2,'0');
        rows.push(normalize({time:new Date(Date.UTC(2026,0,1,9,minute,i)).toISOString(),
          host,kind:'renamed',channel:'FileSystemWatcher',code:0,record:String(rows.length+1),
          detail:name+(i%2?'.pdf.':'.docx.')+suffix,account:'',source:'',dest:''}));
      }
    }
    return {rows,hosts:[snapshot({host,at:rows.at(-1).time,checks:[]})],gap:false};
  }
  function demo(){
    const sec='Security', sys='Microsoft-Windows-Sysmon/Operational', def='Microsoft-Windows-Windows Defender/Operational';
    const now='2026-01-01T04:01:00.000Z';
    let id=2100;
    function ev(time,host,kind,channel,code,detail='',source='',dest=''){
      const context={
        remote:{logon:'0xa01',sourcePort:'51118'},process:{logon:'0xa01'},
        connection:{sourcePort:host==='PC-03'?'53128':'51119',outboundTcp:true},
        networkLogin:{sourcePort:'53128',logon:'0xb05'},access:{logon:'0xb05'}
      }[kind];
      return normalize({...context,time:'2026-01-01T'+time+'Z',host,kind,channel,code,detail,source,dest,
        account:channel===def?'':'LAB\\demo-user',record:String(++id)});
    }
    const rows=[];
    for(let i=0;i<47;i++) rows.push(ev('03:41:'+String(i).padStart(2,'0'),'PC-03','failed',sec,4625,'LogonType 10','192.0.2.10'));
    rows.push(ev('03:45:00','PC-03','remote',sec,4624,'LogonType 10','192.0.2.10'),
      ev('03:47:00','PC-03','process',sec,4688,'C:\\Lab\\viewer.exe'),
      ev('03:49:00','PC-03','protection',def,5001),
      ev('03:52:00','PC-03','connection',sys,3,'viewer.exe · TCP 445','10.0.0.3','10.0.0.8'),
      ev('03:52:01','SERVER-01','networkLogin',sec,4624,'LogonType 3','10.0.0.3'),
      ev('03:55:00','SERVER-01','access',sec,4663,'D:\\Finance\\budget.xlsx'),
      ev('04:01:00','SERVER-01','connection',sys,3,'TCP 443','10.0.0.8','198.51.100.10'));
    const hosts=['PC-03','SERVER-01'].map(host=>snapshot({host,at:now,checks:[...groups].map(group=>{
      const channel=group==='protection'?def:['connection','file'].includes(group)?sys:sec;
      return {channel,group,oldest:'2025-12-30T01:00:00Z',skipped:0,status:group==='usb'&&host==='SERVER-01'?'denied':'ok',
        count:rows.filter(r=>r.host===host&&(r.kind===group||group==='login'&&['remote','networkLogin'].includes(r.kind))).length};
    })}));
    return {rows,hosts,gap:false};
  }
  return {limit,byteLimit,normalize,snapshot,parse,merge,combineHost,markEvictions,hasLoss,priority,bands,investigate,follow,findings,brief,links,demo,fileDemo};
})();
if(typeof module!=='undefined')module.exports=Model;
