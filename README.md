# OptiWin

Makes Windows calmer, faster and nicer to look at: a Mac or Linux look in one click, fewer apps slowing down startup, a terminal that works like on Linux and macOS, and no more ads, nags or web results in search. One small app, nothing to install, and everything it changes can be undone.

![OptiWin home screen](docs/home.png)

## Get it

1. Download **OptiWin.exe** from the [latest release](https://github.com/ElyasAhm4di/opti_win/releases/latest).
2. Double-click it.

That is the whole setup. OptiWin is a single file of about 400 KB that uses the .NET runtime already built into Windows.

The first time, Windows may say "Windows protected your PC" because the file is not signed with a paid certificate. Choose **More info**, then **Run anyway**. Some antivirus programs also hold an unknown program for a moment while they look at it.

To look around without changing anything on your PC, start it in demo mode:

```bash
OptiWin.exe --demo
```

## How it works

- **One click.** "Review and apply" on the home screen gathers everything worth changing: the recommended settings (safer files, no ads or nags, a search that stays on your PC) and the apps that do not need to start with Windows. You see the full list and can untick anything before it applies.
- **A whole look in one click.** Pick Mac, Linux or Clean Windows; see [Looks](#looks).
- **Nothing changes without your say-so.** OptiWin reads your settings and shows what it suggests. Every setting also has its own switch that acts at once.
- **Everything can be undone.** Before a setting is changed for the first time, its original value is saved. History lists what OptiWin changed, with an Undo button per line and an "Undo all".
- **Only what it changed.** A setting that was already the way OptiWin recommends shows "Already set" and is left alone.
- **Administrator rights only when needed.** Settings that need them carry a shield; Windows asks once per batch.
- **No surprise restarts.** When File Explorer must restart to show a change, a bar offers it. The only exception is a look: its review says beforehand that the taskbar restarts for a second, so the result shows at once.
- **It notices when Windows undoes your choices.** After an update resets a setting, the home screen says so and offers to turn it back on.
- **Always the latest.** When a newer version is out, the home screen says so. Open the new file and it closes the old window by itself.
- **It points out two antivirus programs running at once,** a common reason for a slow PC, and opens Installed apps so you can keep just one. It never uninstalls or switches off an antivirus itself.

Each setting unfolds to show exactly what is changed, and for the visible ones, a before/after sketch.

![A section with a setting unfolded](docs/section.png)

The window follows your Windows light or dark mode and accent colour, has a see-through sidebar on Windows 11 (the same Mica material as the Settings app), works entirely from the keyboard (Ctrl+K or `/` jumps to search), exposes every control to screen readers, and honours the "animation effects" setting of Windows.

## Looks

Three looks, each a set of ordinary settings you can review, untick and undo:

| Look | What changes |
|---|---|
| **Mac** | Taskbar icons in the centre, like a dock, and a taskbar that hides until you move the pointer to the bottom edge. No search box, Task view, Widgets or Copilot button. An empty desktop, and a dusk wallpaper. |
| **Linux** | Dark mode, everything on the left like a desktop panel, the same tidy taskbar, an empty desktop and a northern-lights wallpaper. |
| **Clean Windows** | Windows as you know it, without Widgets, Copilot, Task view or the search box, on a pastel wallpaper. |

Photographed on the test machine right after applying each look (the lower part of the screen). With the Mac look, the taskbar has slid out of sight and comes back when the pointer reaches the bottom edge:

| Mac | Linux |
|---|---|
| ![The Mac look on a real desktop: dusk wallpaper down to the bottom edge](docs/desktop-mac.png) | ![The Linux look on a real desktop: dark taskbar with its icons on the left, northern lights](docs/desktop-linux.png) |

Every look is reviewed before anything changes:

![The review of the Mac look](docs/look-review.png)

Switching from one look to another puts back what the previous one changed in its place (the taskbar that hides, the wallpaper, the icon position), and undoing everything brings back your own wallpaper and taskbar.

The wallpapers are original pictures drawn by OptiWin at your screen's exact resolution and saved in `%LOCALAPPDATA%\OptiWin\Wallpapers`. Nothing is copied from Apple or anyone else. Windows stays Windows: a look cannot add a menu bar at the top of the screen or move the buttons of windows to the left.

For a Mac habit that is hard to give up, File Explorer can also install **QuickLook**: select a file and press Space to see it.

## Startup apps

Many apps start with Windows and keep running in the background: chat apps, game launchers, updaters. Startup apps lists each of them with its own icon, in two groups:

- **Can start later**: apps OptiWin knows can wait (chat, games, music, browsers, updaters: Discord, Steam, Spotify, Teams, Edge's launcher...). Only these are part of the one-click list on the home screen.
- **Up to you**: apps OptiWin does not know. They have a switch, but OptiWin never turns them off for you: a VPN, a backup or a screenshot tool you rely on keeps starting.
- **Better left on**: drivers' companions (sound, touchpad, graphics), security, VPN, sync (OneDrive, Dropbox), password managers, the tools OptiWin installs (Everything, QuickLook) and parts of Windows. They have a switch too, but are never proposed in bulk.

![Startup apps, each with its own icon and a switch](docs/startup.png)

OptiWin finds them where Task Manager does (the Run keys, the Startup folders, and Store apps such as Teams or Spotify) and turns them off the way Task Manager does: a "disabled" mark, nothing deleted. An app you turn off still opens normally when you click it, and you can let it start again from OptiWin, Task Manager or Settings.

Two more things run in the background without being asked: Microsoft Edge preloads itself when you sign in, and keeps running after you close it. Both can be turned off here. Edge then says "Your browser is managed by your organization" in its settings; that only means a setting was chosen for it, here by you.

## A terminal like Linux and macOS

In the Developer section, "A Linux and Mac-style terminal" sets up Windows Terminal so it feels like the terminal of a Mac or a Linux PC:

- **One click**: what is missing is installed first (Git for Windows, which brings Bash, and Windows Terminal on Windows 10). There is nothing to prepare.
- **Bash opens by default**: Ubuntu if it is installed, otherwise the Bash that comes with Git for Windows. `ls`, `grep`, `cat`, `ssh` and the rest work as you expect.
- **Calm colours**: Catppuccin Mocha and Nord (two popular, MIT-licensed palettes), the Cascadia Code font, a little padding and a bar cursor. PowerShell and Command Prompt get the same look.
- **Your `.bashrc` gains the usual aliases** (`ll`, `la`, coloured `ls` and `grep`) between `# >>> OptiWin >>>` and `# <<< OptiWin <<<`, and the Starship prompt if you install it.

Nothing of Windows Terminal's own settings is rewritten except the default profile: the profiles and colours are added as a separate file (a Windows Terminal "fragment"), and undoing removes it and puts your default back. Close Windows Terminal and open it again to see the change.

"sudo, as on Linux and Mac" turns on the `sudo` command of Windows 11 (version 24H2 and later) in its inline mode: type `sudo` before a command to run it as administrator in the same window. Microsoft notes that this mode is less isolated than the one that opens a new window; the setting says so before you turn it on.

"Real Linux: Ubuntu" runs Microsoft's own `wsl --install -d Ubuntu` in a window with administrator rights. Windows then asks you to restart; after that, open Ubuntu from Start to choose a user name. Your PC needs virtualisation turned on, which most have.

## Settings

✅ marks the recommended ones: settings with no known downside (security, ads, nags). Everything that is a matter of taste is offered, never switched on for you, and not counted in the score.

### File Explorer

Find and open your files faster, without getting tricked.

| Setting | Recommended | Needs admin |
|---|:-:|:-:|
| Show real file extensions | ✅ |  |
| Full right-click menu |  |  |
| Open File Explorer on your drives |  |  |
| Tighter rows |  |  |
| Show hidden files |  |  |
| Navigation pane follows the open folder |  |  |
| Remove Gallery from the navigation pane |  |  |
| Remove Home from the navigation pane |  |  |
| Install QuickLook: preview a file with the space bar |  |  |

### Desktop & keyboard

Taskbar, Start menu, windows, keyboard and mouse.

| Setting | Recommended | Needs admin |
|---|:-:|:-:|
| Close a frozen app from the taskbar | ✅ |  |
| Taskbar icons on the left |  |  |
| One button per window, with its title |  |  |
| Remove Widgets |  | yes |
| Remove the Copilot button |  |  |
| Remove the Task view button |  |  |
| Shrink search to an icon |  |  |
| Start menu without promotions | ✅ |  |
| Start menu without Microsoft account nags | ✅ |  |
| Hide recent files in Start |  |  |
| Always show scrollbars | ✅ |  |
| Alt+Tab without Edge tabs |  |  |
| Menus without the wait |  |  |
| No surprise pop-up after pressing Shift five times | ✅ |  |
| Find your recent copies again | ✅ |  |
| Stop the keyboard layout from switching by itself |  |  |
| Constant mouse speed |  |  |

### Look & feel (your choice)

Make Windows calmer and cleaner to look at: colours, taskbar and desktop.

| Setting | Recommended | Needs admin |
|---|:-:|:-:|
| Dark mode for Windows and apps |  |  |
| Solid taskbar and menus |  |  |
| A clean, empty desktop |  |  |
| Taskbar icons in the centre |  |  |
| Hide the taskbar until you need it |  |  |
| No search on the taskbar |  |  |
| Dusk wallpaper |  |  |
| Aurora wallpaper |  |  |
| Pastel wallpaper |  |  |

### Search

Find what you are looking for, without a detour through the web.

| Setting | Recommended | Needs admin |
|---|:-:|:-:|
| Search without web results | ✅ | yes |
| Search without daily illustrations | ✅ |  |
| Search this PC only |  |  |
| Do not keep search history |  |  |
| Install Everything: find any file instantly |  |  |
| Install PowerToys: launch anything from the keyboard |  |  |

### Peace & quiet

Fewer ads, nags and suggestions.

| Setting | Recommended | Needs admin |
|---|:-:|:-:|
| No more "Let's finish setting up" screen | ✅ |  |
| No tour after updates | ✅ |  |
| No tips notifications | ✅ |  |
| No apps installed behind your back | ✅ |  |
| Settings without promotional banners | ✅ |  |
| Lock screen without messages | ✅ |  |
| File Explorer without OneDrive banners | ✅ |  |
| No targeted ads in apps | ✅ |  |
| No offers based on your usage data | ✅ |  |
| Quick access without recent files |  |  |

### Startup apps (your choice)

Apps that start with Windows and keep running in the background. Turning one off makes Windows start faster and frees memory; the app still opens when you click it.

Every app that starts with Windows on your PC is listed with its own icon and a switch (see [Startup apps](#startup-apps)). Two more settings:

| Setting | Recommended | Needs admin |
|---|:-:|:-:|
| Edge does not preload when you sign in |  | yes |
| Edge quits when you close it |  | yes |

### Developer (your choice)

For people who use the command line. If that is not you, nothing here is needed.

| Setting | Recommended | Needs admin |
|---|:-:|:-:|
| A Linux and Mac-style terminal |  |  |
| Real Linux: Ubuntu |  |  |
| sudo, as on Linux and Mac |  | yes |
| Windows Terminal by default | ✅ |  |
| A nicer PowerShell | ✅ |  |
| Allow your own PowerShell scripts | ✅ |  |
| "python" no longer opens the Microsoft Store | ✅ |  |
| Paths longer than 260 characters | ✅ | yes |
| Git accepts long paths | ✅ |  |
| Install Git for Windows (with Bash) |  |  |
| Install Starship prompt |  |  |
| Install PowerShell 7 |  |  |
| Install Windows Terminal |  |  |
| Windows developer mode *(advanced)* |  | yes |
| Old console: a click no longer freezes the program *(advanced)* |  |  |
| UTF-8 for the whole system *(advanced)* |  | yes |

### Apps (your choice)

Uninstall preinstalled apps you never use. They stay available in the Microsoft Store.

Uninstalls, for your account and after confirmation: Clipchamp, News, Weather, Solitaire Collection, Microsoft 365 (Office), Tips, Get Help, Feedback Hub, Cortana.

"A nicer PowerShell" adds a block between `# >>> OptiWin >>>` and `# <<< OptiWin <<<` to your PowerShell profile. The rest of the profile is left alone, and undoing removes only that block.

## What OptiWin leaves to you

Some improvements stay manual, because they depend too much on your hardware or habits, or are too risky to automate:

- **Windows Defender exclusions and Dev Drive** for faster builds: OptiWin does not touch your antivirus. Create a Dev Drive instead (Settings > System > Storage > Disks & volumes).
- **Uninstalling a second antivirus**: OptiWin points it out but leaves the choice and the uninstall to you (Settings > Apps > Installed apps), because antivirus programs are best removed with their own uninstaller.
- **Grouping by date in Downloads**: right-click in the folder > Group by > (None).
- **Default browser and apps**: Settings > Apps > Default apps.
- **Windows Update active hours**: Settings > Windows Update > Advanced options.

## Where things are kept

| What | Where |
|---|---|
| The original value of every setting OptiWin changed | `%LOCALAPPDATA%\OptiWin\state.json` |
| Details of any error | `%LOCALAPPDATA%\OptiWin\optiwin.log` |
| Wallpapers drawn by OptiWin | `%LOCALAPPDATA%\OptiWin\Wallpapers` |
| The terminal's profiles and colours | `%LOCALAPPDATA%\Microsoft\Windows Terminal\Fragments\OptiWin\optiwin.json` |

OptiWin collects nothing. The only connection it makes by itself: once per start, it asks GitHub for the number of the latest OptiWin release, so it can tell you about a new version; nothing about you or your PC is sent. Installing a tool runs `winget`, and uninstalling a preinstalled app asks Windows to do it, only when you ask.

## How it is checked

Every change to this repository is built and checked on a real Windows machine by [the build workflow](.github/workflows/build.yml):

| Check | What it proves |
|---|---|
| Engine tests (`tests/OptiWin.Tests`) | Apply, undo, history, looks, startup apps, wallpapers, the terminal set-up and failure handling, against an in-memory PC. Runs anywhere. |
| Self-test (`OptiWin.exe --selftest`) | Every registry setting, the wallpapers, the taskbar that hides and the terminal set-up are turned on, read back, undone, and the machine compared with how it started. A startup app and a Store app startup task are created, turned off and on again. The three looks are applied one after the other, then everything is undone and must match the start. |
| Window test (`tests/ui-smoke.ps1`) | The real window is driven through its main journeys the way assistive tools drive it: one-click apply and undo, a startup app switched off and on, the terminal set-up, a look applied after its review, Undo all. |
| Visual proof (`OptiWin.exe --selftest-visual`) | On a real desktop: the screen is photographed, settings are turned on, File Explorer is restarted, and the pixels are checked (icons moved, desktop emptied, taskbar dark). The Mac and Linux looks are applied: the screen must show OptiWin's wallpaper pixel for pixel, down to the bottom edge when the taskbar hides. Then everything is undone and the screen must match the original. |
| Renders (`OptiWin.exe --screenshots`) | Every page is drawn in light and dark, from the demo PC and from the machine's real state. |

What this does not cover:

- The build machine runs Windows Server 2025, which has no Widgets, no Copilot and no antivirus registered with Windows Security, so those are checked in code and in the registry, not on screen.
- Windows Terminal is never restarted on the build machine (its own console runs in it), so the terminal's new look is checked in its files, not on screen.
- Ubuntu is not installed there (it needs a restart), and turning off Store apps and Edge's background modes is checked in the registry, not by watching what starts after a restart.
- Closing an older OptiWin window and the new-version notice are not exercised by the build machine.
- The see-through sidebar depends on the PC's graphics and on the "Transparency effects" setting; where Windows does not provide it, the sidebar is simply opaque.
- The checks run on one Windows build, not on every edition of Windows 10 and 11. Settings that do not apply to yours are listed under "Not relevant on this PC" instead of being offered.

## Building it yourself

You need the [.NET SDK](https://dotnet.microsoft.com/download) (8 or later). The build works on Windows, Linux and macOS; the result runs on Windows.

```bash
dotnet build app/OptiWin.csproj -c Release
```

```bash
dotnet run --project tests/OptiWin.Tests -c Release
```

```
app/Core/     The engine: registry access, catalogue, apply and undo, saved state
app/Ui/       The interface (WPF, built in code) and the wallpapers
data/         The settings, one JSON file per section, embedded in the executable
tests/        Engine tests and the window test
```

Adding a registry setting means adding a block to `data/<Section>.json`:

```json
{
  "id": "explorer.my-setting",
  "section": "Navigation",
  "title": "The benefit, in a few words",
  "why": "One sentence on what changes for the person using the PC.",
  "recommended": false,
  "admin": false,
  "minBuild": 22000,
  "restart": "Explorer",
  "registry": [
    { "path": "HKCU\\Software\\...", "name": "ValueName", "type": "DWord", "value": 1 }
  ]
}
```

`admin` is `true` for `HKLM` and `HKCU\Software\Policies`. `minBuild` 22000 means Windows 11. `restart` is `Explorer`, `SignIn`, `Reboot` or `Terminal`. Settings that exclude each other (two wallpapers, two taskbar alignments) share a `group`: turning one on undoes the other. The tests flag what is missing or inconsistent.
