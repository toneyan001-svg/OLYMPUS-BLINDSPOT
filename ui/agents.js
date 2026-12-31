'use strict';
let team={address:'',devices:[],pin:'',ips:[],keep:false};
let selectedIp='',draft='',historyProblem=false;
function agentStatus(device){
  if(!device.last)return 'waiting';
  const age=Date.now()-Date.parse(device.last);
  return age>=0&&age<95000?'online':'stale';
}
function auditStatus(device){
  const a=device.audit;
  if(!a||!device.last)return '—';
  const flags=[];
  if(a.gap)flags.push(t('batchGap'));
  const h=sessions.local.hosts.find(h=>h.host===device.label);
  if(h&&Model.hasLoss(h)&&(!a.gap||h.rowLimitAt||h.byteLimitAt||h.watchGap))
    flags.push(t('partialHistory'));
  if(a.unavailable)flags.push(t('unavailableChecks')+' · '+a.unavailable);
  if(a.limited)flags.push(t('limited')+' · '+a.limited);
  if(a.empty)flags.push(t('emptyChecks')+' · '+a.empty);
  if(Math.abs(Date.parse(device.last)-Date.parse(a.scanned))>120000)flags.push(t('auditDelay'));
  const recovery=a.retry&&a.retriedAt?'<small class="queue-receipt">'+esc(t('lastRetry'))+' · '+
    (a.retry.prior?esc(a.retry.included)+' / '+esc(a.retry.prior):esc(t('checksOnly')))+
    '<br>'+esc(stamp(a.retriedAt))+' UTC</small>':'';
  return '<button class="flat" data-audit="'+esc(device.label)+'">'+t('events')+' · '+a.rows+'</button>'+
    flags.map(text=>'<small class="amber">'+esc(text)+'</small>').join('')+recovery;
}
const addressMissing=()=>!!team.address&&!team.ips.includes(team.address);
function renderTeamStatus(){
  const badge=$('health');
  badge.hidden=mode!=='local'||!team.address;
  if(badge.hidden)return;
  const online=team.devices.filter(d=>agentStatus(d)==='online').length;
  const stale=team.devices.filter(d=>agentStatus(d)==='stale').length;
  const missing=addressMissing();
  badge.textContent=missing?t('addressMissing'):t('online')+' '+online+' / '+team.devices.length+
    (stale?' · '+t('stale')+' '+stale:'');
  badge.className='chip '+(missing||stale?'bad':online&&online===team.devices.length?'good':'');
  badge.title=missing?t('rebindHelp'):t('agentNote');
  $('offline').innerHTML=icon('lock')+t(missing?'addressMissing':'receiving');
}
let countsOn=false,lastCounts='';
function publishCounts(start=false){
  if(!native||(!countsOn&&!start))return;
  const {high,critical}=Model.bands(Model.investigate(sessions.local.rows));
  const key=high+':'+critical;
  if(start||key!==lastCounts){
    lastCounts=key;
    send('counts:'+(start?'on:':'update:')+key);
  }
}
function agentPanel(){
  const active=!!team.address,missing=addressMissing();
  const machine=active?'<span class="chip '+(missing?'bad':'good')+'">'+esc(team.address)+':47731</span>':
    team.ips.length?'<select aria-label="IP" id="team-ip">'+team.ips.map(ip=>'<option '+(ip===selectedIp?'selected':'')+'>'+esc(ip)+'</option>').join('')+'</select>':'';
  const title=t(missing?'addressMissing':active?'receiving':'stopped');
  const start=active?btn('stopReceiver',t('teamStop')):team.ips.length?btn('listen',t('teamStart'),'primary'):'';
  const first='<div class="panel pad stack"><div class="row spread"><h2>'+t('mainPc')+'</h2><span class="chip '+(missing?'bad':active?'good':'')+'">'+title+'</span></div><p class="muted">'+t(missing?'rebindHelp':team.ips.length?'selectIP':'noIP')+'</p><div class="row">'+machine+start+btn('refresh',t('refresh'))+btn('tray',t('toTray'))+(active?btn('trayWatch',t('toTrayWatch')):'')+'</div>'+
    (active?'<div class="muted break">TLS · SHA-256 &nbsp; <code>'+esc(team.pin)+'</code></div>':'')+'</div>';
  const invite=active&&!missing?'<div class="panel pad stack"><h2>'+t('invite')+'</h2><p class="muted">'+t('inviteText')+'</p><div class="row"><input id="team-label" autocomplete="off" maxlength="32" placeholder="PC-01" aria-label="'+t('teamLabel')+'" value="'+esc(draft)+'">'+btn('invite',t('invite'),'primary')+'</div><p class="muted">'+t('instructions')+'</p></div>':'';
  const counts={online:0,stale:0,waiting:0};
  const list=team.devices.map(device=>{
    const status=agentStatus(device),name=esc(device.label);
    counts[status]++;
    const historyOnly=!device.last&&device.previous&&team.keep;
    const received=historyOnly?esc(stamp(device.previous))+'<small class="saved-receipt">'+t('priorReceipt')+'</small>':esc(stamp(device.last));
    return '<tr><td><button class="flat" data-peer="'+name+'">'+name+'</button></td><td><span class="chip '+(status==='online'?'good':status==='stale'?'bad':'')+'">'+t(status)+'</span></td><td>'+received+'</td><td>'+auditStatus(device)+'</td><td><button data-remove="'+name+'">'+t('revoke')+'</button></td></tr>';
  }).join('');
  const overview='<div class="agent-summary row">'+['online','stale','waiting'].map(k=>
    '<span class="'+(k==='online'?'mint':k==='stale'&&counts.stale?'red':'muted')+'">'+t(k)+' <b>'+counts[k]+'</b></span>').join('')+'</div>';
  const devices=active?'<div class="panel">'+head(t('agents')+' · '+team.devices.length,'TCP 47731')+(list?overview+'<table class="agent-list"><thead><tr><th>'+t('teamLabel')+'</th><th>'+t('status')+'</th><th>'+t('lastSeen')+' UTC</th><th>'+t('lastBatch')+'</th><th></th></tr></thead><tbody>'+list+'</tbody></table><p class="muted pad">'+t('agentNote')+'</p>':emptyView('noPeers'))+'</div>':'';
  const warning=historyProblem?'<p class="amber">'+t(team.blocked?'historyBlocked':'historyFailure')+'</p>'+
    (team.blocked?'':btn('retryHistory',t('retryHistory'))):'';
  const receiptWarning=team.timesFailed?'<p class="amber">'+t('receiptWarning')+'</p>':'';
  const history='<div class="panel pad stack"><div class="row spread"><h2>'+t('history')+'</h2><span class="chip '+(team.keep?'good':'')+'">'+t(team.keep?'savedOn':'localOnly')+'</span></div><p class="muted">'+t('keepText')+'</p>'+warning+receiptWarning+btn(team.keep?'forget':'remember',t(team.keep?'forget':'remember'))+'</div>';
  return first+(team.devices.length?devices+invite:invite+devices)+history+archivePanel()+
    '<div class="panel pad stack"><h2>'+t('notifyTitle')+'</h2><p class="muted">'+t('notifyHelp')+'</p>'+
    btn('notifyToggle',t(countsOn?'stopCounts':'startCounts'))+'</div>';
}
function persist(receipt){
  if(receipt && historyProblem && team.keep) {
    for(const id of receipt.split(','))send('reject:'+id);
    return;
  }
  const canSave=team.keep&&!historyProblem&&sessions.local.hosts.length;
  const history=canSave?JSON.stringify({format:'olympus-v1',demo:false,...sessions.local}):'';
  if(receipt)send('receipt:'+receipt+':'+history);
  else if(canSave)send('store:'+history);
}
function handleTeam(msg){
  if(msg.type==='counts'){
    countsOn=msg.enabled;
    if(msg.failed)toast(t('teamFailure'));
  }else if(msg.type==='team'){
    const justEnabled=msg.keep&&!team.keep;
    team=msg;
    if(!team.keep)historyProblem=false;
    if(team.blocked)historyProblem=true;
    if(justEnabled)persist();
    if(team.devices.some(d=>d.label===draft))draft='';
    if(!team.ips.includes(selectedIp))selectedIp=team.ips[0]||'';
  }else if(msg.type==='restore'){
    try{sessions.local=Model.parse(JSON.parse(msg.payload));}
    catch{historyProblem=true;send('team:invalid');}
  }else if(msg.type==='historyFailure')historyProblem=true;
  else if(msg.type==='historyResumed'){historyProblem=false;persist();}
  else if(msg.type==='teamFailure'){toast(t('teamFailure'));return true;}
  else return false;
  if(mode==='local')render();
  return true;
}
function teamAction(d){
  if(!native||mode!=='local')return;
  if(d.remove && window.confirm(t('revokeText')))send('team:remove:'+d.remove);
  if(d.audit){
    reset();host=d.audit;go('coverage');return;
  }
  if(d.peer){
    if(!session().hosts.some(h=>h.host===d.peer)){toast(t('waiting'));return;}
    reset();host=d.peer;go('overview');
  }
  switch(d.action){
    case 'notifyToggle':if(countsOn)send('counts:off');else publishCounts(true);break;
    case 'listen':send('team:on:'+$('team-ip').value);break;
    case 'stopReceiver':send('team:off');break;
    case 'invite':
      if(!/^[A-Za-z0-9][A-Za-z0-9_-]{0,31}$/.test(draft)||team.devices.some(d=>d.label.toLowerCase()===draft.toLowerCase())){toast(t('invalidAgent'));break;}
      send('team:add:'+draft);break;
    case 'remember':send('team:remember');break;
    case 'forget':if(window.confirm(t('forgetText')))send('team:forget');break;
    case 'retryHistory':send('team:retry');break;
    case 'refresh':send('team:refresh');break;
    case 'tray':send(lang==='ru'?'team:hide':'team:hide:'+lang);break;
    case 'trayWatch':if(team.address)send('team:watch:'+lang);break;
  }
}
document.addEventListener('input',e=>{if(e.target.id==='team-label')draft=e.target.value;});
document.addEventListener('change',e=>{if(e.target.id==='team-ip')selectedIp=e.target.value;});
setInterval(()=>{renderTeamStatus();if(page==='agents'&&!$('detail').open&&document.activeElement?.tagName!=='SELECT')render();},15000);
