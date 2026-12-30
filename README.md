<div align="center">

<img src="Launcher/Resources/Drawable/smapi_icon.png" width="128" alt="SMAPI icon">

# SMAPI Launcher

**Stardew Valley + SMAPI, running natively on Android — no PC required.**

[![Platform](https://img.shields.io/badge/Android-9%2B%20%C2%B7%20arm64-3ddc84?style=flat-square&logo=android&logoColor=white)](https://github.com/NRTnarathip/SMAPI-Android-Launcher/wiki/How-To-Install-SMAPI)
[![.NET](https://img.shields.io/badge/.NET-9-512bd4?style=flat-square&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com)
[![License](https://img.shields.io/badge/license-GPL--3.0-blue?style=flat-square)](LICENSE)
[![Discord](https://img.shields.io/badge/Discord-SMAPI%20Thailand-5865f2?style=flat-square&logo=discord&logoColor=white)](https://discord.gg/cHPWYe2RYb)

<a href="https://github.com/Nathwngs/SMAPI-Android-Launcher/releases/latest">
  <img src="https://img.shields.io/badge/%E2%AC%87%EF%B8%8F%20Download%20APK-latest%20release-2ea44f?style=for-the-badge" alt="Download APK" height="44">
</a>

</div>

<br>

<p align="center">
  <img src="Launcher/docs/images/home.png" width="320" alt="SMAPI Launcher home screen showing launcher, game and SMAPI status">
</p>

## About

This is an SMAPI Android Launcher that runs **Stardew Valley with SMAPI mods** directly on your device.

It clones the game you already own, extracts its assemblies, applies Harmony patches,
and boots a custom Mono runtime — all from a small Material 3 interface. No modified game APK,
no PC, no reinstalling the game.

> [!IMPORTANT]
> **Modification Notice (GNU GPL v3.0):** This repository is a modified fork based on
> [NRTnarathip/SMAPI-Android-Launcher](https://github.com/NRTnarathip/SMAPI-Android-Launcher),
> modified on **2026-12-29 – 2026-12-30** and distributed under the same
> [GNU General Public License v3.0](LICENSE). All credit for the original launcher, Mono runtime
> integration, and AssemblyStore v2 work belongs to **NRTnarathip** and upstream contributors.

> [!NOTE]
> This project only works with the **official Stardew Valley app from the Play Store or Galaxy Store**.
> Modified or pirated game builds are not supported.

## Screenshots

<table>
  <tr>
    <td align="center"><img src="Launcher/docs/images/mods.png" width="220" alt="Mods page with search, filter chips and mod switches"><br><sub>Mods</sub></td>
    <td align="center"><img src="Launcher/docs/images/log.png" width="220" alt="SMAPI log page with severity filters"><br><sub>Log</sub></td>
    <td align="center"><img src="Launcher/docs/images/saves.png" width="220" alt="Saves page with farm cards"><br><sub>Saves</sub></td>
  </tr>
  <tr>
    <td align="center"><img src="Launcher/docs/images/settings.png" width="220" alt="Settings page with theme, orientation and SMAPI toggles"><br><sub>Settings</sub></td>
    <td align="center"><img src="Launcher/docs/images/mod-actions.png" width="220" alt="Mod actions menu"><br><sub>Mod actions</sub></td>
    <td align="center"><img src="Launcher/docs/images/mod-json-editor.png" width="220" alt="Built-in mod JSON editor"><br><sub>JSON editor</sub></td>
  </tr>
</table>

### Enhanced Features (v2.4.1)

<table>
  <tr>
    <td align="center"><img src="Launcher/docs/images/v2.4.1/mod-health.jpg" width="220" alt="Mod health & conflict dialog with Auto-Fix and Safe Mode"><br><sub>Mod Health &amp; Safe Mode</sub></td>
    <td align="center"><img src="Launcher/docs/images/v2.4.1/mod-updates.jpg" width="220" alt="Mod update checker dialog with direct download link"><br><sub>Mod Update Checker</sub></td>
  </tr>
  <tr>
    <td align="center"><img src="Launcher/docs/images/v2.4.1/smapi-files.jpg" width="220" alt="SMAPI Files exposed via Android DocumentsProvider"><br><sub>SMAPI Files (DocumentsProvider)</sub></td>
    <td align="center"><img src="Launcher/docs/images/v2.4.1/settings-enhanced.jpg" width="220" alt="Thai Settings with Language, Backup All Saves, and Classic Mode"><br><sub>Thai UI · Backup · Classic Mode</sub></td>
  </tr>
</table>

## Features

| | Feature | What it does |
|:-:|---------|--------------|
| 🧩 | **Mod manager** | Install one or many `.zip` / `.rar` / `.7z` archives at once, import unpacked mod folders via SAF, toggle mods on or off, search, filter **All / Enable / Disable** with live counts, sort by date / name / size, and page through the list. |
| 🩺 | **Health & conflict map** | Pre-launch analyzer scans `manifest.json` dependencies and Content Patcher `content.json` (`Load` / `EditImage` / `EditMap` / `EditData`) conflicts, showing badges and one-tap **Auto-Fix** & **Safe Mode** (disable all broken mods). |
| 🔎 | **Mod update checker** | Queries `smapi.io/api/v3.0/mods` (`Platform=Android`) for newer mod versions, direct download links, and compatibility warnings (`Broken`, `Obsolete`, `Unofficial`, `Workaround`). |
| 🧠 | **Crash & error diagnosis** | Translates common SMAPI stack traces into plain language with jump-to-mod links, and detects silent Android kills (OOM/LMK with RAM usage, native crash, ANR) via Android 11+ `ApplicationExitInfo`. |
| 📂 | **SMAPI Files (`DocumentsProvider`)** | Exposes `Mods`, `Saves`, and `ErrorLogs` directly to Android's system `DocumentsUI` (with Settings button and Home Screen shortcut) without requiring restricted `Android/data` access or Shizuku. |
| 🌐 | **Languages** | Switch between **Auto (System)**, **English**, and **ไทย (Thai)** in Settings. |
| ✏️ | **Mod actions** | Tap a mod to view issues/updates, open its folder, edit `manifest.json`, edit any JSON file in the mod, or delete it. |
| 🗂️ | **JSON editor** | Lists every `.json` in a mod off the UI thread and edits them as a form or raw JSON, then saves back to the same file. |
| 📜 | **Log viewer** | Severity chips (INFO / DEBUG / TRACE / WARN / ERROR), paged view, error diagnosis banner, and tap a mod name in the log to jump straight to its card in Mods. |
| 📤 | **Share log** | Uploads the SMAPI log to [smapi.io/log](https://smapi.io/log) and copies a Discord-ready report (link + versions) to the clipboard; unchanged logs reuse the cached link. |
| 💾 | **Save manager** | Lists each farm with its farm type, in-game date and season, gold and play time. Import `.zip` / `.rar` / `.7z` saves, export any save to `.zip`, or **Backup All Saves** to a single `.zip` from Settings before uninstalling/switching builds. |
| ↩️ | **Classic mode** | One toggle in Settings disables all extra pre-launch analyzers, update badges, and crash banners so the launcher behaves like the stock upstream UI without uninstalling. |
| ⬇️ | **SMAPI manager** | Check, download and Install / Reinstall / Uninstall SMAPI without touching your game. The zip is validated by content (Android SMAPI build, 4.5.2.3+) and your `settings.json` is kept when updating. |
| 🔄 | **Launcher updates** | Built-in checker shows the latest launcher release and opens the download page when an update is available. |
| ⚙️ | **SMAPI settings** | Toggle **Disable All Mods** (NoMods), **ADB Integration**, **Skip Intro**, **Rewrite Cache**, and **Quick Hotkey Bar (Keys)** directly from Settings, with an unavailable notice if `settings.json` is missing. |
| 🎨 | **Themes & layout** | Dark and Christmas themes, plus launcher screen orientation (Auto / Portrait / Landscape). |
| 📌 | **Play Game shortcut** | Adds a home-screen shortcut that opens the launcher and starts the game right away. |
| 📊 | **Status panel** | Launcher, game and SMAPI versions, git commit, build code, build date and install state at a glance. |
| 🛠️ | **Diagnostics** | Built-in install debug log viewer (Settings → Install Debug Log) and long-press **+ Add** to inspect install traces. |

## Requirements

- Android **9.0 (API 28)** or newer
- **64-bit** device (`arm64-v8a`) — 32-bit devices are not supported
- Stardew Valley **1.6.15.3 or newer** installed from the **Play Store** or **Galaxy Store**
- SMAPI **4.5.2.3 or newer** — the launcher can install and update it for you
- Internet connection for SMAPI download, update checks and log upload (everything else works offline)

## Install

1. Download the latest APK from the [Releases page](https://github.com/Nathwngs/SMAPI-Android-Launcher/releases/latest).
2. Install it, then open **SMAPI Launcher**.
3. On the **SMAPI** card tap **Check Update** → **Download** if a newer SMAPI is available, then **Install** and pick the downloaded SMAPI Android zip (the launcher validates it for you).
4. Tap **Play Game**.

Full walkthrough with screenshots: **[How To Install SMAPI →](https://github.com/NRTnarathip/SMAPI-Android-Launcher/wiki/How-To-Install-SMAPI)**

<sub>Building from source or working on the launcher? See [Launcher/docs/building.md](Launcher/docs/building.md).</sub>

## Community & credits

- Original launcher by **[NRTnarathip](https://github.com/NRTnarathip/SMAPI-Android-Launcher)**
- 💬 **[SMAPI Thailand & Global Discord](https://discord.gg/cHPWYe2RYb)** — support and modding chat
- Thanks to **Eky-Team** for the guides and resources on patching .NET 8 to .NET 9
- Thanks to **Pathoschild** for SMAPI, guidance and the Stardew modding community

## Running PC logic tests

Core analysis modules (`ModAnalyzer/`) are pure `.NET 9` and can be verified on desktop without an Android device:

```powershell
dotnet run --project ModAnalyzer.Tests/ModAnalyzer.Tests.csproj -c Release
```

## Star History

<a href="https://star-history.com/#NRTnarathip/SMAPI-Android-Launcher&Date">
  <img src="https://api.star-history.com/svg?repos=NRTnarathip/SMAPI-Android-Launcher&type=Date" alt="Star History Chart" width="640">
</a>

## License

[GNU General Public License v3.0](LICENSE)
