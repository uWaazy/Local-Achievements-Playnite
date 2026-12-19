# Local Achievements Addon (`v0.2.3`)

Optional Windows desktop plugin for [Millennium](https://github.com/SteamClientHomebrew/Millennium). The Playnite extension works independently without Millennium. When installed, this addon brings a native Steam-style game details layout to non-Steam shortcuts linked through **Local Achievements**. It does not unlock Steamworks achievements or modify your Steam account.

## Previews

### Grand Theft Auto VI
![Grand Theft Auto VI Preview](previews/with-addon.jpeg)

### REMATCH
![REMATCH Preview](previews/with-addon-1.jpeg)

### Fortnite
![Fortnite Preview](previews/without-addon-1.jpeg)

## Features (`v0.2.3`)

* **Steam-Native Playbar:** Displays `LAST PLAYED`, `PLAY TIME`, and `ACHIEVEMENTS` progress bar (with the 100% completion ribbon when all achievements are unlocked) directly beside the Play button.
* **Right-Sidebar Achievements Card:** Translucent Steam-style `ACHIEVEMENTS` card showing your latest unlocked achievement, progress bar, icon showcase with golden completion glow, and a quick button to open the full Achievements modal.
* **About the Game & Activity Feed:** Fills the left column with an expandable `ABOUT THE GAME` summary (description, developer, publisher, genres) followed by a chronological `ACTIVITY` feed of unlocked achievements grouped by date.
* **Full Achievements Modal:** Click any achievement progress element to inspect unlocked and locked achievements with descriptions, unlock dates, progress bars, and spoiler-safe hidden achievement handling.
* **Multi-Language UI:** Automatically follows your Steam / Playnite language (English, Portuguese, and Spanish).

## Build

Use Node.js 24 and npm. Run these commands from the repository root in PowerShell. The output directory is deliberately separate from Steam.

```powershell
npm.cmd install --prefix bin/MillenniumBuild --ignore-scripts --no-audit --no-fund --save-exact @steambrew/starlight@1.1.7
node --test "Millennium Addon/tests/progress.test.mjs"
$out = New-Item -ItemType Directory -Force "bin/MillenniumBuild/out"
& bin/MillenniumBuild/node_modules/.bin/starlight.cmd -d "Millennium Addon" -o $out.FullName --release pack
& bin/MillenniumBuild/node_modules/.bin/starlight.cmd inspect "$out/dev.uwaazy.localachievements.star"
```

## Install and update

In Playnite, open **Local Achievements** settings and use the Millennium Addon button:
* If Millennium is not installed, the button opens its official release page so you can install it first.
* When the addon is not installed, the button installs and enables it (optional).
* When a newer bundled version is available, Playnite notifies you on startup and the button updates directly to the latest version, restarts Steam cleanly, and refreshes your local snapshots automatically.

For a linked shortcut, **Update information and achievements** refreshes its local snapshot without editing Steam files or restarting Steam.

### Manual installation

1. Install Millennium separately (targets Millennium 3.7.0+ and the Steam desktop library on Windows).
2. With Steam closed, copy `dev.uwaazy.localachievements.star` to `<Steam>/millennium/plugins/`. Start Steam and enable **Local Achievements Addon** in Millennium's plugin settings.
3. In Playnite, link a non-Steam game with the local SuccessStory snapshot enabled.
4. Open the shortcut under the same Steam account to see the playbar stats, sidebar card, game info, and activity timeline.

## Data and limitations

The Lua backend reads only link and snapshot files in the standard installed Playnite data folder under `%APPDATA%/Playnite/ExtensionsData`. Portable installations with another data path are not supported. A matching game GUID, Steam account, shortcut ID, and enabled snapshot are required. Local executable paths and launch arguments are not sent to the panel. Achievement images are loaded on demand from supported HTTPS providers or local cached icons. Text is rendered as plain text, and locked secret details stay hidden.

The view refreshes approximately every 15 seconds while active. Steam client updates can change the navigation state or CSS classes used by the panel. Big Picture, controller navigation, and Steam overlay notifications are outside this build.

To uninstall, disable the addon, exit Steam, and remove its single `.star` file. Playnite links, backups, snapshots, and Steam shortcuts are preserved.
