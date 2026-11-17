"""Stage only the three audited application archives and their checksums."""
from pathlib import Path
import argparse
import hashlib
import shutil
import subprocess
import sys

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--artifacts", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    if args.output.exists():
        raise SystemExit("Output must be new")
    allowed = {f"PigPigMe-{rid}.zip" for rid in ("win-x64", "osx-arm64", "osx-x64")}
    archives = {}
    for item in args.artifacts.rglob("*"):
        if item.is_symlink():
            raise SystemExit("Symlinks are not release inputs")
        if not item.is_file():
            continue
        if item.name not in allowed or item.name in archives:
            raise SystemExit("Unexpected or duplicate release artifact")
        archives[item.name] = item
    if set(archives) != allowed:
        raise SystemExit("Missing platform package")
    root = Path(__file__).resolve().parent.parent
    for archive in archives.values():
        subprocess.run([sys.executable, str(root / "tools/release-safety.py"), "--root", str(root), "--archive", str(archive)], check=True)
    args.output.mkdir(parents=True)
    sums = []
    for name, source in sorted(archives.items()):
        target = args.output / name
        shutil.copyfile(source, target)
        with target.open("rb") as stream:
            digest = hashlib.sha256()
            for block in iter(lambda: stream.read(1024 * 1024), b""):
                digest.update(block)
            sums.append(digest.hexdigest() + "  " + name)
    (args.output / "SHA256SUMS.txt").write_text("\n".join(sums) + "\n", encoding="utf-8")
    print("Prepared three audited application packages; personal attachments are not accepted.")

if __name__ == "__main__":
    main()
