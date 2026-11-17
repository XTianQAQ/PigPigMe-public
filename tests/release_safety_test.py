#!/usr/bin/env python3
"""Synthetic regression cases for the release gate; no real credentials needed."""
import contextlib
import importlib.util
import io
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
import zipfile

ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location("release_safety", ROOT / "tools" / "release-safety.py")
safety = importlib.util.module_from_spec(SPEC)
sys.modules[SPEC.name] = safety
SPEC.loader.exec_module(safety)


class ReleaseSafetyChecks(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="PigPigMe-release-safety-")
        self.root = Path(self.temp.name)

    def tearDown(self):
        self.temp.cleanup()

    def archive(self, entries):
        target = self.root / "package.zip"
        with zipfile.ZipFile(target, "w") as archive:
            for name, content in entries:
                archive.writestr(name, content)
        return target

    def token(self):
        # Construct a token-shaped synthetic value without storing a literal in Git.
        return "ghp_" + ("Ab34Cd56" * 5)

    def git(self, *arguments):
        result = subprocess.run(["git", "-C", str(self.root), *arguments], capture_output=True)
        self.assertEqual(result.returncode, 0, "Synthetic Git operation failed")
        return result.stdout

    def test_runtime_metadata_and_library_names_are_allowed(self):
        for name in ["PigPigMe.deps.json", "PigPigMe.runtimeconfig.json", "Microsoft.Web.WebView2.Core.dll",
                     "selection-worker/PigPigMe.SelectionWorker.runtimeconfig.json", "assets/pig/provenance.json",
                     "PigPigMe.app/Contents/_CodeSignature/CodeResources"]:
            with self.subTest(name=name):
                self.assertEqual(safety.path_findings(name, package=True), set())

    def test_configuration_schema_mentions_do_not_look_like_secrets(self):
        text = '''public string ApiKey { get; set; } = "";
        var protectedKey = root.GetProperty("protectedKey");
        { "api_key": null, "password": "", "BaseUrl": "https://api.deepseek.com" }'''
        self.assertEqual(safety.content_findings(text), set())

    def test_personal_records_never_ship_even_when_empty(self):
        for name in ["training.json", "todo.json", "translation.json", "settings.json", "runtime.json",
                     "last-session.json", "todo.json.bak", "Cookies", "auth.json"]:
            with self.subTest(name=name):
                self.assertIn("personal-data-file", safety.path_findings(name, package=True))

    def test_sensitive_directories_and_backups_are_rejected(self):
        for name in ["user-data/key", "qoj-browser/profile", ".aws/config", ".git/config",
                     ".work/payload", "backups/original-assets/pig.png"]:
            self.assertIn("private-directory", safety.path_findings(name, package=True))
        for name in ["recovery-key.txt", "recovery-key-2026.txt", "data.ppmb", "data.encrypted",
                     "deepseek-key.bin", "certificate.pfx", "private.pem"]:
            self.assertIn("credential-or-migration-file", safety.path_findings(name, package=True))

    def test_runtime_diagnostics_and_generated_outputs_are_rejected(self):
        for name in ["error.log", "crash.dmp", "PigPigMe.pdb", "fixture.flag", "payload.tmp"]:
            self.assertIn("diagnostic-or-backup-file", safety.path_findings(name, package=True))
        for name in ["src/bin/Release/app.exe", "src/obj/assets.json", "dist/app.exe"]:
            self.assertIn("generated-directory", safety.path_findings(name, package=False))

    def test_env_example_only_is_allowed(self):
        self.assertEqual(safety.path_findings(".env.example", package=False), set())
        self.assertIn("environment-secrets-file", safety.path_findings(".env.production", package=False))

    def test_actual_token_syntax_and_utf16_assemblies_are_detected(self):
        token = self.token()
        self.assertIn("github-token", safety.content_findings(token))
        self.assertIn("github-token", safety.scan_stream(io.BytesIO(b"prefix" + token.encode("utf-16-le"))))
        self.assertIn("github-token", safety.scan_stream(io.BytesIO(b"p" + token.encode("utf-16-le"))))
        api_key = "sk-" + "Ab1234Cd" * 5
        self.assertIn("service-api-key", safety.content_findings(api_key))
        self.assertIn("aws-access-key-id", safety.content_findings("AK" + "IA" + "1A" * 8))

    def test_private_key_and_literal_password_detected(self):
        marker = "-" * 5 + "BEGIN RSA PRIVATE KEY" + "-" * 5
        self.assertIn("private-key", safety.content_findings(marker))
        literal = 'password="' + "UnrelatedCredentialValue42" + '"'
        self.assertIn("literal-credential", safety.content_findings(literal))
        shorter = 'password="' + "MyPw0rd42" + '"'
        self.assertIn("literal-credential", safety.content_findings(shorter))

    def test_allowlist_is_exact_and_limited_to_test_sources(self):
        fixture = next(iter(safety.TEST_LITERALS))
        self.assertTrue(safety.content_findings(fixture))
        self.assertFalse(safety.content_findings(fixture, allow_test_literals=True))
        self.assertTrue(safety.content_findings(self.token(), allow_test_literals=True))

    def test_chunk_boundary_cannot_hide_a_token(self):
        data = b" " * (safety.CHUNK - 10) + self.token().encode("ascii")
        self.assertIn("github-token", safety.scan_stream(io.BytesIO(data)))

    def test_clean_directory_and_zip_pass(self):
        package = self.root / "package"
        (package / "assets").mkdir(parents=True)
        (package / "PigPigMe.runtimeconfig.json").write_text('{"runtimeOptions":{}}')
        (package / "assets" / "pet.json").write_text('{"actions":[]}')
        findings, count = safety.directory_findings(package)
        self.assertFalse(findings)
        self.assertEqual(count, 2)
        archive = self.archive([("PigPigMe.app/Contents/MacOS/PigPigMe.Desktop", b"synthetic executable"),
                                ("__MACOSX/PigPigMe.app/Contents/Resources/._icon.icns", b"metadata")])
        self.assertFalse(safety.archive_findings(archive)[0])

    def test_package_scans_values_without_printing_them(self):
        token = self.token()
        archive = self.archive([("PigPigMe.dll", b"prefix" + token.encode("utf-16-le"))])
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            result = safety.main(["--package", str(archive)])
        self.assertEqual(result, 1)
        self.assertIn("github-token", output.getvalue())
        self.assertNotIn(token, output.getvalue())

    def test_unsafe_and_duplicate_archive_paths_are_rejected(self):
        archive = self.archive([("../escape.txt", b"bad"), ("foo.dll:stream", b"bad"),
                                ("PigPigMe.dll", b"first"), ("pigpigme.DLL", b"second")])
        rules = {f.rule for f in safety.archive_findings(archive)[0]}
        self.assertIn("unsafe-path", rules)
        self.assertIn("duplicate-archive-path", rules)

    def test_nested_archives_and_archive_size_limits_are_rejected(self):
        archive = self.archive([("nested.zip", b"uninspected payload")])
        self.assertIn("nested-archive", {f.rule for f in safety.archive_findings(archive)[0]})
        archive = self.archive([("large.dat", b"x" * 64)])
        old = safety.MAX_ENTRY_BYTES
        try:
            safety.MAX_ENTRY_BYTES = 32
            self.assertIn("archive-size-limit", {f.rule for f in safety.archive_findings(archive)[0]})
        finally:
            safety.MAX_ENTRY_BYTES = old

    def test_resource_fork_cannot_hide_private_record(self):
        archive = self.archive([("__MACOSX/PigPigMe.app/._training.json", b"metadata")])
        self.assertIn("personal-data-file", {f.rule for f in safety.archive_findings(archive)[0]})

    def test_failed_read_is_a_failed_gate(self):
        output = io.StringIO()
        with contextlib.redirect_stderr(output):
            code = safety.main(["--package", str(self.root / "missing.zip")])
        self.assertEqual(code, 2)
        self.assertIn("scan-error", output.getvalue())

    def test_removed_history_secret_is_still_detected(self):
        self.git("init", "--quiet")
        self.git("config", "user.name", "Synthetic Test")
        self.git("config", "user.email", "test@example.invalid")
        (self.root / "source.txt").write_text(self.token())
        (self.root / "training.json").write_text("{}")
        self.git("add", "."); self.git("commit", "--quiet", "-m", "synthetic fixture")
        self.git("rm", "--quiet", "source.txt", "training.json")
        (self.root / "README.md").write_text("clean")
        self.git("add", "."); self.git("commit", "--quiet", "-m", "remove synthetic sensitive files")
        self.assertFalse(safety.tracked_findings(self.root)[0])
        findings, count = safety.history_findings(self.root)
        self.assertGreater(count, 0)
        self.assertIn("github-token", {f.rule for f in findings})
        self.assertIn("personal-data-file", {f.rule for f in findings})
        self.assertFalse(any(self.token() in f.location for f in findings))


if __name__ == "__main__":
    unittest.main(verbosity=2)
