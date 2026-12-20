<p align="center">
  <img src="docs/rewind.svg" width="300" alt="Rewind">
</p>
<h3 align="center">Your year in movies and TV, on Emby and Jellyfin.</h3>
<p align="center">
  <a href="https://github.com/rob1998/rewind/raw/main/docs/rewind.mp4"><strong>Download the 24-second demo</strong></a> &nbsp;·&nbsp;
  <a href="#quick-start">Quick start</a> &nbsp;·&nbsp;
  <a href="docs/guide.md">Server guide</a> &nbsp;·&nbsp;
  <a href="#contribute">Contribute</a>
</p>

https://github.com/user-attachments/assets/f658c71d-33a1-4ae5-b998-0020666e74b8

Which show took over your evenings? Who kept turning up in your favorite films? Rewind turns your Playback Reporting history into an animated recap, with posters from your library and a quiz before the big reveal.

Each viewer opens the same link and signs in with their own server account. Rewind runs inside your media server. You don’t need a separate app, domain or API key.

## Inside a recap

| | What you’ll discover |
| --- | --- |
| **The favorites** | Films ranked by watch time, shows by distinct episodes and actors by the number of different films and series you watched. |
| **The surprises** | What you started on release day, which library addition you watched first and how you ranked among active viewers on your server. |
| **The routine** | Your busiest day, longest streak, favorite hour and how your viewing changed month by month. |

Stories depend on your history and library metadata. Rankings stay hidden for small groups. The demo uses fictional viewing history, original artwork and AI narration generated with OpenAI’s Marin voice.

## Quick start

1. Install **Playback Reporting** and check that it’s recording plays. Keep enough history for the year you want to recap.
2. [Download the matching ZIP](https://github.com/rob1998/rewind/releases/latest) or [use the Jellyfin catalog](docs/guide.md#plugin-updates). For manual installation, stop your server, extract the ZIP into its plugins directory and restart.

   | Server | Package | Installed path |
   | --- | --- | --- |
   | Emby | `Rewind-Emby-X.Y.Z.zip` | `plugins/Rewind.dll` |
   | Jellyfin | `Rewind-Jellyfin-X.Y.Z.zip` | `plugins/Rewind/Jellyfin.Plugin.Rewind.dll` |

3. Open **Dashboard → Plugins → Rewind**. Check the publication date and share the HTTPS link ending in `/rewind/`.

By default, **Refresh Rewind** publishes recaps for all accounts on **December 1 at 03:00** server time. Startup and daily checks fill in missing recaps. Saved editions stay frozen until you choose **Regenerate all recaps now**. A rebuild can only use history that Playback Reporting still has.

Read the [server guide](docs/guide.md) for [updates](docs/guide.md#plugin-updates), [scheduling and privacy](docs/guide.md#annual-publication) and [reverse proxies](docs/guide.md#proxy-and-architecture-checks).

## Contribute

Ideas, bug reports, forks and pull requests are welcome. Have a story you’d love to see in your recap? Open an issue and tell us what would make it interesting. For bugs, include your server and plugin versions and a few steps to reproduce the problem. Keep account details, tokens and viewing history private.

[Build and test locally](docs/guide.md#build-and-test) · [Playback Reporting checks](docs/guide.md#playback-reporting-integration-checks) · [Release guide](RELEASING.md)

Rewind is available under the [MIT License](LICENSE). Emby, Jellyfin and Playback Reporting have their own licenses.
