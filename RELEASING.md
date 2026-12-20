# Releasing Rewind

## Before enabling Actions

Use a repository intended for distribution. Review the project license and third-party terms. Keep deployment credentials and production workflows outside this repository. Restrict creation and modification of `v*` tags to trusted maintainers. Only tag reviewed commits. Enable GitHub Actions, GitHub-hosted Linux x64 and ARM64 runners and artifact attestations. Check plan availability before using a private repository.

## Checks and releases

- Branch pushes run lint, calculation tests and package verification. Pull requests, pushes to main, manual checks and the nightly run at 03:17 UTC also run the server matrix.
- The [integration workflow](.github/workflows/integration.yml) runs against pinned Linux images for Emby and Jellyfin on both architectures. Each runner receives the same candidate files. It checks login, native scheduling, upgrades, Playback Reporting, movie and series metadata, proxy routing and cache isolation.
- A tag of the form `v1.2.3` runs the full suite and then [prepares a draft](.github/workflows/release.yml). The tag supplies the assembly version (1.2.3.0). Existing published versions must be strictly older. Use stable tags only.
- The release job verifies the tested files, generates GitHub build provenance, and creates a draft with generated notes. It never publishes the draft or deploys a plugin. A pushed tag, workflow run, CI artifacts and provenance can be visible before the release is published. Do not push a tag for a private rehearsal.
- Review the draft, compare checksums, check the notes for private information and verify the tag and manifest. Publish manually as the latest stable release only after approval. Keep previous release assets available. Finish or discard each draft before tagging the next version so the newest manifest includes every published version.

## Local rehearsal

From a clean source tree without `dist/`, `previous/` or `release-assets/`, run the following. Substitute the intended GitHub slug for the example. No GitHub writes occur.

```sh
python3 scripts/prepare-release.py --repository example/rewind --tag v1.0.0
python3 tests/smoke.py
```

For a subsequent release, put the previous stable release's five assets in `previous/` first and supply both `--previous-tag v1.0.0` and `--tag v1.0.1`. The script verifies SHA-256 checksums, extracts only the expected DLLs, and retains the previous Jellyfin manifest entries. The first run uses a local 0.0.0.0 build of the same source to exercise the upgrade mechanism. This cannot establish compatibility with older source code. CI fetches the latest stable release automatically once available.

The five candidate files in `release-assets/` are the two versioned ZIP files, `Rewind.dll`, `manifest.json` and `SHA256SUMS`. For a normal local build, `python3 scripts/build.py` omits the repository manifest unless given `--repository OWNER/REPO`.

Run each test with SERVER set to Emby or Jellyfin and IMAGE set to its matching Docker image from the matrix.

```sh
python3 tests/docker.py "$SERVER" "$IMAGE"
PREVIOUS_VERSION="$(cat previous/version.txt)" REWIND_VERSION="$(cat dist/version.txt)" \
  python3 tests/upgrade.py "$SERVER" "$IMAGE" previous
python3 tests/integration.py "$SERVER" "$IMAGE"
```

The Jellyfin upgrade test redirects package URLs to a temporary repository inside a Docker network. It installs the old version through the catalog and invokes **Update Plugins** for the candidate. The Emby test replaces the DLL while the server is stopped. Both tests change the underlying playback history before restart to detect unwanted snapshot regeneration.

## Emby catalog submission

Follow [Emby's catalog process](https://dev.emby.media/doc/plugins/dev/Getting-your-plug-in-in-the-catalog.html) and review its development policy before submission. Start with a community beta and collect feedback. Request a developer ID once the plugin is stable. Submission and future uploads are separate manual actions.

| Field | Value |
| --- | --- |
| Package | Rewind |
| Package GUID | `bf594fbd-5811-46c0-a47c-9576241f0643` |
| File | `Rewind.dll` |
| Tested baseline | Emby Server 4.9.3.0 |
| Dependency | Playback Reporting |
| Short description | Personalized annual movie and TV recaps for each viewer |
| Overview | Rewind prepares annual snapshots for all accounts. Viewers sign in at /rewind/ to explore their watch time, favorite series, movies, genres and cast. |

Keep both plugin GUIDs stable across releases. Confirm the uploaded assembly version and target compatibility, supply artwork and release notes, and test the catalog update on a disposable installation before announcing availability.
