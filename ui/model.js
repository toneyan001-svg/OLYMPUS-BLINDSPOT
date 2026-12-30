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
    return new Date(t).toISOString();
  }
  function normalize(e) {
    assert(e && kinds.has(e.kind) && Number.isInteger(e.code) && e.code>=0 && e.code<65536);
    const r={time:iso(e.time),kind:e.kind,code:e.code};
    for (const k of ['host','channel','record','account','source','dest','detail']) r[k]=string(e[k]);
    assert(r.host.trim() && r.channel.trim());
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
    return {host,at:iso(s.at),checks};
  }
  function parse(data){
    assert(data && data.format==='olympus-v1' && data.demo===false && Array.isArray(data.rows) &&
      data.rows.length<=limit && Array.isArray(data.hosts) && data.hosts.length<=1000 && data.hosts.length>0);
    const hosts=data.hosts.map(snapshot),rows=data.rows.map(normalize);
    const names=new Set(hosts.map(h=>h.host));
    assert(names.size===hosts.length && rows.every(r=>names.has(r.host)));
    const ordered=merge([],rows);
    return {hosts,rows:ordered.rows,gap:!!data.gap||ordered.gap};
  }
  function merge(old,added){
    const seen=new Map();
    for(const row of old.concat(added)){
      const item=index(row);
      if(!seen.has(item.key))seen.set(item.key,item);
    }
    const ordered=[...seen.values()].sort((a,b)=>a.row.time<b.row.time?-1:a.row.time>b.row.time?1:0);
    const rows=[];
    let used=0;
    for(let i=ordered.length-1;i>=0&&rows.length<limit;i--){
      used+=ordered[i].bytes;
      if(used>byteLimit)break;
      rows.push(ordered[i].row);
    }
    return {rows:rows.reverse(),gap:rows.length<ordered.length};
  }
  // Rules operate on structured, ordered fields only. Never infer identity from a label.
  function investigate(rows) {
    const alerts=[], failed=new Map(), files=new Map(), last=new Map();
    function alert(rule,r,evidence) {
      alerts.push({rule,r,evidence});
    }
    for (const r of rows) {
      const t=Date.parse(r.time);
      if (['protection','cleared','threat'].includes(r.kind)) alert(r.kind,r,[r]);
      if ((r.kind==='failed'||r.kind==='remote') && r.account && r.source && !['-','::','0.0.0.0'].includes(r.source)) {
        const key=JSON.stringify([r.host,r.source,r.account.toLowerCase()]);
        const attempts=failed.get(key)||[];
        if (r.kind==='failed') {
          attempts.push(r);
          failed.set(key,attempts);
        } else if(attempts.length) {
          const evidence=attempts.filter(f=>t>Date.parse(f.time)&&t-Date.parse(f.time)<=600000);
          if(evidence.length) alert('sequence',r,[...evidence,r]);
          failed.delete(key);
        }
      }
      if (['changed','renamed','created'].includes(r.kind) && r.channel==='FileSystemWatcher' && r.detail) {
        if(!files.has(r.host)) files.set(r.host,{q:[],paths:new Map(),head:0});
        const state=files.get(r.host);
        const path=r.detail.toLowerCase();
        state.q.push([path,t,r]); state.paths.set(path,r);
        while(t-state.q[state.head][1]>30000) {
          const [p,,old]=state.q[state.head++];
          if (state.paths.get(p)===old) state.paths.delete(p);
        }
        if (state.paths.size>=20 && (!last.has(r.host)||t-last.get(r.host)>30000)) {
          alert('burst',r,[...state.paths.values()].slice(-20));last.set(r.host,t);
        }
      }
    }
    return alerts.reverse();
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

  function demo(){
    const sec='Security', sys='Microsoft-Windows-Sysmon/Operational', def='Microsoft-Windows-Windows Defender/Operational';
    const now='2026-01-01T04:01:00.000Z';
    let id=2100;
    function ev(time,host,kind,channel,code,detail='',source='',dest=''){
      return normalize({time:'2026-01-01T'+time+'Z',host,kind,channel,code,detail,source,dest,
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
  return {limit,byteLimit,normalize,snapshot,parse,merge,investigate,links,demo};
})();
if(typeof module!=='undefined')module.exports=Model;
