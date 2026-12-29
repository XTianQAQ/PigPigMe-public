"""Plan a stable Mac release and update only verified Mac links."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess

REPO = "XTianQAQ/PigPigMe-public"
RELEASES = f"https://github.com/{REPO}/releases"
PACKAGES = ("PigPigMe-osx-arm64.zip", "PigPigMe-osx-x64.zip")
SUMS = "SHA256SUMS.txt"
NUMBER = r"(?:0|[1-9][0-9]{0,8})"
TAG = rf"v{NUMBER}\.{NUMBER}\.{NUMBER}"


def version(tag):
    if not re.fullmatch(TAG, tag):
        raise ValueError("请输入正式版本号，例如 v1.0.3")
    return tuple(map(int, tag[1:].split(".")))


def plan(requested, tags):
    latest = max((t for t in tags if re.fullmatch(TAG, t)), key=version)
    tag = requested if requested.startswith("v") else "v" + requested
    if version(tag) < version(latest):
        raise ValueError(f"不能回退到 {latest} 之前的版本")
    return tag, latest


def update_readme(text, tag):
    version(tag)
    # Match the Mac release label and its URL as a pair. Historical versions
    # in the upgrade instructions and Windows links must remain unchanged.
    label = re.compile(rf"\[macOS ({TAG}) 更新说明\]\({re.escape(RELEASES)}/tag/\1\)")
    matches = label.findall(text)
    if len(matches) != 1 or version(matches[0]) > version(tag):
        raise ValueError("README 中的 Mac 版本缺失、重复或比目标版本更新")
    old = matches[0]
    text = label.sub(f"[macOS {tag} 更新说明]({RELEASES}/tag/{tag})", text)
    for name in (*PACKAGES, SUMS):
        url = f"{RELEASES}/download/{old}/{name}"
        if text.count(f"({url})") != 1:
            raise ValueError(f"请检查 README 中的 Mac 下载地址 {name}")
        text = text.replace(f"({url})", f"({RELEASES}/download/{tag}/{name})")
    return text


def verify_assets(tag, release, sums):
    if release["tag_name"] != tag or release["draft"] or release["prerelease"]:
        raise ValueError("需要已公开的 Mac 正式版")
    # The client relies on GitHub's asset digests when selecting an update.
    assets = {a["name"]: a for a in release["assets"]}
    if len(release["assets"]) != 3 or set(assets) != {*PACKAGES, SUMS}:
        raise ValueError("Mac 发布附件不完整或含多余文件")
    expected = {SUMS: hashlib.sha256(sums).hexdigest()}
    for line in sums.decode("ascii").splitlines():
        digest, name = line.split("  ", 1)
        if name not in PACKAGES or name in expected or not re.fullmatch("[0-9a-f]{64}", digest):
            raise ValueError("SHA256SUMS.txt 格式错误")
        expected[name] = digest
    for name, asset in assets.items():
        if (asset["state"] != "uploaded" or asset["size"] <= 0 or name not in expected
                or asset["digest"] != "sha256:" + expected[name]
                or asset["browser_download_url"] != f"{RELEASES}/download/{tag}/{name}"):
            raise ValueError(f"远端附件校验失败 {name}")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("action", choices=("plan", "notes", "verify"))
    parser.add_argument("tag")
    args = parser.parse_args()
    tags = subprocess.check_output(["git", "tag", "--list"], text=True).splitlines()
    tag, latest = plan(args.tag, tags)
    readme = Path("README.md")
    updated = update_readme(readme.read_text(encoding="utf-8"), tag)
    if args.action == "plan":
        with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as output:
            print(f"tag={tag}\nversion={tag[1:]}\nbuild={str(tag != latest).lower()}", file=output)
    elif args.action == "notes":
        path = Path(f"docs/releases/macos-{tag}.md")
        if path.exists():
            notes = path.read_text(encoding="utf-8")
        else:
            summary = os.environ.get("MAC_SUMMARY", "").strip()
            if not summary:
                summary = f"[查看自 {latest} 以来的改动](https://github.com/{REPO}/compare/{latest}...{tag})"
            notes = f"""# PigPigMe macOS {tag}

## 更新内容

- {summary}

## 下载与安装

macOS 14 及以上版本可用。v1.0.2 起可在主窗口右上角点击「更新并重启」。更早版本请退出应用，解压后替换原应用。

Apple Silicon 请下载 `{PACKAGES[0]}`，Intel 请下载 `{PACKAGES[1]}`。可用 `{SUMS}` 校验下载文件。
应用使用临时签名，尚未经过 Apple Developer ID 签名和公证。
"""
        if "## 更新内容" not in notes:
            raise ValueError("发布说明缺少更新内容")
        print(notes)
    else:
        release = json.loads(subprocess.check_output(["gh", "api", f"repos/{REPO}/releases/tags/{tag}"]))
        sums = subprocess.check_output(["gh", "release", "download", tag, "--repo", REPO,
                                        "--pattern", SUMS, "--output", "-"])
        verify_assets(tag, release, sums)
        local = Path("verified-artifacts") / SUMS
        if local.exists() and local.read_bytes() != sums:
            raise ValueError("远端校验清单与本次构建不符")
        readme.write_text(updated, encoding="utf-8")
        print(f"Verified {RELEASES}/tag/{tag}")


if __name__ == "__main__":
    main()
