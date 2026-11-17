#!/usr/bin/env python3
"""Read-only release checks. Findings never include matched credential values.

This is a defense-in-depth gate, not a proof that arbitrary data has no secrets.
It scans reachable Git history and package bytes, including UTF-16 strings in
managed assemblies. It never reads ignored local user-data directories.
"""
from __future__ import annotations

import argparse
from dataclasses import dataclass
import io
import os
from pathlib import Path, PurePosixPath
import re
import stat
import subprocess
import sys
import zipfile

CHUNK = 1024 * 1024
OVERLAP = 4096
MAX_ARCHIVE_FILES = 20000
MAX_ARCHIVE_BYTES = 2 * 1024**3
MAX_ENTRY_BYTES = 256 * 1024**2

# Match actual token syntax, not references to configuration field names.
TOKEN_RULES = (
    ("github-token", re.compile(r"\bgh[pousr]_[A-Za-z0-9]{36,255}\b", re.ASCII)),
    ("github-fine-grained-token", re.compile(r"\bgithub_pat_[A-Za-z0-9_]{60,255}\b", re.ASCII)),
    ("service-api-key", re.compile(r"\bsk-(?:proj-|svcacct-)?[A-Za-z0-9_-]{24,255}\b", re.ASCII)),
    ("aws-access-key-id", re.compile(r"\b(?:AKIA|ASIA)[A-Z0-9]{16}\b", re.ASCII)),
    ("slack-token", re.compile(r"\bxox[baprs]-[A-Za-z0-9-]{20,255}\b", re.ASCII)),
    ("private-key", re.compile(r"-----BEGIN (?:RSA |EC |DSA |OPENSSH |ENCRYPTED )?PRIVATE KEY-----")),
    ("embedded-password-url", re.compile(r"https?://[^\s/:@\"']{1,100}:[^\s/@\"']{8,255}@")),
    ("literal-credential", re.compile(
        r"[\"']?(?:api[_-]?key|password|client[_-]?secret|access[_-]?token|refresh[_-]?token)[\"']?"
        r"\s*[:=]\s*[\"'](?P<credential>[A-Za-z0-9_+/=.!@#$%^&*-]{8,255})[\"']", re.I)),
)

# Exact, intentionally non-working test literals only. Never ignore whole source
# directories or all strings containing 'test': real leaked credentials still fail.
TEST_LITERALS = frozenset({
    "sk-" + "test-only-not-a-real-key-" + "1234567890",
    "sk-" + "test-only-not-a-real-key-" + "12345678901234567890",
})
PERSONAL_NAMES = frozenset({
    "todo.json", "training.json", "settings.json", "translation.json",
    "runtime.json", "last-session.json", "error.log", "cookies", "cookies-journal",
    "login data", "login data-journal", "local state", "web data", "history",
    "credentials.json", "auth.json", "token.json", "tokens.json", "secrets.json",
})
PRIVATE_PARTS = frozenset({
    "user-data", "qoj-browser", "browser-profile", "browser-data", ".codex",
    ".aws", ".ssh", ".work", ".build-home", ".git", "original-assets",
})
GENERATED_PARTS = frozenset({"bin", "obj", "dist", "node_modules"})
PRIVATE_SUFFIXES = (".ppmb", ".encrypted", ".pfx", ".p12", ".key", ".pem", ".sqlite", ".sqlite3", ".db")
DIAGNOSTIC_SUFFIXES = (".log", ".dmp", ".pdb", ".tmp", ".flag", ".bak")


@dataclass(frozen=True, order=True)
class Finding:
    rule: str
    location: str


def safe_label(value: str) -> str:
    """Keep filenames on one console line; never display file contents."""
    for _, pattern in TOKEN_RULES:
        value = pattern.sub("<redacted>", value)
    return value.encode("unicode_escape").decode("ascii") if any(ord(c) < 32 for c in value) else value


def path_findings(name: str, *, package: bool) -> set[str]:
    normalized = name.replace("\\", "/")
    parts = PurePosixPath(normalized).parts
    folded = [p.casefold() for p in parts]
    if not folded:
        return set()
    basename = folded[-1]
    # Apple's ZIP resource forks are metadata, not independent copies of code.
    # Strip their prefix so a resource fork of a forbidden personal file also fails.
    if folded[0] == "__macosx":
        folded = folded[1:]
        if not folded:
            return set()
        basename = folded[-1].removeprefix("._")
        folded[-1] = basename
    rules = set()
    rules.update(content_findings(normalized))
    if normalized.startswith(("/", "\\")) or re.match(r"^[A-Za-z]:", normalized) or any(p in {"..", "."} or ":" in p for p in normalized.split("/")):
        rules.add("unsafe-path")
    if any(p in PRIVATE_PARTS for p in folded):
        rules.add("private-directory")
    if any(p in GENERATED_PARTS for p in folded):
        rules.add("generated-directory")
    if basename in PERSONAL_NAMES or any(basename.startswith(n + ".") for n in PERSONAL_NAMES):
        rules.add("personal-data-file")
    if basename.startswith(("deepseek-key", "recovery-key")) or "recovery-key" in basename or basename.endswith(PRIVATE_SUFFIXES):
        rules.add("credential-or-migration-file")
    if basename.startswith(".env") and basename != ".env.example":
        rules.add("environment-secrets-file")
    if basename.endswith(DIAGNOSTIC_SUFFIXES):
        rules.add("diagnostic-or-backup-file")
    if package and basename.endswith((".zip", ".7z", ".rar", ".tar", ".tgz", ".gz")):
        rules.add("nested-archive")
    return rules


def content_findings(text: str, *, allow_test_literals: bool = False) -> set[str]:
    found = set()
    for rule, pattern in TOKEN_RULES:
        for match in pattern.finditer(text):
            value = match.groupdict().get("credential") or match.group(0)
            if allow_test_literals and value in TEST_LITERALS:
                continue
            # These are conventional documentation placeholders, not real secrets.
            # Only accept an exact fixed literal, never a wildcard/token prefix.
            if rule == "literal-credential" and value in {"YOUR_API_KEY_HERE", "YOUR_PASSWORD_HERE", "DO-NOT-EXPORT", "DO_NOT_EXPORT_THIS_KEY"}:
                continue
            found.add(rule)
    return found


def scan_stream(stream, length: int | None = None, *, allow_test_literals: bool = False) -> set[str]:
    remaining = length
    tail = b""
    found = set()
    while remaining is None or remaining > 0:
        count = CHUNK if remaining is None else min(CHUNK, remaining)
        block = stream.read(count)
        if not block:
            if remaining not in (None, 0):
                raise OSError("incomplete input")
            break
        if remaining is not None:
            remaining -= len(block)
        data = tail + block
        found |= content_findings(data.decode("latin-1"), allow_test_literals=allow_test_literals)
        # Managed assembly string heaps use UTF-16. Test both byte alignments.
        for offset in (0, 1):
            text = data[offset:len(data) - ((len(data) - offset) % 2)].decode("utf-16-le", errors="ignore")
            found |= content_findings(text, allow_test_literals=allow_test_literals)
        tail = data[-OVERLAP:]
    return found


def git(root: Path, *args: str) -> bytes:
    process = subprocess.run(["git", "-C", str(root), *args], stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    if process.returncode:
        # stderr can contain remote URLs/credential helpers; don't echo it.
        raise OSError("Git read operation failed")
    return process.stdout


def tracked_findings(root: Path) -> tuple[set[Finding], int]:
    paths = git(root, "ls-files", "-z").decode("utf-8").split("\0")
    findings = set()
    count = 0
    for name in filter(None, paths):
        count += 1
        location = "tracked:" + name
        findings.update(Finding(rule, location) for rule in path_findings(name, package=False))
        path = root / name
        if path.is_symlink():
            findings.add(Finding("symbolic-link", location))
            continue
        with path.open("rb") as stream:
            rules = scan_stream(stream, allow_test_literals=name.startswith("tests/"))
        findings.update(Finding(rule, location) for rule in rules)
    return findings, count


def history_findings(root: Path) -> tuple[set[Finding], int]:
    findings = set()
    names = git(root, "-c", "core.quotepath=false", "log", "--all", "--format=", "--name-only", "-z").decode("utf-8").split("\0")
    for name in set(n.strip("\n") for n in names if n.strip("\n")):
        findings.update(Finding(rule, "history-path:" + name) for rule in path_findings(name, package=False))
    # rev-list includes each reachable object once, regardless of its current path.
    # Scan blobs, commit messages and tags; ignore trees' binary filename structure.
    objects = git(root, "rev-list", "--objects", "--all").decode("utf-8").splitlines()
    objects_with_paths = {}
    for line in objects:
        oid, _, name = line.partition(" ")
        objects_with_paths[oid] = name
    process = subprocess.Popen(["git", "-C", str(root), "cat-file", "--batch"], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL)
    count = 0
    try:
        for oid, name in objects_with_paths.items():
            process.stdin.write((oid + "\n").encode("ascii")); process.stdin.flush()
            header = process.stdout.readline().decode("ascii").split()
            if len(header) != 3:
                raise OSError("Git object read failed")
            kind, size = header[1], int(header[2])
            if kind in {"blob", "commit", "tag"}:
                rules = scan_stream(process.stdout, size, allow_test_literals=name.startswith("tests/"))
                findings.update(Finding(rule, "history-object:" + oid + (":" + name if name else "")) for rule in rules)
                count += 1
            else:
                left = size
                while left:
                    data = process.stdout.read(min(left, CHUNK))
                    if not data: raise OSError("Git object read failed")
                    left -= len(data)
            if process.stdout.read(1) != b"\n": raise OSError("Git object framing failed")
    finally:
        process.stdin.close(); process.stdout.close()
        if process.poll() is None: process.terminate()
        process.wait()
    return findings, count


def directory_findings(folder: Path) -> tuple[set[Finding], int]:
    findings = set()
    count = 0
    if folder.is_symlink(): return {Finding("symbolic-link", "package-root")}, count
    for directory, directories, files in os.walk(folder, followlinks=False):
        for name in directories + files:
            path = Path(directory) / name
            relative = path.relative_to(folder).as_posix()
            location = "package:" + relative
            findings.update(Finding(rule, location) for rule in path_findings(relative, package=True))
            if path.is_symlink():
                findings.add(Finding("symbolic-link", location))
                continue
            if path.is_file():
                count += 1
                with path.open("rb") as stream:
                    findings.update(Finding(rule, location) for rule in scan_stream(stream))
    return findings, count


def archive_findings(archive: Path) -> tuple[set[Finding], int]:
    findings = set()
    count = 0
    names = set()
    total = 0
    with zipfile.ZipFile(archive) as zipped:
        entries = zipped.infolist()
        if len(entries) > MAX_ARCHIVE_FILES:
            return {Finding("archive-entry-limit", "archive")}, 0
        for entry in entries:
            name = entry.filename.replace("\\", "/")
            location = "archive:" + name
            findings.update(Finding(rule, location) for rule in path_findings(name, package=True))
            key = name.rstrip("/").casefold()
            if key in names:
                findings.add(Finding("duplicate-archive-path", location))
            names.add(key)
            if stat.S_ISLNK(entry.external_attr >> 16): findings.add(Finding("symbolic-link", location))
            if entry.flag_bits & 1:
                findings.add(Finding("encrypted-archive-entry", location)); continue
            if entry.is_dir(): continue
            count += 1
            total += entry.file_size
            if entry.file_size > MAX_ENTRY_BYTES or total > MAX_ARCHIVE_BYTES:
                findings.add(Finding("archive-size-limit", location)); continue
            # Don't decompress nested packages: reject them rather than miss secrets inside.
            if name.casefold().endswith((".zip", ".7z", ".rar", ".tar", ".tgz", ".gz")): continue
            with zipped.open(entry) as stream:
                findings.update(Finding(rule, location) for rule in scan_stream(stream, entry.file_size))
    return findings, count


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=Path.cwd())
    parser.add_argument("--tracked", action="store_true", help="scan current tracked files and bytes")
    parser.add_argument("--history", action="store_true", help="scan all locally reachable refs, objects and historical paths")
    parser.add_argument("--package", type=Path, action="append", default=[], help="scan a clean unpacked directory or ZIP (repeatable)")
    parser.add_argument("--archive", type=Path, action="append", default=[], help="scan a ZIP without extracting (repeatable)")
    arguments = parser.parse_args(argv)
    if not (arguments.tracked or arguments.history or arguments.package or arguments.archive): parser.error("select --tracked, --history, --package or --archive")
    findings = set()
    count = 0
    try:
        if arguments.tracked:
            found, scanned = tracked_findings(arguments.root); findings |= found; count += scanned
        if arguments.history:
            found, scanned = history_findings(arguments.root); findings |= found; count += scanned
        for path in arguments.package + arguments.archive:
            if path.is_dir(): found, scanned = directory_findings(path)
            else: found, scanned = archive_findings(path)
            findings |= found; count += scanned
    except (OSError, ValueError, zipfile.BadZipFile, RuntimeError):
        print("FAIL scan-error: unable to complete selected checks (file contents suppressed)", file=sys.stderr)
        return 2
    for finding in sorted(findings):
        print("FAIL " + finding.rule + " " + safe_label(finding.location))
    if findings:
        print(f"FAIL release safety: {len(findings)} findings; matched values suppressed")
        return 1
    print(f"PASS release safety: {count} files/objects scanned; no configured rule matched")
    return 0


if __name__ == "__main__":
    sys.exit(main())
