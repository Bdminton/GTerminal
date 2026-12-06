# GTerminal — a graphical console for Casualties: Unknown
this is a competitively product of AI,if u don't like AI's product pls ignore this repo
> 中文: [README.zh.md](README.zh.md)

Replaces the game's built-in developer console (the strip you open with `~`) with a proper window:
searchable command list, bilingual descriptions, an argument form, history, favorites and log export.

> Requires **BepInEx 5.4.x (Mono, x64)**. No game files are redistributed.
> UI language: Chinese / English / follow the game.

---

## How To Install
1.u need install BepInEx, the repositives of BepInEx/BepInEx is recommanded
> https://github.com/BepInEx/BepInEx
> 
> GTerminal is test on the base with BepInEx 5.4.23.6 & BepInEx 5.4.23.5
2. download the GTerminal and install into `BepInEx\plugins`
3. enjoy the game~
4. Uninstall: delete `BepInEx\plugins\GTerminal\`. Nothing in the game itself is modified.

---

## Features

| Feature | Details |
|---|---|
| Graphical window | Open with `` ` `` / `F8`, or by right-clicking a Terminal building in-game |
| Command list | Reads every command registered by the game and by installed mods (tagged Base / MP / CUCoreLib) |
| Bilingual | 130+ commands and ~140 argument descriptions translated to Chinese; English mode shows the game's original text |
| Argument form | Booleans as two cells, small enums as cells, large candidate lists as a searchable picker (`spawn` has 561 prefabs, shown as `id — localized name`) |
| Search & ranking | Name matches rank above description matches; matched text is highlighted |
| History & favorites | Last 120 commands, star to favorite, clear button |
| Output panel | All/errors only, keyword filter, copy, clear, export to txt |
| Adjustable layout | Drag the bottom-right triangle to resize; two splitters resize the three panes |
| HiDPI aware | Everything scales from a 1080p baseline by screen height |
| Settings panel | Font size, font name, language, optional Vanilla button |

---

## Requirements

- **Casualties: Unknown** (tested on 1.0.2, Unity 2022.3.62f3)
- **BepInEx 5.4.x** (Mono / x64) — the plugin is not loaded without it

Optional (auto-detected and tagged in the list):

- Casualties Together / CasualtiesMP 5.5.x
- CUCoreLib 1.2

---


---

## Usage

See [USAGE.md](USAGE.md) (Chinese) — quick reference:

| Action | Result |
|---|---|
| `` ` `` / `F8` | Open / close the window |
| Type in the top box | Filters the command list live (first word is the query) |
| Enter | Runs the line when the first word is an exact command name |
| `Tab` / `Shift+Tab` | Move the selection |
| `Esc` | Close the open panel, then the window |

> While the window is open the player input is gated through the game's own `ConsoleScript.active` flag, so your character will not move.

---

## Configuration

`BepInEx\config\casualtiesunknown.gterminal.cfg`

| Key | Default | Meaning |
|---|---|---|
| `ToggleKey` | `BackQuote` | Main hotkey |
| `FallbackKey` | `F8` | Fallback hotkey |
| `FontName` | `Microsoft YaHei` | UI font |
| `FontSize` | `14` | Font size at a 1080p baseline (auto-scaled) |
| `WindowRect` | `160,70,800,515` | Window rect in 1080p virtual units |
| `ListWidth` / `LogHeight` | `0` | Pane sizes (0 = auto); written when you drag a splitter |
| `Language` | `auto` | `auto` / `zh` / `en` |
| `UpdateRepo` | (empty) | `owner/repo` for the GitHub update check; empty disables it |

A command-list snapshot is written to `BepInEx\config\gterminal_commands.txt`.
If the game or a mod changes the available commands, the plugin says so in the log and the status bar.

---

## Build from source

Requires **.NET SDK 8+** (only its bundled Roslyn compiler is used — no NuGet, no internet).

```powershell
# repo inside the game folder
powershell -ExecutionPolicy Bypass -File tools\build-gterminal.ps1

# repo elsewhere
powershell -ExecutionPolicy Bypass -File tools\build-gterminal.ps1 -GameDir "D:\Steam\steamapps\common\Casualties Unknown"
```

Output: `out\GTerminal.dll` — copy it to `BepInEx\plugins\GTerminal\`.

The build only *references* the game's `Assembly-CSharp.dll` and Unity modules; nothing is copied or redistributed.

### Editing translations

`GTerminal\data\translations.tsv` (`English <TAB> Chinese [<TAB> note]`), then:

```powershell
powershell -ExecutionPolicy Bypass -File tools\gen-translations.ps1
```

---

## Known limitations

- Unity IMGUI has poor IME support; typing Chinese into `talk` / `log` arguments is awkward — paste it instead
- The command list is registered during the game's `Start()`; it may be empty in the very first main-menu frames
- Only public game APIs are used; a major game update may change the command table (the plugin reports it)

---

## License & disclaimer

- Code: MIT (see LICENSE)
- Not affiliated with the game's developer; use at your own risk
- Game assets and their text remain property of their respective owners
