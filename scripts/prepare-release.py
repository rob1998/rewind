"""Prepare candidate and upgrade inputs in a clean checkout. Never upload anything."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import zipfile

import build

ROOT = Path(__file__).resolve().parents[1]


def unpack(previous, number):
    expected = {}
    for line in (previous / "SHA256SUMS").read_text().splitlines():
        digest, name = line.split("  ")
        if name in expected:
            raise ValueError("Duplicate checksum")
        expected[name] = digest
    for name in ("manifest.json", "Rewind.dll", f"Rewind-Emby-{number}.zip", f"Rewind-Jellyfin-{number}.zip"):
        if hashlib.sha256((previous / name).read_bytes()).hexdigest() != expected[name]:
            raise ValueError(f"Checksum mismatch for {name}")
    for server, dll in (("Emby", "Rewind.dll"), ("Jellyfin", "Jellyfin.Plugin.Rewind.dll")):
        folder = previous / server
        folder.mkdir()
        with zipfile.ZipFile(previous / f"Rewind-{server}-{number}.zip") as z:
            (folder / dll).write_bytes(z.read(dll))
    if (previous / "Emby/Rewind.dll").read_bytes() != (previous / "Rewind.dll").read_bytes():
        raise ValueError("Emby release binaries differ")
    head = json.loads((previous / "manifest.json").read_text())[0]["versions"][0]
    if head["version"] != number + ".0":
        raise ValueError("Release tag and repository version differ")


def run(*args):
    subprocess.run([sys.executable, *args], cwd=ROOT, check=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repository", required=True, type=build.repository)
    parser.add_argument("--tag", default="")
    parser.add_argument("--previous-tag", default="")
    args = parser.parse_args()
    previous = ROOT / "previous"
    dist = ROOT / "dist"
    if dist.exists():
        parser.error("Use a clean checkout without dist/")
    for tag in (args.tag, args.previous_tag):
        if tag and not tag.startswith("v"):
            parser.error("Tags must start with v")
    history = []
    if args.previous_tag:
        old = build.version(args.previous_tag[1:])
        unpack(previous, old)
        history = ["--previous-manifest", str(previous / "manifest.json")]
        major, minor, patch = map(int, old.split("."))
        default = f"{major}.{minor}.{patch+1}"
    else:
        old, default = "0.0.0", "1.0.0"
        print("No stable release yet. Testing against a local baseline build.", flush=True)
        if previous.exists():
            parser.error("Unexpected previous/ directory")
        run("scripts/build.py", "--version", old)
        dist.rename(previous)
    new = build.version(args.tag[1:] if args.tag else default)
    if new == old:
        parser.error("Candidate must be newer than the previous version")
    options = ["--version", new, "--repository", args.repository, *history]
    run("scripts/build.py", *options)
    run("tests/packages.py", *options)
    for folder, version in ((previous, old), (dist, new)):
        (folder / "version.txt").write_text(version + ".0\n")
    release = ROOT / "release-assets"
    release.mkdir()
    for name in ("SHA256SUMS", "manifest.json", "Rewind.dll",
                 f"Rewind-Emby-{new}.zip", f"Rewind-Jellyfin-{new}.zip"):
        shutil.copyfile(dist / name, release / name)


if __name__ == "__main__":
    main()
