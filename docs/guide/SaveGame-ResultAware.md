# Result-aware SaveGame (ModLib 2.3.13)

## Problem

`GameHelper.SaveGame()` called `g.data.SaveData` with an empty `Action<bool>`, so callers could not tell success from failure. A second call while `DataMgr.isSaveData` used a 1 s `DelayEvent` retry (easy to stack). Taoist time skip only waited until `!isSaveData`, so accelerated months could continue after a failed or never-started checkpoint. `WatchRun` could also continue after `RUN_TIMEOUT_MS` while the native run was still marked running.

## API (backward compatible)

| Member | Role |
|---|---|
| `SaveGame()` | Same entry point; now routes through the coordinator (bool still ignored by this overload’s callers). |
| `SaveGame(Action<bool> onComplete)` | Bool is the native result for **this** request, or for the coalesced **follow-up** if a save was already running. |
| `SaveEpoch` / `LastSaveSucceeded` / `IsSaveInProgress` | Watermark + status for observers. |
| `ObserveSaveSince(epochBefore, requireSave, onResult)` | Fires when idle; `requireSave` demands a successful save started after the watermark. |
| `WhenSaveIdle` / `CancelPendingSave` | Idle wait / drop follow-up (optional failure callbacks). |

Implementation: `ModLib.Helper.SaveRequestCoordinator` (unit-tested without the game).

## Overlap

One native `SaveData` at a time. Further `SaveGame` calls set a single follow-up and attach their callbacks to that follow-up only (not the in-flight request).

## Mutation deferral (no Harmony)

While `IsSaveInProgress`, `ModDelayEvent` keeps due **method** handlers queued (`DelayInfo.DeferDuringSave`, default true). **CustomMethod** actions still run (save pumps, time skip, UI).

## Tests

- Unit: `tests/ModLib/SaveRequestCoordinatorTests.cs`
- In-game (Taoist): TX-12, TX-13
