# Result-aware SaveGame and save diagnostics (ModLib 2.3.15)

## Problem

`GameHelper.SaveGame()` called `g.data.SaveData` with an empty callback: a caller could not tell a failed save. A second
call while `DataMgr.isSaveData` retried every second (easy to stack). When the game cannot write its data ("Fail to save
the game", e.g. `InvalidCastException: Unable to cast object of type 'Int32' to type 'String'` in `DataBase.Save`), its
log never says which data is broken.

## API (compatible)

| Member | Role |
|---|---|
| `SaveGame()` | Same entry point, through the coordinator (result ignored). |
| `SaveGame(Action<bool> onComplete)` | `onComplete` gets the result of this save, or of the shared follow-up save when one was running. Main thread. |
| `SaveEpoch` / `LastSaveSucceeded` / `IsSaveInProgress` | Mark (increments when a save of ModLib starts), last result (a timeout is a failure), busy (ModLib save running or queued, or the game saving). |
| `ObserveSaveSince(epochBefore, requireSave, onResult)` | Once no save is running or queued: true when every save of ModLib started after the mark succeeded (with `requireSave`: at least one did). False after the timeout. |
| `WhenSaveIdle(act)` / `CancelPendingSave()` | Idle wait / drop the queued follow-up (its callbacks get false). |
| `SaveDiagnosticsHelper.Probe()` | Writes every data block (`g.data.*`) to JSON as the game does: the blocks that fail with the JSON path of the bad value. |
| `SaveDiagnosticsHelper.LastFailures` / `LastProbeMs` / `ProbeCount` / `SkippedProbeCount` | Last probe (failures, duration), probes run / skipped. |
| `SaveDiagnosticsHelper.NativeSaveResults` / `LastNativeSaveSucceeded` / `IsPatched` | Saves of the game seen (each once), last result, patch applied. |
| `SaveDiagnosticsHelper.MinProbeIntervalMs` | Minimum time between two probes asked by failed saves (default 5 min). |
| `GameHelper.GameSession` | Increments each time a game is loaded (`ModMaster.OnLoadGameBefore`). |
| `GameHelper.IsModLibSaveCall`, `ModMaster.SaveEventsHandled` / `SaveEventsSkipped` | The `g.data.SaveData` of a ModLib save is running; SaveData events run (OnSave) / skipped. |

## How it works

- `SaveRequestCoordinator` (`ModLib/Helper/SaveRequestCoordinator.cs`, unit-tested without the game) is a state machine
  driven by `Tick()`: `ModDelayEvent.OnTimeUpdate10ms` calls `GameHelper.TickSaves()` on the main thread.
- One native `g.data.SaveData` at a time. A request while a save runs (ModLib's or the game's own) sets one follow-up,
  shared by every request meanwhile; it starts in the Tick after the running save ended and the game no longer saves.
- The completion of the game may come from its save thread: it is only queued there. Callbacks, follow-ups and observers
  always run in `Tick`.
- A save whose completion never comes counts as failed after 180 s (`DEFAULT_TIMEOUT_MS`); its late completion is
  ignored. The follow-up still waits while `DataMgr.isSaveData` (a second native save while one writes hangs the game).
- OnSave once per save: a save of ModLib raises the SaveData event itself (the mods save first: a month spread
  over frames is finished, the caches written) and then calls `g.data.SaveData`, which raises SaveData again inside the
  call: `ModMaster._OnSave` skips it (`GameHelper.IsModLibSaveCall`). A save of the game alone (the player, the game)
  raises it once and runs OnSave once. Before 2.3.15 every save of ModLib ran OnSave twice.
- The saving state of the game (`DataMgr.isSaveData`) or the game check throwing in `Tick` counts as "saving" / "not in a
  game": the completions already taken are delivered, no follow-up starts until it answers.
- One game at a time: a queued follow-up starts only in a game (`IsInGame`; on the title screen it waits). When another
  game is loaded (`GameSession` changed), the follow-up is dropped and the callbacks of the running save and the observers
  get false (they belong to the game left); a running native save is still awaited before the next one.
- Diagnostics: ModLib patches `DataMgr.SaveData` once (prefix: the callback wrapped), so every save of the game reports its
  result, the player's too. A failed save asks for a probe: in the next Tick where the game no longer saves, the blocks
  are written again and the result goes to the ModLib log: `SaveDiagnostics: a save of the game failed: buildSchool: path
  'allBuild.<id>.npcIn[3]': Unable to cast object of type 'Int32' to type 'String'. (850 ms)`. Only the path and the
  error are logged, never the data: the blocks are written to `TextWriter.Null`. A probe stops the game for a moment, so
  one runs at most every 5 min (`MinProbeIntervalMs`): a save failing again meanwhile logs the failures of the last probe.
  A failed save of a game left (another game loaded) is not probed.

## Tests

- Unit: `tests/ModLib/SaveRequestCoordinatorTests.cs` (results in Tick, overlap, the game saving, completion from another
  thread, timeout, start error, observers, cancel, title screen / another game loaded).
- In game (Taoist): TI-09 (a boxed Int32 put into `SchoolData.npcIn`: SaveGame false on the main thread, diagnostics,
  direct save seen once by the patch and its probe skipped, repaired), TI-10 (a save without callback, the saves of the
  game itself during a month run, duration of a probe), TI-11 (OnSave once per save for every path: ModLib save, direct
  save, two at once, a save during a sliced month, the next month button of the map with and without the save of ModLib;
  `UnitDynPropertyEnum.Set`). Taoist PR #25 adds TX-12, TX-13.
