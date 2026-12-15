# Shared tools of the mod repositories

This repository: `ModLib/` (C# sources, `ModLib.csproj`), `3385996759/` (the ModLib Workshop project: ModMain, configs,
SampleConfs, build output `debug/Mod_flQrxq` committed and reused by the mods), the tools below. ModLib is built and
released here (`3385996759/scripts/`, `scripts/release/`, `.github/workflows/release.yml`: tags `ModLib-<version>`).

The tools used by every mod repository built on ModLib live here, so a fix reaches every mod with the submodule
update. The **data stays in the mod repository** (logs, scenarios, configs, pictures, translation cache, generated
viewer pages). A mod repository holds this repository as the `GuiGuBaHuang-ModLib` submodule at its root; the tools
find it as the parent folder of ModLib (or `$env:MOD_REPO`).

## What a mod repository provides

| File | Content |
|---|---|
| `scripts/settings.json` | `"projects"` (built / deployed / released by this repository, in this order), `"dependencies"` (projects of other repositories copied to the Workshop folder, not built, before them: `GuiGuBaHuang-ModLib/3385996759`, the ModLib build committed in the submodule), `"modProject"` (project id of the mod), `"modName"` (shown by the viewers and the autotest), `"modId"` (folder of the mod in `<game data>\mod`, e.g. `nE7UL2`: autotest requests and snapshots), `"steamWorkshopPath"`, `"repositoryPath"`, `"requiredMods"` (Workshop folder ids of the other mods the mod needs to play, e.g. `["3844723387", "3161035078"]`: read only by `-RequiredModsOnly`) |
| `scripts/setup/install.ps1`, `01-clone-repository.ps1` | the setup of a new machine: clones the repository with this submodule, then runs the shared steps of `scripts/setup/` here (downloaded from GitHub before the clone) |
| `<ProjectId>/scripts/settings.json` | `projectId`, `modName` (`Mod_<id>`), `releaseName`, `releaseRequires` (e.g. `ModLib`: the release notes link to the release of the version in the submodule, `ModLib-<version>`, and `create-release-tag.ps1` stops while it is not released), version file, auto-build delays |
| `<ProjectId>/scripts/*.ps1` | 2-line wrappers of `scripts/project/*.ps1` (`-ProjectScripts $PSScriptRoot @args`) |
| `<modProject>/tests/scenarios.json`, `scenario-status.json` | autotest scenarios and the latest OK/NG per id |
| `tests/UnitTests/UnitTests.csproj` | imports `GuiGuBaHuang-ModLib/tests/UnitTests.props`, references its build output, holds the mod tests |

## Tools

| Folder | Tools | Writes into the mod repository |
|---|---|---|
| `scripts/setup/` | `install` (ModLib alone), `00-install-dependencies`, `02-configure-settings`, `04-verify-environment`, `setup-nexus` (`-RepoPath`: ModLib or a mod repository), `_common.ps1` (helpers, also of the game tools) | the paths of `scripts/settings.json` and `<ProjectId>/scripts/settings.json` |
| `scripts/run-unittests.ps1` | builds the projects and runs `tests/UnitTests/UnitTests.csproj` of the repository (ModLib alone: `tests/ModLibTests.csproj`) | `logs/unittests/` |
| `scripts/release/` | `create-release-tag`, `package-release` (+ `_release.ps1`), `new-signing-key` / `protect-signing-key` / `endorse-signing-key` / `set-signing-secrets` / `sign-mod` (+ `_signing-key.ps1`) / `verify-mod` / `bundle-signatures` (signed mods: [guide/10-Signing](guide/10-Signing.md)): each repository releases its own projects (repository: `-RepoRoot` or the git repository of the current folder) | `dist/` |
| `scripts/project/` | `build-project`, `clean-project`, `rebuild-project`, `rebuild-and-deploy`, `copy-to-steam`, `copy-from-steam`, `compress`, `start-auto-build` (+ `auto-build-and-deploy.py`) | `<ProjectId>/debug/`, `<ProjectId>/scripts/auto-built-errors.log` |
| `scripts/game/` | `run-game`, `run-autotest` (+ `-parallel`, `merge-parallel-run`), `new-game-slot`, `set-scenario-status`, `run-promo` / `collect-promo`, effect galleries (`run-effect-gallery`, `collect-effects`, `*_effects.py`) | `logs/game-runs/`, `logs/autotest/`, `<modProject>/tests/scenario-status.json`, `<modProject>/ModProject/SteamImg/promo-*/`, `logs/promo-clips/` (video clips of `AutoTestContext.Clip`, `"clip": true` promo entries) (effects go to `docs/Effects/` here, their lists to `3385996759/ModProject/ModConf/_Def_Res_Efx_*.txt`) |
| `scripts/` | `pin-test-run.ps1`, `clean-logs.ps1` (deletes the items of `logs/` older than `-Days` after listing them with their creation date and size and a y / N; `-KeepLatest X` keeps the newest X of each kind (the folder of a run, the name of a file without its numbers), `-Pinned keep|delete` (pinned runs kept by default, marked PINNED when deleted), the viewers and locks always kept; `-List` only lists; VS Code task **Logs: Clean Old Logs**), `effect-viewer-server.py` (viewer server with saving), `extract-game-assets.py` (writes `docs/GameAssets/` here) | `logs/*/<run>/pinned.json` |
| `viewer-theme.js` | the theme of every viewer (test, promo, effect, game assets): a button Auto / Light / Dark after the viewers switch, kept in localStorage; loaded in `<head>`, it sets `<html data-theme>`; the style sheets put their dark colours under `:root[data-theme="dark"]` | - |
| `test-viewer/` | page template, `app.js`, `style.css`, `update-data.ps1 [-RepoRoot]` (also the evidence files `*.md` / `*.csv` of a run, at most 512 KB each: shown in the scenario whose checks name them, markdown and CSV tables as tables; `merge-parallel-run.ps1` keeps them in the merged run; with `balance-units.csv` + `balance-matrix.csv` (Taoist TB-25) a balance view: an overview of hits to bring down by realm and a realm view, as heat maps; the summary and the trend by realm on tabs of their own, the variants stepped with prev / next or the keys left / right; no predicted line (the fitted formulas of Taoist were dropped: the growth is set by hand); a band only at the realms judged and measured: a monster of another kind there with no target that way, the tortoise at the realm 3 alone, a target with no hit measured: none, not counted) | `logs/test-viewer/index.html` + `data/runs.js` (git-ignored with `logs/`) |
| `promo-viewer/` | page template, `app.js`, `style.css`, `update-data.py [--repo]` | `logs/promo-viewer/index.html` + `data/promo.js` (git-ignored with `logs/`) |
| `Translate/` | `run.py`, `ai_bridge.py` (see `Translate/README.md`) | `<ProjectId>/ModProject/ModConf/**`, `.translate-cache/` (in git: a text is never translated twice) |
| `tests/` | `UnitTests.props` (framework, MSTest, game assemblies), `Shared/` (`TestSetup`, `Check`), `ModLib/` (tests of ModLib, `IncludeModLibTests=true`), `ModLibTests.csproj` (ModLib alone) | - |
| `tools/SlotDataPath/` | MelonLoader plugin of the game slots (installed by `new-game-slot.ps1`) | - |

The games started by an autotest run (`run-autotest-parallel.ps1`, `run-effect-gallery.ps1`, `run-autotest.ps1` without `-KeepGame`) end with the run, also when its script is killed: a Windows job object "kill on job close" held by the first script of the run (`Enable-GameKillJob` / `Add-GameToKillJob` in `scripts/game/_game.ps1`, name in `GGBH_KILL_JOB`). `run-game.ps1` alone leaves its game running.

**Required mods only** (`-RequiredModsOnly` of `run-game.ps1`, `run-autotest.ps1`, `run-autotest-parallel.ps1`; `GGBH_REQUIRED_MODS_ONLY=1` for the runs of the slots): the game loads only the projects of the repository, ModLib (3385996759) and the `"requiredMods"` of `scripts/settings.json`, to prove that a mod still plays without its optional mods (ModLib alone: ModLib only). The game keeps its mod list in the registry (`HKCU\Software\guigugame\guigubahuang`, `Mod_LoadData_h<hash>`: UTF-8 JSON `{"mods":[{"modFolderName":..,"isLoad":..}]}`, `modFolderName` = the folder of the `ModExportData.cache` of the mod; a mod missing from the list is loaded), shared by every game slot. `scripts/game/_modset.ps1` writes the list with `isLoad:false` for every other mod of the Workshop folder (the order of the list, the load order, is kept) and restores the original when the game is closed: the game reads the list at its start and again when a save is entered (it loads the configs of every enabled mod again). Every run holds its list while its game runs (`%LOCALAPPDATA%\ggbh-locks\modset-holder-<pid>.lock`: "normal" or the hash of a short list, and its slot; `modset.lock`: a short mutex around the checks and changes): runs with the same list share it (the slots of one parallel run), a run with another list waits until they end, and a short list also waits until every other game is closed (games of older scripts, manual play). The original stays in `modset-state.json` until the last holder of the short list restores it: a run killed meanwhile is repaired by the next run. `summary.json` of the run: `modsEnabled`, `unexpectedMods` (loaded although not required: Player.log). A scenario that needs an optional mod skips itself when the mod's assembly is not loaded (e.g. TG-114 of Taoist).

## ModLib alone

A clone of this repository alone has its own `scripts/settings.json` (`"projects": ["3385996759"]`), setup
(`scripts/setup/install.ps1`, guide: `INSTALLATION.md`), tests and VS Code tasks (`.vscode/tasks.json`: build / deploy / compress / auto-build of
3385996759, release, unit tests, viewers, game pictures, Translate with its cache `.translate-cache/`, setup, Nexus).
As a submodule, use the tasks of the mod repository: they offer the ModLib project too.

## Autotest in the game

The runner is ModLib's: `ModLib/AutoTest/` (`AutoTestRunner`: request, phases, steps, screenshots, game slots, the player
put back between scenarios; `AutoTestContext` / `Scenario` / `AutoTestRequest`; `ScenarioRegistry`; `MockBugSplatServer`;
`Scenarios/EffectGallery.cs`: the effect galleries TE-01..03, tools run only when asked by id; the shortcuts of the
scenario files, 2.4.2: `AutoTestHelper` - dramas, screen texts and buttons, `Player`, `Npcs`, `AnyTown`, `Store` (the
ParameterStore of the mod under test), `FeatureEvent` / `RaiseOpenUIEnd`, `FindButtons`, `WindowTexts` - and
`TownTestHelper` - towns, building UIs, battles: `StartRealDuel`, `ProtectPlayer`, `StartBattle`, `PlayerHit` / `PlayerKill`,
`EndBattle`, `LeaveBattle` -, imported with `using static ModLib.AutoTest.AutoTestHelper` / `TownTestHelper`; taken from
the AutoTest folder of Taoist). A mod adds:

- its runner, a subclass with a Cache attribute (`[Cache("AutoTestEvent", CacheType = CacheAttribute.CType.Global, WorkOn =
  CacheAttribute.WType.All)] public class AutoTestEvent : AutoTestRunner`) and its hooks: `ModVersion`, `OnRequestLoaded`,
  `OnNewCharacterRequested`, `CaptureModState` / `RestoreModState` (its data put back between scenarios), `ModBusyReason` (work of the mod still running, e.g. a time skip: a game scenario starts once the game is idle - no loading window, no such work - 120 s at most), `CanFightInTests`;
- its scenarios: `IScenarioDefinition` classes of its assembly (`CreateScenarios` finds them with ModLib's), their ids in
  `<modProject>/tests/scenarios.json` (the TE-xx ids too when the mod checks that every scenario class has an entry);
- `modId` in `scripts/settings.json` (the folder of the requests: `<game data>\mod\<modId>\autotest\`);
- only its own shortcuts, in a class of another name than `AutoTestHelper` / `TownTestHelper` (both imported with
  `using static`, the same names would be ambiguous), e.g. the lost battles of Taoist.

Dramas: the runner closes a drama left open for `DramaTimeoutSec` (5 s). A drama the mod opens by itself (a battle second,
a timer) pauses the game, so no step can answer it: a step calls `AutoTestRunner.AnswerDramas(label, ...)` before, the
runner clicks that option a second after such a drama opened (the option's callback runs, as for a player) and lists it in
`AnsweredDramas` (text, option); the answers are cleared when the next scenario starts (2.3.11).

The reference: `3161035078/ModProject/ModCode/ModMain/Mod/AutoTestEvent.cs` and `AutoTest/` of GuiGuBaHuang-Taoist.

## Security checks (CI)

`.github/workflows/security.yml` is a reusable workflow: ModLib runs it on its pushes, every mod repository calls it
from its own `.github/workflows/security.yml` (`uses: 4azuo/GuiGuBaHuang-ModLib/.github/workflows/security.yml@main`) on
a push to `main`, a release tag and a pull request. Its jobs:

- **Suspicious code and DLLs** (`scripts/security/scan-suspicious.py`, Python, no dependency): the `*.cs` the repository
  tracks and the DLLs it ships - its own (`MOD_*.dll`, `ModLib.dll`: starting processes, network, code loaded at run
  time, native calls, the registry, key hooks, coin mining, long encoded payloads, read from the .NET metadata of the
  DLL) and the third-party ones (their SHA-256 must be known). Accepted findings: `.github/security/allowlist.txt`
  (`<file or DLL name>|<indicator>`, with a comment saying why), known hashes: `.github/security/third-party.sha256`, both
  in the mod repository. A new finding or an unknown hash fails the job. After a change: `python
  GuiGuBaHuang-ModLib/scripts/security/scan-suspicious.py --root . --update` and review the diff before committing.
- **ClamAV**: the antivirus on the files of the repository.
- **CodeQL** (C#, `build-mode: none`: no game DLL needed): results in the Security tab of the repository.

A push to `main` checks out without Git LFS (the DLLs in LFS, `debug-ml-<ver>`, are skipped with a notice); a release tag
checks out with LFS, so everything a release zip holds is scanned. Secret scanning and push protection are settings of
each repository (on in the four repositories since 2026-12-10).
