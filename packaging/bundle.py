"""Bundle the offline console into the single HTML resource used by WebView2."""
from pathlib import Path
import sys

base=Path(__file__).resolve().parents[1]/'ui'
page=(base/'index.html').read_text(encoding='utf-8')
for token,path in [('STYLE','style.css'),('MODEL','model.js'),('I18N','i18n.js'),('AGENTS','agents.js'),('ARCHIVE','archive.js'),('APP','app.js')]:
    body=(base/path).read_text(encoding='utf-8')
    assert '</script' not in body.lower()
    page=page.replace('/*'+token+'*/',body)
if '--demo' in sys.argv:
    page=page.replace('<html lang="ru">','<html lang="en" data-tour>')
    page=page.replace('<title>BLINDSPOT</title>',"""<title>BLINDSPOT by OLYMPUS.AM · Windows incident replay demo</title>
<meta name="description" content="Replay 47 sign-in failures, a remote logon and a possible second host. Explore a synthetic Windows investigation in English, Armenian or Russian.">
<meta property="og:title" content="BLINDSPOT · Replay a Windows incident">
<meta property="og:description" content="What happened after 47 failed sign-ins? Open a sample investigation in your browser.">
<meta property="og:image" content="https://toneyan001-svg.github.io/OLYMPUS-BLINDSPOT/investigation.png">
<meta name="twitter:card" content="summary_large_image">""")
    page=page.replace('<button id="switch">',"""<a class="tour-link" href="https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT">GitHub</a>
      <a id="download" class="tour-link" href="https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/releases">Windows</a>
      <button id="switch">""")
    page=page.replace('<select id="period">','<button id="tour" class="primary"></button><select id="period">')
out=Path(sys.argv[1])
out.parent.mkdir(exist_ok=True,parents=True)
out.write_bytes(page.encode('utf-8'))
