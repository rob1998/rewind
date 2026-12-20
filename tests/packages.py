"""Check the exact release files produced by scripts/build.py without network access."""
import argparse
import hashlib
import json
from pathlib import Path
import sys
import zipfile

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "scripts"))
import build  # noqa: E402


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--version", type=build.version, default="1.0.0")
    parser.add_argument("--repository", type=build.repository)
    parser.add_argument("--previous-manifest", type=Path)
    args = parser.parse_args()
    version = args.version
    dist = ROOT / "dist"
    raw = dist / "Rewind.dll"
    files = [raw]
    for platform, name in (("Emby", "Rewind.dll"), ("Jellyfin", "Jellyfin.Plugin.Rewind.dll")):
        archive = dist / f"Rewind-{platform}-{version}.zip"
        files.append(archive)
        dll = (dist / platform / name).read_bytes()
        assert dll[:2] == b"MZ" and (version + ".0").encode("utf-16le") in dll
        if platform == "Emby":
            assert raw.read_bytes() == dll
        with zipfile.ZipFile(archive) as z:
            assert sorted(z.namelist()) == sorted(["LICENSE", name])
            assert z.read("LICENSE") == (ROOT / "LICENSE").read_bytes()
            assert z.read(name) == dll

    if args.repository:
        feed = dist / "manifest.json"
        files.append(feed)
        plugin, = json.loads(feed.read_text(encoding="utf-8"))
        source = (ROOT / "src/Jellyfin/Plugin.cs").read_text(encoding="utf-8")
        assert plugin["guid"] == build.GUID and build.GUID in source
        assert plugin["name"] == "Rewind"
        row = plugin["versions"][0]
        assert row["version"] == version + ".0"
        assert row["targetAbi"] == "12.4.0.0"
        package = dist / f"Rewind-Jellyfin-{version}.zip"
        expected = f"https://github.com/{args.repository}/releases/download/v{version}/{package.name}"
        assert row["sourceUrl"] == expected
        assert row["checksum"] == hashlib.md5(package.read_bytes(), usedforsecurity=False).hexdigest()
        if args.previous_manifest:
            previous, = json.loads(args.previous_manifest.read_text(encoding="utf-8"))
            assert plugin["versions"][1:] == previous["versions"]
        try:
            build.history(feed, args.repository, version)
        except ValueError:
            pass
        else:
            raise AssertionError("Reusing the same release version must fail")

    expected = [hashlib.sha256(p.read_bytes()).hexdigest() + "  " + p.name for p in files]
    assert sorted((dist / "SHA256SUMS").read_text().splitlines()) == sorted(expected)
    print(f"Verified Rewind {version} release files and checksums")


if __name__ == "__main__":
    main()
