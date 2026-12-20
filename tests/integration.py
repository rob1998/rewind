"""Start a disposable localhost media server and test two isolated accounts."""

import hashlib
import json
import secrets
import shutil
import subprocess
import sys
import tempfile
import time
import zipfile
from datetime import UTC, datetime
from pathlib import Path
from urllib.error import URLError
from urllib.request import Request, urlopen

from proxycheck import verify_proxy

ROOT = Path(__file__).resolve().parents[1]
server = sys.argv[1]
assert server in ("Emby", "Jellyfin")
emby = server == "Emby"
image = sys.argv[2]
dll = ROOT / "dist" / server / ("Rewind.dll" if emby else "Jellyfin.Plugin.Rewind.dll")
if not dll.is_file():
    sys.exit("Build the plugin first.")
name = "rewind-integration-" + secrets.token_hex(5)
password = secrets.token_urlsafe(21)


def docker(*args):
    return subprocess.check_output(["docker", *args], text=True).strip()


def api(path, body=None, token=None):
    scheme = "Emby" if emby else "MediaBrowser"
    auth = (
        scheme
        + ' Client="Rewind", Device="Browser", DeviceId="fixture", Version="1.0.0"'
    )
    if token and not emby:
        auth += ', Token="' + token + '"'
    headers = {"Authorization": auth, "Content-Type": "application/json"}
    if token and emby:
        headers["X-Emby-Token"] = token
    data = None if body is None else json.dumps(body).encode()
    req = Request(base + path, headers=headers, data=data)
    with urlopen(req, timeout=30) as response:
        raw = response.read()
        if response.headers.get_content_type() == "application/json" and raw:
            return json.loads(raw)
        return raw


def ready():
    for _ in range(90):
        try:
            return api("/System/Info/Public")["Version"]
        except (URLError, OSError, KeyError):
            time.sleep(1)
    raise RuntimeError("Server startup timed out")


def login(user):
    result = api("/Users/AuthenticateByName", {"Username": user, "Pw": password})
    return result["User"]["Id"].replace("-", ""), result["AccessToken"]


def install(temp):
    if emby:
        url = "https://embydata.com/admin/service/packageFiles/playback_reporting.dll_2.1.0.7.exe"
        checksum = "fc84e5a46af5987d4fc2645fe80ffdd577e0de1022f552dd42f5381808ce6c1b"
    else:
        url = "https://repo.jellyfin.org/files/plugin/playback-reporting/playback-reporting_19.0.0.0.zip"
        checksum = "6599f6d84406e170a176d5177ddea04af682ddb2f34fe9424392f2a81a511180"
    archive = temp / "reporting"
    subprocess.run(
        ["curl", "--proto", "=https", "-fsSL", "--retry", "3", url, "-o", str(archive)],
        check=True,
    )
    if hashlib.sha256(archive.read_bytes()).hexdigest() != checksum:
        raise RuntimeError("Playback Reporting package digest mismatch")
    plugins = temp / "plugins"
    target = plugins if emby else plugins / "Rewind"
    target.mkdir(parents=True)
    shutil.copy(dll, target)
    if emby:
        archive.rename(plugins / "playback_reporting.dll")
    else:
        with zipfile.ZipFile(archive) as package:
            package.extractall(plugins / "Reporting")
    docker("cp", str(plugins) + "/.", name + ":/config/plugins/")


def media(temp):
    movie = temp / "Movies" / "Orbit"
    series = temp / "Shows" / "Echo"
    movie.mkdir(parents=True)
    series.mkdir(parents=True)
    ffmpeg = ["ffmpeg", "-loglevel", "error", "-f", "lavfi", "-i"]
    subprocess.run(
        ffmpeg
        + [
            "testsrc2=size=320x180:rate=5",
            "-t",
            "125",
            "-c:v",
            "libx264",
            "-movflags",
            "faststart",
            movie / "Orbit.mp4",
        ],
        check=True,
    )
    subprocess.run(
        ffmpeg
        + [
            "testsrc2=size=600x900",
            "-frames:v",
            "1",
            "-threads",
            "1",
            movie / "poster.jpg",
        ],
        check=True,
    )
    shutil.copy(movie / "poster.jpg", series)
    credits = "<genre>Drama</genre><studio>Example Films</studio><actor><name>Test Star</name></actor>"
    (movie / "Orbit.nfo").write_text(f"<movie><title>Orbit</title>{credits}</movie>")
    (series / "tvshow.nfo").write_text(f"<tvshow><title>Echo</title>{credits}</tvshow>")
    for index in (1, 2):
        stem = series / f"Echo S01E0{index}"
        shutil.copy(movie / "Orbit.mp4", stem.with_suffix(".mp4"))
        stem.with_suffix(".nfo").write_text(
            f"<episodedetails><title>Part {index}</title><season>1</season><episode>{index}</episode></episodedetails>"
        )
    for folder in ("Movies", "Shows"):
        docker("cp", str(temp / folder), name + ":/")


def scan(uid, admin):
    for folder, kind, count in [("Movies", "movies", 1), ("Shows", "tvshows", 3)]:
        path = f"/Library/VirtualFolders?name={folder}&collectionType={kind}&refreshLibrary=true"
        if emby:
            api(
                path,
                {
                    "LibraryOptions": {
                        "PathInfos": [{"Path": "/" + folder}],
                        "EnableInternetProviders": False,
                    }
                },
                admin,
            )
        else:
            api(path + "&paths=%2F" + folder, {}, admin)
        for i in range(90):
            time.sleep(1)
            prefix = "/Users/" + uid if emby else ""
            items = api(
                prefix
                + "/Items?Recursive=true&IncludeItemTypes=Movie,Episode&Fields=People,MediaSources",
                token=admin,
            )["Items"]
            if len(items) == count and all(
                x.get("SeriesId") or x.get("People") for x in items
            ):
                break
            if i == 12:
                api("/Library/Refresh", {}, admin)
        else:
            raise RuntimeError("Incomplete library scan: " + folder)
    return items


def play(x, admin):
    print("Streaming", x["Name"], flush=True)
    key = x["Id"]
    assert (
        len(api("/Items/" + x.get("SeriesId", key) + "/Images/Primary", token=admin))
        > 100
    )
    suffix = ".mp4" if emby else ""
    assert len(api(f"/Videos/{key}/stream{suffix}?static=true", token=admin)) > 10000
    payload = {
        "ItemId": key,
        "MediaSourceId": x["MediaSources"][0]["Id"] if emby else key,
        "PlaySessionId": secrets.token_hex(16),
        "PlayMethod": "DirectPlay",
        "PositionTicks": 0,
        "CanSeek": True,
        "IsPaused": False,
    }
    api("/Sessions/Playing", payload, admin)
    for i in range(1, 9):
        time.sleep(5)
        payload["PositionTicks"] = i * 50000000
        api("/Sessions/Playing/Progress", payload, admin)
    api("/Sessions/Playing/Stopped", payload, admin)


def connect():
    global base
    base = "http://127.0.0.1:" + docker("port", name, "8096/tcp").split(":")[-1]
    print(server, ready(), flush=True)


def check():
    connect()
    api("/Startup/User")
    api("/Startup/User", {"Name": "ViewerA", "Password": password})
    api("/Startup/Complete", {})
    first, admin = login("ViewerA")
    second = api("/Users/New", {"Name": "ViewerB", "Password": password}, admin)[
        "Id"
    ].replace("-", "")
    if emby:
        api("/Users/" + second + "/Password", {"NewPw": password}, admin)
    with tempfile.TemporaryDirectory() as work:
        install(Path(work))
        media(Path(work))
    docker("restart", name)
    connect()
    first, admin = login("ViewerA")
    plugins = {p["Name"]: p["Version"] for p in api("/Plugins", token=admin)}
    assert plugins["Playback Reporting"] == ("2.1.0.7" if emby else "19.0.0.0")
    time.sleep(5)
    items = scan(first, admin)
    for x in items:
        play(x, admin)
    verify(admin, first, second, items)


def verify(admin, first, second, items):
    time.sleep(5)
    plugin = (
        "bf594fbd-5811-46c0-a47c-9576241f0643"
        if emby
        else "3e8b085c-9d8b-4768-8b5a-d6e375279fe6"
    )
    path = f"/Plugins/{plugin}/Configuration"
    settings = api(path, token=admin)
    settings.update(Month=1, Day=1, Revision=settings["Revision"] + 1)
    api(path, settings, admin)
    task = next(t for t in api("/ScheduledTasks", token=admin) if "Rewind" in t["Name"])
    triggers = {x["Type"]: x for x in task["Triggers"]}
    assert "StartupTrigger" in triggers
    assert triggers["DailyTrigger"]["TimeOfDayTicks"] == 108000000000
    api("/ScheduledTasks/Running/" + task["Id"], {}, admin)
    for _ in range(30):
        time.sleep(1)
        result = api("/rewind/recap?UserId=" + second, token=admin)
        if result.get("plays") == 3:
            break
    assert result.get("plays") == 3, result
    assert result["minutes"] >= 1
    assert result["movies"] == 1 and result["episodes"] == 2
    assert (
        result["topShows"][0]["title"] == "Echo"
        and result["topShows"][0]["episodes"] == 2
    )
    assert result["topMovies"][0]["title"] == "Orbit"
    assert result["actors"][0]["titles"] == 2
    movie = next(x for x in items if x["Type"] == "Movie")
    assert result["actors"][0]["id"] == movie["People"][0]["Id"]
    assert result["genres"][0]["title"] == "Drama"
    assert result["studios"][0]["title"] == "Example Films"
    for entry in result["topShows"] + result["topMovies"]:
        assert len(api("/Items/" + entry["id"] + "/Images/Primary", token=admin)) > 100
    _, other = login("ViewerB")
    assert api("/rewind/recap?UserId=" + first, token=other)["empty"]
    print(
        "Verified movie, two episodes, distinct credits, posters and account isolation"
    )

    verify_proxy(name, password, server)


# Keep January 1 test playbacks after the server's 03:00 publication boundary.
now = datetime.now(UTC)
zone = "Etc/GMT-6" if (now.month, now.day) == (1, 1) and now.hour < 4 else "UTC"
docker(
    "run",
    "-e",
    "TZ=" + zone,
    "-d",
    "--name",
    name,
    "-p",
    "127.0.0.1::8096",
    "-p",
    "127.0.0.1::443",
    image,
)
try:
    check()
finally:
    docker("rm", "-fv", name)
