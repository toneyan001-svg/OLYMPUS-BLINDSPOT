const {test}=require('node:test');
const assert=require('node:assert/strict');
const m=require('../ui/model');
const sample=m.demo();
const session={...sample,format:'olympus-v1',demo:false};
test('invalid watcher IDs and whitespace-only paths never produce a file burst',()=>{
  const files=changedNames();
  const bursts=rows=>m.investigate(rows).filter(a=>a.rule==='burst').length;
  assert.equal(bursts(files),1);
  assert.equal(bursts(files.map(r=>({...r,code:4625}))),0);
  assert.equal(bursts([...files.slice(0,19),{...files[19],detail:'   '}]),0);
});
test('late host updates preserve the latest channel checks and accumulated gap markers',()=>{
  const earlier={...sample.hosts[0],queueGap:true,checks:[]};
  const latest={...sample.hosts[0],at:'2027-01-02T00:00:00.000Z',watchGap:true};
  const result=m.combineHost(latest,earlier);
  assert.equal(result.at,latest.at);
  assert.deepEqual(result.checks,latest.checks);
  assert.ok(result.queueGap&&result.watchGap);
});
test('a truncated account cannot establish a user or device link',()=>{
  const account='TEAM\\'+'x'.repeat(379);
  assert.equal(account.length,384);
  const rows=sample.rows.map(r=>m.normalize({...r,account}));
  const a=rows[47],lead={rule:'manual',r:a,evidence:[a]};
  const review=m.follow(rows,lead);
  assert.equal(review.candidates,0);
  assert.equal(m.findings(review).local.length,0);
  assert.equal(m.investigate(rows).filter(x=>x.rule==='sequence').length,0);
});
test('ordered correlation and replay cutoff',()=>{
  assert.equal(sample.rows.length,54);
  assert.equal(m.investigate(sample.rows)[1].evidence.length,48);
  assert.deepEqual(m.investigate(sample.rows).map(a=>a.rule),['protection','sequence']);
  assert.equal(m.investigate(sample.rows.slice(0,47)).length,0);
  assert.equal(m.investigate(sample.rows.slice(0,48)).length,1);
});
test('correlation requires all identifiers and a short interval',()=>{
  const [a,b]=[sample.rows[0],sample.rows[47]];
  for(const diff of [{time:'2026-01-01T03:51:00.001Z'},{host:'PC-04'},{source:''},{source:'192.0.2.99'},{account:'other'}]){
    assert.equal(m.investigate([a,{...b,...diff}]).length,0);
  }
});
test('distinct paths and a single host are required for a burst',()=>{
  const changes=Array.from({length:20},(_,n)=>({...sample.rows[0],channel:'FileSystemWatcher',code:0,kind:'changed',detail:'File'+n}));
  assert.equal(m.investigate(changes)[0].rule,'burst');
  assert.equal(m.investigate(changes.map(r=>({...r,detail:'same'}))).length,0);
  changes[19].host='other'; assert.equal(m.investigate(changes).length,0);
  changes[19].host='PC-03'; changes[19].time='2026-01-01T03:41:31.000Z';
  assert.equal(m.investigate(changes).length,0);
});
test('snapshot round trip and deduplication',()=>{
  const parsed=m.parse(JSON.parse(JSON.stringify(session)));
  assert.deepEqual(m.merge(parsed.rows,parsed.rows.reverse().slice()).rows,sample.rows);
  assert.equal(m.links(sample.rows).length,4);
});
test('reject bad snapshots and simulated data',()=>{
  for(const diff of [{demo:true},{rows:[{}]},{hosts:[]},{rows:[{...session.rows[0],time:'bad'}]},{format:'unknown'}]){
    assert.throws(()=>m.parse({...session,...diff}));
  }
});
test('retain newest records when capacity is reached',()=>{
  const records=Array.from({length:m.limit+1},(_,i)=>({...sample.rows[0],record:String(i)}));
  const merged=m.merge([],records);
  assert(merged.gap);assert.equal(merged.rows.length,m.limit);
  assert.equal(merged.budget,'rowLimitAt');
  assert.deepEqual([...merged.evicted],[[sample.rows[0].host,sample.rows[0].time]]);
  const retry=m.merge(merged.rows,records.slice().reverse());
  assert.deepEqual(retry.rows.map(r=>r.record),merged.rows.map(r=>r.record));
});

test('ten full queues plus a local scan survive a checkpoint and duplicate retry',()=>{
  const queues=Array.from({length:10},(_,i)=>'PC-'+i);
  const hosts=[...queues,'MAIN'].map(host=>({...sample.hosts[0],host}));
  const rows=hosts.flatMap(({host})=>Array.from({length:host==='MAIN'?2750:3200},(_,n)=>
      m.normalize({...sample.rows[48],host,record:String(n)})));
  const first=m.merge([],rows);
  assert.equal(first.rows.length,34750);
  assert.equal(first.gap,false);
  const restored=m.parse(JSON.parse(JSON.stringify({...session,hosts,rows:first.rows})));
  const retried=m.merge(restored.rows,rows);
  assert.equal(retried.rows.length,34750);
  assert.equal(retried.gap,false);
  assert.equal(new Set(retried.rows.map(r=>r.host)).size,11);
});
test('escaped Unicode rows use a byte budget and evict the oldest with an explicit warning',()=>{
  const detail='界'.repeat(300)+'"'.repeat(80);
  const rows=Array.from({length:9000},(_,n)=>m.normalize({...sample.rows[48],record:String(n),
      detail,account:detail,source:detail,time:new Date(Date.parse(sample.rows[48].time)+n).toISOString()}));
  const result=m.merge([],rows);
  assert(result.gap && result.rows.length>0 && result.rows.length<rows.length);
  assert.equal(result.rows.at(-1).record,'8999');
  assert.equal(result.budget,'byteLimitAt');
  const hosts=sample.hosts.map(h=>({...h}));
  m.markEvictions(hosts,result);
  assert.equal(hosts[0].byteLimitAt,rows[rows.length-result.rows.length-1].time);
  assert.equal(m.hasLoss(hosts[1]),false);
  assert.equal(result.rows[0].record,String(rows.length-result.rows.length));
  assert(Buffer.byteLength(JSON.stringify(JSON.stringify(result.rows)))<=m.byteLimit);
});
test('restore orders records and collapses exact retries before replay',()=>{
  const restored=m.parse({...session,rows:[sample.rows[47],sample.rows[0],sample.rows[0]]});
  assert.equal(restored.rows.length,2);
  assert.equal(m.investigate(restored.rows)[0].rule,'sequence');
});

function trace(rows=sample.rows,cutoff=null){
  return m.follow(rows,m.investigate(rows).find(a=>a.rule==='sequence'),cutoff);
}
function edited(i,values){return sample.rows.map((r,j)=>i===j?{...r,...values}:r);}
function reviewManual(anchor,rest,cutoff=null){
  const rows=m.merge([anchor],rest).rows;
  return m.follow(rows,{rule:'manual',r:anchor,evidence:[anchor]},cutoff);
}
test('the same bare account on two computers does not identify a shared account',()=>{
  for(const account of ['demo-user','.\\demo-user','localhost\\demo-user','-\\demo-user']){
    const rows=sample.rows.map(r=>({...r,account}));
    const review=trace(rows);
    assert.equal(review.candidates,0);
    assert(review.unscopedAccount);
    assert(!review.missingAccount);
    assert.deepEqual(m.findings(review).local.map(s=>s.r),[rows[48]]);
    assert.deepEqual(review.steps.map(s=>s.basis),['loginFact','sameSession','timeOnly']);
  }
  for(const account of ['LAB\\demo-user','demo-user@lab.example','ԼԱԲ\\Անի','ОТДЕЛ\\Тест']){
    const rows=sample.rows.map(r=>({...r,account}));
    rows[51].account=account.toUpperCase();
    const review=trace(rows);
    assert.equal(review.candidates,1);
    assert(!review.unscopedAccount);
    assert.equal(m.findings(review).other.length,1);
  }
  for(const i of [48,50,51,52]){
    const review=trace(edited(i,{account:'OTHER\\demo-user'}));
    if(i===48)assert.equal(m.findings(review).local.length,0);
    else assert.equal(m.findings(review).other.length,0);
  }
});
test('a domain prefix with no actual name is not usable for correlation',()=>{
  for(const account of ['LAB\\','LAB\\ -','LAB\\-','\\','LAB\\   ']){
    const rows=sample.rows.map(r=>({...r,account}));
    assert(!m.investigate(rows).some(a=>a.rule==='sequence'));
    const result=reviewManual(rows[47],rows.slice(48));
    assert(result.missingAccount);
    assert.deepEqual(result.steps.map(s=>s.basis),['loginFact','timeOnly']);
  }
});
test('reused sign-in IDs stop later network attribution at the originating PC',()=>{
  const anchor=sample.rows[47],at=Date.parse(sample.rows[50].time);
  for(const relation of [-1,0,1]){
    const time=new Date(at+relation).toISOString();
    const again={...anchor,time,record:'9999',kind:'login',account:'OTHER\\new-user'};
    const rows=m.merge(sample.rows,[again]).rows;
    const result=trace(rows);
    assert.equal(result.candidates,relation>0?1:0);
    assert(result.ambiguous);
    assert.equal(m.findings(result).local.length,1);
    assert.equal(m.findings(result).other.length,relation>0?1:0);
    assert(!trace(rows,Date.parse(time)-1).ambiguous);
    for(const diff of [{channel:'Other'},{host:'OTHER'},{logon:'0xb42'},{kind:'failed'}]){
      const unrelated=trace(m.merge(sample.rows,[{...again,...diff}]).rows);
      assert(!unrelated.ambiguous);
      assert.equal(unrelated.candidates,1);
    }
  }
});
test('history includes only strictly earlier logins, independent of ties and retry order',()=>{
  const base=sample.rows[47];
  const prior=['2025-12-29','2025-12-30'].map((day,i)=>({...base,
    record:String(i),source:'192.0.2.20',time:day+'T04:00:00.000Z'}));
  const tied={...base,record:'9800',source:'192.0.2.20'};
  const later={...base,record:'9810',time:'2026-01-01T03:45:00.001Z',source:'192.0.2.100'};
  for(const group of [[tied,base],[base,tied]]){
    const events=[...prior,...group];
    assert.equal(m.investigate(events).length,0);
    const alerts=m.investigate([...events,later]);
    assert.equal(alerts.length,1);
    assert.equal(alerts[0].history.count,4);
    assert.equal(alerts[0].history.days,3);
    assert(alerts[0].history.examples.every(r=>r.time<later.time));
    const retried=m.merge(events,events.slice().reverse()).rows;
    assert.equal(m.investigate(retried).length,0);
  }
});
test('same-millisecond failures cannot leak into the next sign-in',()=>{
  const login=sample.rows[47],failed={...sample.rows[0],time:login.time};
  const later={...login,record:'9090',time:'2026-01-01T03:45:00.001Z'};
  for(const group of [[failed,login],[login,failed]]){
    assert.deepEqual(m.investigate([...group,later]),[]);
    const before=sample.rows[0];
    const leads=m.investigate([before,...group,later]);
    assert.equal(leads.length,1);
    assert.deepEqual(leads[0].evidence,[before,login]);
    for(const diff of [{host:'OTHER'},{account:'OTHER\\demo-user'},{source:'192.0.2.19'}]){
      const different=group.map(r=>r===login?{...r,...diff}:r);
      assert.deepEqual(m.investigate([...different,later])[0].evidence,[failed,later]);
    }
  }
});
test('a log service boundary tied with a sign-in never depends on channel sort order',()=>{
  const [anchor,action]=sample.rows.slice(47,49), attempt=sample.rows[0];
  for(const [kind,code] of [['start',6005],['stop',6006]]){
    const stop={...attempt,kind,code,host:anchor.host,channel:'System',time:anchor.time};
    for(const tied of [[anchor,stop],[stop,anchor]]){
      assert.equal(m.investigate([attempt,...tied,action]).length,0);
    }
    const review=reviewManual(anchor,[stop,action]);
    assert(review.interrupted);
    assert.deepEqual(review.steps.map(s=>s.basis),['loginFact']);
    assert.equal(m.investigate([attempt,{...stop,host:'OTHER'},anchor]).length,1);
    const later={...anchor,time:'2026-01-01T03:45:02.000Z'};
    const newAttempt={...attempt,time:'2026-01-01T03:45:01.000Z'};
    assert.deepEqual(m.investigate([attempt,anchor,stop,newAttempt,later])[0].evidence,[newAttempt,later]);
  }
});
test('manual review needs an account for local activity and possible connections',()=>{
  const anchor=sample.rows[47], rest=sample.rows.slice(48,53);
  for(const account of ['',' ','-',' - ']){
    const review=reviewManual({...anchor,account},rest.map(r=>({...r,account})));
    assert(review.missingAccount);
    assert.deepEqual(review.steps.map(s=>s.basis),['loginFact','timeOnly']);
    assert.equal(review.candidates,0);
  }
  const actor={...rest[0],account:' '+anchor.account.toUpperCase()+' '};
  assert.deepEqual(m.findings(reviewManual(anchor,[actor])).local.map(s=>s.r),[actor]);
});
test('a prior outbound event may rule out a pair without appearing as session evidence',()=>{
  const anchor=sample.rows[47];
  const link={...sample.rows[50],time:'2026-01-01T03:45:01.000Z'};
  const login={...sample.rows[51],time:'2026-01-01T03:45:02.000Z'};
  for(const offset of [-3001,-3000,-1,0,1]){
    const previous={...link,record:'881',host:'OTHER',time:new Date(Date.parse(anchor.time)+offset).toISOString()};
    const rows=[previous,link,login,sample.rows[52]];
    const review=reviewManual(anchor,rows);
    assert.equal(review.uncertainLink,offset>=-3000);
    assert.equal(review.candidates,offset>=-3000?0:1);
    assert.equal(m.findings(review).other.length,review.candidates);
    assert(!review.steps.some(s=>s.r===previous));
    assert.equal(reviewManual(anchor,rows,Date.parse(login.time)-1).uncertainLink,false);
  }
  const earlier={...link,time:'2026-01-01T03:44:59.000Z'};
  assert.equal(reviewManual(anchor,[earlier,login]).candidates,0);
});
test('peer interruption is disclosed only for a linked PC and only once visible',()=>{
  const login=sample.rows[51];
  const stop={...sample.rows[0],channel:'System',kind:'stop',code:6006,host:login.host,
    time:'2026-01-01T03:54:00.000Z'};
  const rows=m.merge(sample.rows,[stop]).rows;
  assert(!trace(rows,Date.parse(stop.time)-1).peerInterrupted);
  assert(trace(rows,Date.parse(stop.time)).peerInterrupted);
  const review=trace(rows);
  assert(!review.interrupted);
  assert.equal(review.candidates,1);
  assert.equal(m.findings(review).other.length,0);
  assert(!trace(m.merge(sample.rows,[{...stop,host:'OTHER'}]).rows).peerInterrupted);
});
test('time-only Defender context also checks the provider, category and event code',()=>{
  const event=sample.rows[49];
  for(const [kind,code] of [['protection',5001],['restored',5000],['threat',1116]]){
    const nearby=changes=>m.findings(reviewManual(sample.rows[47],[{...event,kind,code,...changes}])).nearby;
    assert.equal(nearby({}).length,1);
    assert.equal(nearby({code:999}).length,0);
    assert.equal(nearby({channel:'Other'}).length,0);
  }
});
test('review distinguishes local session evidence, timing and possible cross-device activity',()=>{
  const review=trace();
  assert.equal(review.failed,47);
  assert.equal(review.first.record,sample.rows[0].record);
  assert.equal(review.candidates,1);
  assert.deepEqual(review.steps.map(({r,basis})=>[r.kind,basis]),[
    ['remote','loginFact'],['process','sameSession'],['protection','timeOnly'],
    ['connection','outboundFact'],['networkLogin','possibleHop'],['access','sameSession']]);
  assert.equal(review.steps[5].r.host,'SERVER-01');
  assert.equal(review.steps[5].r.logon,'0xb05');
  assert(!review.steps.some(({r})=>r.dest==='198.51.100.10'));
});
test('review obeys replay cutoff, host filter and a 30-minute window',()=>{
  assert.equal(trace(sample.rows,Date.parse(sample.rows[46].time)),null);
  assert.equal(trace(sample.rows,Date.parse(sample.rows[47].time)).steps.length,1);
  assert.equal(trace(sample.rows,Date.parse(sample.rows[50].time)).candidates,0);
  assert.equal(trace(sample.rows,Date.parse(sample.rows[51].time)).steps.length,5);
  assert.equal(trace(sample.rows.filter(r=>r.host==='PC-03')).steps.length,3);
  const later={...sample.rows[48],time:'2026-01-01T04:15:00.001Z'};
  assert.equal(trace([...sample.rows,later]).steps.length,6);
});
test('never transfer a session ID between hosts, identities, restarts or missing metadata',()=>{
  for(const change of [{host:'OTHER'},{account:'LAB\\other'},{logon:'0x999'},{logon:undefined},{channel:'unrelated'}]){
    assert(!trace(edited(48,change)).steps.some(({r})=>r.kind==='process'));
  }
  assert(!trace(edited(52,{logon:'0xa01'})).steps.some(({r})=>r.kind==='access'));
  const stopped={...sample.rows[0],time:'2026-01-01T03:46:00.000Z',channel:'System',code:6006,kind:'stop'};
  const review=trace(m.merge(sample.rows,[stopped]).rows);
  assert(review.interrupted);
  assert.equal(review.steps.length,1);
  const legacy=sample.rows.map(({logon,sourcePort,outboundTcp,...rest})=>m.normalize(rest));
  assert.deepEqual(trace(legacy).steps.map(e=>e.basis),['loginFact','timeOnly']);
});
test('a network hypothesis requires a unique, short, outbound account/address/port match',()=>{
  for(const [i,change] of [[50,{outboundTcp:false}],[50,{sourcePort:''}],[50,{dest:'127.0.0.1'}],
      [51,{sourcePort:'53129'}],[51,{account:'other'}],[51,{source:'10.0.0.4'}],
      [51,{host:'PC-03'}],[51,{time:'2026-01-01T03:52:05.001Z'}],[51,{time:'2026-01-01T03:51:59.999Z'}]]){
    assert.equal(trace(edited(i,change)).candidates,0);
  }
  assert.equal(trace(edited(51,{source:'::ffff:10.0.0.3'})).candidates,1);
  assert.equal(trace(edited(51,{time:'2026-01-01T03:52:05.000Z'})).candidates,1);
  const ambiguity={...sample.rows[51],host:'OTHER',record:'999'};
  assert.equal(trace(m.merge(sample.rows,[ambiguity]).rows).candidates,0);
  const overlapping={...sample.rows[50],host:'OTHER',record:'1000'};
  assert.equal(trace(m.merge(sample.rows,[overlapping]).rows).candidates,0);
});
test('reject malformed correlation fields and leave them absent in old snapshots',()=>{
  for(const change of [{sourcePort:'0'},{sourcePort:'65536'},{outboundTcp:true},{logon:'0x0'},
      {logon:'<not-a-logon>'},{sourcePort:12345}]){
    assert.throws(()=>m.normalize({...sample.rows[47],...change}));
  }
  assert.throws(()=>m.normalize({...sample.rows[50],outboundTcp:'true'}));
  assert.equal(m.normalize({...sample.rows[47],logon:null}).logon,undefined);
});
test('management aggregation includes only counts and fixed rule IDs',()=>{
  const data=m.brief(sample.hosts,sample.rows,m.investigate(sample.rows));
  assert.deepEqual(data.rules,[{rule:'protection',count:1,hosts:1},{rule:'sequence',count:1,hosts:1}]);
  assert.equal(data.machines,2);assert.equal(data.events,54);assert.equal(data.flagged,1);
  assert.equal(data.unavailable,1);
  const sensitive=['PC-03','SERVER-01','demo-user','192.0.2.10','budget.xlsx','0xb05','53128','2026-01'];
  assert(sensitive.every(v=>!JSON.stringify(data).includes(v)));
  const unknown=m.brief([{host:'name',checks:[]}],[],[]);
  assert.equal(unknown.missingChecks,1);assert.equal(unknown.events,0);
  assert.equal(unknown.leads,0);assert.equal(unknown.unavailable,0);
});

test('retention identifies only the affected hosts and keeps the latest omission per budget',()=>{
  const [a,b]=sample.hosts.map(h=>({...h}));
  const c={...a,host:'OTHER'};
  const old=sample.rows.slice(0,3).map((r,i)=>({...r,host:i?b.host:a.host}));
  const kept=Array.from({length:m.limit},(_,i)=>({...sample.rows[47],record:String(i),host:c.host}));
  const merged=m.merge(old,kept);
  m.markEvictions([a,b,c],merged);
  assert.equal(a.rowLimitAt,old[0].time);
  assert.equal(b.rowLimitAt,old[2].time);
  assert(!m.hasLoss(c));
  m.markEvictions([a,b,c],{gap:true,evicted:new Map([[b.host,old[1].time]]),budget:'rowLimitAt'});
  assert.equal(b.rowLimitAt,old[2].time);
  const roundTrip=m.parse(JSON.parse(JSON.stringify({...session,hosts:[a,b,c],rows:[]})));
  assert(roundTrip.gap);
  assert.equal(m.brief(roundTrip.hosts,[],[]).affectedByGaps,2);
});
test('gap causes combine across scans and imported snapshots without downgrading latest checks',()=>{
  const a={...sample.hosts[0],rowLimitAt:sample.rows[0].time,queueGap:true};
  const b={...a,at:'2026-01-02T10:00:00.000Z',checks:[],watchGap:true,queueGap:false,byteLimitAt:sample.rows[5].time};
  delete b.rowLimitAt;
  const combined=m.combineHost(b,a,true);
  assert.equal(combined.at,b.at);
  assert.equal(combined.checks.length,0);
  assert(combined.watchGap&&combined.queueGap&&combined.rowLimitAt===a.rowLimitAt&&combined.byteLimitAt===b.byteLimitAt);
  assert.deepEqual(m.combineHost(a,b,true),combined);
  assert.deepEqual(m.combineHost(a,b),combined);
  assert.throws(()=>m.combineHost(a,sample.hosts[1]));
  for(const invalid of [{queueGap:'yes'},{watchGap:1},{rowLimitAt:'<img src=x>'},{byteLimitAt:'today'}])
    assert.throws(()=>m.snapshot({...a,...invalid}));
  const legacy=m.parse({...session,gap:true});
  assert(legacy.gap&&legacy.hosts.every(h=>!m.hasLoss(h)));
});

test('sign-in leads require trustworthy field structure and a usable literal source',()=>{
  const [failed,login]=[sample.rows[0],sample.rows[47]];
  const count=(first,last)=>m.investigate([{...failed,...first},{...login,...last}]).length;
  for(const diff of [{source:'0.0.0.0'},{source:'127.0.0.1'},{source:'::'},{source:'::1'},
    {source:'::ffff:0.0.0.0'},{source:'::ffff:127.0.0.1'},{source:'255.255.255.255'},
    {source:'ff02::1'},{source:'::ffff:7f00:1'},{source:'lab.example'},{source:'999.1.2.3'},{source:'bad:address'},{source:'-'},{source:' '},
    {account:'-'},{account:'  '},{channel:'Other'},{code:0}])assert.equal(count(diff,diff),0);
  assert.equal(count({code:4624},{}),0);
  assert.equal(count({},{code:4625}),0);
  assert.equal(count({source:'::ffff:192.0.2.10'},{}),1);
  assert.equal(count({source:'2001:0db8::2'},{source:'2001:db8:0:0:0:0:0:2'}),1);
  assert.equal(count({source:'2001:db8::2'},{source:'2001:db8::3'}),0);
  assert.equal(count({},{time:'2026-01-01T03:51:00.000Z'}),1);
});
test('a local event log service boundary separates failed attempts and file bursts',()=>{
  const [a,b]=[sample.rows[0],sample.rows[47]];
  for(const [code,kind] of [[6005,'start'],[6006,'stop']]){
    const boundary={...a,channel:'System',code,kind,time:'2026-01-01T03:42:00.000Z'};
    assert.equal(m.investigate([a,boundary,b]).length,0);
    assert.equal(m.investigate([a,{...boundary,host:'OTHER'},b]).length,1);
    const after={...a,time:'2026-01-01T03:43:00.000Z'};
    assert.deepEqual(m.investigate([a,boundary,after,b])[0].evidence,[after,b]);
    const changes=Array.from({length:20},(_,n)=>({...a,channel:'FileSystemWatcher',kind:'created',
      time:'2026-01-01T03:42:'+String(n).padStart(2,'0')+'.000Z',detail:'doc-'+n}));
    changes.splice(10,0,{...boundary,time:'2026-01-01T03:42:09.500Z'});
    assert.equal(m.investigate(changes).length,0);
  }
});
test('a second login with the same local ID limits session evidence from that moment',()=>{
  for(const [index,target] of [[47,'process'],[51,'access']]){
    const again={...sample.rows[index],kind:'login',record:'10101',account:'LAB/other',
      time:index===47?'2026-01-01T03:46:00.000Z':'2026-01-01T03:53:00.000Z'};
    const rows=m.merge(sample.rows,[again]).rows;
    const result=trace(rows);
    assert(result.ambiguous);
    assert(!result.steps.some(s=>s.r.kind===target));
    assert(!trace(rows,Date.parse(again.time)-1).ambiguous);
    const later=trace(m.merge(sample.rows,[{...again,time:'2026-01-01T04:03:00.000Z'}]).rows);
    assert(later.steps.some(s=>s.r.kind===target));
    const other=trace(m.merge(sample.rows,[{...again,host:'OTHER'}]).rows);
    assert(!other.ambiguous&&other.steps.some(s=>s.r.kind===target));
  }
});

test('TCP reuse outside the five second window preserves unrelated observations',()=>{
  const unrelated={...sample.rows[51],time:'2026-01-01T03:52:05.001Z',host:'OTHER',record:'9801'};
  const rows=m.merge(sample.rows,[unrelated]).rows;
  assert.equal(trace(rows).candidates,1);
  assert.equal(trace(rows).uncertainLink,false);
  const later={...sample.rows[50],time:'2026-01-01T03:54:00.000Z',record:'9802'};
  const next={...sample.rows[51],time:'2026-01-01T03:54:01.000Z',host:'SECOND',logon:'0x991',record:'9803'};
  const both=m.merge(rows,[later,next]).rows;
  assert.equal(trace(both).candidates,2);
  assert.equal(trace(both,Date.parse('2026-01-01T03:54:00Z')).candidates,1);
});
test('only mutually unique matches are displayed and ambiguity is explained',()=>{
  const competing={...sample.rows[50],time:'2026-01-01T03:51:56.000Z',host:'OTHER',record:'9900'};
  const clash=trace(m.merge(sample.rows,[competing]).rows);
  assert.equal(clash.candidates,0);
  assert(clash.uncertainLink);
  assert(!clash.steps.some(s=>s.r.kind==='access'));
  const second={...sample.rows[51],time:'2026-01-01T03:52:05.000Z',host:'OTHER',record:'9901'};
  const two=m.merge(sample.rows,[second]).rows;
  assert(trace(two).uncertainLink);
  assert.equal(trace(two).candidates,0);
  assert.equal(trace(two,Date.parse('2026-01-01T03:52:04Z')).uncertainLink,false);
});

function changedNames(n=20,source='watcher'){
  const remote=source==='sysmon';
  return Array.from({length:n},(_,i)=>m.normalize({...sample.rows[0],host:'LAB',
    kind:remote?'file':'renamed',record:String(i),code:remote?11:0,
    channel:remote?'Microsoft-Windows-Sysmon/Operational':'FileSystemWatcher',
    detail:'C:/Test/'+(i%3)+'/name'+i+(i%2?'.docx':'.pdf')+'.locked',
    time:new Date(Date.parse(sample.rows[0].time)+i*1000).toISOString()}));
}
const suffixLeads=rows=>m.investigate(rows).filter(r=>r.rule==='suffix');
test('file comparison is isolated, time-bounded and does not label checksums as critical',()=>{
  const s=m.fileDemo();
  assert.equal(s.rows.length,40);
  assert.deepEqual(m.investigate(s.rows.slice(0,39)).map(a=>a.rule),['burst']);
  const all=m.investigate(s.rows);
  assert.deepEqual(all.map(a=>a.priority.score),[25,85,25]);
  assert.deepEqual(all[1].fileWindow,{paths:20,folders:3,types:2,suffix:'locked'});
  assert.deepEqual(all[1].evidence,s.rows.slice(20));
  assert.deepEqual(all[2].evidence,s.rows.slice(0,20));
  assert.equal(m.demo().rows.length,54);
  assert.doesNotMatch(JSON.stringify(m.brief(s.hosts,s.rows,all)),/locked|sha256sum|LAB-01|fileWindow/);
});
test('file counts reflect the full window at the trigger, not the 20 examples or later data',()=>{
  const rows=changedNames(60).map((r,i)=>i<50?{...r,detail:r.detail.replace(/Test.\d/,'Test/1')}:r);
  const leads=suffixLeads(rows);
  assert.equal(leads.length,1);
  assert.equal(leads[0].r,rows[50]);
  assert.equal(leads[0].evidence.length,20);
  assert.deepEqual(leads[0].fileWindow,{paths:31,folders:2,types:2,suffix:'locked'});
  assert.deepEqual(leads,suffixLeads(rows.slice(0,51)));
});
test('labeled bulk workflows keep observations without treating companion files as critical',()=>{
  const companions=['md5sum','sha1sum','sha224sum','sha256sum','sha384sum','sha512sum',
    'sha3-224','sha3-256','sha3-384','sha3-512','blake3','b3sum','minisig'];
  for(const source of ['watcher','sysmon']){
    for(const ext of [...companions,'sync','filepart','bak','locked','locked2']){
      const rows=changedNames(25,source).map((r,i)=>({...r,detail:r.detail.replace('locked',i%2?ext:ext.toUpperCase())}));
      const stored=m.merge(rows,rows).rows;
      assert.equal(stored.length,25);
      const alerts=m.investigate(stored);
      assert.equal(alerts.some(a=>a.rule==='burst'),source==='watcher',source+' '+ext);
      assert.equal(alerts.some(a=>a.rule==='suffix'),ext.startsWith('locked'),source+' '+ext);
    }
    // A companion in the same folder must not suppress a different signal.
    const rows=changedNames(21,source);
    rows[0]={...rows[0],detail:rows[0].detail.replace('locked','minisig')};
    assert.deepEqual(suffixLeads(rows)[0].evidence,rows.slice(1));
  }
});
test('a suspicious suffix needs twenty different files, two folders and two document types',()=>{
  for(const source of ['sysmon','watcher']){
    const rows=changedNames(20,source);
    assert.equal(suffixLeads(rows.slice(0,19)).length,0);
    const alerts=suffixLeads(rows);
    assert.equal(alerts.length,1);
    assert.deepEqual(alerts[0].evidence,rows);
    assert.equal(suffixLeads([...rows.slice(0,19),{...rows[19],detail:rows[18].detail.toUpperCase()}]).length,0);
    for(const edit of [
      r=>r.detail.replace(/Test.\d/,'Test/1'), r=>r.detail.replace('.pdf','.docx'),
      r=>r.detail.replace('.locked',''), r=>r.detail.replace('.locked','.bak'),
      r=>r.detail.replace('.locked','.zip'), r=>r.detail.replace('.locked','.tmp'),
      r=>r.detail.replace('.locked','.sync'), r=>r.detail.replace('.locked','.gpg')
    ])assert.equal(suffixLeads(rows.map(r=>({...r,detail:edit(r)}))).length,0);
    assert.equal(suffixLeads(rows.map(r=>({...r,kind:'created'}))).length,0);
  }
});
test('suffix alerts neither cross hosts, sources and restarts nor consume later evidence',()=>{
  const base=changedNames(),last=base.at(-1),before=base.slice(0,-1);
  for(const diff of [{host:'ANOTHER'},changedNames(20,'sysmon').at(-1),{time:'2026-01-01T03:41:30.001Z'},
      {code:11},{detail:'C:/Test/2/name19.docx.other'}])
    assert.equal(suffixLeads([...before,{...last,...diff}]).length,0);
  assert.equal(suffixLeads([...before,{...last,time:'2026-01-01T03:41:30.000Z'}]).length,1);
  assert.equal(suffixLeads([...before,{...last,kind:'stop',channel:'System',code:6006},last]).length,0);
  const large=changedNames(60);
  const alerts=suffixLeads(large);
  assert.equal(alerts.length,2);
  for(const a of alerts){
    assert(a.evidence.includes(a.r));
    assert(a.evidence.every(r=>Date.parse(a.r.time)-Date.parse(r.time)<=30000));
    assert.equal(new Set(a.evidence.map(r=>r.detail)).size,20);
  }
});
test('Defender family alerts need the original provider, event code and category',()=>{
  const e={...sample.rows[49],kind:'threat',code:1116,detail:'Ransom:Win32/Example.A'};
  const leads=m.investigate([e]);
  assert.equal(leads.length,1);
  assert.equal(leads[0].rule,'ransom');
  for(const detail of ['Example','C:/Data/Ransom:Win32/Example','Trojan:Win32/Ransom','Ransom:']){
    assert.equal(m.investigate([{...e,detail}])[0].rule,'threat');
  }
  for(const diff of [{channel:'System'},{code:1117},{kind:'action'}])
    assert.equal(m.investigate([{...e,...diff}]).length,0);
  const brief=m.brief(sample.hosts,[e],leads);
  assert.equal(brief.rules[0].rule,'ransom');
  assert(!JSON.stringify(brief).includes('Example'));
});
test('case findings distinguish sessions on each PC, nearby facts and a pair of supporting records',()=>{
  const data=trace(sample.rows);
  assert.deepEqual(data.hops,[{link:sample.rows[50],login:sample.rows[51]}]);
  const f=m.findings(data);
  assert.deepEqual(f.peers,['SERVER-01']);
  assert.deepEqual(f.local.map(s=>s.r),[sample.rows[48]]);
  assert.deepEqual(f.other.map(s=>s.r),[sample.rows[52]]);
  assert.deepEqual(f.nearby.map(s=>s.r),[sample.rows[49]]);
  for(const end of [47,49,50]){
    const early=trace(sample.rows,Date.parse(sample.rows[end].time));
    assert.deepEqual(early.hops,[]);
    assert.deepEqual(m.findings(early).other,[]);
    assert.deepEqual(m.findings(early).peers,[]);
  }
});
test('10, 50 and 100 synthetic workstations keep event identity and do not invent remote links',()=>{
  for(const size of [10,50,100]){
    const hosts=Array.from({length:size},(_,i)=>({...sample.hosts[0],host:'BENCH-'+i}));
    const rows=hosts.flatMap(({host},i)=>Array.from({length:250},(_,j)=>m.normalize({
      ...sample.rows[0],host,record:String(j),source:'192.0.2.'+(i+1),
      detail:'synthetic',time:new Date(Date.UTC(2026,0,1,0,0,j)).toISOString()})));
    const merged=m.merge([],rows);
    const retry=m.merge(merged.rows,rows);
    assert(!merged.gap&&!retry.gap);
    assert.equal(retry.rows.length,size*250);
    assert.equal(new Set(retry.rows.map(r=>r.host)).size,size);
    assert.deepEqual(m.investigate(retry.rows),[]);
    const restored=m.parse({format:'olympus-v1',demo:false,hosts,rows:retry.rows});
    assert.equal(restored.rows.length,size*250);
    assert.equal(restored.hosts.length,size);
  }
});

test('priorities distinguish typos from sustained failures without any later records',()=>{
  const r=sample.rows[47];
  for(const [count,score] of [[1,15],[2,35],[5,55],[10,70],[20,85],[47,85]]){
    const [lead]=m.investigate([...sample.rows.slice(0,count),r]);
    assert.equal(lead.priority.score,score);
  }
  const signals=m.investigate(sample.rows);
  assert.deepEqual(m.bands(signals),{low:0,medium:0,high:1,critical:1});
  assert.equal(m.priority('ransom').score,95);
  assert.equal(m.priority('burst').score,25);
});
test('new address is relative to earlier visible sessions on this PC and account',()=>{
  const login=sample.rows[47];
  const prior=['2025-12-29','2025-12-30','2025-12-31'].map((day,i)=>({...login,record:String(i),
    source:'192.0.2.20',time:day+'T04:00:00.000Z'}));
  const [lead]=m.investigate([...prior,login]);
  assert.equal(lead.rule,'newSource');assert.equal(lead.history.count,3);
  assert.equal(lead.priority.score,40);
  const [combined]=m.investigate([...prior,...sample.rows.slice(0,48)]);
  assert.equal(combined.rule,'sequence');assert.equal(combined.priority.score,95);
  assert.equal(m.investigate([...prior,{...login,source:'::ffff:192.0.2.20'}]).length,0);
  for(const diff of [{host:'PC-09'},{account:'LAB2'}, {time:'2026-01-12T00:00:00.000Z'}])
    assert.equal(m.investigate([...prior,{...login,...diff}]).length,0);
  assert.equal(m.investigate([...prior.slice(1),login]).length,0);
  assert.equal(m.investigate([...prior.map(r=>({...r,time:prior[0].time})),login]).length,0);
  const restarted={...login,channel:'System',kind:'start',code:6005,time:'2026-01-01T00:00:00.000Z'};
  assert.equal(m.investigate([...prior,restarted,login]).length,0);
});
test('manual review uses a successful sign-in without inventing attempts or crossing cutoff',()=>{
  const rows=sample.rows.slice(47),r=rows[0];
  const review=m.follow(rows,{r,rule:'manual',evidence:[r]},Date.parse(rows[1].time));
  assert.equal(review.failed,0);
  assert.deepEqual(review.steps.map(s=>s.basis),['loginFact','sameSession']);
  assert.equal(m.investigate([r]).length,0);
});

test('UTC import rejects calendar rollover and keeps valid leap days',()=>{
  for(const time of ['2025-02-29T10:00:00Z','2026-04-31T03:14:00.000Z','2026-12-31T24:00:00Z']){
    assert.throws(()=>m.normalize({...sample.rows[0],time}),/Invalid snapshot/);
    assert.throws(()=>m.snapshot({...sample.hosts[0],at:time}),/Invalid snapshot/);
  }
  const time='2028-02-29T23:59:59.1234567Z';
  assert.equal(m.normalize({...sample.rows[0],time}).time,'2028-02-29T23:59:59.123Z');
});
test('checksum, signature and sync companions stay visible without an elevated suffix alert',()=>{
  for(const source of ['sysmon','watcher']){
    for(const extension of ['md5','sha1','sha224','sha256','sha384','sha512','sig','asc','p7s','filepart','icloud','locked']){
      const rows=changedNames(25,source).map(r=>({...r,detail:r.detail.replace('locked',extension.toUpperCase())}));
      const results=m.investigate(rows).map(a=>a.rule);
      assert.equal(results.includes('suffix'),extension==='locked',source+' '+extension);
      assert.equal(results.includes('burst'),source==='watcher');
    }
  }
});
test('file burst counts canonical Windows paths and includes the latest triggering row',()=>{
  const rows=changedNames(23);
  const repeat={...rows[19],detail:rows[0].detail.replaceAll('/','\\').toUpperCase()};
  const leads=input=>m.investigate(input).filter(a=>a.rule==='burst');
  assert.equal(leads([...rows.slice(0,19),repeat]).length,0);
  const changed={...repeat,time:new Date(Date.parse(rows[0].time)+30001).toISOString(),
    detail:rows[1].detail};
  const alerts=leads([...rows,changed]);
  assert.equal(alerts.length,1);
  const series=changedNames(55);
  series[50]={...series[50],detail:series[25].detail};
  const second=leads(series)[0];
  assert.equal(second.r,series[50]);
  assert.equal(second.evidence.at(-1),second.r);
  assert.equal(new Set(second.evidence.map(r=>r.detail)).size,20);
});
