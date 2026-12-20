"""Build both plugins locally. Supplying a GitHub repository also builds the feed."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
import re
import shutil
import subprocess
import zipfile

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "dist"
GUID = "3e8b085c-9d8b-4768-8b5a-d6e375279fe6"
PLATFORMS = ("Emby", "Jellyfin")


def version(value):
    if (not re.fullmatch(r"(?:0|[1-9][0-9]{0,4})(?:\.(?:0|[1-9][0-9]{0,4})){2}", value)
            or max(map(int, value.split("."))) > 65534):
        raise argparse.ArgumentTypeError("Expected MAJOR.MINOR.PATCH with each number below 65535")
    return value


def repository(value):
    if not re.fullmatch(r"[a-zA-Z0-9][a-zA-Z0-9-]*/[a-zA-Z0-9_][a-zA-Z0-9_.-]*", value):
        raise argparse.ArgumentTypeError("Expected GitHub owner/repository")
    return value


def release_url(repo, number):
    return f"https://github.com/{repo}/releases/download/v{number}/Rewind-Jellyfin-{number}.zip"


def history(path, repo, number):
    if not path:
        return []
    if not repo:
        raise ValueError("--previous-manifest requires --repository")
    plugin, = json.loads(path.read_text(encoding="utf-8"))
    if plugin["guid"] != GUID or plugin["name"] != "Rewind" or not plugin["versions"]:
        raise ValueError("Expected a Rewind repository manifest")
    ceiling = tuple(map(int, number.split(".")))
    for row in plugin["versions"]:
        old = version(row["version"].removesuffix(".0"))
        current = tuple(map(int, old.split(".")))
        if current >= ceiling or row["version"] != old + ".0":
            raise ValueError("Expected strictly older releases, newest first")
        if (row["sourceUrl"] != release_url(repo, old)
                or not re.fullmatch(r"[0-9a-fA-F]{32}", row["checksum"])
                or not re.fullmatch(r"[0-9]+(?:\.[0-9]+){3}", row["targetAbi"])):
            raise ValueError("Unexpected previous package URL, checksum or ABI")
        ceiling = current
    return plugin["versions"]


def manifest(repo, number, archive, previous):
    entry = {
        "version": number + ".0",
        "targetAbi": "12.4.0.0",
        "sourceUrl": release_url(repo, number),
        # Jellyfin requires MD5 for compatibility. SHA256SUMS covers every asset.
        "checksum": hashlib.md5(archive.read_bytes(), usedforsecurity=False).hexdigest(),
        "timestamp": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "changelog": f"https://github.com/{repo}/releases/tag/v{number}",
    }
    return [{
        "guid": GUID, "name": "Rewind", "owner": repo.split("/")[0],
        "category": "General", "overview": "Personal annual viewing recaps",
        "description": "Requires Playback Reporting. Sign in at /rewind/ to view your recap.",
        "versions": [entry, *previous],
    }]


def package(platform, number):
    project = next((ROOT / "src" / platform).glob("*.csproj"))
    target = OUT / platform
    subprocess.run(["dotnet", "build", str(project), "-c", "Release", "-t:Rebuild",
                    f"-p:Version={number}", f"-p:AssemblyVersion={number}.0",
                    f"-p:FileVersion={number}.0", "-p:DebugType=none",
                    "-p:DebugSymbols=false", "-p:IncludeSourceRevisionInInformationalVersion=false"],
                   check=True)
    target.mkdir(parents=True, exist_ok=True)
    dll, = (project.parent / "bin/Release").glob("*/" + project.stem + ".dll")
    shutil.copyfile(dll, target / dll.name)
    archive = OUT / f"Rewind-{platform}-{number}.zip"
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as z:
        z.write(dll, dll.name)
        z.write(ROOT / "LICENSE", "LICENSE")
    return archive


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--version", type=version, default="1.0.0")
    parser.add_argument("--repository", type=repository)
    parser.add_argument("--previous-manifest", type=Path)
    args = parser.parse_args()
    try:
        previous = history(args.previous_manifest, args.repository, args.version)
    except (ValueError, KeyError, TypeError, AttributeError, OSError, argparse.ArgumentTypeError) as error:
        parser.error(f"Cannot use previous manifest ({error})")

    npm = shutil.which("npm") or "npm"
    for command in (["ci"], ["run", "build"]):
        subprocess.run([npm, *command], cwd=ROOT / "src/Web", check=True)
    assets = [package(platform, args.version) for platform in PLATFORMS]
    raw = OUT / "Rewind.dll"
    shutil.copyfile(OUT / "Emby/Rewind.dll", raw)
    feed = OUT / "manifest.json"
    if args.repository:
        data = manifest(args.repository, args.version, assets[1], previous)
        feed.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")
        assets.append(feed)
    assets.append(raw)
    checks = [hashlib.sha256(asset.read_bytes()).hexdigest() + "  " + asset.name for asset in assets]
    (OUT / "SHA256SUMS").write_text("\n".join(checks) + "\n", encoding="ascii", newline="\n")


if __name__ == "__main__":
    main()
