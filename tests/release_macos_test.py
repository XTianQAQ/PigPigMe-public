import copy
import hashlib
from pathlib import Path
import re
import sys
import unittest

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import macos_release as mac


class MacReleaseTests(unittest.TestCase):
    def test_plan_uses_stable_mac_versions_only(self):
        tags = ["v1.0.9", "v1.0.10", "v2.0.0-preview.1", "windows-v5.0.0"]
        self.assertEqual(mac.plan("1.0.11", tags), ("v1.0.11", "v1.0.10"))
        self.assertEqual(mac.plan("v1.0.10", tags), ("v1.0.10", "v1.0.10"))
        for invalid in ["1.0.9", "1.0.011", "v1.0", "v2.0.0-beta", "1.0.11\nx=y", "../1.0.11"]:
            with self.subTest(invalid=invalid), self.assertRaises(ValueError):
                mac.plan(invalid, tags)

    def test_only_download_links_and_label_change(self):
        text = (ROOT / "README.md").read_text(encoding="utf-8")
        old = re.search(r"\[macOS (v[0-9.]+) 更新说明\]", text)[1]
        new = f"v{mac.version(old)[0] + 1}.0.0"
        text += f"\nHistorical note for {old}.\n"
        updated = mac.update_readme(text, new)
        self.assertEqual(updated.count(new), 5)
        self.assertEqual(updated.replace(new, old), text)
        self.assertIn("windows-v", updated)
        self.assertEqual(mac.update_readme(updated, new), updated)
        for invalid in [updated, text.replace(mac.PACKAGES[0], "missing"), text + text]:
            with self.assertRaises(ValueError):
                mac.update_readme(invalid, old)

    def test_verify_all_published_assets(self):
        tag = "v2.0.0"
        files = {name: name.encode() for name in mac.PACKAGES}
        files[mac.SUMS] = "".join(f"{hashlib.sha256(data).hexdigest()}  {name}\n"
                                  for name, data in files.items()).encode()
        release = dict(tag_name=tag, draft=False, prerelease=False, assets=[
            dict(name=name, state="uploaded", size=len(data),
                 digest="sha256:" + hashlib.sha256(data).hexdigest(),
                 browser_download_url=f"{mac.RELEASES}/download/{tag}/{name}")
            for name, data in files.items()])
        mac.verify_assets(tag, release, files[mac.SUMS])
        for key, value in (("draft", True), ("prerelease", True), ("tag_name", "v1.0.0"),
                           ("assets", release["assets"][:-1]), ("assets", release["assets"] * 2)):
            with self.subTest(key=key), self.assertRaises(ValueError):
                mac.verify_assets(tag, {**release, key: value}, files[mac.SUMS])
        for key, value in (("digest", None), ("size", 0), ("state", "new"),
                           ("browser_download_url", "https://example.org/file")):
            bad = copy.deepcopy(release)
            bad["assets"][0][key] = value
            with self.subTest(key=key), self.assertRaises(ValueError):
                mac.verify_assets(tag, bad, files[mac.SUMS])
        with self.assertRaises(ValueError):
            mac.verify_assets(tag, release, files[mac.SUMS].splitlines()[0])
