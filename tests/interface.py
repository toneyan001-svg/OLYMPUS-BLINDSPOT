"""Run after bundling. Set CHROMIUM to use an existing browser binary."""
import hashlib
import json
import os
from pathlib import Path
from playwright.sync_api import sync_playwright

viewer=(Path(__file__).resolve().parents[1]/'build/app/Viewer.html').resolve()
def envelope(name):
    payload=json.dumps(dict(format='olympus-v1',demo=False,hosts=[
        dict(host=name,at="2026-01-01T03:55:00Z",checks=[])],rows=[
            dict(kind="file",code=11,account="sample",host=name,time="2026-01-01T03:55:00Z",
                 channel="Sysmon",record="20",source="",dest="",detail='<img src=x onerror=alert(1)>')
        ]))
    return dict(name='test.json',mimeType='application/json',buffer=json.dumps(dict(
        payload=payload,sha256=hashlib.sha256(payload.encode()).hexdigest())).encode())

with sync_playwright() as p:
    browser=p.chromium.launch(executable_path=os.getenv('CHROMIUM'))
    errors=[]
    page=browser.new_page(viewport={'width':1350,'height':840})
    page.on('pageerror',lambda e:errors.append(str(e)))
    page.on('request',lambda q:errors.append(q.url) if q.url.startswith('http') else None)
    page.goto(viewer.as_uri())
    el=page.locator
    assert el('.brand small').inner_text()=='OLYMPUS'
    assert 'OLYMPUS' not in el('.foot').inner_text()
    assert 'OLYMPUS.AM' not in el('body').inner_text()
    assert el('#stats strong').all_inner_texts()[:3]==['2','54','2']
    assert '85/100' in el('.lead .rank').last.inner_text()
    el('nav [data-action=alerts]').click()
    el('[data-action=order]').click()
    assert '85/100' in el('.lead .rank').first.inner_text()
    el('.lead').first.click()
    assert el('dialog .entry').count()==48
    el('[data-action=close]').click()
    el('[data-action=order]').click()
    el('nav [data-action=overview]').click()
    el('.lead').last.click()
    assert el('dialog .entry').count()==48
    el('dialog .entry').last.click()
    assert '192.0.2.10' in el('dialog').inner_text()
    el('[data-action=close]').click()
    for locale in ('ru','hy','en'):
        el('#lang').select_option(locale)
        el('.lead').last.click()
        el('[data-action=follow]').click()
        assert el('dialog .trace-step').count()==6
        assert el('dialog .trace-step .amber').count()==2
        assert 'PC-03' in el('dialog').inner_text() and 'SERVER-01' in el('dialog').inner_text()
        assert page.evaluate("document.querySelector('dialog').textContent.includes(t('hopNote'))")
        # Exercise both the interactive dialog and printable case notes.
        assert page.evaluate("""()=>{
          const sample=Model.demo(),anchor=sample.rows[47],other=sample.rows[51];
          const stop={...sample.rows[0],kind:'stop',code:6006,channel:'System',
            host:other.host,time:'2026-01-01T03:54:00.000Z'};
          const rows=Model.merge(sample.rows,[stop]).rows;
          const lead=Model.investigate(rows).find(a=>a.rule==='sequence');
          const review=Model.follow(rows,lead);
          const early=Model.follow(rows,lead,Date.parse(stop.time)-1);
          const blank={...anchor,account:' - '};
          const manual=Model.follow([blank,{...sample.rows[48],account:' - '}],
            {r:blank,rule:'manual',evidence:[blank]});
          return [false,true].every(interactive=>{
            const actual=caseNotes(review,interactive);
            const unknown=caseNotes(manual,interactive);
            return actual.includes(t('stoppedPeer'))&&!actual.includes('budget.xlsx')&&
              !caseNotes(early,interactive).includes(t('stoppedPeer'))&&
              unknown.includes(t('missingAccount'))&&!unknown.includes('viewer.exe')&&
              !unknown.includes('undefined');
          });
        }""")
        # Scope and ID reuse must be visible on the map and in both note formats.
        assert page.evaluate("""()=>{
          const data=Model.demo();
          const local=data.rows.map(r=>({...r,account:'demo-user'}));
          const again={...data.rows[47],kind:'login',record:'99003',time:data.rows[50].time};
          const reused=Model.merge(data.rows,[again]).rows;
          return [[local,'localNameOnly'],[reused,'reuseNetwork']].every(([rows,key])=>{
            const lead=Model.investigate(rows).find(a=>a.rule==='sequence');
            const review=Model.follow(rows,lead);
            const views=[routePanel(review),caseNotes(review,true),caseNotes(review,false)];
            return t(key)&&t(key)!==key&&views.every(v=>v.includes(t(key))&&!v.includes('SERVER-01')&&
              !v.includes('budget.xlsx')&&!v.includes('undefined'))&&
              views.slice(1).every(v=>v.includes('viewer.exe'));
          });
        }""")
        # A second local sign-in must suppress subsequent attribution on disk
        # as well as in the review dialog, in each translation.
        assert page.evaluate("""()=>{
          const data=Model.demo();
          const again={...data.rows[51],kind:'login',record:'92001',time:'2026-01-01T03:54:00.000Z'};
          const rows=Model.merge(data.rows,[again]).rows;
          const review=Model.follow(rows,Model.investigate(rows).find(a=>a.rule==='sequence'));
          return [false,true].every(dialog=>{
            const notes=caseNotes(review,dialog);
            return notes.includes(t('reusedLogon'))&&!notes.includes('budget.xlsx')&&notes.includes('viewer.exe');
          });
        }""")
        assert page.evaluate("""()=>{
          const demo=Model.demo();
          const rows=Model.merge([demo.rows[0],...demo.rows.slice(47)],
            [{...demo.rows[51],record:'99999',host:'SECOND'}]).rows;
          const review=Model.follow(rows,Model.investigate(rows).find(a=>a.rule==='sequence'));
          const html=caseNotes(review,false);
          return html.includes(t('singleAttempt'))&&html.includes(t('uncertainLink'))&&!html.includes('budget.xlsx');
        }""")
        with page.expect_download() as casefile:el('dialog [data-action=saveCase]').click()
        case=Path(casefile.value.path()).read_text(encoding='utf-8')
        assert 'viewBox="0 0 128 128"' in case and '#FF2338' in case
        assert '<em>OLYMPUS</em>' in case and 'OLYMPUS.AM' not in case
        assert '85/100' in case and 'budget.xlsx' in case and '<button' not in case and '<script' not in case
        el('dialog .trace-step').last.click()
        assert '0xb05' in el('dialog').inner_text() and '4663' in el('dialog').inner_text()
        el('[data-action=close]').click()
    el('#seek').evaluate("(e)=>{e.value=Date.parse('2026-01-01T03:45:00Z');e.dispatchEvent(new Event('input'));e.dispatchEvent(new Event('change'))}")
    assert el('#stats strong').all_inner_texts()[1:3]==['48','1']
    # A host filter is not a request to jump from the replay to the present.
    el('#host').select_option('PC-03')
    assert page.evaluate("cursor===Date.parse('2026-01-01T03:45:00Z') && display.every(r=>Date.parse(r.time)<=cursor)")
    el('#host').select_option('')
    assert el('#stats strong').all_inner_texts()[1:3]==['48','1']
    el('nav [data-action=reports]').click()
    assert el('.case-report .trace-step').count()==1
    with page.expect_download() as cutoff:el('[data-action=report]').click()
    early=Path(cutoff.value.path()).read_text(encoding='utf-8')
    assert 'class="answers"' in early and 'SERVER-01 · Доступ' not in early
    assert '0xa01' in early and '0xb05' not in early and 'budget.xlsx' not in early
    el('[data-action=end]').click()
    assert el('.case-report .trace-step').count()==6
    with page.expect_download() as complete:el('[data-action=report]').click()
    assert complete.value.suggested_filename=='BlindSpot-Technical.html'
    html=Path(complete.value.path()).read_text(encoding='utf-8')
    assert '<em>OLYMPUS</em>' in html and 'OLYMPUS.AM' not in html
    assert 'class="answers"' in html and page.evaluate("t('verifyFiles')") in html
    assert '0xb05' in html and 'budget.xlsx' in html and '53128' in html
    assert 'Content-Security-Policy' in html and '<script' not in html and '<button' not in html
    assert 'possibleHop' not in html and page.evaluate("t('hopNote')") in html
    # The brief report is built from aggregates only. Verify the downloaded
    # bytes rather than just the visible text (including active filters).
    el('#host').select_option('PC-03')
    el('#query').fill('PRIVATE_SEARCH_STRING')
    for locale in ('ru','hy','en'):
        el('#lang').select_option(locale)
        with page.expect_download() as summary:el('[data-action=brief]').click()
        assert summary.value.suggested_filename=='BlindSpot-Summary.html'
        brief=Path(summary.value.path()).read_text(encoding='utf-8')
        assert '<em>OLYMPUS</em>' in brief and 'OLYMPUS.AM' not in brief
        assert page.evaluate("t('briefTitle')") in brief and page.evaluate("t('loginAfter')") in brief
        assert '<b>51</b>' in brief and '<b>2</b>' in brief
        assert '<script' not in brief and '<button' not in brief and 'Content-Security-Policy' in brief
        for private in ('PRIVATE_SEARCH_STRING','PC-03','SERVER-01','demo-user','192.0.2.10','viewer.exe',
                        'budget.xlsx','53128','0xa01','0xb05','#2101','2026-01-01 03:45:00 UTC'):
            assert private not in brief,private
    el('#query').fill('')
    el('#host').select_option('PC-03')
    assert el('.case-report .trace-step').count()==3
    el('#host').select_option('')
    for locale in ('hy','en','ru'):
        el('#lang').select_option(locale)
        for panel in ('timeline','alerts','coverage','map','files','reports','overview'):
            el('nav [data-action='+panel+']').click()
            assert el('#content').inner_text().strip()
            assert page.evaluate('document.body.scrollWidth<=innerWidth')
    el('nav [data-action=map]').click()
    assert el('.edge').count()==4
    for locale in ('ru','hy','en'):
        el('#lang').select_option(locale)
        assert el('.route-node').count()==3
        el('[data-mapnode=source]').click()
        assert '4625' in el('dialog').inner_text()
        el('[data-action=close]').click()
        el('[data-pair]').click()
        assert el('dialog .entry').count()==2
        el('dialog .entry').first.click()
        assert '53128' in el('dialog').inner_text() and 'Sysmon' in el('dialog').inner_text()
        el('[data-action=close]').click()
        el('[data-action=mapReview]').click()
        assert el('dialog .answers article').count()==5
        assert page.evaluate("""()=>{
          const body=document.querySelector('dialog .answers').textContent;
          return ['howIn','whenIn','whichPc','whatDone','nextAction','entryUnknown','verifyFiles','verifyProtection']
            .every(k=>body.includes(t(k)))&&body.includes('budget.xlsx')&&body.includes('viewer.exe');
        }""")
        el('[data-action=close]').click()
    el('#seek').evaluate("(e)=>{e.value=Date.parse('2026-01-01T03:52:00Z');e.dispatchEvent(new Event('input'));e.dispatchEvent(new Event('change'))}")
    assert el('.route-node').count()==2 and el('[data-pair]').count()==0
    assert 'SERVER-01' not in el('.route').inner_text()
    el('[data-action=end]').click()
    assert el('.route-node').count()==3
    # An additional sign-in can be selected without matching the earlier path.
    page.evaluate("""()=>{
        const demo=Model.demo();
        addRows(sessions.demo,[{...demo.rows[0],record:'8000',time:'2026-01-01T04:02:00.000Z'},
          {...demo.rows[47],record:'8001',time:'2026-01-01T04:03:00.000Z'}]);
        render();
    }""")
    el('[data-mapmove="-1"]').click()
    assert '8001' in el('.route').inner_text() and el('[data-pair]').count()==0
    el('[data-mapmove="1"]').click()
    assert el('[data-pair]').count()==1
    page.evaluate("sessions.demo=Model.demo(); render()")
    for width in (900,1024,1280):
        page.set_viewport_size({'width':width,'height':720})
        assert page.evaluate("Array.from(document.querySelectorAll('.route,.route-node')).every(n=>n.scrollWidth<=n.clientWidth+1)")
    page.set_viewport_size({'width':1350,'height':840})
    el('#host').select_option('SERVER-01')
    assert el('.edge').count()==2
    el('#input').set_input_files([envelope('PC-'+str(i)) for i in range(10)])
    page.wait_for_selector('#mode.data')
    assert el('#stats strong').all_inner_texts()[:3]==['10','10','0']
    assert el('img').count()==0
    el('nav [data-action=reports]').click()
    with page.expect_download() as download: el('[data-action=report]').click()
    html=Path(download.value.path()).read_text(encoding='utf-8')
    assert '&lt;img' in html and '<img' not in html
    with page.expect_download() as summary:el('[data-action=brief]').click()
    brief=Path(summary.value.path()).read_text(encoding='utf-8')
    assert 'onerror' not in brief and 'PC-0' not in brief and 'sample' not in brief
    assert page.evaluate("t('noAudit')") in brief and '<b>10</b>' in brief
    with page.expect_download() as download: el('[data-action=save]').click()
    data=json.loads(Path(download.value.path()).read_text(encoding='utf-8'))
    assert hashlib.sha256(data['payload'].encode()).hexdigest()==data['sha256']
    file=envelope('C')
    file['buffer']=file['buffer'].replace(b'sample',b'changed')
    el('#input').set_input_files(file)
    page.wait_for_selector('#toast')
    assert el('#stats strong').all_inner_texts()[0]=='10'

    # The two file batches must stay separate from the imported and live data.
    page.goto(viewer.as_uri()+'?case=files')
    assert el('.lead').count()==3
    el('nav [data-action=reports]').click()
    with page.expect_download() as download: el('[data-action=report]').click()
    report=Path(download.value.path()).read_text(encoding='utf-8')
    assert 'class="file-facts"' in report and '.locked' in report and '.sha256sum' in report
    with page.expect_download() as download: el('[data-action=brief]').click()
    brief=Path(download.value.path()).read_text(encoding='utf-8')
    assert not any(word in brief for word in ('LAB-01','.locked','.sha256sum','item-01','class="file-facts"'))
    page.goto(viewer.as_uri())
    # Exercise the same bridge contract as the embedded Windows view.
    page.add_init_script("""window.chrome=window.chrome||{};
      window.chrome.webview={addEventListener:(k,f)=>window.receive=f,postMessage:m=>window.request=m};""")
    page.reload()
    assert page.evaluate('window.request')=='scan1'
    page.evaluate("""receive({data:{type:'scan',snapshot:{...Model.demo().hosts[0],
      rows:Model.demo().rows.filter(e=>e.host==='PC-03')}}})""")
    assert el('#stats strong').all_inner_texts()[:3]==['1','51','2']
    page.evaluate("""receive({data:{...team,type:'team',keep:true}})""")
    el('nav [data-action=agents]').click()
    el('[data-action=notifyToggle]').click()
    assert page.evaluate("request==='counts:on:1:1'")
    page.evaluate("receive({data:{type:'counts',enabled:true}})")
    el('[data-action=notifyToggle]').click()
    assert page.evaluate("request==='counts:off'")
    page.evaluate("receive({data:{type:'counts',enabled:false}})")
    el('[data-action=archiveKeep]').click()
    assert page.evaluate('window.request')=='archive:keep:7'
    page.evaluate("""receive({data:{type:'archive',days:7,rows:36500,bytes:2000000,
      first:'2026-01-01T02:00:00.000Z',last:'2026-01-01T03:55:00.000Z'}})""")
    el('[data-action=archiveRead]').click()
    assert page.evaluate("request==='archive:read:'+Date.parse('2026-01-01T03:00:00Z')+':60'")
    page.evaluate("""receive({data:{type:'archiveWindow',rows:Model.demo().rows.slice(47,49),
      start:Date.parse('2026-01-01T03:00:00Z'),end:Date.parse('2026-01-01T04:00:00Z')}})""")
    assert page.evaluate("mode==='archive'&&leads.length===0&&display.length===2&&sessions.local.rows.length===51")
    el('.entry').last.click()
    el('dialog [data-action=follow]').click()
    assert el('dialog .trace-step').count()==2 and el('dialog .rank').count()==0
    el('[data-action=close]').click()
    el('#switch').click()
    page.evaluate("""receive({data:{type:'archive',days:0,rows:0}});
      receive({data:{...team,type:'team',keep:false}})""")
    assert page.evaluate("mode==='local'&&sessions.archive.rows.length===0")
    el('#live').click()
    el('#switch').click()
    assert page.evaluate("mode==='demo'&&!live")
    el('#switch').click()
    assert el('#stats strong').all_inner_texts()[0]=='1'
    el('nav [data-action=reports]').click()
    el('[data-action=brief]').click()
    assert page.evaluate("window.request.startsWith('brief:<!doctype html>') && !window.request.includes('PC-03')")
    el('[data-action=report]').click()
    assert page.evaluate("window.request.startsWith('html:<!doctype html>') && window.request.includes('PC-03')")
    el('nav [data-action=files]').click()
    el('[data-action=watch]').click()
    assert page.evaluate('window.request')=='watch'
    # The UI only confirms merged batches. A retry must not duplicate a record.
    page.evaluate("""()=>{
      const now=new Date().toISOString();
      window.teamState={type:'team',address:'192.168.0.10',ips:['192.168.0.10'],pin:'AB',
        devices:[{label:'PC-42',last:now,audit:{rows:1,gap:true,unavailable:2,limited:1,empty:4,
          retry:{prior:4,included:1},retriedAt:now,scanned:new Date(Date.now()-121000).toISOString()}},{label:'PC-43',last:''},
          {label:'PC-44',last:new Date(Date.now()-96000).toISOString()}],keep:false};
      receive({data:teamState});
      window.batch={type:'remote',receipt:'t1',snapshot:{...Model.demo().hosts[0],host:'PC-42',
        rows:[{...Model.demo().rows[0],host:'PC-42'}]}};
      receive({data:batch});
    }""")
    assert page.evaluate("window.request")=='receipt:t1:'
    page.evaluate("receive({data:batch})")
    assert el('#stats strong').all_inner_texts()[:2]==['2','52']
    page.evaluate("""receive({data:{...batch,receipt:'bad',snapshot:{...batch.snapshot,
                    rows:[Model.demo().rows[0]]}}})""")
    assert page.evaluate('window.request')=='reject:bad'
    assert el('#stats strong').all_inner_texts()[:2]==['2','52']
    assert el('#health').is_visible() and '1 / 3' in el('#health').inner_text()
    assert 'bad' in el('#health').get_attribute('class')
    el('#health').click()
    assert el('button[data-peer]').count()==3
    el('#team-label').fill('DRAFT-01')
    page.evaluate("receive({data:{...teamState,ips:['10.11.12.13']}})")
    assert el('#health').inner_text()==page.evaluate("t('addressMissing')")
    assert el('[data-action=invite]').count()==0
    assert el('[data-action=stopReceiver]').count()==1
    assert page.evaluate("document.querySelector('#content').textContent.includes(t('rebindHelp'))")
    page.evaluate("receive({data:teamState})")
    assert el('#team-label').input_value()=='DRAFT-01'
    assert el('[data-action=invite]').count()==1
    assert page.evaluate("team.devices.map(agentStatus)")==['online','waiting','stale']
    assert el('.agent-summary b').all_inner_texts()==['1','1','1']
    assert el('.agent-list .amber').count()==5
    assert page.evaluate("agentStatus({last:new Date(Date.now()+60000).toISOString()})")=='stale'
    assert page.evaluate("agentStatus({last:'invalid'})")=='stale'
    page.set_viewport_size({'width':900,'height':650})
    for locale in ('hy','en','ru'):
        el('#lang').select_option(locale)
        assert page.evaluate("document.body.scrollWidth<=innerWidth && document.querySelector('.agent-list').scrollWidth<=document.querySelector('.agent-list').parentElement.clientWidth+1")
        assert page.evaluate("document.querySelector('.agent-list').textContent.includes(t('auditDelay'))")
        el('[data-action=trayWatch]').click()
        assert page.evaluate('window.request')=='team:watch:'+locale
        el('[data-action=tray]').click()
        assert page.evaluate('window.request')==('team:hide' if locale=='ru' else 'team:hide:'+locale)
        assert page.evaluate("document.querySelector('.agent-list .queue-receipt').textContent.includes(t('lastRetry')+' · 1 / 4')")
        assert page.evaluate("auditStatus({last:'now',audit:{retry:{prior:0,included:0},retriedAt:'now'}}).includes(t('checksOnly'))")
        assert page.evaluate("Array.from(document.querySelectorAll('aside, nav button')).every(el=>el.scrollWidth<=el.clientWidth+1)")
    page.set_viewport_size({'width':1350,'height':840})
    page.evaluate("""receive({data:{...teamState,keep:true,timesFailed:true,
        devices:[{label:'PC-42',last:'',previous:new Date().toISOString()}]}})""")
    assert el('.agent-summary b').all_inner_texts()==['0','0','1']
    assert el(".queue-receipt").count()==0
    assert el('.saved-receipt').inner_text()==page.evaluate("t('priorReceipt')")
    assert page.evaluate("document.querySelector('#content').textContent.includes(t('receiptWarning'))")
    assert el('[data-audit]').count()==0
    page.evaluate("receive({data:teamState})")
    assert el('.saved-receipt').count()==0
    # One admitted PC has no data in this session and a second went stale.
    # Count both without leaking any identifier to the management summary.
    page.evaluate("""()=>{
      teamState.devices[1].previous='2025-02-11T10:11:12.000Z';
      teamState.pin='NEVER-EXPORT-THIS-FINGERPRINT';
      receive({data:{...teamState,keep:true}});
    }""")
    el('nav [data-action=reports]').click()
    for locale in ('ru','en','hy'):
        el('#lang').select_option(locale)
        el('[data-action=brief]').click()
        brief=page.evaluate('window.request')
        assert page.evaluate("t('deliveryNow')") in brief and page.evaluate("t('deliveryAdvice')") in brief
        part=brief.split('<section class="delivery-status">')[1].split('</section>')[0]
        assert part.count('<b>1</b>')==3
        for secret in ['PC-42','PC-43','PC-44','192.168.0.10','2025-02-11','NEVER-EXPORT-THIS-FINGERPRINT','1 / 4']:
            assert secret not in brief,secret
        el('[data-action=report]').click()
        technical=page.evaluate('window.request')
        part=technical.split('<section class="delivery-status">')[1].split('</section>')[0]
        assert all(word in part for word in ['PC-42','PC-43','PC-44','1 / 4','2025-02-11',page.evaluate("t('priorReceipt')")])
        assert 'NEVER-EXPORT-THIS-FINGERPRINT' not in technical and '192.168.0.10' not in technical
    el('#host').select_option('PC-42')
    el('[data-action=report]').click()
    assert page.evaluate("request.includes('PC-42')&&!request.includes('PC-43')&&!request.includes('PC-44')")
    el('#host').select_option('')
    el('#seek').evaluate("(e)=>{e.value=Date.parse('2026-01-01T03:45:00Z');e.dispatchEvent(new Event('input'));e.dispatchEvent(new Event('change'))}")
    for command in ('brief','report'):
        el('[data-action='+command+']').click()
        assert page.evaluate("!request.includes(t('deliveryNow'))&&!request.includes('PC-43')")
    el('[data-action=end]').click()
    page.evaluate("receive({data:teamState})")
    el('nav [data-action=agents]').click()
    el('[data-audit="PC-42"]').click()
    assert el('#host').input_value()=='PC-42' and el('#content tbody tr').count()==10
    page.evaluate("""receive({data:{...batch,snapshot:{...batch.snapshot,gap:true}}});
                     receive({data:batch})""")
    assert el('.loss-note').count()==1 and page.evaluate("document.querySelector('.loss-note').textContent.includes(t('queueHistoryGap'))")
    el('#host').select_option('PC-03')
    assert el('.loss-note').count()==0
    page.evaluate("receive({data:{type:'files',host:'PC-03',rows:[],gap:true}})")
    assert page.evaluate("document.querySelector('.loss-note').textContent.includes(t('watcherHistoryGap'))")
    el('nav [data-action=agents]').click()
    el('[data-peer="PC-42"]').click()
    assert el('#host').input_value()=='PC-42'
    page.evaluate("receive({data:{...teamState,keep:true}})")
    assert page.evaluate("window.request.startsWith('store:')")
    page.evaluate("receive({data:{...batch,receipt:'t2'}})")
    key,ticket,saved=page.evaluate("window.request").split(':',2)
    assert (key,ticket)==('receipt','t2')
    case=json.loads(saved)
    assert len(case['hosts'])==2 and len(case['rows'])==52 and case['demo'] is False
    assert case['gap'] and {h['host'] for h in case['hosts'] if h.get('queueGap')}=={'PC-42'}
    assert {h['host'] for h in case['hosts'] if h.get('watchGap')}=={'PC-03'}
    page.evaluate("receive({data:{type:'historyFailure'}});receive({data:batch})")
    assert page.evaluate("window.request")=='reject:t1'
    page.evaluate("""()=>{
      const post=window.chrome.webview.postMessage;
      results=[];
      window.chrome.webview.postMessage=m=>results.push(m);
      receive({data:{type:'remote',batch:[batch,{...batch,receipt:'t3'}]}});
      window.chrome.webview.postMessage=post;
    }""")
    assert page.evaluate('results')==['reject:t1','reject:t3']
    el('nav [data-action=agents]').click()
    el('[data-action=retryHistory]').click()
    assert page.evaluate("window.request")=='team:retry'
    page.evaluate("receive({data:{type:'historyResumed'}})")
    assert page.evaluate("window.request.startsWith('store:')")
    page.reload()
    page.evaluate("payload=>receive({data:{type:'restore',payload}})",saved)
    assert el('#stats strong').all_inner_texts()[:2]==['2','52']
    el('nav [data-action=coverage]').click()
    assert el('.loss-note').count()==2
    el('nav [data-action=reports]').click()
    el('[data-action=report]').click()
    assert page.evaluate("window.request.includes(t('queueHistoryGap')) && window.request.includes(t('watcherHistoryGap'))")
    el('[data-action=brief]').click()
    assert page.evaluate("window.request.includes(t('affectedByGaps')) && !window.request.includes('PC-42')")
    page.evaluate("receive({data:{type:'restore',payload:'{broken'}})")
    assert page.evaluate("window.request")=='team:invalid'
    assert el('#stats strong').all_inner_texts()[:2]==['2','52']
    # Longest permitted labels and mixed live / saved receipts in every locale.
    # Do not let a status or the revoke control disappear off the right edge.
    page.reload()
    page.evaluate("""()=>{
      receive({data:{type:'scan',snapshot:{...Model.demo().hosts[0],rows:[]}}});
      const at=new Date().toISOString(),address='192.168.222.233';
      receive({data:{type:'team',address,ips:[address],pin:'AF'.repeat(32),keep:true,
        devices:Array.from({length:10},(_,i)=>({label:'W'.repeat(31)+i,last:i===2?'':at,previous:i===2?at:'',
          audit:i===2?null:{scanned:at,rows:3200,unavailable:3,limited:3,empty:5,gap:true,
            retry:{prior:3200,included:3155},retriedAt:at}}))}});
    }""")
    el('nav [data-action=agents]').click()
    for width in (900,1024,1280,1600):
        page.set_viewport_size({'width':width,'height':720})
        for locale in ('hy','ru','en'):
            el('#lang').select_option(locale)
            assert el('[data-peer]').count()==el('[data-remove]').count()==10
            assert el('.queue-receipt').count()==9 and el('.saved-receipt').count()==1
            assert page.evaluate("""()=>{
              const list=document.querySelector('.agent-list');
              const fields=document.querySelectorAll('nav button,.agent-list button,.agent-list small,.agent-list td');
              return document.documentElement.scrollWidth<=innerWidth && list.scrollWidth<=list.parentElement.clientWidth+1 &&
                Array.from(fields).every(x=>!x.clientWidth || x.scrollWidth<=x.clientWidth+1);
            }"""),(width,locale)
    assert not errors,errors
    browser.close()
    print('Desktop bridge, receipts, simulation, replay cutoff, case evidence, 3 languages, import, HTML and checksum verified.')
