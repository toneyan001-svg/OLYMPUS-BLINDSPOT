"""Check public tour and optionally capture the synthetic screens for the README."""
import os
import base64
from pathlib import Path
import sys
from playwright.sync_api import sync_playwright

root = Path(__file__).resolve().parents[1]
page_file = root / 'build' / 'public' / 'index.html'
with sync_playwright() as p:
    browser = p.chromium.launch(executable_path=os.getenv('CHROMIUM'))
    page = browser.new_page(viewport={'width': 1440, 'height': 970})
    errors = []
    page.on('pageerror', lambda e: errors.append(str(e)))
    page.on('request', lambda req: errors.append(req.url) if req.url.startswith('http') else None)
    page.goto(page_file.as_uri()+'?lang=en')
    assert page.title() == 'BLINDSPOT · Windows incident replay demo'
    el = page.locator
    icon=el('link[rel=icon]').get_attribute('href')
    assert base64.b64decode(icon.split(',',1)[1])==(root/'ui/mark.svg').read_bytes()
    assert el('.brand svg').get_attribute('viewBox')=='0 0 128 128'
    assert el('.brand svg path').count()==3
    assert el('.brand svg path').last.get_attribute('fill')=='#FF2338'
    assert el('#input, #open, nav [data-action=agents]').count() == 0
    assert el('#stats strong').all_inner_texts()[:3] == ['2', '54', '2']
    assert not el('#scan').is_visible()
    assert '85/100' in el('.rank.critical').inner_text()
    if '--capture' in sys.argv:
        out = root / 'docs' / 'images'
        out.mkdir(exist_ok=True)
        page.screenshot(path=str(out / 'overview.png'))
        el('nav [data-action=map]').click()
        page.screenshot(path=str(out / 'investigation.png'))
    for w in (1440, 390):
        page.set_viewport_size({'width': w, 'height': 880})
        for language in ('en', 'ru', 'hy'):
            page.goto(page_file.as_uri()+'?lang='+language)
            assert el('#lang').input_value()==language
            assert el('.brand small').text_content()=='OLYMPUS'
            assert el('.foot .muted').text_content()=='v0.3.0 β5'
            assert el('aside').text_content().count('OLYMPUS')==1
            assert 'OLYMPUS.AM' not in el('body').inner_text()
            assert page.evaluate("document.documentElement.scrollWidth<=innerWidth")
            el('#tour').click()
            assert el('dialog .answers article').count()==5
            assert el('dialog .trace-step').count()==6
            el('dialog [data-action=close]').click()
            assert el('[data-pair]').count()==1
            assert page.evaluate("document.documentElement.scrollWidth<=innerWidth")
    assert not errors, errors
    browser.close()
    print('Public demo OK: synthetic case, 3 languages, desktop, mobile, no uploads.')
