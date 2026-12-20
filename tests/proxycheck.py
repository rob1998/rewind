"""Check the viewer flow through a TLS-terminating subpath proxy."""
import json
from pathlib import Path
import ssl
import subprocess
import tempfile
import time
from urllib.error import HTTPError, URLError
from urllib.request import Request, urlopen

NGINX = "nginx:1.27-alpine@sha256:65645c7bb6a0661892a8b03b89d0743208a18dd2f3f17a54ef4b76fb8e2f2a10"


def verify_proxy(name, password, server):
    def docker(*args):
        return subprocess.check_output(["docker", *args], text=True).strip()

    proxy = name + "-proxy"
    with tempfile.TemporaryDirectory() as temp:
        path = Path(temp)
        subprocess.run(["openssl", "req", "-x509", "-newkey", "rsa:2048", "-nodes",
                        "-days", "1", "-subj", "/CN=localhost", "-addext",
                        "subjectAltName=IP:127.0.0.1", "-keyout", "key.pem", "-out", "cert.pem"],
                       cwd=temp, check=True, stderr=subprocess.PIPE)
        (path / "default.conf").write_text("""
proxy_cache_path /tmp/cache keys_zone=rewind:2m;
server {
    listen 443 ssl;
    ssl_certificate /test/cert.pem;
    ssl_certificate_key /test/key.pem;
    location /media/ {
        proxy_pass http://127.0.0.1:8096/;
        proxy_set_header Host $http_host;
        proxy_set_header X-Forwarded-Proto https;
        proxy_set_header X-Forwarded-For $remote_addr;
        proxy_cache rewind;
        proxy_cache_key $uri;
        proxy_cache_valid 200 5m;
        add_header X-Cache $upstream_cache_status always;
    }
}
""")
        try:
            docker("run", "-d", "--name", proxy, "--network", "container:" + name,
                   "-v", temp + ":/test:ro", "-v", str(path / "default.conf") +
                   ":/etc/nginx/conf.d/default.conf:ro", NGINX)
            port = docker("port", name, "443/tcp").split(":")[-1]
            base = "https://127.0.0.1:" + port + "/media/"
            context = ssl.create_default_context(cafile=str(path / "cert.pem"))
            for attempt in range(30):
                try:
                    with urlopen(base + "rewind", context=context, timeout=10) as page:
                        assert page.url == base + "rewind/"
                        assert b"rewind-platform" in page.read()
                    break
                except URLError:
                    if attempt == 29:
                        raise
                    time.sleep(0.5)
            for asset in ("style.css", "app.js"):
                with urlopen(base + "rewind/" + asset, context=context, timeout=10) as response:
                    assert len(response.read()) > 100
            scheme = "Emby" if server == "Emby" else "MediaBrowser"
            headers = {"Authorization": scheme + ' Client="Rewind", Device="Browser", DeviceId="proxytest", Version="1.0.0"',
                       "Content-Type": "application/json"}
            body = json.dumps({"Username": "ViewerA", "Pw": password}).encode()
            with urlopen(Request(base + "Users/AuthenticateByName", body, headers), context=context, timeout=15) as response:
                token = json.load(response)["AccessToken"]
            if server == "Emby":
                headers["X-Emby-Token"] = token
            else:
                headers["Authorization"] += ', Token="' + token + '"'
            recap = base + "rewind/recap"
            try:
                for _ in range(2):
                    with urlopen(Request(recap, headers=headers), context=context, timeout=10) as response:
                        assert "no-store" in response.headers["Cache-Control"]
                        assert response.headers["X-Cache"] == "MISS"
                        assert json.load(response)["plays"] > 0
            finally:
                urlopen(Request(base + "Sessions/Logout", b"", headers), context=context, timeout=10).close()
            try:
                urlopen(recap, context=context, timeout=10).close()
            except HTTPError as exc:
                assert exc.code == 401
            else:
                raise AssertionError("Anonymous request received a recap")
            print("TLS proxy, authentication and cache isolation passed")
        finally:
            subprocess.run(["docker", "rm", "-fv", proxy], stdout=subprocess.DEVNULL)
