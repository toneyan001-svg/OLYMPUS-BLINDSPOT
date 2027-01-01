"""Check the bundled UI with a synthetic WebView2 bridge and no network."""
import os
from pathlib import Path
from playwright.sync_api import sync_playwright

viewer = (Path(__file__).resolve().parents[1] / "build/app/Viewer.html").as_uri()
with sync_playwright() as pw:
    browser = pw.chromium.launch(executable_path=os.getenv("CHROMIUM"))
    for language in ("en", "hy", "ru"):
        page = browser.new_page(viewport={"width": 900, "height": 630}, offline=True)
        page.set_default_timeout(3500)
        page.goto(viewer)
        assert page.locator("#updates").is_hidden()
        page.add_init_script("""
            window.requests=[];
            window.chrome=window.chrome||{};
            window.chrome.webview={
              postMessage: message => window.requests.push(message),
              addEventListener: (name,handler) => window.receive=handler
            };
        """)
        page.reload()
        page.select_option("#lang", language)
        count = lambda: page.evaluate("requests.filter(m=>m==='checkRelease').length")
        page.click("#updates")
        assert count() == 0 and "GitHub" in page.inner_text("#releaseInfo")
        page.keyboard.press("Escape")
        assert count() == 0
        page.click("#updates")
        page.click("#checkRelease")
        assert page.is_disabled("#checkRelease") and count() == 1
        page.click("#releaseClose")
        page.evaluate("receive({data:{type:'releaseStatus',tag:null}})")
        assert not page.is_visible("#releaseBox")
        page.click("#updates")
        assert page.inner_text("#releaseResult") == page.evaluate("t('releaseFailed')")
        page.click("#checkRelease")
        page.evaluate("receive({data:{type:'releaseStatus',tag:'v1.0.0'}})")
        assert "v1.0.0" in page.inner_text("#releaseResult") and count() == 2
        page.click("#checkRelease")
        page.evaluate("receive({data:{type:'releaseStatus',tag:''}})")
        assert page.inner_text("#releaseResult") == page.evaluate("t('releaseSame')")
        assert page.evaluate("document.querySelector('#releaseBox').scrollWidth<=document.querySelector('#releaseBox').clientWidth+1")
        page.close()
    browser.close()
print("Opt-in update UI passed EN, HY and RU, including cancel, offline, retry and late response")
