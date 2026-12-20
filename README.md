# Fouru's ModLib

[![Steam Workshop](https://img.shields.io/badge/Steam%20Workshop-Fouru's%20ModLib-1b2838?logo=steam)](https://steamcommunity.com/sharedfiles/filedetails/?id=3385996759)
[![License: Fouru Mod License](https://img.shields.io/badge/License-Fouru%20Mod%20License-blue)](LICENSE)
[![Ko-fi](https://img.shields.io/badge/Ko--fi-support-ff5e5b?logo=ko-fi)](https://ko-fi.com/fouru)
[![Patreon](https://img.shields.io/badge/Patreon-support-f96854?logo=patreon)](https://www.patreon.com/Fouru)

A framework for code mods of Gui Gu Ba Huang (鬼谷八荒 / Tale of Immortal): C# (.NET Framework 4.7.2) +
MelonLoader/Harmony. Write a mod as a set of small events; ModLib takes care of the game's timers, the save data, the
configs, the translations and the UI.

ModLib sits between the game (Unity Il2Cpp + MelonLoader/Harmony) and content mods such as
[Taoist](https://steamcommunity.com/sharedfiles/filedetails/?id=3161035078), a hardcore rework of the game built
entirely on it.

## For players

- Subscribe on the [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3385996759), then **move
  ModLib to the TOP of your mod list** (above every mod that uses it) and **restart the game**. Mods that need a newer
  ModLib tell you so on the title screen.
- **Save-safe**: mod data is stored in separate JSON files and never written into your save file, so removing a mod
  will not break your save. The data of the saves you delete in the game is cleaned up automatically.
- **Fast**: the monthly events of the mods are dispatched quickly, and the mod data is saved in the background (only
  the files that changed).
- Child mods load and update in a fixed order, so they do not conflict with each other.
- Error reports to the author of a mod (BugSplat or the author's own server, shown next to each mod) are sent **only if you allow it** (title screen).

## For modders

| | |
|---|---|
| **Event system** | One ordered event model for game, map, battle, UI and timers (including a monthly tick), with conditions and delayed execution |
| **Persistence** | Global and per-save caches as plain JSON (no encryption): easy to inspect and debug |
| **Data sharing** | Child mods exchange data; each mod gets its own Parameter Store |
| **Configs** | Create or replace game configs from JSON, with a sample of every config type ([docs/ModConf](docs/ModConf/00-SampleConfs-List.md)) |
| **Translations** | `*_localText.json` per feature, 4 languages of the game + 13 locale folders (de, es, fr, ja, la, ru, th, vi, pt-BR, id, pl, tr, it) |
| **UI framework** | Build windows, buttons, inputs and other controls in code, or cover a window of the game |
| **Icons in texts** | Write the game's icons (spirit stones, herbs, ores, stats...) in any text with `[icon:NAME]` ([gallery](docs/GameAssets/index.html)) |
| **Dramas and portraits** | Dialogs with options and backgrounds; characters drawn with the game's portrait art |
| **Battle helpers** | Damage, skills, the game's visual effects ([effect viewer](effect-viewer/index.html)), the battle scene and camera |
| **Helpers** | Units, items, async and delay functions, Workshop descriptions as rich text, UI automation for tests, and more |
| **Debug** | Log levels, error dialogs, a monthly profile of the slowest handlers, error reports to your own BugSplat database or HTTPS server |

## Create a mod with ModLib

This repository holds the ModLib sources (`ModLib/`), the ModLib Workshop project (`3385996759/`: ModMain, configs,
SampleConfs, build output) and the tools shared by the mod repositories ([docs/06-Shared-Tools.md](docs/06-Shared-Tools.md)).
The complete example mod is [GuiGuBaHuang-Taoist](https://github.com/4azuo/GuiGuBaHuang-Taoist) (it holds this repository
as its `GuiGuBaHuang-ModLib` submodule). Step-by-step guide:
[Getting started](docs/guide/00-Getting-Started.md) →
[ModMain](docs/guide/01-ModMain.md) →
[Events](docs/guide/02-Events.md) →
[Configs](docs/guide/03-Configs.md) →
[LocalText](docs/guide/04-LocalText.md) →
[Helpers](docs/guide/05-Helpers.md) →
[Debug](docs/guide/06-Debug.md) →
[Build and deploy](docs/guide/07-Build-Deploy.md) →
[Writing a mod in VS Code](docs/guide/09-VS-Code.md).

### 1. VS Code and the mod repository

The mods are written in **VS Code**: building, deploying, starting the game with its log and testing are VS Code tasks
of the mod repository (**Terminal → Run Task...**). Visual Studio is not needed. Full walkthrough:
[docs/guide/09-VS-Code.md](docs/guide/09-VS-Code.md).

- Install VS Code with the **C#** extension, the .NET Framework 4.7.2 Developer Pack, the .NET SDK, Git + Git LFS, and
  start the game once with MelonLoader (the mod compiles against `<game>\MelonLoader\Managed\`).
- Clone the mod repository with its submodules (`git clone --recurse-submodules`; it holds this repository as
  `GuiGuBaHuang-ModLib`) and open its root folder in VS Code. `.vscode/settings.json`:
  `{ "dotnet.preferCSharpExtension": true }` (the projects use the old .NET Framework format, which C# Dev Kit does not load).
- `ModMain.csproj` references `ModLib.dll` of the submodule (`GuiGuBaHuang-ModLib/3385996759/debug/Mod_flQrxq/ModCode/dll/`)
  and the game DLLs; change the game folder in it if the game is not in `C:\Program Files (x86)\Steam\steamapps\common\鬼谷八荒`
  (or make a junction, [INSTALLATION.md](INSTALLATION.md#3-build-and-deploy)).
- **Project: Build** (Release) puts your DLL and `ModLib.dll` in `debug/Mod_<your mod id>/ModCode/dll/` with `ModConf/`
  and `ModImg/`; **Project: Rebuild & Deploy** copies it to the Workshop folder; **Game: Run & Watch Logs** starts the
  game and shows the log. The errors of a build go to the Problems panel. Build with the tasks, not with `dotnet build`
  in a VS Code terminal (the MSBuild hooks of C# Dev Kit break it; the scripts remove them).

### 2. ModMain and events

1. Inherit **ModChild** to configure your mod (its cache id must be your mod id); ModLib calls its on-events.
2. Write the features as **ModEvent** classes; use **ModMain** only to configure the mod.
3. Mark an event with `[Cache]` to register it:
   - `CacheType = Global`: created when the game starts; `CacheType = Local`: created when a save is loaded.
   - `WorkOn = Global`: deleted when a save is loaded.
   - Every property of a ModEvent is cached as JSON; skip one with `[JsonIgnore]`.
4. Add your events to `_EventOrderIndex.json` (the order of the dispatch).
5. Add every new `.cs` file to `ModMain.csproj` (`<Compile Include="Mod\MyEvent.cs" />`): VS Code does not do it, and a
   file missing there is not compiled.

```csharp
[ModOrder("_EventOrderIndex.json")]
[Cache("<mod id>", CacheType = CacheAttribute.CType.Global, OrderIndex = 0)]
public class ModMain : ModChild { }

[Cache("MyFirstEvent", CacheType = CacheAttribute.CType.Local, WorkOn = CacheAttribute.WType.Local)]
public class MyFirstEvent : ModEvent
{
    public int Months { get; set; } //saved with the save

    public override void OnMonthly()
    {
        base.OnMonthly();
        Months++;
        DebugHelper.WriteLine($"MyFirstEvent: month {Months}");
    }
}
```

Every event and when it is called: [docs/01-Event-Reference.md](docs/01-Event-Reference.md); the events ModLib ships:
[docs/03-Builtin-Events.md](docs/03-Builtin-Events.md); examples of the game's API (timers, events, world, battle, resources): [ModLib/Example/Example.cs](ModLib/Example/Example.cs).

### 3. Game configs as JSON

Put JSON files into `ModConf/` of your mod; ModLib loads them into the game's configs.

1. The file name is split by `_`: the last part is the name of the config (`mymod_taskBase.json` → `taskBase`).
2. Write only the properties you change. `"__name"` is a comment.
3. `|` gives the same value to several properties; for an array, `@` then `|` as separator.
4. A row whose `"id"` exists replaces that row; a new id adds a row.

Every config type and its fields: [docs/ModConf/00-SampleConfs-List.md](docs/ModConf/00-SampleConfs-List.md).

`ModConf/mymod_taskBase.json`, only the changed property of an existing row:

```json
[
    { "__name": "task 101001: 12 months", "id": "101001", "duration": "12" }
]
```

### 4. Texts

- No hardcoded text: every text shown to the player is a localText key, read with `GameTool.LS(key)` (never a language
  field such as `allText[key].en`).
- One `<feature>_localText.json` per feature, with `en`, `ch`, `tc`, `kr`; the locale folders `de es fr ja la ru th vi pt-BR id pl tr it`
  hold the same keys with one text each (`"en|ch|tc|kr"`).
- Numbers: `{0:#,##0}` for amounts. Icons: `[icon:NAME]`, e.g. `{0:#,##0} [icon:zm_lingshi]`; set such texts with
  `Text.Set(...)` so the icon is drawn.

### 5. Logs, caches, error reports

- Logs (`DebugHelper.WriteLine`): `%USERPROFILE%\AppData\LocalLow\guigugame\guigubahuang\mod\flQrxq\`
  (every log is written by ModLib, mod id `flQrxq`). `ModConf/mod_configs.json` of ModLib sets the level
  (`Info`, `Fine`, `Finest`).
- Caches of your mod: `...\guigubahuang\mod\<your mod id>\` (`globals\` and `saves\<player id>\`).
- Error reports: create a free [BugSplat](https://www.bugsplat.com) database (letters, digits, `-` and `_`, not your
  e-mail or real name) and add `ModConf/crash_reports.json` to your mod:

  ```json
  { "Database": "mymod-ggbh", "ModName": "My mod", "LogLines": 200 }
  ```

  Or (and) your own server: `"Endpoint": "https://my.site/api/crash"` receives one POST of a JSON report
  (`docs/guide/06-Debug.md`).

  Every `DebugHelper.WriteLine(exception)` (also the errors ModLib catches in your events) goes to the database of the
  mod found in the stack trace, once per error and at most 5 per game session, and only if the player allowed it. Set
  the version of the reports with `CrashReportHelper.SetModVersion(modId, "1.0.0")` in `OnLoadClass`. Details:
  [docs/06-Debug.md](docs/guide/06-Debug.md#error-reports-bugsplat).

## Documentation

[docs/](docs/README.md): ModLib internals ([architecture](docs/00-Architecture.md), event reference, caches, built-in
events, [UI framework](docs/04-UI-Framework.md), attributes / objects), the game's config samples
([docs/ModConf](docs/ModConf/00-SampleConfs-List.md)), the effects of the game recorded in battle (`docs/Effects/`,
browse them with [effect-viewer/index.html](effect-viewer/index.html) after `python effect-viewer/update-data.py`) and
the pictures extracted from the game (`docs/GameAssets/`, gallery [index.html](docs/GameAssets/index.html)). The
pictures are kept with Git LFS: run `git lfs install` before cloning.

## Build

Setup of a machine, build, tests and release of ModLib: [INSTALLATION.md](INSTALLATION.md) (VS Code tasks in
`.vscode/tasks.json`).

- VS Code task **ModLib: Build** (`Ctrl+Shift+B`) / `3385996759/scripts/build-project.ps1` (Release, .NET Framework 4.7.2
  Developer Pack + .NET SDK).
- The game references point to `C:\Program Files (x86)\Steam\steamapps\common\鬼谷八荒\MelonLoader\...`: change the
  paths in `ModLib/ModLib.csproj` if the game is installed elsewhere (the game must have been started once with MelonLoader).
- `lib/Newtonsoft.Json.dll`: the Newtonsoft.Json shipped with the mod.

## Support

ModLib is free and stays free. If it helps you, you can buy me a coffee on [Ko-fi](https://ko-fi.com/fouru) or support me on [Patreon](https://www.patreon.com/Fouru).
Bugs and feedback: on the [Discord server](https://discord.gg/42Qw4jH8Ru).

## Credits

- [arcaneink](https://github.com/arcaneink): fixed and tested the ultrawide / widescreen layout of the dialogs
  ([#3](https://github.com/4azuo/GuiGuBaHuang-ModLib/pull/3)); proposed the result-aware `SaveGame` (overlapping saves
  merged, the result given back, [#5](https://github.com/4azuo/GuiGuBaHuang-ModLib/pull/5)): the base of the save fixes
  and save diagnostics of 2.3.15.

## License

Fouru Mod License 1.1, see [LICENSE](LICENSE): build your own mod on top of ModLib, study and reuse its code in a mod of your own (with credit); no re-release of ModLib as it is or with small changes, no malware or scam, no commercial use without a written agreement (versions released before it stay MIT).
