# Debug and Troubleshooting

## Log Location

**Mod logs:** `C:\Users\<USER>\AppData\LocalLow\guigugame\guigubahuang\mod\flQrxq\`

All mods using ModLib save logs in this folder.

**Important:** Admin permissions required to create and write logs. Without admin rights, mod will not load.

## Log Files

**Global logs:** `debug-YYYYMMDD.log`
- Example: `debug-20251122.log`
- Contains logs from menu screen and global functions
- Created daily

**Save game logs:** `<saveId>_debug-YYYYMMDD.log`
- Example: `8jAQEE_debug-20251122.log`
- Contains logs for specific save game
- `saveId` is the player unit ID (e.g., `8jAQEE`)
- Created daily per save game

**Save state:** `<saveId>_configs.json`
- Example: `8jAQEE_configs.json`
- Stores global state for the save game

## MelonLoader Logs

**Location:** `<GameFolder>\MelonLoader\Latest.log`

Contains MelonLoader system logs, mod loading sequence, and framework-level errors.

**View in real-time:**
```powershell
Get-Content -Path "<GameFolder>\MelonLoader\Latest.log" -Wait -Tail 50
```

## Unity Player Log

**Location:** `C:\Users\<USER>\AppData\LocalLow\guigugame\guigubahuang\Player.log` (previous run: `Player-prev.log`)

Shows the game's own mod loader: one `加载模组：<path>` line per mod config (`ModExportData.cache`) it loads, plus Unity errors.

**MelonLoader must be active for code mods:** `<GameFolder>\version.dll` is the MelonLoader proxy. Without it the game still starts and still loads mod *configs*, but no mod DLL (ModLib, Taoist) runs and `MelonLoader\Latest.log` is not updated. Restore it with Steam → game → Properties → Installed Files → *Verify integrity of game files*.

**Non-ASCII game path:** the proxy stops the game within about 2 s (exit code 0, no log) when the game path contains non-ASCII characters, as with Steam's default `...\common\鬼谷八荒`. `run-game.ps1` starts the game through an ASCII junction (`%LOCALAPPDATA%\ggbh-game-link`) to avoid this. `-Steam` forces a normal Steam launch instead.

## Run the Game and Collect Logs

`GuiGuBaHuang-ModLib\scripts\game\run-game.ps1` starts the game (through Steam), follows **Player.log**, **MelonLoader\Latest.log** and the **ModLib logs** (`mod\<modId>\*.log`, incl. per save game) live, and saves each run to `logs\game-runs\<yyyyMMdd-HHmmss>\`:

| File | Content |
|---|---|
| `timeline.log` | Every new line of every log, time-stamped and tagged with its source |
| `player.log`, `melonloader.log`, `mod-<modId>-<file>.log` | New content of each log during the run |
| `summary.json` | `melonProxyPresent`, `melonLoaderStarted`, `assembliesRegenerated`, `modLoadComplete`, `modsConfLoaded`, `errorCount`, `errors`, `stopReason` |

The console shows only important lines (errors, MelonLoader, ModLib logs, mod loading); `-ShowAll` shows everything.

```powershell
# start, follow logs until the game is closed
.\scripts\game\run-game.ps1
# automated check: wait until code mods are loaded (max 10 min), then close the game
.\scripts\game\run-game.ps1 -UntilModLoaded -StopGame -Duration 600
# stop when a log line matches a regex, e.g. a ModLib message
.\scripts\game\run-game.ps1 -Until 'ModLib loaded' -StopGame
# game already running: follow new lines only
.\scripts\game\run-game.ps1 -Attach
# only the mod, ModLib and the "requiredMods" of scripts\settings.json loaded (optional mods off until the game is closed)
.\scripts\game\run-game.ps1 -RequiredModsOnly -UntilModLoaded -StopGame -Duration 600
```

Other options: `-Restart` (close a running game first), `-Direct` (start the exe instead of Steam), `-ExtraLog <path/glob>` (follow more log files), `-StartTimeout`, `-RestartGraceSec` (the game may restart itself, the new process is followed).
Exit codes: `0` game ran, `1` setup error, `2` game did not start.

VS Code tasks: **Game: Run & Watch Logs**, **Game: Run until Mods Loaded**, **Game: Watch Logs (attach)**, and **Open: Folder...** (game, MelonLoader, Workshop, build output, log folders; same as `GuiGuBaHuang-ModLib\scripts\open-folder.ps1 <target>`).

## Using DebugHelper

**Basic logging:**
```csharp
DebugHelper.WriteLine("Message");  // With timestamp
DebugHelper.WriteLine("Message", addTime: false);  // Without timestamp
DebugHelper.Write("Message");  // No line break
```

**Log exceptions:**
```csharp
try {
    // Your code
} catch (Exception ex) {
    DebugHelper.WriteLine(ex);  // Logs full exception with stack trace
}
```

- It never throws, so it is safe in the `catch` of a handler, a patch or a button.
- The same error again and again (a handler failing every frame) is written in full and shown once, then only counted:
  one line at the 10th, 100th, 1000th... time. Not seen for 30 seconds, it is new again (`ErrorRepeat`).
- From a background thread it is safe too: the main thread writes it and shows the dialog a moment later.

**Manual save:**
```csharp
DebugHelper.Save();  // Flush logs to file immediately
```

**Debug mode:**
```csharp
DebugHelper.IsDebugMode = true;  // Show exception dialogs (default)
DebugHelper.IsDebugMode = false;  // Silent mode
```

**Log format:**
- Global: `[HH:mm:ss.fff] Message`
- In-game: `[HH:mm:ss.fff (YYYY/MM/DD)] Message` (includes game date)

## Error Reports (BugSplat / HTTPS endpoint)

`DebugHelper.WriteLine(Exception)` also hands the exception to `CrashReportHelper` (ModLib), which sends it **to the mod where the error happened**: to its [BugSplat](https://www.bugsplat.com) database and / or to its own HTTPS address (`Endpoint`), only when the player allowed it.

The exception dialog says what happened to the error in a red note at the bottom, centered above the buttons like the note of the S&M configs (`CrashReportHelper.GetReportNotice`, placed with `UICoverTextInfoLong` = the grid of `UICustom1`): sent to BugSplat (`libtxt999990023`, also when the same error was already sent this session), or not sent (not allowed, mod without a database, `MAX_REPORTS_PER_SESSION` reached): the player is asked to report it with the log to the author of the mod (`libtxt999990024`; no link: ModLib is used by many authors).

**Each mod sets where its reports go** in its `ModConf/crash_reports.json` (not a game config: `ConfHelper` skips it): a BugSplat database, its own HTTPS address, or both (each report goes to both). No file / neither valid: the errors of that mod are never sent. Taoist: `3161035078/ModProject/ModConf/crash_reports.json`.

```json
{
	"Database": "my-bugsplat-db",
	"Endpoint": "https://my.site/api/crash",
	"ModName": "My mod",
	"LogLines": 200
}
```

| Key | Meaning |
|---|---|
| `Database` | BugSplat database (`https://<db>.bugsplat.com`; letters, digits, `-`, `_`); optional with an `Endpoint` |
| `Endpoint` | HTTPS address of the mod's own server that receives and handles the reports (below); `http` only to this machine (tests); no user/password in it; optional with a `Database` |
| `ModName` | Shown to the player in the consent dialog; BugSplat application name (default: the mod id) |
| `LogLines` | Last lines of the ModLib log sent as `log.txt` (default 200, 0 = no log; at most 64 KB, the end kept) |
| `GameErrors` | `true`: also receives the errors of the game while a scene loads whose stack names no mod (below; default `false`) |

Version of the reports: `CrashReportHelper.SetModVersion(modId, version)` at init (Taoist: `ModMain.OnLoadClass`, `TAOIST_VERSION`), else the ModLib version.

**Mod of an error**: the first `MOD_<modId>` assembly with a database in the stack of the exception (innermost first), then in the stack of the code that logged it (an error inside ModLib called by Taoist goes to Taoist); else ModLib's own mod when it has a database; else not sent.

**Errors of the game while a scene loads** (`GameErrorHelper`, 2.4.19): thrown inside the game, no mod catches them and the loading screen stays forever. They are read from the errors of MelonLoader (0.6+: `During invoking native->managed trampoline`) and the exceptions of Unity (`Application.logMessageReceived`); only those whose stack loads a scene (`LoadSceneAsync`, `MapWorldMgr.Init`, `WorldMgr.IntoWorld`) are noted in the ModLib log and sent, under the same consent and limits: to the mod named in the stack (`MOD_<modId>`), else to every mod with `GameErrors`. The other errors of the game are not sent.

**Consent**: on the title screen a Yes/No dialog lists the mods sending reports and what is sent; the answer is saved with its key (`ModTitleEvent.CrashReportConsent` + `CrashReportConsentKey` = `v<CONSENT_VERSION>:<mod ids>`, global cache). The player is asked again when the key changes: a new mod with a database, or `CrashReportHelper.CONSENT_VERSION` increased (do it whenever more data is sent). Change it any time: **title screen → ModCreator → Error reports**. Closing the dialog without answering = asked again next start.

**Sent**: `Callstack.txt` (`Exception.ToString()`), `log.txt` (last `LogLines` lines of the ModLib log of the day, with the game data folder, the user folder, the Windows account and the player id replaced by `<game data>`, `<user folder>`, `<user>`, `<player>`), application name/version of the mod, a one-line description, an anonymous random id (`user`) and attributes `modId`, `modLibVersion`, `caller`, `gameVersion`, `mods` (loaded mod ids), `language`. Not sent: saves, Steam account. Each distinct error (`DebugHelper.GetErrorKey`) is sent once per session, at most 5 per session, on a worker thread (one retry); the result is in the MelonLoader log (`[CrashReport] sent` / `not sent`).

**Endpoint** (`CrashReportHelper.SendEndpointAsync`): one `POST <Endpoint>` with `Content-Type: application/json`, `User-Agent: GuiGuBaHuang-ModLib`, no redirect followed (a `3xx` = not received), any `2xx` = received (one retry after 2 s on a network error or a `5xx`, none after a `4xx` such as `413` / `429`; 30 s timeout). Body (`BuildEndpointPayload`, `ENDPOINT_PAYLOAD_VERSION` 1):

```json
{
	"v": 1,
	"modId": "tzPClH",
	"appName": "My mod",
	"appVersion": "1.2.3",
	"user": "<anonymous random id>",
	"description": "NullReferenceException: ...",
	"callstack": "<Exception.ToString()>",
	"log": "<last LogLines lines of the log, sanitized>",
	"attributes": { "modId": "...", "modLibVersion": "...", "caller": "...", "gameVersion": "...", "mods": "...", "language": "..." },
	"time": 1765584000
}
```

The server is the mod author's: it checks the size it accepts, rate-limits and stores as it wants (the body is sent by the players' games: anyone can post to it, treat it as untrusted text). The consent dialog shows each mod with where its reports go (`My mod (BugSplat, my.site)`); the consent key holds the host of each `Endpoint` (`<id>@<host>`), so a mod that sends to a new host asks the players again (a mod of BugSplat only keeps its former key).

Protocol (BugSplat .NET Standard client): `GET https://<db>.bugsplat.com/api/getCrashUploadUrl` → `PUT` zip to the returned URL → `POST /api/commitS3CrashUpload` (crashTypeId 18). Check a database without the game: `$env:BUGSPLAT_TEST_DB="<db>"; GuiGuBaHuang-ModLib/scripts/run-unittests.ps1` runs `CrashReportHelperTests.Live_SendToBugSplat` (skipped when the variable is not set).

In the game: autotest **TT-06** (`.\scripts\game\run-autotest.ps1 -Deploy -Scenario TT-06`) drives the consent dialog and checks every request against a local stand-in of BugSplat (`AutoTest/MockBugSplatServer.cs`, through `CrashReportHelper.ServerUrlOverride`; for an Endpoint, `CrashReportHelper.EndpointOverride = mock.EndpointUrl`: `POST /endpoint` answered `{"status":"received"}`, the JSON kept as `<n>-endpoint.json`); evidence in the test viewer (screenshots: consent dialog, captured requests, ModCreator row) and in `logs/autotest/<run>/bugsplat/` (`requests.json`, uploaded zip, `Callstack.txt`, commit form). Set `$env:BUGSPLAT_TEST_DB` before the run to also send one real report. Every autotest run keeps the reports local: when a request is loaded, `AutoTestRunner` points `ServerUrlOverride` and `EndpointOverride` to its own `MockBugSplatServer` (`AutoTestRunner.RunCrashServer`), so the errors the scenarios cause on purpose never reach BugSplat or the Endpoint of a mod; what was sent is written into `<run>/crash-reports/`. A scenario testing the reports sets its own mock and puts the former values back (not null).
