#!/usr/bin/env python3
"""Validate the release-asset allowlist with synthetic packages only."""
import hashlib
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
import zipfile

ROOT = Path(__file__).resolve().parents[1]


class ReleaseAssetChecks(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="PigPigMe-release-assets-")
        self.root = Path(self.temp.name)
        self.artifacts = self.root / "artifacts"
        self.output = self.root / "output"
        self.artifacts.mkdir()

    def tearDown(self):
        self.temp.cleanup()

    def packages(self, missing=None, private_platform=None):
        paths = []
        for runtime in ("win-x64", "osx-arm64", "osx-x64"):
            if runtime == missing:
                continue
            folder = self.artifacts / runtime
            folder.mkdir()
            target = folder / f"PigPigMe-{runtime}.zip"
            with zipfile.ZipFile(target, "w") as archive:
                archive.writestr("PigPigMe.runtimeconfig.json", '{"runtimeOptions":{}}')
                archive.writestr("assets/pig/pet.json", '{"actions":[]}')
                if private_platform == runtime:
                    archive.writestr("training.json", "{}")
            paths.append(target)
        return paths

    def prepare(self):
        return subprocess.run([sys.executable, str(ROOT / "tools" / "prepare-release.py"),
                               "--artifacts", str(self.artifacts), "--output", str(self.output)],
                              stdout=subprocess.PIPE, stderr=subprocess.PIPE)

    def test_three_clean_packages_and_checksums_are_exact(self):
        originals = self.packages()
        result = self.prepare()
        self.assertEqual(result.returncode, 0, "Clean synthetic release failed")
        names = {p.name for p in self.output.iterdir()}
        self.assertEqual(names, {p.name for p in originals} | {"SHA256SUMS.txt"})
        checksums = {}
        for line in (self.output / "SHA256SUMS.txt").read_text().splitlines():
            digest, filename = line.split("  ", 1)
            checksums[filename] = digest
        for source in originals:
            target = self.output / source.name
            self.assertEqual(target.read_bytes(), source.read_bytes())
            self.assertEqual(checksums[source.name], hashlib.sha256(target.read_bytes()).hexdigest())

    def test_extra_personal_backup_is_rejected(self):
        self.packages()
        (self.artifacts / "data.ppmb").write_bytes(b"synthetic encrypted private backup")
        result = self.prepare()
        self.assertNotEqual(result.returncode, 0)
        self.assertFalse(self.output.exists())

    def test_duplicate_platform_is_rejected(self):
        packages = self.packages()
        extra = self.artifacts / "duplicate"
        extra.mkdir()
        (extra / packages[0].name).write_bytes(packages[0].read_bytes())
        result = self.prepare()
        self.assertNotEqual(result.returncode, 0)
        self.assertFalse(self.output.exists())

    def test_missing_platform_is_rejected(self):
        self.packages(missing="osx-x64")
        result = self.prepare()
        self.assertNotEqual(result.returncode, 0)
        self.assertFalse(self.output.exists())

    def test_private_json_inside_zip_is_rejected(self):
        self.packages(private_platform="osx-arm64")
        result = self.prepare()
        self.assertNotEqual(result.returncode, 0)
        self.assertFalse(self.output.exists())
        self.assertIn(b"personal-data-file", result.stdout)


if __name__ == "__main__":
    unittest.main(verbosity=2)
