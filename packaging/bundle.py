"""Bundle the offline console into the single HTML resource used by WebView2."""
from pathlib import Path
import sys

base=Path(__file__).resolve().parents[1]/'ui'
page=(base/'index.html').read_text(encoding='utf-8')
for token,path in [('STYLE','style.css'),('MODEL','model.js'),('I18N','i18n.js'),('AGENTS','agents.js'),('APP','app.js')]:
    body=(base/path).read_text(encoding='utf-8')
    assert '</script' not in body.lower()
    page=page.replace('/*'+token+'*/',body)
out=Path(sys.argv[1])
out.parent.mkdir(exist_ok=True,parents=True)
out.write_bytes(page.encode('utf-8'))
