'use strict';
const $=id=>document.getElementById(id);
const publicDemo=document.documentElement.hasAttribute('data-tour');
const native=publicDemo?null:window.chrome?.webview;
const send=msg=>native?.postMessage(msg);
const esc=v=>String(v??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
let lang='ru',page='overview',mode=native?'local':'demo',scan=false,live=false,folder='',limit=60;
let host='',kind='',query='',cursor=null,playId=null,toastId,display=[],leads=[],pool=[],detailRows=[];
if(publicDemo){
  const selected=new URLSearchParams(location.search).get('lang')||document.documentElement.dataset.language||navigator.language.slice(0,2);
  lang=['ru','hy'].includes(selected)?selected:'en';
  $('lang').value=lang;
  $('open').remove();$('input').remove();
}
const empty=()=>({hosts:[],rows:[],gap:false});
let fileExample=!native&&(new URLSearchParams(location.search).get('case')==='files'||document.documentElement.hasAttribute('data-file-example'));
if(fileExample)page='alerts';
const sessions={demo:fileExample?Model.fileDemo():Model.demo(),local:empty(),data:empty(),archive:empty()};
const session=()=>sessions[mode];
const t=k=>messages[k]?.[['ru','en','hy'].indexOf(lang)]||k;
const label=k=>({start:'System',protection:'Defender',usb:'USB',file:'Sysmon · 11'}[k]||t(k));
const stamp=s=>s?s.slice(0,10)+' '+s.slice(11,19):'—';
const icons={
 agents:'M3 4h13v10H3z M9 14v5m-4 0h7 M16 9h5v12h-5z',overview:'M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z',
 timeline:'M2 12h5l3-8 4 16 3-8h5', alerts:'M12 3 2 20h20L12 3z M12 9v4m0 3v.5',
 coverage:'M12 2 3 6v6c0 5 6 9 9 10 3-1 9-5 9-10V6z M8 12l3 3 5-6',
 map:'M9 2h6v6H9zM2 16h6v6H2zM16 16h6v6h-6z M12 8v4H5v4 M12 12h7v4',
 files:'M2 5h8l2 2h10v13H2z', reports:'M5 2h9l5 5v15H5z M14 2v6h5M9 12h6M9 16h6',
 pcs:'M2 4h20v13H2z M12 17v4m-5 0h10',
 scan:'M4 10a8 8 0 0 1 14-4l2 3 M20 4v5h-5 M20 14A8 8 0 0 1 6 18l-2-3 M4 20v-5h5',
 open:'M12 3v12m-5-5 5 5 5-5M3 15v6h18v-6',play:'M6 4v16l14-8z',pause:'M8 4v16M16 4v16',
 lock:'M5 10h14v11H5zM8 10V7a4 4 0 0 1 8 0v3',
};
const icon=(k,n=17)=>'<svg width="'+n+'" height="'+n+'" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round" stroke-width="1.7" aria-hidden="true"><path d="'+icons[k]+'"/></svg>';
const btn=(id,name,cls='')=>'<button data-action="'+id+'" class="'+cls+'">'+name+'</button>';
const navBtn=k=>btn(k,icon(k,18)+t(k),page===k?'active':'');
const options=(values,selected,first,print=v=>v)=>'<option value="">'+t(first)+'</option>'+values.map(v=>'<option value="'+esc(v)+'" '+(selected===v?'selected':'')+'>'+esc(print(v))+'</option>').join('');
function toast(s){$('toast').textContent=s;$('toast').hidden=false;clearTimeout(toastId);toastId=setTimeout(()=>$('toast').hidden=true,5000);}
let releaseState='releaseIdle',releaseTag='';
if(native)document.body.append($('releaseTemplate').content.cloneNode(true));
function renderRelease(){
  if(!native)return;
  $('updates').hidden=!native;
  $('updates').textContent=t('updates');
  $('releaseTitle').textContent=t('updates');
  $('releaseInfo').textContent=t('releaseInfo');
  $('checkRelease').textContent=t('releaseCheck');
  $('checkRelease').disabled=releaseState==='releaseLoading';
  $('releaseClose').textContent=t('close');
  $('releaseResult').textContent=releaseState==='releaseIdle'?'':t(releaseState)+releaseTag;
}
$('updates').onclick=()=>{if(native){renderRelease();$('releaseBox').showModal();}};
if(native)$('releaseClose').onclick=()=>$('releaseBox').close();
if(native)$('checkRelease').onclick=()=>{
  if(!native||!$('releaseBox').open||releaseState==='releaseLoading')return;
  releaseState='releaseLoading';releaseTag='';renderRelease();send('checkRelease');
};
function layout(){
  renderRelease();
  document.documentElement.lang=lang;
  $('nav').innerHTML='<small>'+t('monitor')+'</small>'+['overview','timeline','alerts','map',...(native&&mode==='local'?['agents']:[])].map(navBtn).join('')+'<small>'+t('tools')+'</small>'+['coverage','files','reports'].map(navBtn).join('');
  $('offline').innerHTML=icon('lock')+t(addressMissing()?'addressMissing':team.address?'receiving':'offline');
  renderTeamStatus();
  $('title').textContent=t(page);
  $('subtitle').textContent=t(page==='agents'?'teamText':page==='overview'?'subtitle':page==='coverage'?'coverageText':page==='map'?'networkText':page==='reports'?'scope':'context');
  $('mode').className=mode==='local'?'real':mode;
  $('mode').textContent=t(mode==='local'&&team.address?'mainPc':mode)+(live&&mode==='local'?' · 30 s':'');
  $('fresh').textContent=mode==='local'&&scan?t('wait'):session().hosts.length?stamp(session().hosts.map(h=>h.at).sort().pop())+' UTC':'';
  $('switch').textContent=t(mode==='local'?'demo':native?'local':mode==='data'?'demo':'back');
  $('switch').hidden=!native && mode==='demo';
  if(!publicDemo)$('open').innerHTML=icon('open')+t('open');
  else{
    $('tour').textContent=t('tour');
    $('download').textContent=t('windowsBuild');
  }
  $('live').textContent=t(live?'pause':'live');$('live').className=live?'mint':'';
  $('scan').innerHTML=icon('scan')+t(scan?'wait':'scan'); $('scan').disabled=scan;
  for(const id of ['scan','live','period']) $(id).hidden=mode!=='local';
  $('period').title=t('total');$('period').options[1].textContent=t('days');
  $('query').placeholder=t('search');$('clear').textContent=t('clear');
  $('host').innerHTML=options(session().hosts.map(h=>h.host),host,'all');
  $('kind').innerHTML=options([...new Set(session().rows.map(r=>r.kind))],kind,'any',t);
  const noFilter=['coverage','alerts','map'].includes(page);
  for(const id of ['query','kind']) $(id).hidden=noFilter;
  $('host').hidden=false;
  for(const el of [document.querySelector('.filters'),$('stats')])el.style.display=page==='agents'?'none':'';
  if(page==='agents')for(const id of ['scan','live','period'])$(id).hidden=true;
}
function render(){
  const editing=document.activeElement?.id==='team-label';
  const caret=editing?document.activeElement.selectionStart:0;
  const s=session();
  const machines=s.hosts.filter(h=>!host||h.host===host);
  const checks=machines.flatMap(h=>h.checks);
  pool=s.rows.filter(r=>!host||host===r.host);
  if(cursor!==null && (!pool.length || cursor>=Date.parse(pool.at(-1).time))) cursor=null;
  const past=pool.filter(r=>cursor===null||Date.parse(r.time)<=cursor);
  leads=Model.investigate(past);
  const q=query.trim().toLowerCase();
  display=past.filter(r=>(!kind||kind===r.kind)&&(!q||[t(r.kind),...Object.values(r)].join(' ').toLowerCase().includes(q)));
  if(page==='files') display=display.filter(r=>['access','file','usb','changed','renamed','deleted','created'].includes(r.kind));
  display.reverse();
  layout();
  $('banner').textContent=[mode==='local'&&archiveProblem?t('archivePartial'):'',mode==='archive'?archiveRange+' · '+t('archiveOnly'):'',mode==='local'&&historyProblem?t('historyFailure'):'',mode==='demo'?t('sim'):mode==='data'?t('imported'):'',s.gap?t('gap'):'',
    checks.some(c=>c.status!=='ok'||c.skipped)&&!['coverage','agents'].includes(page)?t('partial'):''].filter(Boolean).join('  ');
  $('stats').innerHTML=[
    ['pcs','map','blue',machines.length],['events','timeline','mint',past.length],
    ['leads','alerts','amber',leads.length],['gaps','coverage','red',checks.filter(c=>!c.count||c.status!=='ok'||c.skipped).length]
  ].map(([k,id,color,value])=>btn(id,'<span class="icon '+color+'">'+icon(k==='pcs'?k:id,22)+'</span><span><span class="muted">'+t(k)+'</span><strong>'+value+'</strong></span>','card')).join('');
  renderTime();
  let html=page==='agents'?agentPanel():'';
  if(page==='overview') html='<div class="split">'+eventPanel(7)+leadPanel(4)+'</div>';
  if(page==='timeline') html=eventPanel(limit);
  if(page==='alerts') html=leadPanel(limit);
  if(page==='coverage') html=machines.map(coverage).join('')||emptyView();
  if(page==='map') html=mapPanel(past);
  if(page==='files') html=(mode==='local'?'<div class="panel pad stack"><div class="row spread"><h2>File Watcher</h2>'+btn(folder?'unwatch':'watch',t(folder?'unwatch':'watch'))+'</div><p class="muted break">'+esc(folder||t('watchText'))+'</p></div>':'')+eventPanel(limit);
  if(page==='reports')html='<div class="panel pad stack"><h2>'+t('snapshot')+'</h2><p class="muted">'+t('saveText')+'</p><div class="row">'+
    (mode!=='demo'&&machines.length?btn('save',t('save'),'primary'):'')+btn('brief',t('briefTitle'),'primary')+btn('report',t('report'))+btn('print',t('print'))+'</div><p class="muted">'+t('briefPolicy')+'</p></div>'+latestCase()+leadPanel(12)+eventPanel(40);
  if(mode==='demo'&&(page==='files'||(page==='alerts'&&fileExample))){
    html='<div class="panel pad stack sample-case"><div class="row spread"><h2>'+t('compareFiles')+'</h2>'+
      btn('fileExample',t(fileExample?'loginExample':'openFiles'),fileExample?'flat':'primary')+'</div>'+
      '<p class="muted">'+t(fileExample&&cursor===null?'compareHelp':'fileInvite')+'</p></div>'+html;
  }
  $('content').innerHTML=html;
  if(editing&&$('team-label')){$('team-label').focus({preventScroll:true});$('team-label').setSelectionRange(caret,caret);}
}
function renderTime(){
  const target=$('timeline');
  if(page==='coverage'||page==='agents'||!pool.length){target.innerHTML='';return;}
  if(dragging && $('seek')){
    const el=$('seek');
    const pos=cursor??Number(el.max);
    target.querySelector('.mint').textContent=stamp(new Date(pos).toISOString())+' UTC';
    target.querySelectorAll('.bar').forEach((b,i)=>b.classList.toggle('future',Number(el.min)+i/79*(el.max-el.min)>pos));
    return;
  }
  const min=Date.parse(pool[0].time),max=Date.parse(pool.at(-1).time),span=max-min;
  const buckets=Array.from({length:80},()=>({n:0,hot:false}));
  for(const r of pool){
    const b=buckets[Math.floor(79*(Date.parse(r.time)-min)/(span||1))];
    b.n++; if(['failed','protection','threat','cleared'].includes(r.kind)) b.hot=true;
  }
  const peak=Math.log2(1+Math.max(...buckets.map(b=>b.n)));
  const clock=n=>new Date(n).toISOString();
  const bars=buckets.map((b,i)=>'<div class="bar '+(b.hot?'hot ':'')+(cursor!==null&&min+i/79*span>cursor?'future':'')+'" style="height:'+(b.n?Math.round(Math.log2(b.n+1)/peak*58)+5:3)+'px" title="'+stamp(clock(min+span*i/79))+' UTC · '+b.n+'"></div>').join('');
  target.innerHTML='<div class="panel"><div class="row spread"><div class="row"><h2>Attack Replay</h2><small class="mint">'+stamp(clock(cursor??max))+' UTC</small></div><div class="row">'+btn('play',icon(playId?'pause':'play',13)+t(playId?'freeze':'play'),'flat')+btn('end',t('end'),'flat')+'</div></div><div class="plot">'+bars+'</div><input id="seek" aria-label="UTC" type="range" min="'+min+'" max="'+max+'" step="1" value="'+(cursor??max)+'"><div class="ticks">'+[0,.25,.5,.75,1].map(p=>'<span>'+clock(min+p*span).slice(span>=86400000?5:11,19).replace('T',' ')+'</span>').join('')+'</div></div>';
  // Keep the same range element during a drag so it retains pointer capture.
  $('seek').oninput=e=>{
    halt(); cursor=Number(e.target.value);
    dragging=true;render();
  };
  $('seek').onchange=()=>{dragging=false;render();};
}
let dragging=false;
const emptyView=(k='empty')=>'<div class="empty">'+t(k)+'</div>';
function entry(r,i,attr='row'){
  let color=['failed','account','service'].includes(r.kind)?'amber':['cleared','threat','protection'].includes(r.kind)?'red':['remote','networkLogin','connection'].includes(r.kind)?'blue':'mint';
  let text=[r.account,r.source,r.dest,r.detail].filter(Boolean).join(' · ')||r.channel+' · '+r.code;
  return '<button class="entry" data-'+attr+'="'+i+'"><time title="'+stamp(r.time)+' UTC">'+r.time.slice(11,19)+'</time><span class="dot '+color+'"></span><span class="fill"><h3>'+t(r.kind)+'</h3><small>'+esc(text)+'</small></span><span class="node">'+esc(r.host)+'</span></button>';
}
const head=(title,right='')=>'<div class="row head spread"><h2>'+title+'</h2>'+right+'</div>';
const more=(total,n)=>total>n?'<div class="pad">'+btn('more',t('more')+' · '+(total-n))+'</div>':'';
function eventPanel(n){
  const small=page==='overview'||page==='reports';
  return '<div class="panel">'+head(t('recent')+' · '+display.length,small?btn('timeline',t('show')+' →','flat'):'UTC')+(display.length?display.slice(0,n).map((r,i)=>entry(r,i)).join(''):emptyView())+(!small?more(display.length,n):'')+'</div>';
}
const reason=rule=>t(({sequence:'seqText',newSource:'newSourceText',burst:'burstText',suffix:'suffixText',ransom:'ransomText',cleared:'clrText',protection:'proText',threat:'threatText'})[rule]);
let priorityFirst=fileExample;
function priorityBadge(a){
  if(!a?.priority)return '';
  const {band,score}=a.priority;
  return '<span class="rank '+band+'">'+t(band)+' · '+score+'/100</span>';
}
function explain(a){
  if(!a?.priority)return '';
  if(a.fileWindow)return '<div class="priority-info">'+priorityBadge(a)+' <b>'+esc(a.r.host)+'</b><p class="muted">'+t('scoreNote')+'</p></div>';
  const p=a.priority, h=a.history;
  const why=a.rule==='sequence'?t('failed')+' × '+(a.evidence.length-1):t(a.rule);
  return '<div class="priority-info">'+priorityBadge(a)+' <b>'+why+' · '+p.points+'</b>'+
    (h?'<p>'+t('newSource')+(p.bonus?' +'+p.bonus:'')+' · '+t('baseline')+' '+h.count+' / '+h.days+' '+t('utcDays')+'</p>'+
      '<small>'+h.examples.map(r=>stamp(r.time)+' UTC · '+esc(r.source)+' #'+esc(r.record)).join(' / ')+'</small>':'')+
    '<p class="muted">'+t('scoreNote')+'</p></div>';
}
function riskSummary(){
  if(!leads.length)return '';
  const counts=Model.bands(leads);
  return '<h2>'+t('priority')+'</h2>'+metrics(Object.entries(counts))+'<p>'+t('scoreNote')+'</p>';
}
function leadLabel(a){
  if(a.fileWindow?.suffix)return t('suffix')+' · .'+esc(a.fileWindow.suffix);
  return a.rule==='sequence'?t('failed')+' × '+(a.evidence.length-1)+' → '+t('remote'):t(a.rule);
}
function fileFacts(a){
  const w=a.fileWindow;
  if(!w)return '';
  const counts=[['pathCount',w.paths],...(w.suffix?[['folderCount',w.folders],['typeCount',w.types]]:[]),
    ['sampleSize',a.evidence.length]];
  return '<div class="file-facts"><small>'+esc(a.r.channel)+' · '+t('fileWindow')+' · '+stamp(a.r.time)+' UTC</small>'+
    '<div class="file-counts">'+counts.map(([label,n])=>'<span><b>'+n+'</b>'+t(label)+'</span>').join('')+'</div></div>';
}
function leadPanel(n){
  const small=page==='overview'||page==='reports';
  const sort=priorityFirst&&page==='alerts';
  const order=leads.map((_,i)=>i);
  if(sort)order.sort((a,b)=>leads[b].priority.score-leads[a].priority.score);
  return '<div class="panel">'+head(t('leads')+' · '+leads.length,small?btn('alerts',t('show')+' →','flat'):btn('order',t(sort?'timeFirst':'priorityFirst'),'flat'))+
  (leads.length?order.slice(0,n).map(i=>({i,...leads[i]})).map(({i,rule,r,priority})=>'<button class="lead '+(priority.band==='critical'?'urgent':'')+'" data-lead="'+i+'"><div class="row spread"><h3 class="amber">'+leadLabel(leads[i])+'</h3>'+priorityBadge(leads[i])+'</div><small>'+esc(r.host)+' · '+stamp(r.time)+' UTC</small><p>'+reason(rule)+'</p></button>').join(''):emptyView('quiet'))+
  (!small?more(leads.length,n):'')+'<p class="pad muted">'+t('unknown')+'</p></div>';
}
function coverageLoss(h){
  if(!Model.hasLoss(h))return '';
  const lines=[];
  if(h.queueGap)lines.push(t('queueHistoryGap'));
  if(h.watchGap)lines.push(t('watcherHistoryGap'));
  for(const field of ['rowLimitAt','byteLimitAt']){
    if(h[field])lines.push(t(field)+' · '+esc(h[field]));
  }
  return '<div class="loss-note notice"><strong>'+t('partialHistory')+'</strong><ul>'+
    lines.map(line=>'<li>'+line+'</li>').join('')+'</ul></div>';
}
function coverage(h){
  return '<div class="panel">'+head(esc(h.host),stamp(h.at)+' UTC')+coverageLoss(h)+'<table><thead><tr>'+['check','status','events','oldest'].map(k=>'<th>'+t(k)+'</th>').join('')+'</tr></thead><tbody>'+h.checks.map(c=>{
    const state=c.status==='ok'?(c.skipped?'limited':c.count?'ok':'none'):c.status;
    return '<tr><td>'+label(c.group)+'<small>'+esc(c.channel)+'</small></td><td><span class="chip '+(state==='ok'?'good':state==='none'||state==='limited'?'warn':'bad')+'">'+t(state)+'</span></td><td>'+c.count+(c.skipped?'<small>'+t('skipped')+' '+c.skipped+'</small>':'')+'</td><td>'+stamp(c.oldest)+'</td></tr>';
  }).join('')+'</tbody></table></div>';
}
let edges=[],mapCase=null,mapAnchor=null,hopLimit=6;
function mapPanel(past){
  edges=Model.links(past);
  const cases=leads.filter(a=>a.rule==='sequence');
  const index=Math.max(0,cases.findIndex(c=>c.r===mapAnchor));
  const current=cases[index];
  if(!current||current.r!==mapAnchor)hopLimit=6;
  mapAnchor=current?.r||null;
  mapCase=current?Model.follow(past,current,cursor):null;
  const move=(offset,name)=>'<button data-mapmove="'+offset+'" '+(!cases[index+offset]?'disabled':'')+'>'+t(name)+'</button>';
  const selector=cases.length>1?'<div class="row">'+move(1,'prevCase')+'<small>'+(cases.length-index)+' / '+cases.length+'</small>'+move(-1,'nextCase')+'</div>':'';
  const route='<div class="panel">'+head(t('accessPath'),selector)+(mapCase?routePanel(mapCase):emptyView('noChain'))+'</div>';
  return route+'<div class="panel">'+head(t('rawLinks')+' · '+edges.length)+(edges.length?edges.slice(0,limit).map((v,i)=>'<button class="edge" data-edge="'+i+'"><span class="machine">'+icon('pcs')+' '+esc(v.a)+'</span><span class="link">'+esc(v.r.host)+' · ×'+v.count+'</span><span class="machine">'+icon('pcs')+' '+esc(v.b)+'</span></button>').join(''):emptyView())+more(edges.length,limit)+'</div>';
}
function noHopText(review){
  return t(review.unscopedAccount?'localNameOnly':review.anchorReused?'reuseNetwork':'noHop');
}
function routePanel(review){
  const {anchor,first,hops,failed}=review;
  const node=(key,name,value,r,what,colour)=>'<button data-mapnode="'+key+'" class="route-node '+colour+'">'+
    '<span>'+icon(what,16)+t(name)+'</span><b>'+esc(value)+'</b><small>'+stamp(r.time)+' UTC · #'+esc(r.record)+'</small></button>';
  const start=node('source','firstFailed',first.source,first,'lock','blue');
  const pc=node('login','remote',anchor.host,anchor,'pcs','mint');
  const destinations=hops.slice(0,hopLimit).map(({login},i)=>
    '<div class="branch">'+node(i,'possibleTarget',login.host,login,'pcs','amber')+
    '<button class="flat" data-pair="'+i+'">'+t('showPair')+' ↗︎</button></div>').join('');
  const caveat=review.uncertainLink?t('uncertainLink'):hops.length?t('hopNote'):noHopText(review);
  return '<div class="pad stack"><div class="row spread"><span class="break">'+esc(anchor.account)+' · '+t('failed')+' × '+failed+
    '</span>'+btn('mapReview',t('openCase'),'primary')+'</div>'+
    '<div class="route">'+start+'<i aria-hidden="true"></i>'+pc+
    (destinations?'<div class="branches">'+destinations+'</div>':'')+'</div>'+
    (hops.length>hopLimit?btn('moreHops',t('moreHops')+' · '+(hops.length-hopLimit)):'')+
    '<p class="muted">'+(hops.length?t('mapHelp')+' ':'')+caveat+'</p></div>';
}
function comparePair(hop){
  halt();
  detailRows=[hop.link,hop.login];
  modal(t('relatedRecords'),'<p class="pad">'+t('hopNote')+'</p>'+
    detailRows.map((r,i)=>entry(r,i,'evidence')).join('')+'<p class="pad muted">'+t('unknown')+'</p>');
}
function modal(title,content){
  $('detail').innerHTML='<div class="row spread"><h2>'+title+'</h2>'+btn('close',t('close'))+'</div>'+content;
  if(!$('detail').open)$('detail').showModal();
}
function showRow(r){
  selectedReview=null;
  if(r.channel==='Security'&&r.kind==='remote'&&r.code===4624){
    const lead=leads.find(a=>a.r===r)||{rule:'manual',r,evidence:[r]};
    selectedReview=Model.follow(pool,lead,cursor);
  }
  const props={UTC:r.time,pc:r.host,user:r.account,logon:r.logon,source:r.source,sourcePort:r.sourcePort,dest:r.dest,channel:r.channel,ID:r.code,record:r.record,detail:r.detail};
  modal(t(r.kind),'<dl>'+Object.entries(props).filter(([,v])=>v).map(([k,v])=>'<dt>'+t(k)+'</dt><dd>'+esc(v)+'</dd>').join('')+'</dl>'+(selectedReview?btn('follow',t('follow'),'primary'):''));

}
let selectedReview=null;
function eventContext(r){
  return [r.account,r.source,r.sourcePort?t('sourcePort')+' '+r.sourcePort:'',r.dest,r.detail,
    r.logon?t('logon')+' '+r.logon:''].filter(Boolean).join(' · ');
}
function answers(review,story){
  const {anchor,first}=review;
  const {peers,local,other,nearby}=Model.findings(review);
  const shortList=list=>list.slice(0,4).join(', ')+(list.length>4?' +'+(list.length-4):'');
  const evidence=entries=>entries.map(s=>s.r);
  function actions(entries,heading){
    if(!entries.length)return '';
    const rows=evidence(entries);
    const counts=['process','access'].map(kind=>{
      const items=rows.filter(r=>r.kind===kind);
      if(!items.length)return '';
      const item=items[0];
      return t(kind)+' × '+items.length+' · '+item.host+' · '+(item.detail||item.channel)+' #'+item.record;
    });
    return heading+' — '+counts.filter(Boolean).join(' / ');
  }
  const timing=nearby.length?anchor.host+' · '+t('timeOnly')+' — '+shortList(evidence(nearby).map(r=>t(r.kind)+' #'+r.record)):'';
  const checks=[t('askOwner')];
  if(nearby.some(s=>s.r.kind==='cleared'))checks.push(t('verifyClear'));
  if(nearby.some(s=>['protection','threat'].includes(s.r.kind)))checks.push(t('verifyProtection'));
  if([...local,...other].some(s=>s.r.kind==='access'))checks.push(t('verifyFiles'));
  if(review.candidates)checks.push(t('hopNote'));
  const parts=[
    ['howIn',[story,t('entryUnknown'),review.failed===1?t('singleAttempt'):'']],
    ['whenIn',[review.failed?t('firstFailed')+' · '+stamp(first.time)+' UTC #'+first.record:'',
      t('remote')+' · '+stamp(anchor.time)+' UTC #'+anchor.record]],
    ['whichPc',[t('remote')+' · '+anchor.host,peers.length?t('possibleHop')+' · '+shortList(peers):noHopText(review),
      review.uncertainLink?t('uncertainLink'):'']],
    ['whatDone',[actions(local,t('sameSession'))||t('noAction'),actions(other,t('peerActivity')),timing,t('unknown')]],
    ['nextAction',checks]
  ];
  return '<div class="answers">'+parts.map(([title,lines],i)=>
    '<article><h3><span>0'+(i+1)+'</span> '+t(title)+'</h3>'+
    lines.filter(Boolean).map(line=>'<p>'+esc(line)+'</p>').join('')+'</article>').join('')+'</div>';
}
function caseNotes(review,interactive){
  const {anchor,steps,first}=review;
  const fields={pc:anchor.host,ip:anchor.source,user:anchor.account,count:review.failed};
  if(lang==='ru')fields.attempts=({one:'неудачную попытку',few:'неудачные попытки',many:'неудачных попыток'})[new Intl.PluralRules('ru').select(review.failed)];
  const story=review.failed===0?[t('remote'),anchor.host,anchor.account,anchor.source].join(' · '):t('signInStory').replace(/\{(pc|ip|user|count|attempts)\}/g,(_,key)=>fields[key]);
  const hints=[!anchor.logon?t('noLogon'):'',review.missingAccount?t('missingAccount'):'',
    review.interrupted?t('stoppedTrace'):'',review.peerInterrupted?t('stoppedPeer'):'',
    review.ambiguous?t('reusedLogon'):''].filter(Boolean);
  const shown=steps.slice(0,60);
  const records=shown.map(({r,basis},i)=>{
    const tag=interactive?'button':'article';
    const color=basis==='possibleHop'||basis==='timeOnly'?'amber':'mint';
    return '<'+tag+' class="trace-step" '+(interactive?'data-evidence="'+i+'"':'')+'>'+
        '<small class="'+color+'">'+t(basis)+'</small><b>'+stamp(r.time)+' UTC · '+esc(r.host)+' · '+t(r.kind)+'</b>'+
        '<span>'+esc(eventContext(r))+'</span><small>'+esc(r.channel+' · '+r.code+' #'+r.record)+'</small></'+tag+'>';
  }).join('');
  return '<div class="story stack">'+explain(review.lead)+answers(review,story)+
    (hints.length?'<ul>'+hints.map(x=>'<li>'+x+'</li>').join('')+'</ul>':'')+
    '<h3>'+t('basis')+'</h3><p class="muted">'+t('facts')+'</p><div class="trace-items">'+records+'</div>'+
    (shown.length<steps.length?'<p>'+t('traceMore')+'</p>':'')+'</div>';
}
function latestCase(){
  const lead=leads.find(a=>a.rule==='sequence');
  const review=lead&&Model.follow(pool,lead,cursor);
  return review?'<div class="panel pad stack case-report"><h2>'+t('latestCase')+'</h2>'+caseNotes(review,false)+'</div>':'';
}
function showReview(){
  if(!selectedReview)return;
  detailRows=selectedReview.steps.map(step=>step.r);
  modal(t('incidents'),'<div class="case-actions">'+btn('saveCase',t('saveCase'))+'</div>'+caseNotes(selectedReview,true));
  $('detail').scrollTop=0;
}
function showLead(lead){
  halt();
  detailRows=lead.evidence;
  selectedReview=Model.follow(pool,lead,cursor);
  const action=selectedReview?'<div class="review-action">'+btn('follow',t('follow'),'primary')+'</div>':'';
  modal(leadLabel(lead),explain(lead)+fileFacts(lead)+'<p class="pad">'+reason(lead.rule)+'</p>'+action+'<h3>'+t('basis')+'</h3>'+detailRows.map((r,i)=>entry(r,i,'evidence')).join('')+'<p class="muted pad">'+t('unknown')+'</p>');
  $('detail').scrollTop=0;
}
function halt(){ clearInterval(playId);playId=null; }
function reset(){
  halt();mapAnchor=null;mapCase=null;hopLimit=6;cursor=null;host=kind=query='';$('query').value='';limit=60;
}
function go(k){
  halt();limit=60;
  if(k==='agents')reset();
  if(['map','alerts','coverage','files'].includes(k)){kind=query='';$('query').value='';}
  if(k==='coverage')cursor=null;
  page=k;render();window.scrollTo(0,0);
}
function switchMode(k){
  if(k!=='local'&&k!=='archive'){live=false;if(folder)send('stop');}
  mode=k;reset();go('overview');
}
function loadExample(files){
  if(mode!=='demo')return;
  fileExample=files;
  sessions.demo=files?Model.fileDemo():Model.demo();
  priorityFirst=files;
  reset();go(files?'alerts':'map');
}
function run(){
  if(!native||scan||!['local','archive'].includes(mode))return;
  scan=true;render();send('scan'+$('period').value);
}
function play(){
  if(playId){halt();render();return;}
  if(!pool.length)return;
  const first=Date.parse(pool[0].time), last=Date.parse(pool.at(-1).time);
  if(last===first)return;
  if(cursor===null)cursor=first;
  playId=setInterval(()=>{
    cursor+=Math.ceil((last-first)/80);
    if(cursor>=last){halt();cursor=null;}
    render();
  },160);
  render();
}
function addRows(s,rows){
  const result=Model.merge(s.rows,rows);
  Model.markEvictions(s.hosts,result);
  s.rows=result.rows;s.gap=s.gap||result.gap||s.hosts.some(Model.hasLoss);
}
const pendingHashes=new Map();
let hashId=0;
async function sha(text){
  if(globalThis.crypto?.subtle){
    const digest=await crypto.subtle.digest('SHA-256',new TextEncoder().encode(text));
    return Array.from(new Uint8Array(digest),b=>b.toString(16).padStart(2,'0')).join('');
  }
  if(!native)throw Error();
  return new Promise((resolve,reject)=>{
    const id=++hashId;
    const expiry=setTimeout(()=>{pendingHashes.delete(id);reject(Error());},10000);
    pendingHashes.set(id,value=>{clearTimeout(expiry);resolve(value);});
    send('hash:'+id+':'+text);
  });
}
function output(ext,text){
  if(native){send(ext+':'+text);return;}
  const url=URL.createObjectURL(new Blob([text],{type:ext==='json'?'application/json':'text/html'}));
  const a=document.createElement('a');a.download=ext==='brief'?'BlindSpot-Summary.html':ext==='html'?'BlindSpot-Technical.html':'BlindSpot.'+ext;a.href=url;a.click();
  setTimeout(()=>URL.revokeObjectURL(url),1000);
}
async function save(){
  if(mode==='demo')return;
  try{
    const payload=JSON.stringify({format:'olympus-v1',demo:false,created:new Date().toISOString(),...session()});
    const result=JSON.stringify({sha256:await sha(payload),payload});
    if(new Blob([result]).size>32*1024*1024) throw Error();
    output('json',result);
  }catch{toast(t('failedScan'));}
}
async function importFiles(files){
  if(!files.length)return;
  try{
    if(files.reduce((sum,f)=>sum+f.size,0)>32*1024*1024)throw Error();
    const data=empty(),hosts=new Map();
    for(const f of files){
      const envelope=JSON.parse(await f.text());
      if(typeof envelope.payload!=='string'||(await sha(envelope.payload))!==envelope.sha256)throw Error();
      const s=Model.parse(JSON.parse(envelope.payload));
      for(const h of s.hosts)hosts.set(h.host,Model.combineHost(hosts.get(h.host),h,true));
      if(hosts.size>1000)throw Error();
      data.hosts=[...hosts.values()];
      data.gap=data.gap||s.gap;addRows(data,s.rows);
    }
    sessions.data=data;switchMode('data');
  }catch{toast(t('bad'));}
}
const reportMark=/*REPORT_MARK*/"";
function reportShell(title,scope,body){
  const css=`
    *{box-sizing:border-box}
    body{font:15px/1.5 "Segoe UI",Arial,sans-serif;max-width:1160px;margin:32px auto;color:#162838;padding:0 24px;overflow-wrap:anywhere}
    header{display:flex;gap:12px;flex-wrap:wrap;align-items:baseline;justify-content:space-between;border-top:5px solid #087967;padding:16px 0}
    header svg{width:32px;height:32px;vertical-align:middle;margin-right:10px}header b{letter-spacing:2px}header em{font:600 12px "Segoe UI",sans-serif;color:#087967}
    h1{font-size:30px;line-height:1.25;margin:14px 0 6px;letter-spacing:-.6px}h2{font-size:20px;margin:28px 0 10px}h3{font-size:16px;margin:0}
    h1,h2,h3{break-after:avoid}p{margin:8px 0 12px}small,.muted{display:block;color:#476076}.amber{color:#974a00}
    article,td,th{padding:11px 10px;border-bottom:1px solid #d3dde4;text-align:left;vertical-align:top}th{background:#f0f5f7}
    table{width:100%;border-collapse:collapse;font-size:12px;table-layout:fixed}
    tr,article,.metrics,.notice{break-inside:avoid}
    .metrics{display:grid;grid-template-columns:repeat(auto-fit,minmax(135px,1fr));gap:10px;margin:22px 0}
    .metrics div{border:1px solid #d4e0e1;border-radius:9px;padding:14px;font-size:13px;color:#455969}
    .metrics b{display:block;color:#11695d;font-size:27px;line-height:1.2;margin-top:3px}
    .notice{border-left:3px solid #ab6117;padding:10px 14px;background:#fff6e7;margin:16px 0}
    .trace-step b,.trace-step span{display:block}.trace-step{border-left:3px solid #397a78;margin:8px 0;background:#f2f7f8}
    .answers article{padding:10px 0}.answers h3 span{color:#087967;margin-right:6px}.answers p{margin:4px 0 0}
    .rank{font-weight:700;color:#843a08}.priority-info{padding:12px;background:#f4f7fb;border-left:3px solid #087967}
    .file-counts{display:flex;flex-wrap:wrap;gap:16px}.file-counts b{margin-right:6px}
    .story ul{padding-left:22px}.story li+li{margin-top:6px}
    footer{border-top:1px solid #b6c7cf;margin-top:34px;padding:16px 0;color:#526876;font-size:13px}
    @media print{body{margin:0;padding:0}table{font-size:9px}th,td{padding:5px}.metrics div{padding:8px}}
  `;
  const now=stamp(new Date().toISOString())+' UTC';
  const head='<!doctype html><html lang="'+lang+'"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">'+
    '<meta http-equiv="Content-Security-Policy" content="default-src \'none\';style-src \'unsafe-inline\';base-uri \'none\';form-action \'none\'">'+
    '<title>BLINDSPOT · '+title+'</title><style>'+css+'</style></head>';
  return head+'<body><header><b>'+reportMark+'BLINDSPOT &nbsp; <em>OLYMPUS</em></b><small>'+now+'</small></header>'+
    '<h1>'+title+'</h1><div class="muted">'+scope+'</div>'+body+'<footer>'+t('unknown')+'</footer></body></html>';
}
function metrics(pairs){
  return '<div class="metrics">'+pairs.map(([label,n])=>'<div>'+t(label)+'<b>'+n+'</b></div>').join('')+'</div>';
}
// Report the receiver's current state independently of the history window.
// The brief path must never reuse HTML containing a name or timestamp.
function deliverySection(detail){
  if(mode!=='local'||cursor!==null||!team.address)return '';
  const devices=team.devices.filter(d=>!host||d.label===host);
  if(!devices.length)return '';
  const counts={online:0,stale:0,waiting:0};
  const rows=devices.map(device=>{
    const status=agentStatus(device);
    counts[status]++;
    if(!detail)return '';
    const prior=!device.last&&device.previous&&team.keep&&!team.blocked;
    const date=prior?stamp(device.previous)+' · '+t('priorReceipt'):stamp(device.last);
    const a=device.audit;
    const recovery=a?.retry&&a.retriedAt&&device.last?
      (a.retry.prior?a.retry.included+' / '+a.retry.prior:t('checksOnly'))+' · '+stamp(a.retriedAt):'—';
    return '<tr>'+[device.label,t(status),date,recovery].map(value=>'<td>'+esc(value)+'</td>').join('')+'</tr>';
  });
  const warnings=[counts.stale||counts.waiting?t('deliveryAdvice'):'',
    addressMissing()?t('addressMissing'):'',team.timesFailed?t('receiptWarning'):''].filter(Boolean);
  return '<section class="delivery-status"><h2>'+t('deliveryNow')+'</h2><p>'+t('deliveryScope')+'</p>'+
    metrics([['online',counts.online],['stale',counts.stale],['waiting',counts.waiting]])+
    (warnings.length?'<p class="notice">'+warnings.join(' ')+'</p>':'')+
    (detail?'<table><thead><tr>'+['teamLabel','status','lastSeen','lastRetry'].map((k,i)=>
      '<th>'+t(k)+(i>=2?' UTC':'')+'</th>').join('')+'</tr></thead><tbody>'+rows.join('')+'</tbody></table>':'')+
    '</section>';
}
function briefReport(){
  const selected=session().hosts.filter(h=>!host||h.host===host);
  const rows=pool.filter(r=>cursor===null||Date.parse(r.time)<=cursor);
  const data=Model.brief(selected,rows,leads);
  // Only include fixed UI phrases and aggregate numbers. Never reuse a DOM
  // fragment, a host label, a query, a lead title or a technical event here.
  const scope=[t(mode),cursor===null?t('allRecorded'):stamp(new Date(cursor).toISOString())+' UTC'].join(' · ');
  const coverage=metrics([['unavailableChecks',data.unavailable],['limited',data.limited],
    ['emptyChecks',data.empty],['noAudit',data.missingChecks],['affectedByGaps',data.affectedByGaps]]);
  const actions=data.rules.map(({rule,count,hosts})=>'<article><h3>'+t(rule==='sequence'?'loginAfter':rule)+'</h3>'+
    '<small>'+t('leads')+' · '+count+' &nbsp; '+t('pcs')+' · '+hosts+'</small><p>'+reason(rule)+'</p></article>').join('');
  const flags=[mode==='archive'?t('archiveOnly'):'',mode==='demo'?t('sim'):mode==='data'?t('imported'):'',session().gap?t('gap'):'',
    mode==='local'&&historyProblem?t('historyFailure'):''].filter(Boolean);
  const out=reportShell(t('briefTitle'),scope,'<p>'+t('briefPolicy')+'</p>'+
    (flags.length?'<div class="notice">'+flags.join(' ')+'</div>':'')+
    metrics([['pcs',data.machines],['events',data.events],['leads',data.leads],['flagged',data.flagged]])+
    riskSummary()+deliverySection(false)+'<h2>'+t('nextCheck')+'</h2>'+(actions||'<p>'+(data.events?t('quiet'):t('insufficient'))+'</p>')+
    '<h2>'+t('coverage')+'</h2><p>'+t('auditScope')+'</p>'+coverage+
    (data.unavailable+data.limited+data.missingChecks>0?'<p>'+t('auditAdvice')+'</p>':''));
  output('brief',out);
}
function report(){
  const selected=session().hosts.filter(h=>!host||h.host===host);
  const scope=[t(mode),host||t('all'),kind?t(kind):t('any'),query,
    cursor===null?t('allRecorded'):new Date(cursor).toISOString()].filter(Boolean).map(esc).join(' · ');
  const body=($('banner').textContent?'<div class="notice">'+esc($('banner').textContent)+'</div>':'')+
    metrics([['pcs',selected.length],['inTable',display.length],['leads',leads.length]])+
    riskSummary()+deliverySection(true)+latestCase()+'<h2>'+t('leads')+' · '+leads.length+'</h2><p>'+t('context')+'</p>'+
    (leads.length?leads.map(a=>'<article><b>'+stamp(a.r.time)+' UTC · '+esc(a.r.host)+' · '+leadLabel(a)+'</b><br>'+priorityBadge(a)+' · '+reason(a.rule)+fileFacts(a)+'<small>'+a.evidence.map(r=>esc(r.channel+' #'+r.record)).join(', ')+'</small></article>').join(''):t('quiet'))+
    '<h2>'+t('coverage')+'</h2><p>'+t('coverageText')+'</p>'+selected.map(coverage).join('')+
    '<h2>'+t('events')+' · '+display.length+'</h2><table><thead><tr>'+['UTC','pc','events','user','logon','source','sourcePort','dest','detail','channel'].map(k=>'<th>'+t(k)+'</th>').join('')+'</tr></thead><tbody>'+
    display.map(r=>'<tr>'+[stamp(r.time),r.host,t(r.kind),r.account,r.logon,r.source,r.sourcePort,r.dest,r.detail,r.channel+' '+r.code+' #'+r.record].map(v=>'<td>'+esc(v)+'</td>').join('')+'</tr>').join('')+'</tbody></table>';
  output('html',reportShell(t('technicalTitle'),scope,body));
}
document.addEventListener('click',e=>{
  const b=e.target.closest('button');if(!b)return;
  const d=b.dataset;
  if(page==='map'&&mapCase){
    if('mapmove' in d){
      halt();
      const cases=leads.filter(a=>a.rule==='sequence');
      const next=cases[cases.findIndex(a=>a.r===mapAnchor)+Number(d.mapmove)];
      if(next){mapAnchor=next.r;hopLimit=6;render();}
      return;
    }
    if('pair' in d)return comparePair(mapCase.hops[d.pair]);
    if('mapnode' in d){
      halt();
      return showRow(d.mapnode==='login'?mapCase.anchor:d.mapnode==='source'?mapCase.first:mapCase.hops[d.mapnode].login);
    }
    if(d.action==='mapReview'){halt();selectedReview=mapCase;return showReview();}
    if(d.action==='moreHops'){halt();hopLimit+=12;return render();}
  }
  if(d.action?.startsWith('archive'))return archiveAction(d.action);
  if(d.audit||d.peer||d.remove||['notifyToggle','listen','stopReceiver','refresh','invite','retryHistory','remember','forget','tray','trayWatch'].includes(d.action))return teamAction(d);
  if('row' in d)return showRow(display[d.row]);
  if('lead' in d)return showLead(leads[d.lead]);
  if('edge' in d)return showRow(edges[d.edge].r);
  if('evidence' in d)return showRow(detailRows[d.evidence]);
  switch(d.action){
    case 'fileExample':loadExample(!fileExample);break;
    case 'order':priorityFirst=!priorityFirst;render();break;
    case 'saveCase':
      if(selectedReview){
        const scope=[t(mode),t('technicalTitle'),t('through')+' '+selectedReview.end].map(esc).join(' · ');
        const flags=$('banner').textContent;
        output('html',reportShell(t('incidents'),scope,(flags?'<p class="notice">'+esc(flags)+'</p>':'')+
          '<p>'+t('casePrivacy')+'</p>'+caseNotes(selectedReview,false)));
      }
      break;
    case 'follow':showReview();break;
    case 'play':play();break;
    case 'end':halt();cursor=null;render();break;
    case 'more':limit+=100;render();break;
    case 'watch':send('watch');break;
    case 'unwatch':send('stop');break;
    case 'close':$('detail').close();break;
    case 'save':save();break;
    case 'brief':briefReport();break;
    case 'report':report();break;
    case 'print':if(native)send('print');else window.print();break;
    default:if(d.action)go(d.action);
  }
});
$('switch').onclick=()=>switchMode(mode==='local'||!native?'demo':'local');
if(publicDemo){
  $('tour').onclick=()=>{
    loadExample(false);
    if(mapCase){selectedReview=mapCase;showReview();}
  };
}else{
  $('open').onclick=()=>$('input').click();
  $('input').onchange=e=>{const files=Array.from(e.target.files);e.target.value='';importFiles(files);};
}
$('scan').onclick=run;
$('live').onclick=()=>{live=!live;if(live)run();render();};
$('period').onchange=run;
$('lang').onchange=e=>{lang=e.target.value;render();};
$('host').onchange=e=>{halt();host=e.target.value;cursor=null;limit=60;render();};
$('kind').onchange=e=>{kind=e.target.value;limit=60;render();};
$('query').oninput=e=>{query=e.target.value;limit=60;render();};
$('clear').onclick=()=>{reset();render();};
native?.addEventListener('message',({data:m})=>{
  if(m.type==='releaseStatus'){
    releaseTag=typeof m.tag==='string'?m.tag:'';
    releaseState=releaseTag?'releaseFound':m.tag===''?'releaseSame':'releaseFailed';
    renderRelease();return;
  }
  const s=sessions.local;
  try{
    if(handleArchive(m)||handleTeam(m))return;
    if(m.type==='hash'){pendingHashes.get(m.id)?.(m.value);pendingHashes.delete(m.id);return;}
    if(m.type==='scan'||m.type==='remote'){
      const remote=m.type==='remote';
      if(!remote)scan=false;
      const frames=remote&&Array.isArray(m.batch)?m.batch:[m];
      const validated=[],incoming=[];
      for(const frame of frames){
        try{
          const machine=Model.snapshot(frame.snapshot);
          const records=frame.snapshot.rows.map(Model.normalize);
          if(records.some(r=>r.host!==machine.host))throw Error();
          validated.push({machine,receipt:frame.receipt,gap:!!frame.snapshot.gap});
          incoming.push(...records);
        }catch{
          if(!remote)throw Error();
          send('reject:'+frame.receipt);
        }
      }
      if(!validated.length)return;
      for(const {machine,gap} of validated){
        if(remote&&gap)machine.queueGap=true;
        const previous=s.hosts.find(h=>h.host===machine.host);
        const current=Model.combineHost(previous,machine);
        const other=s.hosts.filter(h=>h.host!==machine.host);
        s.hosts=remote?[...other,current]:[current,...other];
        s.gap=s.gap||gap;
      }
      addRows(s,incoming);
      publishCounts();
      persist(remote?validated.map(v=>v.receipt).join(','):null);
    }else if(m.type==='files'){
      const records=m.rows.map(Model.normalize);
      const name=m.host||records[0]?.host;
      if(name){
        if(records.some(r=>r.host!==name))throw Error();
        let local=s.hosts.find(h=>h.host===name);
        if(!local){
          local=Model.snapshot({host:name,at:new Date().toISOString(),checks:[]});
          s.hosts.unshift(local);
        }
        if(m.gap)local.watchGap=true;
      }
      addRows(s,records);
      s.gap=s.gap||!!m.gap;publishCounts();persist();
    }else if(m.type==='folder'){folder=m.path;}
    else if(m.type==='saved'){toast(t('saved'));return;}
    else if(m.type==='error'){scan=false;toast(t('failedScan'));}
  }catch{
    if(m.type==='remote')for(const frame of m.batch||[m])send('reject:'+frame.receipt);
    if(m.type==='scan')scan=false;
    toast(t('failedScan'));
  }
  if(mode==='local')render();
});
setInterval(()=>{if(live&&['local','archive'].includes(mode))run();},30000);
render();
if(native){send('team:init');run();}
