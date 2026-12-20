"""Start a disposable localhost media server and test two isolated accounts."""
import datetime
import json
from pathlib import Path
import platform
import secrets
import sqlite3
import subprocess
import sys
import tempfile
import time
from urllib.error import HTTPError, URLError
from urllib.request import Request, urlopen

ROOT = Path(__file__).resolve().parents[1]
server = sys.argv[1]
assert server in ("Emby", "Jellyfin")
emby = server == "Emby"
arm = platform.machine().lower() in ("arm64", "aarch64")
image = ("emby/embyserver_arm64v8" if arm else "emby/embyserver") if emby else "jellyfin/jellyfin"
image = sys.argv[2] if len(sys.argv) > 2 else image + ":latest"
dll = ROOT / "dist" / server / ("Rewind.dll" if emby else "Jellyfin.Plugin.Rewind.dll")
if not dll.is_file():
    sys.exit("Build the plugin first.")
name = "rewind-smoke-" + secrets.token_hex(5)
password = secrets.token_urlsafe(21)


def docker(*args):
    return subprocess.check_output(["docker", *args], text=True).strip()


def api(path, body=None, token=None, method=None, status=None):
    scheme = "Emby" if emby else "MediaBrowser"
    auth = scheme + ' Client="Rewind", Device="Browser", DeviceId="fixture", Version="1.0.0"'
    if token and not emby:
        auth += ', Token="' + token + '"'
    headers = {"Authorization": auth, "Content-Type": "application/json"}
    if token and emby:
        headers["X-Emby-Token"] = token
    data = None if body is None else json.dumps(body).encode()
    req = Request(base + path, headers=headers, data=data, method=method)
    try:
        with urlopen(req, timeout=8) as response:
            if status:
                assert response.status == status, (path, response.status)
            raw = response.read()
            if response.headers.get_content_type() == "application/json" and raw:
                return json.loads(raw)
            return raw
    except HTTPError as exc:
        if exc.code != status:
            raise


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


def fixture(users):
    with tempfile.TemporaryDirectory() as temp:
        path = Path(temp) / "playback_reporting.db"
        with sqlite3.connect(path) as db:
            db.execute("CREATE TABLE PlaybackActivity(DateCreated TEXT,UserId TEXT,ItemName TEXT,ItemType TEXT,ItemId TEXT,PlayDuration INT" +
                       (",PauseDuration INT DEFAULT 0" if emby else "") + ")")
            for year in range(datetime.date.today().year-1, datetime.date.today().year+1):
                for i, user in enumerate(users):
                    db.execute("INSERT INTO PlaybackActivity(DateCreated,UserId,ItemName,ItemType,ItemId,PlayDuration) VALUES(?,?,?,?,?,?)",
                               (f"{year}-01-01 09:00:00", user, f"Sample {i}", "Movie", str(501+i) if emby else f"{501+i:032x}", 1200+i*60))
        db.close()
        docker("cp", str(path), name + ":/config/data/playback_reporting.db")


def check():
    global base
    print(server, ready(), flush=True)
    api("/Startup/User")
    api("/Startup/User", {"Name":"ViewerA","Password":password})
    api("/Startup/Complete", {})
    first, admin = login("ViewerA")
    second = api("/Users/New", {"Name":"ViewerB","Password":password},admin)["Id"].replace("-", "")
    if emby: api("/Users/"+second+"/Password",{"NewPw":password},admin)
    fixture([first,second])
    docker("restart", name)
    port=docker("port",name,"8096/tcp").split(":")[-1]
    base="http://127.0.0.1:"+port
    ready()
    first,admin=login("ViewerA")
    second,other=login("ViewerB")
    for path in ("/rewind", "/Rewind", "/Rewind/", "/rewind/"):
        with urlopen(base+path, timeout=8) as page:
            assert page.url == base+"/rewind/" and b'rewind-platform' in page.read()
    for old in ("index.html", "index"):
        api("/rewind/"+old,status=404)
    for asset in ("","style.css","app.js"):
        assert len(api("/rewind/"+asset))>100
    api("/rewind/recap",status=401)
    config="/Plugins/bf594fbd-5811-46c0-a47c-9576241f0643/Configuration" if emby else "/Plugins/3e8b085c-9d8b-4768-8b5a-d6e375279fe6/Configuration"
    settings=api(config,token=admin)
    assert settings["Month"]==12
    assert b"rewind-form" in api("/web/ConfigurationPage?name=Rewind",token=admin)
    if emby: assert b"getPluginConfiguration" in api("/web/ConfigurationPage?name=RewindSettingsJs",token=admin)
    settings["PublicAddress"]="https://example.org/media"
    api(config,settings,admin)
    assert api(config,token=admin)["PublicAddress"]==settings["PublicAddress"]
    tasks=api("/ScheduledTasks",token=admin)
    task=next(t for t in tasks if "Rewind" in t["Name"])
    triggers = {x["Type"]: x for x in task["Triggers"]}
    assert "StartupTrigger" in triggers
    assert triggers["DailyTrigger"]["TimeOfDayTicks"] == 3 * 3600 * 10_000_000
    print("Verified startup and 03:00 daily triggers for", task["Name"], flush=True)
    for _ in range(30):
        if docker("exec",name,"sh","-c","find /config/data -name '*.json' -path '*/Rewind/*' | wc -l").strip() == "2":
            break
        time.sleep(1)
    for i, token in enumerate([admin,other]):
        data=api("/rewind/recap?UserId="+[second,first][i],token=token)
        assert data["minutes"]==20+i and data["top"][0]["title"]==f"Sample {i}"
    status = "/rewind/admin/status"
    rebuild = "/rewind/admin/rebuild"
    for endpoint, method in ((status,"GET"), (rebuild,"POST")):
        for actor in (None, other):
            try:
                api(endpoint, token=actor, method=method)
            except HTTPError as exc:
                assert exc.code in (401, 403), (endpoint, exc.code)
            else:
                raise AssertionError("Non-admin could access " + endpoint)
    def report():
        return {key.lower(): value for key, value in api(status,token=admin).items()}
    before = report()
    assert before["result"] == "Completed" and before["generated"] == before["total"] == 2, before
    settings["Automatic"] = False
    api(config,settings,admin)
    fixture([second,first])
    api(rebuild, token=admin, method="POST")
    for _ in range(60):
        current = report()
        if not current["running"] and current["finishedutc"] != before["finishedutc"]:
            break
        time.sleep(0.5)
    assert current != before and current["result"] == "Completed", current
    assert current["generated"] == current["total"] == 2
    assert api(config,token=admin)["Automatic"] is False
    assert api("/rewind/recap",token=admin)["minutes"] == 21
    assert api("/rewind/recap",token=other)["minutes"] == 20
    print("Admin-only manual rebuild, counts and paused settings passed")
    for token in [admin,other]:
        api("/Sessions/Logout",token=token,method="POST")
        api("/rewind/recap",token=token,status=401)
    docker("restart", name)
    base="http://127.0.0.1:"+docker("port",name,"8096/tcp").split(":")[-1]
    ready()
    first,admin=login("ViewerA")
    assert report() == current
    assert api(config,token=admin)["Automatic"] is False
    api("/Sessions/Logout", token=admin, method="POST")
    print("Assets, generation history after restart, account isolation and logout passed")


if __name__ == "__main__":
    docker("run","-d","--name",name,"-p","127.0.0.1::8096",image)
    try:
        port=docker("port",name,"8096/tcp").split(":")[-1]
        base="http://127.0.0.1:"+port
        check_version=ready()
        target="/config/plugins" + ("" if emby else "/Rewind")
        docker("exec",name,"mkdir","-p",target)
        docker("cp",str(dll),name+":"+target+"/"+dll.name)
        check()
    finally:
        docker("rm","-fv",name)
