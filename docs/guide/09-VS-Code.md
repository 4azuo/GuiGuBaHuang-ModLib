# Writing a mod in VS Code

The mods of ModLib are written, built, deployed and tested in **Visual Studio Code**: every step is a VS Code task
(`.vscode/tasks.json` of the mod repository) that runs a shared script of ModLib. Visual Studio is not needed (the older
screenshots of this guide showed it; the projects still open in it).

Example: [GuiGuBaHuang-Taoist](https://github.com/4azuo/GuiGuBaHuang-Taoist) (project `3161035078`, mod id `nE7UL2`).

## 1. Install

| What | Why |
|---|---|
| [VS Code](https://code.visualstudio.com/) | the editor |
| Extension **C#** (`ms-dotnettools.csharp`) | IntelliSense, go to definition, errors while typing |
| .NET Framework **4.7.2 Developer Pack** + .NET SDK (9+) | `dotnet build` of a .NET Framework 4.7.2 project |
| Git + **Git LFS** | the repository, its ModLib submodule, the committed DLLs |
| Python 3 (optional) | auto build, viewers |
| dnSpy or ILSpy (optional; ILSpy also as the VS Code extension `icsharpcode.ilspy-vscode`) | read the game's code (`<game>\MelonLoader\Managed\Assembly-CSharp.dll`) |
| The game with **MelonLoader**, started once | creates `MelonLoader\Managed\`, the DLLs the mod compiles against |

The installation guide of the mod repository (e.g. [Taoist](https://github.com/4azuo/GuiGuBaHuang-Taoist/blob/main/INSTALLATION.md))
installs the tools and writes the settings with one script (`install.ps1`), also as tasks **Setup: ...**.

## 2. Open the repository

```powershell
git lfs install
git clone --recurse-submodules https://github.com/<you>/<your mod repository>.git
code <your mod repository>
```

Open the **root of the repository** (the folder with `.vscode/`), not the project folder: the tasks and the scripts
work from there. `.vscode/settings.json`:

```json
{
    "dotnet.preferCSharpExtension": true
}
```

The projects are .NET Framework projects in the old format (`ModMain.csproj`, `ModMain.sln`); the C# extension alone
loads them (C# Dev Kit does not). When VS Code asks which solution to open, take
`<ProjectId>/ModProject/ModCode/ModMain/ModMain.sln`.

## 3. The tasks

**Terminal → Run Task...** (or `Ctrl+Shift+P` → *Tasks: Run Task*). `Ctrl+Shift+B` runs the default build task.

| Task | Does |
|---|---|
| **Project: Build** | `dotnet build` (Release) + copy `ModConf` / `ModImg` / `SteamImg` / `LICENSE` to `debug/Mod_<id>/` |
| **Project: Rebuild & Deploy** | clean + build + copy the mod (and ModLib of the submodule) to the Steam Workshop folder: the game loads it |
| **Project: Start Auto Build** | rebuilds and deploys on every change of `ModCode` / `ModConf` / `ModImg` |
| **Game: Run & Watch Logs** | starts the game and shows the log of ModLib and MelonLoader in the terminal |
| **Game: Watch Logs (attach)** | the game already runs: follow its log |
| **Open: Folder...** | game, MelonLoader, Workshop, build output, mod data / log folders |
| **Test: Unit Tests**, **Test: Autotest** | tests of the mod (see [06-Shared-Tools](../06-Shared-Tools.md)) |
| **Release: Tag ...** | the release of the mod ([07-Build-Deploy](07-Build-Deploy.md#release)) |

The build errors go to the **Problems** panel (`Ctrl+Shift+M`); a click opens the line. Always build in Release.

Build with the tasks (or the scripts of `<ProjectId>/scripts/`), not with `dotnet build` typed in a VS Code terminal:
with C# Dev Kit installed, VS Code puts MSBuild hooks in the environment of its terminals and a plain build fails with
`MSB4062` (`Microsoft.NET.ProjectData.Tasks`); the scripts remove them.

## 4. Write the code

```
<ProjectId>/ModProject/
├── ModCode/ModMain/
│   ├── ModMain.cs          the entry class (ModChild): 01-ModMain
│   ├── ModMain.csproj      the files of the project, the references (game DLLs, ModLib.dll)
│   ├── Mod/                the events (ModEvent): 02-Events
│   ├── Const/ Enum/ Helper/ Object/
├── ModConf/                configs, *_localText.json, _EventOrderIndex.json: 03-Configs, 04-LocalText
├── ModImg/                 pictures of the mod
└── SteamImg/               pictures of the Workshop page
```

**A new file must be added to `ModMain.csproj` by hand.** The old project format lists every file; VS Code (unlike
Visual Studio) does not add it. A `.cs` file missing from it is not compiled (no error: the class does not exist):

```xml
<ItemGroup>
    <Compile Include="Mod\MyFirstEvent.cs" />
</ItemGroup>
```

A first event, `Mod/MyFirstEvent.cs`:

```csharp
using ModLib.Attributes;
using ModLib.Helper;
using ModLib.Mod;

namespace MOD_<id>.Mod
{
    [Cache("MyFirstEvent", CacheType = CacheAttribute.CType.Local, WorkOn = CacheAttribute.WType.Local)]
    public class MyFirstEvent : ModEvent
    {
        public int Months { get; set; } //saved with the save (JSON)

        public override void OnMonthly()
        {
            base.OnMonthly();
            Months++;
            DebugHelper.WriteLine($"MyFirstEvent: month {Months}");
        }
    }
}
```

Then its place in `ModConf/_EventOrderIndex.json` (`"MyFirstEvent": 1100`), **Project: Rebuild & Deploy**, **Game:
Run & Watch Logs**, load a save, and let a month pass: the line is in the terminal.

Useful in the editor: `F12` go to definition (also into `ModLib.dll` and the game: the C# extension decompiles them),
`Shift+F12` find all references, `Ctrl+T` find a type (e.g. `UnitCtrlBase`, `g.conf`), `Ctrl+.` add a `using`.

## 5. Debug

The game is Il2Cpp: no debugger can stop in the mod. Debug with the log (`DebugHelper.WriteLine`, the level in
`mod_configs.json` of ModLib) and the error reports, see [06-Debug](06-Debug.md). The log of a run stays in the
terminal of the task and in the mod data folder (**Open: Folder...**).

## 6. Problems

| Problem | Fix |
|---|---|
| no IntelliSense, `using ModLib` red | `ModLib.dll` is a Git LFS pointer (about 130 bytes): `git lfs pull` in the submodule; then *Developer: Reload Window* |
| many "does not exist" errors on the game types | MelonLoader not installed or the game not started once; the game elsewhere than `C:\Program Files (x86)\Steam\steamapps\common\鬼谷八荒`: a junction to it ([INSTALLATION](../../INSTALLATION.md#3-build-and-deploy)) |
| many "does not contain a definition" errors after a game update | `MelonLoader\Managed` is stale: start the game once with MelonLoader (task **Setup: Verify Environment** checks it) |
| a new class "does not exist" | the file is not in `ModMain.csproj` (section 4) |
| `MSB3644` reference assemblies of 4.7.2 not found | install the 4.7.2 **Developer Pack** |
| `MSB4062` in a terminal | build with the task (section 3) |
| the scripts "are disabled on this system" | the tasks start them with `-ExecutionPolicy Bypass`; by hand: `powershell -NoProfile -ExecutionPolicy Bypass -File <script>` |
