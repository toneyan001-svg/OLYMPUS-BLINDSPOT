"""Check the stable release identifier in offline UI, binaries and release metadata."""
import re
import unittest
from pathlib import Path


def read(name):
    return (Path(__file__).resolve().parent / name).read_text(encoding="utf-8-sig")


class ReleaseLabels(unittest.TestCase):
    def test_release_identity(self):
        installer = read("packaging/setup.nsi")
        match = re.search(r'^VIProductVersion "(\d+\.\d+\.\d+)\.(\d+)"', installer, re.M)
        self.assertIsNotNone(match)
        version, revision = match.groups()
        self.assertEqual((version,revision), ("1.0.0","0"))
        product = version
        tag = f"v{version}"
        self.assertIn(f'Name "BLINDSPOT {product}"', installer)
        self.assertIn(f'"FileVersion" "{version}.{revision}"', installer)
        for file in ("Desktop.cs", "Agent.cs", "SnapshotTool.cs", "ServiceTool.cs"):
            with self.subTest(file=file):
                self.assertIn(f'AssemblyVersion("{version}.{revision}")', read("src/" + file))
        self.assertIn(f"BLINDSPOT {version}", read("src/Desktop.cs"))
        self.assertIn(f"BLINDSPOT Agent {version}", read("src/Agent.cs"))
        self.assertIn(f"{version} ", read("src/Agent.cs"))
        self.assertIn(f"v{version}<", read("ui/index.html"))
        for file in ("README.md", "docs/LAN-RU.md", "packaging/AGENT.txt", "packaging/START.txt"):
            with self.subTest(file=file):
                self.assertIn(product, read(file))
        workflow = read(".github/workflows/windows.yml")
        self.assertIn(f"inputs.release_tag == '{tag}'", workflow)
        self.assertIn(f"gh release edit {tag} --draft=false --prerelease=false --latest", workflow)
        self.assertIn(f"BLINDSPOT {product}", read(f"docs/RELEASE-{version}.md"))
        self.assertIn(f'--title "BLINDSPOT {product}"', workflow)
        for command in ("create", "download", "view"):
            self.assertIn(f"gh release {command} {tag} ", workflow)
