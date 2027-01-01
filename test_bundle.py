"""Guard both bundles against inserting license text inside a script."""
from html import unescape
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest


class LicenseBundleTest(unittest.TestCase):
    def test_notices_after_last_script(self):
        root = Path(__file__).resolve().parent
        expected = '\n'.join((root / f).read_text(encoding='utf-8')
                             for f in ('LICENSE', 'NOTICE'))
        marker = '<template id="olympus-notices"><pre>'
        with tempfile.TemporaryDirectory() as folder:
            for args in ([], ['--demo'], ['--demo', '--file-example']):
                with self.subTest(args=args):
                    output = Path(folder) / 'index.html'
                    subprocess.run([sys.executable, str(root / 'packaging/bundle.py'),
                                    str(output), *args], check=True)
                    page = output.read_text(encoding='utf-8')
                    self.assertEqual(page.count(marker), 1)
                    self.assertGreater(page.index(marker), page.rindex('</script>'))
                    contents = page.split(marker)[1].split('</pre></template>')[0]
                    self.assertEqual(unescape(contents), expected)
