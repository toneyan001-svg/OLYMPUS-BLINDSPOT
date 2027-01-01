"""Check the public beta identifier in offline UI, binaries and release metadata."""
import re
import unittest
from pathlib import Path


def read(name):
    return (Path(__file__).resolve().parent / name).read_text(encoding="utf-8-sig")


class ReleaseLabels(unittest.TestCase):
    def test_beta_identity(self):
        installer = read("packaging/setup.nsi")
        match = re.search(r'^VIProductVersion "(\d+\.\d+\.\d+)\.(\d+)"', installer, re.M)
        self.assertIsNotNone(match)
        version, beta = match.groups()
        product = f"{version} Public Beta {beta}"
        tag = f"v{version}-beta.{beta}"
        self.assertIn(f'Name "BLINDSPOT {product}"', installer)
        self.assertIn(f'"FileVersion" "{version}.{beta}"', installer)
        for file in ("Desktop.cs", "Agent.cs", "SnapshotTool.cs", "ServiceTool.cs"):
            with self.subTest(file=file):
                self.assertIn(f'AssemblyVersion("{version}.{beta}")', read("src/" + file))
        self.assertIn(f"BLINDSPOT {version} Beta {beta}", read("src/Desktop.cs"))
        self.assertIn(f"BLINDSPOT Agent {version} Beta {beta}", read("src/Agent.cs"))
        self.assertIn(f"{version} BETA {beta} ", read("src/Agent.cs"))
        self.assertIn(f"v{version} β{beta}<", read("ui/index.html"))
        for file in ("README.md", "docs/LAN-RU.md", "packaging/AGENT.txt", "packaging/START.txt"):
            with self.subTest(file=file):
                self.assertIn(product, read(file))
        workflow = read(".github/workflows/windows.yml")
        self.assertIn(f"Publish BLINDSPOT {product}", workflow)
        self.assertIn(f'--title "BLINDSPOT {product}"', workflow)
        for command in ("create", "download", "view"):
            self.assertIn(f"gh release {command} {tag} ", workflow)
