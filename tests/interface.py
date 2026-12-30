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
    assert el('#stats strong').all_inner_texts()[:3]==['2','54','2']
    el('.lead').last.click()
    assert el('dialog .entry').count()==48
    el('dialog .entry').last.click()
    assert '192.0.2.10' in el('dialog').inner_text()
    el('[data-action=close]').click()
    el('#seek').evaluate("(e)=>{e.value=Date.parse('2026-01-01T03:45:00Z');e.dispatchEvent(new Event('input'));e.dispatchEvent(new Event('change'))}")
    assert el('#stats strong').all_inner_texts()[1:3]==['48','1']
    el('[data-action=end]').click()
    for locale in ('hy','en','ru'):
        el('#lang').select_option(locale)
        for panel in ('timeline','alerts','coverage','map','files','reports','overview'):
            el('nav [data-action='+panel+']').click()
            assert el('#content').inner_text().strip()
            assert page.evaluate('document.body.scrollWidth<=innerWidth')
    el('nav [data-action=map]').click()
    assert el('.edge').count()==4
    el('#host').select_option('SERVER-01')
    assert el('.edge').count()==2
    el('#input').set_input_files([envelope('PC-'+str(i)) for i in range(10)])
    page.wait_for_selector('#mode.data')
    assert el('#stats strong').all_inner_texts()[:3]==['10','10','0']
    assert el('img').count()==0
    el('nav [data-action=reports]').click()
    with page.expect_download() as download: el('[data-action=report]').click()
    html=Path(download.value.path()).read_text()
    assert '&lt;img' in html and '<img' not in html
    with page.expect_download() as download: el('[data-action=save]').click()
    data=json.loads(Path(download.value.path()).read_text())
    assert hashlib.sha256(data['payload'].encode()).hexdigest()==data['sha256']
    file=envelope('C')
    file['buffer']=file['buffer'].replace(b'sample',b'changed')
    el('#input').set_input_files(file)
    page.wait_for_selector('#toast')
    assert el('#stats strong').all_inner_texts()[0]=='10'

    # Exercise the same bridge contract as the embedded Windows view.
    page.add_init_script("""window.chrome=window.chrome||{};
      window.chrome.webview={addEventListener:(k,f)=>window.receive=f,postMessage:m=>window.request=m};""")
    page.reload()
    assert page.evaluate('window.request')=='scan1'
    page.evaluate("""receive({data:{type:'scan',snapshot:{...Model.demo().hosts[0],
      rows:Model.demo().rows.filter(e=>e.host==='PC-03')}}})""")
    assert el('#stats strong').all_inner_texts()[:3]==['1','51','2']
    el('#live').click()
    el('#switch').click()
    assert page.evaluate("mode==='demo'&&!live")
    el('#switch').click()
    assert el('#stats strong').all_inner_texts()[0]=='1'
    el('nav [data-action=files]').click()
    el('[data-action=watch]').click()
    assert page.evaluate('window.request')=='watch'
    assert not errors,errors
    browser.close()
    print('Desktop bridge, simulation, filters, 3 languages, replay, imports, escaping, report and checksum verified.')
