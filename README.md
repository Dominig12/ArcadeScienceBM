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
