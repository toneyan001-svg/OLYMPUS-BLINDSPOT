'use strict';
// Offline identity and replay regression, synthetic in-memory records only.
const assert=require('node:assert/strict');
const m=require('../ui/model');
const rows=m.demo().rows.slice(47);
const [anchor,action,near,link,login,access]=rows;
const when=r=>Date.parse(r.time);
const iso=n=>new Date(n).toISOString();
let count=0,history=0;
const accounts=[
  ['TEAM\\Demo','team\\DEMO',true],
  ['अ\\ट','अ\\ट',true],
  ['ԼԱԲ\\Անի','լաբ\\անի',true],
  ['ТЕСТ\\Проба','тест\\проба',true],
  ['demo@unit.example','DEMO@UNIT.EXAMPLE',true],
  ['TEAM\\Demo','OTHER\\Demo',false],
  ['demo','demo',false],
  ['.\\demo','.\\demo',false],
  ['localhost\\demo','localhost\\demo',false],
  ['demo','team\\demo',false]
];
for(const [first,second,same] of accounts){
  const data=rows.map(r=>m.normalize({...r,account:r.host===anchor.host?first:second}));
  const a=data[0];
  for(const which of ['local','peer','elsewhere','otherId']){
    const host=which==='elsewhere'?'UNRELATED':which==='peer'?login.host:anchor.host;
    const logon=which==='otherId'?'0x987':which==='peer'?login.logon:anchor.logon;
    for(const pivot of [anchor,action,link,login,access]){
      for(const delta of [-1,0,1]){
        const ms=when(pivot)+delta;
        const again=m.normalize({...a,host,logon,kind:'login',account:'OTHER\\Person',
            record:'990011',time:iso(ms)});
        const batch=[...data,again];
        const stored=m.merge(batch,batch.slice().reverse()).rows;
        assert.equal(stored.length,batch.length);
        for(const end of [when(anchor),when(action),when(link),when(login),when(access),when(access)+1]){
          const result=m.follow(stored,{r:a,rule:'manual',evidence:[a]},end);
          const facts=m.findings(result);
          const reused=which==='local'&&ms>=when(anchor)&&ms<=end;
          const candidate=same&&end>=when(login)&&(!reused||ms>when(link));
          const peerReuse=candidate&&which==='peer'&&ms>=when(login)&&ms<=end;
          assert.equal(result.candidates,Number(candidate));
          assert.equal(result.ambiguous,reused||peerReuse);
          assert.equal(result.anchorReused,reused);
          assert.equal(facts.local.length,Number(end>=when(action)&&(!reused||ms>when(action))));
          assert.equal(facts.other.length,Number(candidate&&end>=when(access)&&(!peerReuse||ms>when(access))));
          assert.equal(facts.nearby.length,Number(end>=when(near)));
          assert(result.steps.every(e=>when(e.r)<=end));
          count++;
        }
      }
    }
  }
}
const at=when(anchor);
for(let n=0;n<=8;n++){
  const prior=Array.from({length:n},(_,i)=>({...anchor,record:String(i),
    time:iso(at-(1+i%3)*86400000+i),source:'192.0.2.8'}));
  for(let k=1;k<=8;k++){
    const group=Array.from({length:k},(_,i)=>({...anchor,record:String(20+i),source:'192.0.2.'+(50+i)}));
    const after={...anchor,record:'90',time:iso(at+1),source:'192.0.2.99'};
    for(const sameTime of [group,group.slice().reverse()]){
      const leads=m.investigate(m.merge([],prior).rows.concat(sameTime,[after]));
      const tied=leads.filter(lead=>lead.r!==after);
      assert.equal(tied.length,n>=3?k:0);
      assert(tied.every(lead=>lead.history.count===n&&lead.history.examples.every(r=>when(r)<at)));
      const latest=leads.find(lead=>lead.r===after);
      assert.equal(!!latest,n>=1&&n+k>=3);
      if(latest) assert.equal(latest.history.count,n+k);
      history++;
    }
  }
}
console.log({identityCases:count,historyCases:history});
