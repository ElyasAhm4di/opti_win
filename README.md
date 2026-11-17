# OptiWin

Fixes the everyday annoyances of Windows 10 and 11: ads and nags, a search that goes to the web, hidden file extensions, a taskbar that shuffles your icons. One small app, nothing to install, and everything it changes can be undone.

![OptiWin home screen](docs/home.png)

## Get it

1. Download **OptiWin.exe** from the [latest release](https://github.com/ElyasAhm4di/opti_win/releases/latest).
2. Double-click it.

That is the whole setup. OptiWin is a single file of about 300 KB that uses the .NET runtime already built into Windows.

The first time, Windows may say "Windows protected your PC" because the file is not signed with a paid certificate. Choose **More info**, then **Run anyway**. Some antivirus programs also hold an unknown program for a moment while they look at it.

To look around without changing anything on your PC, start it in demo mode:

```bash
OptiWin.exe --demo
```

## How it works

- **One click.** "Review and apply" on the home screen gathers everything worth changing: the recommended settings plus a clean look (taskbar on the left, no widgets or Copilot button, a search icon instead of a box, an empty desktop). You see the full list and can untick anything before it applies.
- **Nothing changes without your say-so.** OptiWin reads your settings and shows what it suggests. The home screen is a board of small switches, one per recommended setting, showing its real state.
- **One click, or one by one.** "Review and turn on" lists what would change and lets you untick anything first. Every setting also has its own switch that acts at once.
- **Everything can be undone.** Before a setting is changed for the first time, its original value is saved. History lists what OptiWin changed, with an Undo button per line and an "Undo all".
- **Only what it changed.** A setting that was already the way OptiWin recommends shows "Already set" and is left alone.
- **Administrator rights only when needed.** Settings that need them carry a shield; Windows asks once per batch.
- **No surprise restarts.** When File Explorer must restart to show a change, a bar offers it. It never happens by itself.
- **It notices when Windows undoes your choices.** After an update resets a setting, the home screen says so and offers to turn it back on.

Each setting unfolds to show exactly what is written to the registry, and for the visible ones, a before/after sketch.

![A section with a setting unfolded](docs/section.png)

The window follows your Windows light or dark mode and accent colour, works entirely from the keyboard (Ctrl+K or `/` jumps to search), exposes every control to screen readers, and honours the "animation effects" setting of Windows.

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

### Developer (your choice)

For people who use the command line. If that is not you, nothing here is needed.

| Setting | Recommended | Needs admin |
|---|:-:|:-:|
| Windows Terminal by default | ✅ |  |
| A nicer PowerShell | ✅ |  |
| Allow your own PowerShell scripts | ✅ |  |
| "python" no longer opens the Microsoft Store | ✅ |  |
| Paths longer than 260 characters | ✅ | yes |
| Git accepts long paths | ✅ |  |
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
- **`sudo`** (Windows 11 24H2): Settings > System > For developers.
- **Grouping by date in Downloads**: right-click in the folder > Group by > (None).
- **Default browser and apps**: Settings > Apps > Default apps.
- **Windows Update active hours**: Settings > Windows Update > Advanced options.

## Where things are kept

| What | Where |
|---|---|
| The original value of every setting OptiWin changed | `%LOCALAPPDATA%\OptiWin\state.json` |
| Details of any error | `%LOCALAPPDATA%\OptiWin\optiwin.log` |

OptiWin does not connect to the internet and collects nothing. The two exceptions are actions you start yourself: installing a tool runs `winget`, and uninstalling a preinstalled app asks Windows to do it.

## How it is checked

Every change to this repository is built and checked on a real Windows machine by [the build workflow](.github/workflows/build.yml):

| Check | What it proves |
|---|---|
| Engine tests (`tests/OptiWin.Tests`) | Apply, undo, history and failure handling, against an in-memory registry. Runs anywhere. |
| Self-test (`OptiWin.exe --selftest`) | Every registry setting is turned on, read back, undone, and the real Windows registry compared with how it started. |
| Window test (`tests/ui-smoke.ps1`) | The real window is driven through its main journeys the way assistive tools drive it. |
| Visual proof (`OptiWin.exe --selftest-visual`) | On a real desktop: the screen is photographed, the visible settings are turned on, File Explorer is restarted, and the pixels are checked (icons moved, desktop emptied, taskbar dark). Then everything is undone and the screen must match the original. |
| Renders (`OptiWin.exe --screenshots`) | Every page is drawn in light and dark, from the demo PC and from the machine's real state. |

What this does not cover: the build machine runs Windows Server 2025, which has no Widgets or Copilot, so those two settings are checked in the registry but not on screen. The window tests also run on one Windows build, not on every edition of Windows 10 and 11.  the checks run on one Windows version (the build machine's), not on every edition of Windows 10 and 11. A few settings depend on the Windows build; those that do not apply to yours are listed under "Not relevant on this PC" instead of being offered.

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
app/Ui/       The interface (WPF, built in code)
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

`admin` is `true` for `HKLM` and `HKCU\Software\Policies`. `minBuild` 22000 means Windows 11. `restart` is `Explorer`, `SignIn` or `Reboot`. The tests flag what is missing or inconsistent.
