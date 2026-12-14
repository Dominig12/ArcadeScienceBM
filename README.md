# ArcadeScienceBM

.NET 10 Windows desktop Tetris solver and optional authorized InterceptorTGUI integration.

## Run

```powershell
dotnet run --project src/ArcadeScienceBM.App
```

The local simulator needs no server or SDK credentials. Start, stop, reset, and step through games in the UI. The solver uses reachable moves, BlueMoon centroid rotation / horizontal kicks, line clearing and a two-piece beam search.

### Authorized game integration

Use only with permission from the server operator. Install the updated InterceptorTGUI host (100 ms Tetris input and capture), enable the Tetris interfaces and provision read and action keys according to its README.

```powershell
$env:Interceptor__ReadKey = 'your-read-key'
$env:Interceptor__ActionKey = 'your-action-key'
dotnet run --project src/ArcadeScienceBM.App
```

Open exactly one Tetris window and start a fresh game (zero score). Check the authorization box, then click the Interceptor automation button. Stop cancels further commands; one command already submitted may still complete. Game over, pause, disconnect, unknown receipt or a mismatch stops the bot. There is no auto-restart or direct score submission; the native game calculates results.

SDK v1.0.5 uses typed Tetris datasets, SSE cache and ordinary move actions. No hidden game state is read. The visible board merges active and fixed cells, so the bot reconstructs active cells by subtracting the confirmed fixed board, and verifies each dispatched move. At higher levels, capture / action latency and non-atomic rendering may cause safe stops; live compatibility has not been verified. Local simulator models the relevant rules, not a byte-for-byte React engine.

## CI

GitHub Actions runs deterministic tests and builds a Windows x64 artifact. Download ArcadeScienceBM-win-x64 from a successful run. No score spoofing or administrator alert bypass is implemented.

## Connection and wires

The Connection tab saves the local API endpoint and both keys between sessions using Windows DPAPI (CurrentUser) in `connection.dat` next to the executable (`AppContext.BaseDirectory`). The application folder must be writable. On first run after upgrading, if no local settings exist, the previous `%LOCALAPPDATA%/ArcadeScienceBM/connection.dat` is imported and saved locally; the original is retained as a backup. DPAPI still binds the file to the current Windows user, so copying it to another user or machine may not work. Environment variables are used only on first run if no saved settings exist. Keys are masked in the UI and not committed. Save explicitly or start a session; closing also saves settings. The permission checkbox is intentionally not persisted.

The Wires tab solves a currently open ProblemComputer wires task by resetting existing selections and using the normal left/right color contacts, then the ordinary confirm button. It verifies the current task before each input and waits for the server result. One task per explicit start. A duplicate/unsupported color or unknown action receipt stops execution.

Updated InterceptorTGUI hosts advertise move_sequence; the app sends one bounded, validated native input sequence per placement and reconciles the actual score and field after it. Older hosts fall back to individual inputs. No artificial maximum level is imposed by the application; the native game's own level cap remains. A stale unexecuted plan is recalculated from a newer frame; unknown dispatch, mismatched state, game over and disconnect remain stop conditions. High-level live performance is not yet verified.

### Troubleshooting live controls

If the field is visible but inputs do not work, check the status in the Tetris tab: a fresh game with zero score and no pause is required; HTTP 404 indicates the action channel is disabled, HTTP 401/403 indicates the action key was rejected, and an empty action target list indicates that the current window has no active action listener. Update the host and reopen the game window after restarting it. Rejected placement plans are recalculated only from a new frame, and repeated rejections now stop with an explicit reason. A dispatched receipt alone does not confirm actual movement; the app waits for the changed board.
