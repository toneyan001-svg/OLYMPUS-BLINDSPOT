"""Bundle the offline console into the single HTML resource used by WebView2."""
from pathlib import Path
import sys
from html import escape
import base64
import json

base=Path(__file__).resolve().parents[1]/'ui'
page=(base/'index.html').read_text(encoding='utf-8')
for token,path in [('STYLE','style.css'),('MODEL','model.js'),('I18N','i18n.js'),('AGENTS','agents.js'),('ARCHIVE','archive.js'),('APP','app.js')]:
    body=(base/path).read_text(encoding='utf-8')
    assert '</script' not in body.lower()
    page=page.replace('/*'+token+'*/',body)
# Preserve the supplied vector paths. The adjacent product name already
# identifies the application, so this decorative mark needs no spoken label.
source=(base/'mark.svg').read_bytes()
svg=source.decode('utf-8')
assert svg.startswith('<svg ') and 'viewBox="0 0 128 128"' in svg and svg.rstrip().endswith('</svg>')
mark='<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 128 128" aria-hidden="true">'+svg.split('>',1)[1].strip()
page=page.replace('<!--OLYMPUS_MARK-->',mark)
page=page.replace('<!--OLYMPUS_ICON-->','data:image/svg+xml;base64,'+base64.b64encode(source).decode('ascii'))
page=page.replace('/*REPORT_MARK*/""',json.dumps(mark))
if '--demo' in sys.argv:
    tour='data-tour data-file-example data-language="ru"' if '--file-example' in sys.argv else 'data-tour'
    page=page.replace('<html lang="ru">','<html lang="en" '+tour+'>')
    page=page.replace('<title>BLINDSPOT</title>',"""<title>BLINDSPOT · Windows incident replay demo</title>
<meta name="description" content="Replay 47 sign-in failures, a remote logon and a possible second host. Explore a synthetic Windows investigation in English, Armenian or Russian.">
<meta property="og:title" content="BLINDSPOT · Replay a Windows incident">
<meta property="og:description" content="What happened after 47 failed sign-ins? Open a sample investigation in your browser.">
<meta property="og:image" content="https://toneyan001-svg.github.io/OLYMPUS-BLINDSPOT/investigation.png">
<meta name="twitter:card" content="summary_large_image">""")
    page=page.replace('<button id="switch">',"""<a class="tour-link" href="https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT">GitHub</a>
      <a id="download" class="tour-link" href="https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/releases">Windows</a>
      <button id="switch">""")
    page=page.replace('<select id="period">','<button id="tour" class="primary"></button><select id="period">')
# Keep the full texts in the standalone HTML, including offline copies.
legal = '\n'.join((base.parent / name).read_text(encoding='utf-8')
                  for name in ('LICENSE', 'NOTICE'))
# Report exports also contain closing HTML inside the application script.
body, closing, tail = page.rpartition('</body></html>')
if not closing or tail.strip():
    raise ValueError('Missing final HTML boundary')
page = (body + '<template id="olympus-notices"><pre>' + escape(legal) +
        '</pre></template>' + closing + tail)
out=Path(sys.argv[1])
out.parent.mkdir(exist_ok=True,parents=True)
out.write_bytes(page.encode('utf-8'))
