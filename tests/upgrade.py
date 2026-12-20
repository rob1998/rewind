"""Upgrade a disposable server from PREVIOUS_DIR to dist. Run after building both versions."""
import hashlib
import json
import os
from pathlib import Path
import sys
import tempfile
import time
import zipfile

from proxycheck import NGINX
import docker as host
from docker import api, docker, emby, name, server

old = os.environ["PREVIOUS_VERSION"]
new = os.environ["REWIND_VERSION"]
assert tuple(map(int, new.split("."))) > tuple(map(int, old.split(".")))
candidate = Path(os.environ.get("CANDIDATE_DIR", host.ROOT / "dist"))
previous = Path(sys.argv[3])
guid = "bf594fbd-5811-46c0-a47c-9576241f0643" if emby else "3e8b085c-9d8b-4768-8b5a-d6e375279fe6"
config = "/Plugins/" + guid + "/Configuration"
repo = name + "-repo"
origin = "http://" + repo + "/"
network = name + "-net"


def wait_for(check, reason):
    for _ in range(90):
        result = check()
        if result:
            return result
        time.sleep(1)
    raise RuntimeError(reason)


def connect():
    host.base = "http://127.0.0.1:" + docker("port", name, "8096/tcp").split(":")[-1]
    print(server, host.ready(), flush=True)


def publish(folder, root, version):
    archive = folder / ("rewind-" + version + ".zip")
    package = root / "manifest.json"
    if root == candidate and package.exists():
        plugin = json.loads(package.read_text())[0]
        assert plugin["guid"].lower() == guid and plugin["name"] == "Rewind"
        entry = next(v for v in plugin["versions"] if v["version"] == version)
        archive = root / Path(entry["sourceUrl"]).name
    else:
        with zipfile.ZipFile(archive, "w") as z:
            z.write(root / server / host.dll.name, host.dll.name)
        plugin = dict(guid=guid, name="Rewind", description="Upgrade test", overview="Test",
                      owner="Rewind", category="General")
        entry = dict(version=version, targetAbi="12.4.0.0", timestamp="2026-01-01T00:00:00Z",
                     checksum=hashlib.md5(archive.read_bytes(), usedforsecurity=False).hexdigest(), changelog="Test")
    plugin["versions"] = [entry]
    entry["sourceUrl"] = origin + archive.name
    manifest = folder / "manifest.json"
    manifest.write_text(json.dumps([plugin]))
    for path in (archive, manifest):
        docker("cp", str(path), repo + ":/usr/share/nginx/html/" + path.name)


def install(folder, root, version, token):
    if emby:
        docker("stop", name)
        docker("cp", str(root / server / host.dll.name), name + ":/config/plugins/" + host.dll.name)
    else:
        publish(folder, root, version)
        if version == old:
            api("/Repositories", [dict(Name="Rewind", Url=origin+"manifest.json", Enabled=True)], token)
            api("/Packages/Installed/Rewind?assemblyGuid="+guid+"&version="+version, {}, token)
        else:
            task = next(t for t in api("/ScheduledTasks", token=token) if t["Name"] == "Update Plugins")
            api("/ScheduledTasks/Running/"+task["Id"], {}, token)
        wait_for(lambda: version in docker("exec", name, "find", "/config/plugins", "-name", host.dll.name),
                 "Repository installation failed for " + version)
        docker("stop", name)
    docker("start", name)
    connect()
    token = host.login("ViewerA")[1]
    plugins = api("/Plugins", token=token)
    assert any(p["Name"] == "Rewind" and p["Version"] == version
               and p.get("Status", "Active") == "Active" for p in plugins)
    print("Loaded", version, flush=True)
    return token


def check(folder):
    connect()
    api("/Startup/User")
    api("/Startup/User", dict(Name="ViewerA", Password=host.password))
    api("/Startup/Complete", {})
    user, token = host.login("ViewerA")
    host.fixture([user])
    token = install(folder, previous, old, token)
    settings = api(config, token=token)
    settings.update(PublicAddress="https://example.org/media")
    api(config, settings, token)
    def refresh_end():
        task = next(t for t in api("/ScheduledTasks", token=token) if t["Name"] == "Refresh Rewind")
        result = task.get("LastExecutionResult") or {}
        return result.get("EndTimeUtc", "") if result.get("Status") == "Completed" else ""

    baseline_end = wait_for(refresh_end, "Baseline refresh did not complete")
    baseline = api("/rewind/recap", token=token)
    assert baseline["minutes"] == 20
    # Change the source to distinguish preserving a snapshot from regenerating it.
    host.fixture(["a"*32, user])
    token = install(folder, candidate, new, token)
    # Wait for the new process to finish its startup check. The previous task
    # result can survive a restart, so compare against the baseline task end.
    wait_for(lambda: refresh_end() > baseline_end, "Refresh Rewind did not finish after the upgrade")
    actual = api(config, token=token)
    for field in ("PublicAddress", "Month", "Day"):
        assert actual[field] == settings[field], field
    assert api("/rewind/recap", token=token) == baseline
    print(server, "upgrade preserved settings and snapshot")


docker("network", "create", network)
try:
    if not emby:
        docker("run", "-d", "--network", network, "--name", repo, NGINX)
    docker("run", "-d", "--network", network, "--name", name, "-p", "127.0.0.1::8096", host.image)
    with tempfile.TemporaryDirectory() as tmp:
        check(Path(tmp))
finally:
    for container in ([name] if emby else [name, repo]):
        if docker("ps", "-aq", "--filter", "name=^/"+container+"$"):
            docker("rm", "-fv", container)
    docker("network", "rm", network)
