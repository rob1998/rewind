# Rewind server guide

## Install

1. Install Playback Reporting for your server and confirm it is recording playback. Keep enough history for the entire recap period. Rewind reads the server data directory's `playback_reporting.db` using native SQLite. It cannot recover expired history.
2. Stop the server. Extract **one** package into the plugin directory shown by your server. Keep the two builds separate.

| Server | Package | File relative to plugins | Viewer path |
| --- | --- | --- | --- |
| Emby | Rewind-Emby-X.Y.Z.zip | Rewind.dll | /rewind/ |
| Jellyfin | Rewind-Jellyfin-X.Y.Z.zip | Rewind/Jellyfin.Plugin.Rewind.dll | /rewind/ |

3. Restart and open **Dashboard → Plugins → Rewind**. Check the viewer link before sharing. Emby uses its reported remote address when available. The dashboard can fall back to the browser address. To override it, enter the public server URL including any proxy base path, such as `https://media.example.org/video`. Omit the viewer path. This setting only changes the link.
4. Choose the annual publication date and save your settings. To rebuild immediately, select **Regenerate all recaps now** and confirm. This also works when automatic generation is off.

Use HTTPS. Forward the server API, authentication headers and image routes through the same origin. Plain HTTP login is limited to localhost and 127.0.0.1. No additional web service, domain, API key or client extension is required.

## Plugin updates

**Jellyfin** supports native updates through a custom plugin repository. Add this URL in **Dashboard → Plugins → Repositories**.

```text
https://github.com/rob1998/rewind/releases/latest/download/manifest.json
```

Install Rewind from the catalog and restart Jellyfin. Use the server's **Update Plugins** task to discover newer compatible builds. Restart after installation when prompted. Avoid leaving a second manually installed copy of the DLL. Back up your configuration and snapshots before migrating.

**Emby** currently requires manual updates. Stop Emby, replace `Rewind.dll` with the verified release DLL and restart. A GitHub release alone does not register Rewind in Emby's catalog.

**Refresh Rewind** generates snapshots. It does not update the plugin. See the [release guide](../RELEASING.md) for the automated checks, draft workflow and Emby catalog process.

## Annual publication

Both servers list **Refresh Rewind** under their native Scheduled Tasks. No external scheduler is needed. Startup and daily checks at 03:00 server time fill missing snapshots for all accounts. By default the edition switches on December 1 at 03:00. Earlier in the year the previous edition is active. Each snapshot covers the selected calendar year up to generation, so a late installation includes later activity still in the database. Existing snapshots remain frozen until a rebuild. Accounts without qualifying playback get an empty result. Turning off automatic generation pauses these checks. It leaves saved recaps in place.

### Regenerate all recaps now

Administrators can start a one-time rebuild from the Rewind settings page. The button uses the saved publication date and starts **Refresh Rewind** for every account without changing the automatic generation setting. Starting the native task directly only runs the routine check.

A rebuild replaces the published edition using the playback history still available. Back up the snapshots first if records have expired. **Generation history** shows the last run's edition, local completion time, result and number of accounts processed, including empty recaps. Routine checks with no work leave that record intact. History starts with the first generation on a version that records it.

The server stores private JSON under `data/Rewind/<year>/`. Protect this directory and its backups. Never expose it as a static web directory. Remove obsolete snapshots according to your retention policy. The login page is public. The recap endpoint takes its identity from the authenticated server session. The browser requests artwork with that session and attempts to log out after loading. Closing the recap clears the display. A failed logout or interrupted load can leave a session on the server.

Emby reads library metadata from its local library database. Jellyfin uses its library API. Missing metadata can limit credits, artwork and release stories. Actor rankings count distinct movies and series. Server rankings omit the population size and are suppressed for small groups.

## Build and test

Use Python 3.11+, Node.js 22 with npm, the .NET 11 SDK and native SQLite. Builds restore dependencies from npm and NuGet.

```sh
python3 scripts/build.py
python3 tests/packages.py
python3 tests/smoke.py
python3 tests/docker.py Emby
python3 tests/docker.py Jellyfin
```

The build produces two versioned ZIP files, the standalone Emby DLL and SHA-256 checksums in `dist/`. Docker tests start disposable servers on random loopback ports and inject synthetic playback databases. Pass an optional second argument to select a Docker image with a specific tag. Tests cover two accounts, anonymous access, snapshot isolation, dashboard resources, configuration changes and logout.

## Playback Reporting integration checks

Run `python3 tests/integration.py SERVER IMAGE` with a server and image from [the CI matrix](../.github/workflows/integration.yml). This needs Docker, FFmpeg with libx264, curl and OpenSSL. It downloads checksum-pinned Playback Reporting builds, generates media and NFO files, streams one movie and two episodes, and checks grouping, credits, posters, account isolation and the HTTPS proxy. Allow several minutes for playback.

The following installations were also checked manually in disposable Linux ARM64 containers. The reporting plugins created their own databases. These checks are separate from the automated fixture tests above.

| Server | Playback Reporting | Library and accounts |
| --- | --- | --- |
| Emby 4.9.3.0 | 2.1.0.7 | Two movies and one TV episode on one account |
| Jellyfin 12.4.0 | 19.0.0.0 | Two movies watched by separate accounts, plus two episodes of one series in a separate test |

To repeat the checks on a new server version, use a fresh server profile.

1. Install the matching Playback Reporting release from that server's catalog and install Rewind. Restart and confirm both plugins loaded.
2. Scan playable MP4 files with local NFO metadata, a shared actor, a genre, a studio and local poster images. For TV, put the cast and poster on the parent series.
3. Stream each title and send playback start, progress and stop events. The checks used 40-second sessions through the server APIs. Confirm the recorded durations in Playback Reporting.
4. Select **Regenerate all recaps now** and confirm. Compare each signed-in viewer's recap with their playback records. Check totals after rounding the aggregate, distinct cast titles, genres, studio names and poster links. Verify actor IDs against the server's item details.
5. Check that the other account's viewing history stays private.

These checks used generated media and API clients. They do not cover every native player, external metadata provider, proxy configuration or server version. Test your own setup before sharing the link.

## Proxy and architecture checks

Emby 4.9.3.0, Emby 4.10.3.0 and Jellyfin 12.4.0 were run as Linux x86-64 containers under Docker emulation on ARM64. Browser tests used Nginx with local TLS termination and a stripped `/media/` prefix. The test browser trusted a temporary self-signed certificate. The x86-64 tests used fixture history and scanned local movies. The real Playback Reporting tests above ran on ARM64.

For this setup, forward the whole `/media/` prefix to the server root, including the API. Set the public address override to `https://media.example.org/media`. Check that the generated link ends in `/media/rewind/` on both servers. Preserve the Authorization and X-Emby-Token headers and disable shared caching for personalized responses.
