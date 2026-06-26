# AGENTS.md

## Project Overview

SystemMonitor — a Windows WPF desktop app that displays real-time CPU, memory, and network usage with line charts. Single-window, borderless, transparent background, intended to sit pinned to the desktop background.

## Essential Commands

```bash
dotnet build      # compile
dotnet run        # build + run
```

## CI/CD

Pushing a version tag triggers automatic build and GitHub Release via `.github/workflows/release.yml`:

```bash
git tag v1.0
git push origin v1.0
```

- Tag pattern: `v*.*` or `V*.*` (e.g., `v1.0`, `v2.3.1`)
- Builds on `windows-latest`, publishes as single-file `win-x64` self-contained exe
- Artifact is zipped and attached to the GitHub Release with auto-generated notes

No other CI or test automation exists.

## Architecture

**Flat structure — no layers, no MVVM.** Everything lives in `MainWindow.xaml` (UI) and `MainWindow.xaml.cs` (logic). `App.xaml` just boots `MainWindow`.

- **Data collection**: `System.Diagnostics.PerformanceCounter` reads CPU, memory, and network counters. `DispatcherTimer` fires every 1 second.
- **History**: Three `Queue<double>` (`_cpuHistory`, `_memoryHistory`, `_networkHistory`) capped at `MaxDataPoints = 60`.
- **Chart rendering**: Custom drawing on WPF `Canvas` using `Line` and `Polygon` shapes — no charting library. `DrawChart()` redraws the entire canvas on each tick.
- **Window positioning**: On load, window moves to screen top-right. Uses P/Invoke `SetWindowPos` with `HWND_BOTTOM` to keep the window behind normal windows but above desktop icons.

## Important Gotchas

### Admin privileges required
`PerformanceCounter("Processor", "% Processor Time", "_Total")` and network counters will throw if the process isn't elevated. The app shows a `MessageBox` on failure but **does not self-elevate** — it must be launched as admin externally.

### Network counter double-subtraction quirk
The network counter `"Bytes Received/sec"` is already a **rate** counter, but the code also subtracts `_lastBytesReceived` and divides by elapsed time. This is redundant for rate-based counters but happens to work due to how `PerformanceCounter` computes `NextValue()` (it returns the raw cumulative value, not the rate). If you switch to a true rate counter, this arithmetic will produce wrong results.

### Chart canvas sizing
`DrawChart()` reads `canvas.ActualWidth`/`ActualHeight`, which are `0` until the first layout pass. The method returns early if dimensions are zero, so charts won't render on the very first tick if the canvas hasn't been measured yet. This is handled implicitly because the timer fires after `Loaded`.

### Queue-based history uses `Max()` every frame
`GetMaxNetworkSpeed()` calls `_networkHistory.Max()` on **every tick** (60 elements). Acceptable for this dataset size but would scale poorly.

### Transparency and click-through
`AllowsTransparency="True"` with `Background="Transparent"` means clicks on the background pass through to windows beneath. The `Border` with `Background="#DD000000"` provides the actual clickable surface.

### Window is Not Topmost
Despite the README saying "窗口置顶", `Topmost="False"`. The window stays at the bottom via `SetWindowPos(HWND_BOTTOM)`. After dragging, `SetWindowToBottom()` is called again to re-pin it.

### Commented-out IP feature
IP address display is fully implemented in commented-out code (XAML row 3, `GetLocalIPAddress()` method). The row definition is also commented out, so uncommenting both the row and the `TextBlock` blocks is needed to re-enable.

## Code Style

- C# `using` statements outside namespace (file-scoped)
- Private fields prefixed with `_`
- Null-conditional operators used for nullable reference types (`Nullable=enable` in csproj)
- Chinese text in UI labels and error messages
- `DispatcherTimer` for UI-bound periodic updates (not `System.Timers.Timer`)
