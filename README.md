<p align="center">
  <img src="Windit/Assets/SquareTile150x150.png" width="128" alt="Windit icon">
</p>

<h1 align="center">Windit</h1>

<p align="center">
  <strong>A Reddit client for Windows Phone 8.1.</strong><br>
  Hand-written C#/XAML Silverlight, with themes, colours and typography extracted from the official Reddit Android app.
</p>

<p align="center">
  <strong>English</strong> · <a href="README.it.md">Italiano</a> · <a href="README.pl.md">Polski</a>
</p>

<p align="center">
  <a href="#features">Features</a> ·
  <a href="#install">Install</a> ·
  <a href="#use-it">Use it</a> ·
  <a href="#languages">Languages</a> ·
  <a href="#logs">Logs</a> ·
  <a href="#troubleshooting">Troubleshooting</a>
</p>

<p align="center">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="MIT license"></a>
  <img src="https://img.shields.io/badge/platform-Windows%20Phone%208.1-blue" alt="Platform: Windows Phone 8.1">
  <img src="https://img.shields.io/badge/language-C%23%2FXAML-orange" alt="Language: C#/XAML">
  <img src="https://img.shields.io/badge/UI-it%20%C2%B7%20en%20%C2%B7%20pl-informational" alt="UI: Italian, English, Polish">
</p>

Windit is a Reddit client for Windows Phone 8.1 Silverlight. It is not a port:
the code is hand-written C#/XAML and uses the phone's native APIs
(ApplicationBar, live tiles, tombstoning, Isolated Storage). The 7 themes, the
colours and the type scale come from the official Reddit Android app, converted
resource by resource. The project is free, MIT licensed, and has no middle-man
server: the phone talks to reddit.com directly.

## Features

| Feature | Android (original) | Windit |
|---|---|---|
| Home / popular / r/all feeds | ✓ | ✓ (Best/Hot/New/Top/Rising + time range) |
| Posts: text, link, images | ✓ | ✓ |
| Threaded comments + replies | ✓ | ✓ |
| Upvote/downvote, save | ✓ | ✓ |
| Search posts/subreddits/users | ✓ | ✓ |
| Subreddit page + subscribe | ✓ | ✓ |
| User page + history | ✓ | ✓ |
| Submit link/text | ✓ | ✓ |
| OAuth login (installed client + code) | ✓ | ✓ |
| 7 themes (alienblue, night, midnight, mint, pony, trees, anonymous) | ✓ | ✓ |
| Windit Sans / Roboto fonts | ✓ | ✓ |
| Native live tile (ShellTile) | ✓ | ✓ |
| Automatic it / en / pl UI | — | ✓ |
| Detailed file logs (JSONL) | — | ✓ |
| Desktop log reader | — | ✓ (WPF + ISETool) |

**Good for:** using Reddit from a Windows Phone 8.1 device, studying how a
classic Silverlight app is built, getting real logs of what the code does.

**Not for:** daily driving as a modern app. WP8.1 Silverlight is a 2014
platform, the app is not in the Store and not code-signed: you deploy it from a
PC with the SDK tools. And Reddit blocks many anonymous calls (403) from
datacenter and some home networks: reading and writing needs OAuth login with
your own client id.

## Install

You need Windows, Visual Studio 2013 (or MSBuild 12.0) and the Windows Phone
8.1 SDK: the WebKit bridge (`Windit.WebKit`) uses the `v120_wp81` phone
 toolset, which MSBuild 14 does not include. Full commands and requirements:
 [docs/BUILD.md](docs/BUILD.md).

**Build**: paste this into PowerShell, from the repo root.

```
msbuild Windit.sln /p:Configuration=Release /p:Platform="Any CPU"
```

This produces `Windit\Bin\Release\Windit_Release_AnyCPU.xap` (phone) and
`Windit.LogReader\bin\Release\Windit.LogReader.exe` (desktop).

**Deploy to the phone** (device connected and developer-unlocked):

```
"C:\Program Files (x86)\Microsoft SDKs\Windows Phone\v8.1\Tools\AppDeploy\AppDeployCmd.exe" /installlaunch C:\path\Windit_Release_AnyCPU.xap /targetdevice:de
```

The Windit tile appears on the Start screen. If the install fails with error
0x81030137, uninstall the app first and reinstall: `/uninstall` then
`/installlaunch`.

<details>
<summary><strong>Prefer deploying from Visual Studio?</strong> That works too.</summary>
<br>

Open `Windit.sln`, pick *Device* as the target and press F5. Visual Studio
builds, installs and launches the app with the debugger attached; the output
window also mirrors the logs (`[WinditLog]`).

</details>

## Use it

1. Launch Windit from the Start screen.
2. Go to *settings* → *Windit account (OAuth)* and paste the **client id** of
   an "installed app" registered at
   [reddit.com/prefs/apps](https://www.reddit.com/prefs/apps) (the registered
   redirect uri must match the one shown in settings).
3. Tap *save credentials*, then sign in from the profile. That's it: the feed
   loads.

Tips:
- Without login the app tries the public feeds, but Reddit answers 403 on many
  networks. The client id fixes that.
- Themes live in *settings* → *theme*: the 7 names and colours are the ones of
  the original Android app.
- The hardware back button navigates pages like any Silverlight app: no custom
  gestures to learn.

## Languages

The UI follows the phone language **automatically**: Italian, English and
Polish (`it`, `en`, `pl`). Strings live in `Windit/Themes/Strings_it.xaml`,
`Strings_en.xaml`, `Strings_pl.xaml`; at boot the app reads
`CultureInfo.CurrentUICulture` and loads the matching dictionary. Other
languages fall back to English. To add one: copy `Strings_en.xaml` to
`Strings_<lang>.xaml`, translate the values and add the file to
`Windit.csproj`.

## Logs

Every user action, network call, navigation, theme change and error is written
as JSONL into the phone's Isolated Storage. Three ways to read it:

```
test\SmokeTest.exe     # 27 asserts on JSON, markdown, log parsing
```

- **In the app**: the *logs* page with filter and export (they land in
  Pictures\SavedPictures).
- **From the PC**: `Windit.LogReader.exe` pointed at an extracted folder.
- **Remotely**: `ISETool.exe ts de {1B798ba3-dbdd-4ae5-9c0d-92f67f73a8ff} C:\folder`
  (the tool ships with the WP8.1 SDK).

Format and full commands: [docs/LOGGING.md](docs/LOGGING.md).

## Troubleshooting

<details>
<summary><strong>The feed answers "403 Forbidden"</strong></summary>
<br>

Reddit blocks anonymous API calls from many networks (datacenters, VPNs and
sometimes home networks too). It is not an app bug: you need OAuth login with
your own client id (see *Use it*). With an account, calls go to
`oauth.reddit.com` with a token and work.

</details>

<details>
<summary><strong>AppDeployCmd says "Verify that the device screen is unlocked"</strong></summary>
<br>

Remote install and launch need the phone awake with the screen unlocked.
Unlock it and retry, or tap the Windit tile on Start yourself.

</details>

<details>
<summary><strong>Install fails with error 0x81030137</strong></summary>
<br>

That is the update-on-existing-package refusal. Uninstall the app
(`/uninstall`) and reinstall with `/installlaunch`: that fixes it in most
cases.

</details>

## Development

```
Windit.sln                  solution: phone app + log reader
Windit/                     WP8.1 Silverlight app (produces the .xap)
  Themes/                   7 themes, Typography, XAML icons, Strings_it/en/pl
  Views/                    Silverlight pages
  Net/                      HttpWebRequest + OAuth + Reddit API
  Logging/AppLog.cs         JSONL logs in Isolated Storage
Windit.LogReader/           desktop WPF log reader (.NET 4.5)
tools/                      APK asset extraction + checks
test/SmokeTest.cs           shared-logic tests (27 asserts)
extracted/                  extraction output (EXTRACTION_REPORT.md)
docs/                       BUILD.md, LOGGING.md, FEATURES.md
```

Asset extraction from the APK is reproducible with `tools/extract_assets.py`;
40 icons are verified pixel-perfect by `tools/verify_paths.py`. Full report:
[extracted/EXTRACTION_REPORT.md](extracted/EXTRACTION_REPORT.md).

## Good to know

- The app only uses the phone's APIs: no analytics, no middle-man server. Logs
  stay in Isolated Storage until you export them.
- Vector icons come from
  [Modern UI Icons](https://github.com/Templarian/WindowsIcons) (CC BY 3.0).
- The built-in browser used for web login runs on
  [MetroSurf](https://github.com/MetroSurf/MetroSurf)'s WebKit engine
  (`webkit.dll` + `wkwp.dll`, shipped as-is).
- "Windit" is the only brand shown in the app; the hosts `reddit.com` and
  `redd.it` remain because they are the API endpoints.

## License

MIT, see [LICENSE](LICENSE). Modern UI Icons are CC BY 3.0
(Templarian/WindowsIcons). The WebKit engine (`webkit.dll`, `wkwp.dll`,
`libEGL.dll`, `libGLESv2.dll`, `icudt77l.dat`, `cacert.pem`) comes from
[MetroSurf](https://github.com/MetroSurf/MetroSurf): credit to MetroSurf for
the browser. The fonts from the original APK belong to their
owners; they are used here only to study the layout.