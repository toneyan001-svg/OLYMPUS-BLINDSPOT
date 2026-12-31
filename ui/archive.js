'use strict';
let archive={days:0,rows:0},archiveDays=7,archiveFrom='',archiveMinutes=60;
let archiveProblem=false,archiveLoading=false,archiveRange='';
function archivePanel(){
  if(!team.keep)return '';
  const active=archive.days>0;
  const pick=(values,current,id,name)=>'<select id="'+id+'" aria-label="'+t(name)+'">'+values.map(v=>
    '<option value="'+v+'" '+(v===current?'selected':'')+'>'+v+'</option>').join('')+'</select>';
  const at=archiveFrom||(archive.last||'').slice(0,13)+':00';
  const summary=active?'<div class="row"><b>'+t('events')+' · '+archive.rows.toLocaleString(lang)+'</b>'+
    '<small>'+Math.ceil(archive.bytes/1048576)+' MiB</small>'+
    (archive.rows?'<small>'+stamp(archive.first)+' — '+stamp(archive.last)+' UTC</small>':'')+'</div>':'';
  const read=active&&archive.rows?'<div class="row"><label>UTC <input id="archive-from" type="datetime-local" value="'+esc(at)+'"></label>'+
    '<label>'+t('minutes')+' '+pick([1,5,15,60,360,1440],archiveMinutes,'archive-minutes','minutes')+'</label>'+
    btn('archiveRead',t(archiveLoading?'wait':'openWindow'),'primary')+'</div>':'';
  return '<div class="panel pad stack" id="archive-panel">'+
    '<div class="row spread"><h2>'+t('archive')+' · SQLite</h2><span class="chip '+(active?'good':'')+'">'+
    (active?archive.days+' '+t('utcDays'):t('archiveOff'))+'</span></div><p class="muted">'+t('archiveHelp')+'</p>'+
    (archiveProblem||archive.trimmed?'<p class="amber">'+t('archivePartial')+'</p>':'')+summary+read+
    '<div class="row"><label>'+t('utcDays')+' '+pick([1,7,30],archiveDays,'archive-days','utcDays')+'</label>'+
    btn('archiveKeep',t(active?'setDays':'enableArchive'))+
    (active||archiveProblem?btn('archiveErase',t('forget')):'')+'</div></div>';
}
document.addEventListener('input',e=>{
  if(e.target.id==='archive-from')archiveFrom=e.target.value;
  if(e.target.id==='archive-minutes')archiveMinutes=Number(e.target.value);
  if(e.target.id==='archive-days')archiveDays=Number(e.target.value);
});
function archiveAction(action){
  if(!native||mode!=='local'||!team.keep)return;
  if(action==='archiveKeep'){
    if(archiveDays<archive.days&&!confirm(t('shortenHistory')))return;
    send('archive:keep:'+archiveDays);
  }else if(action==='archiveErase'){
    if(confirm(t('eraseArchive')))send('archive:erase');
  }else if(action==='archiveRead'&&!archiveLoading){
    const value=$('archive-from').value;
    const start=Date.parse(value+'Z');
    if(!value||!Number.isFinite(start)||start<0)return toast(t('badRange'));
    archiveLoading=true;
    send('archive:read:'+start+':'+archiveMinutes);
    render();
  }
}
function handleArchive(m){
  if(m.type==='archive'){
    if(m.days!==archive.days)archiveDays=m.days||7;
    archive=m;
    if(!m.days){
      sessions.archive=empty();archiveFrom=archiveRange='';archiveProblem=false;archiveLoading=false;
    }
    if(mode==='local'&&page==='agents'&&!document.activeElement?.matches('#archive-panel input, #archive-panel select'))render();
  }else if(m.type==='archiveError'){
    archiveLoading=false;archiveProblem=true;
    toast(t('archivePartial'));
    if(mode==='local')render();
  }else if(m.type==='archiveWindow'){
    archiveLoading=false;
    if(!team.keep||!archive.days||mode!=='local'||page!=='agents')return true;
    if(m.wide||!m.rows.length){render();toast(t(m.wide?'narrowWindow':'empty'));return true;}
    const rows=m.rows.map(Model.normalize);
    const merged=Model.merge([],rows);
    if(merged.gap){render();toast(t('narrowWindow'));return true;}
    const hosts=new Map();
    for(const r of merged.rows)hosts.set(r.host,{host:r.host,at:r.time,checks:[]});
    sessions.archive={rows:merged.rows,hosts:[...hosts.values()],gap:!!m.trimmed||archiveProblem};
    archiveRange=stamp(new Date(m.start).toISOString())+' — '+stamp(new Date(m.end).toISOString())+' UTC';
    switchMode('archive');
  }else return false;
  return true;
}
