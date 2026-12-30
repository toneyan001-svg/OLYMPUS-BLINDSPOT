const {test}=require('node:test');
const assert=require('node:assert/strict');
const m=require('../ui/model');
const sample=m.demo();
const session={...sample,format:'olympus-v1',demo:false};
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
  const changes=Array.from({length:20},(_,n)=>({...sample.rows[0],channel:'FileSystemWatcher',kind:'changed',detail:'File'+n}));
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
  assert.equal(result.rows[0].record,String(rows.length-result.rows.length));
  assert(Buffer.byteLength(JSON.stringify(JSON.stringify(result.rows)))<=m.byteLimit);
});
test('restore orders records and collapses exact retries before replay',()=>{
  const restored=m.parse({...session,rows:[sample.rows[47],sample.rows[0],sample.rows[0]]});
  assert.equal(restored.rows.length,2);
  assert.equal(m.investigate(restored.rows)[0].rule,'sequence');
});
