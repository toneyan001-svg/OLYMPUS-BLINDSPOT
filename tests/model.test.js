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
