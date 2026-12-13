# AGENTS.md — Mandatory rules for AI coding agents

> Read this file, `ARCHITECTURE.md`, and every spec referenced by your milestone prompt **before writing any code**.
> These rules override any instruction in a prompt that conflicts with them. If a conflict exists, STOP and report it.

## 0. Session protocol
1. Work on **one milestone** at a time (`docs/PLAN.md`). Only create/edit files listed in that milestone. If another file must change, stop and explain why before touching it.
2. Never change public contracts in `EvoCompanion.Core` (`IModule`, `TickContext`, `TelemetryFrame`, `IActionSink`, etc.) unless the prompt explicitly says so. Propose changes instead.
3. Finish every session with `./build.ps1` (= `dotnet build -warnaserror` + `dotnet test`) green. Paste the test summary in your reply.
4. Append one line to `docs/CHANGELOG.md`: `M<n>: <summary>`.
5. Never delete or weaken an existing test to make the build pass. Fix the code, or stop and report.
6. Do not invent AC EVO struct layouts, field names, offsets, executable names or hotkeys. Use `docs/acevo/` sources or leave a clearly marked `// VERIFY:` with a configurable default.

## 1. Hard safety rules (non-negotiable)
- **S1 — Read-only shared memory.** Open AC EVO maps only with `MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read)` and `CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read)`. These APIs are **forbidden everywhere in `src/` and `tools/`**: `MemoryMappedFile.CreateNew`, `MemoryMappedFile.CreateOrOpen`, `MemoryMappedFile.CreateFromFile`, `CreateFileMapping`, `FILE_MAP_WRITE`, `FILE_MAP_ALL_ACCESS`, `WriteProcessMemory`, `OpenProcess`. `ForbiddenApiTests` enforces this.
- **S2 — Never pre-create maps.** Only try to open maps after `GameProcessWatcher` reports the game process is running. Retry at most once per second. `FileNotFoundException` means "not ready yet". It is not an error.
- **S3 — No game tampering.** No DLL injection, no process hooks, no memory writes, no file edits inside the game install directory.
- **S4 — Passive hardware reading.** DirectInput devices use `CooperativeLevel.Background | CooperativeLevel.NonExclusive` only. Never acquire exclusively, never create, download or start FFB effects, never send vendor commands to a wheelbase. Exclude vJoy devices from listening (product name contains `vJoy`) to prevent feedback loops.
- **S5 — Single output path.** Modules emit **logical actions** through `IActionSink` only. Only `EvoCompanion.Input.Windows/Output/*` may call `SendInput` or vJoy. The `ActionDispatcher` enforces these gates: master enable, game `Live`, kill-switch, per-action rate limit, and, for SendInput only, game window in foreground.
- **S6 — No self-echo.** The keyboard hook ignores events with `LLKHF_INJECTED`. The hook callback must return in < 1 ms: enqueue to a channel and return. No logging, allocation-heavy work, or locks inside the callback.
- **S7 — Never steal focus.** Overlay windows use `WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`, `ShowActivated=false`, `Topmost=true`. No dialogs or message boxes while the game is `Live`. Use non-modal in-app notifications instead.
- **S8 — Fail safe.** If a module throws in a callback, the `ModuleHost` faults that module (after 3 faults in 10 s), stops it, and calls `IActionSink.ReleaseAll()`. On app exit, crash, or kill-switch, all held keys, vJoy buttons and axes are released (`Dispose` + `AppDomain.ProcessExit` + `UnhandledException`).

## 2. Architecture rules
- **A1 — Dependency direction.** `App → Modules.* → UI.Abstractions → Core`; `Telemetry.* → Core`; `Input.Windows → Core`. Modules MUST NOT reference `Telemetry.AcEvo`, `Telemetry.Mock`, `Input.Windows`, `App`, or each other. `Core` references no WPF/WinForms/Win32. `ArchitectureTests` enforce this.
- **A2 — Normalized telemetry only.** Modules consume `TelemetryFrame` / `SessionInfo` / `HighRateSample`. Raw AC EVO structs live only in `Telemetry.AcEvo/Interop`.
- **A3 — Gear convention.** Normalized gear everywhere outside the adapter: `-1 = R, 0 = N, 1..n = forward`. AC EVO raw (`0 = R, 1 = N, 2+ = forward`) is converted **only** in `AcEvoFrameMapper`.
- **A4 — Pure logic.** Code in `Modules.*/Logic/` has no WPF, no P/Invoke, no `DateTime.Now`, no `Stopwatch`, no `Thread.Sleep`, no `Task.Delay`, and no static mutable state. Time comes from `TickContext.Time`. Every logic class is unit-testable with synthetic frames.
- **A5 — UI isolation.** Code in `Modules.*/UI/` reads immutable diagnostics snapshots (`IDiagnosticsSink`) and writes settings via the settings store. It never calls logic objects directly.
- **A6 — Threading.** All module callbacks run on the single **module thread**. No locks in module logic. Cross-thread data uses immutable records, `Channel<T>`, or `SpscRing<T>`.
- **A7 — Hot path discipline.** No LINQ, no string formatting, no exceptions for control flow, and no per-tick logging in `OnTick`, the reader loop, or the dispatcher. Gate trace logs with `logger.IsEnabled`.
- **A8 — Units.** speed km/h, angles in degrees (+ = right), pedals 0..1 (clutch 1 = fully depressed), G in g (+lat = right, +long = accelerating), time in seconds (`double`, monotonic), FFB normalized (1.0 = device full scale).
- **A9 — Config.** `System.Text.Json` only. Every file has `schemaVersion`. Settings are records with defaults. Unknown fields are ignored. Invalid values are clamped, and a warning is logged. Never throw on a bad config.
- **A10 — Dependencies.** Only packages in `Directory.Packages.props` are allowed. Adding one requires the milestone prompt to say so.

## 3. Coding conventions
- .NET 10 (LTS), `LangVersion latest`, `Nullable enable`, `TreatWarningsAsErrors`, file-scoped namespaces, one public type per file.
- Win32 interop via `Microsoft.Windows.CsWin32` (`NativeMethods.txt`), only in `Input.Windows` and `App/Overlay`. vJoy via hand-written `[LibraryImport]` to `vJoyInterface.dll`.
- MVVM via `CommunityToolkit.Mvvm`. DI/logging via `Microsoft.Extensions.Hosting`.
- Tests: xUnit, `Method_Scenario_Expected` naming. Logic tests drive synthetic `TelemetryFrame` sequences through `ScenarioBuilder` + `ManualClock`. Tests that need real hardware or the game are tagged `[Trait("Category","Manual")]` and excluded from `build.ps1`.

## 4. Definition of Done (every milestone)
- [ ] Build passes with zero warnings. All tests pass. New logic has tests covering each spec rule.
- [ ] No forbidden API (S1). No layering violation (A1). No pure-logic violation (A4).
- [ ] Defaults match the spec tables in `docs/specs/*.md`.
- [ ] `docs/CHANGELOG.md` updated. Any `// VERIFY:` items listed in the reply.

## 5. AC EVO facts: verify, don't assume
- Maps: `Local\acevo_pmf_physics`, `Local\acevo_pmf_graphics`, `Local\acevo_pmf_static`. Struct layout must come from the official header placed in `docs/acevo/`.
- Unverified until `docs/acevo/FIELD_VERIFICATION.md` is filled in: steering sign and scale, `accG` axis order, `finalFF` scale and whether it is pre- or post-gain, wheel-slip units, whether indicator state is exposed, game executable name.
