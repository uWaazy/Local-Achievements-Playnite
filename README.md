# Local Achievements (Steam Tools Tracker)

A generic Playnite plugin designed to synchronize local Steam achievements and inject them seamlessly into the SuccessStory plugin database. This tool is built specifically for environments utilizing local `.lua` and `.bin` files (**Steam Tools**, **Lua Tools**, and **GreenLuma** setups using `stplug-in`).

## Why is this plugin not on the official Playnite Add-on Store?

A submission to the official Playnite Add-on Database ([`JosefNemec/PlayniteAddonDatabase#539`](https://github.com/JosefNemec/PlayniteAddonDatabase/pull/539)) was closed by Playnite's creator (Josef Nemec) with the following note:

> *"This is going to be a no go for the addon DB since it's integration for a tool designed for piracy."*

Because of that, **Local Achievements** is distributed exclusively through this GitHub repository and includes a built-in auto-updater that checks GitHub Releases directly.

## Features

* **Offline Synchronization:** Reads local Steam binary files and schemas to recover accurate achievement unlock dates.
* **Automatic Tagging:** Scans your library and automatically applies a "Steam Tools" tag to supported games.
* **SuccessStory Integration:** Temporarily hides supported games from SuccessStory during gameplay to prevent data overwriting, silently injecting the correct data once the game is closed.
* **Playtime Sync:** Imports the hours played from Steam (`localconfig.vdf`) into Playnite for Steam Tools / Lua Tools games. If Steam has more playtime than Playnite, Playnite is updated to the Steam value; if Playnite has equal or more, nothing changes.
* **Automatic Restore:** If SuccessStory refreshes a Steam Tools game and drops its unlocked achievements, the plugin restores them within a few seconds and offers to restart Playnite right on screen (showing the game and achievement count) and via notification. It can be turned off in the plugin settings.
* **Automatic Updates:** Checks GitHub Releases when Playnite starts and, when a new version exists, shows the installed and new version numbers plus what changed. One click downloads the release, verifies its SHA-256 and installs it, with automatic rollback if anything fails. Choose a window, a Playnite notification only, or no checks in the plugin settings.
* **Localization:** Native support for English (en-US), Portuguese (pt-BR), and Spanish (es-ES).

## Installation

1. Navigate to the Releases page of this repository.
2. Download the `.pext` directly or extract it from the release ZIP. The release notes list a separate SHA-256 checksum for each download.
3. Drag and drop the `.pext` file into your open Playnite window, or install it manually via the Playnite menu: Add-ons > Install extension file...

## Usage

* Right-click any supported game and open the **Local Achievements** submenu: **Sync Achievements**, **Playtime** (**Sync from Steam**, plus optional **Edit in Steam...** and **Send from Playnite to Steam**), or **Copy Diagnostic Report**.
* The plugin will automatically scan for new games and sync data in the background upon application startup or library updates.

## Non-Steam Integration & Optional Millennium Addon

Select any non-Steam game in Playnite and open **Local Achievements → Non-Steam integration** to create, link, or manage a Steam shortcut with artwork, playtime sync, and local achievement snapshots.

### Optional Millennium Addon (`v0.2.3`)

The [Local Achievements Addon](Millennium%20Addon/README.md) for [Millennium](https://github.com/SteamClientHomebrew/Millennium) is **completely optional**. Without it, Playnite still manages your non-Steam shortcuts, custom artwork, and playtime sync normally. With the addon installed, linked non-Steam shortcuts gain a native Steam-style details page displaying `LAST PLAYED`, `PLAY TIME`, `ACHIEVEMENTS` progress (including the 100% completion ribbon), a translucent `ACHIEVEMENTS` sidebar card, `ABOUT THE GAME`, and an `ACTIVITY` achievement unlock timeline.

| Without Millennium Addon | With Millennium Addon (`v0.2.3`) |
| :---: | :---: |
| ![Without Millennium Addon](Millennium%20Addon/previews/without-addon.jpeg) | ![With Millennium Addon](Millennium%20Addon/previews/with-addon-1.jpeg) |

* **Install / Update in Settings:** Open **Local Achievements** settings in Playnite and click the Millennium Addon button. It automatically detects whether the addon is not installed (optional), up to date, or has a newer bundled version available. Playnite also notifies you on startup whenever an addon update is ready.
* **Instant Refresh:** Updating the addon or closing a linked game automatically refreshes local snapshots. You can also use **Update information and achievements** inside the Non-Steam window to refresh metadata and achievements without restarting Steam.

### How to use Non-Steam integration

For changes to Steam files, the plugin requests a normal Steam shutdown, waits up to 45 seconds, writes safely with `.la-*.bak` backups, and reopens Steam automatically.

1. Choose **Add, update or repair shortcut** and select a launch action. The editor reads Playnite File actions, compatible library actions (including Epic launcher URLs), and automatically discovers executables inside the game's install folder (prioritizing `gamelaunchhelper.exe` for Xbox / Game Pass games). You can also use **Choose executable…** (supports `.exe` and `.lnk` shortcuts) or **Enter path manually…** for protected `C:\XboxGames` / `WindowsApps` folders.
2. Select the artwork slots to replace (`Cover`, `Horizontal`, `Hero`, `Logo`, `Icon`). Playnite media and `ExtraMetadata` are loaded automatically, and each slot includes **Choose…** for local files and **Search online…** to browse SteamGridDB (auto-detecting your existing Playnite SteamGridDB API key if installed) or Steam Store artwork dynamically.
3. **Play via Steam** is enabled by default for new links and can be disabled. Legacy links without an explicit preference default to enabled in the editor. Saving a choice or restoring the original action keeps that preference. At startup the plugin repairs missing or competing Playnite actions for verified shortcuts already configured to launch through Steam. Launch through Steam with configurable folder tracking and delay, while preserving the previous play actions for restoration. Other play actions and automatic library launching are temporarily disabled when this option is enabled.
4. Review the affected files and confirm.

### Time, local progress, recovery and removal

* **Playtime Sync:** Export Playnite playtime to Steam, import from Steam to Playnite, or keep totals unchanged. Automatic higher-total imports recover sessions played directly from Steam.
* **Local Snapshots & Sessions:** Session logs are saved under `NonSteam/sessions`, and SuccessStory achievement + metadata snapshots are saved under `NonSteam/<GUID>.progress.json` for the optional Millennium Addon. No official Steamworks achievements are unlocked or modified.
* **Recovery & Removal:** Use **Link an existing shortcut**, **Copy selected shortcut from userdata/0**, **Restore original action**, **Unlink**, or **Back up and remove** (with full **Restore removed shortcut** support from `NonSteam/backups/removals`). Replaced Steam files always keep adjacent `.la-*.bak` backups.



## More Playnite Projects by uWaazy

* **[Backloggd Sync](https://github.com/uWaazy/backloggd-sync-playnite)** — Syncs your Playnite playtime, completion status, ratings, and favorites with Backloggd.
* **[Your Gamer Profile Sync](https://github.com/uWaazy/ygp-sync-playnite)** — Syncs your Playnite playtime with Your Gamer Profile.
* **[Dune Crimson](https://github.com/uWaazy/dune-crimson)** — Custom theme for Playnite Desktop Mode.
