# ARCHITECTURE.md — EvoCompanion

Modular Windows companion app for Assetto Corsa EVO. Core + plugin modules: **TCU Autoshifter**, **Blinker Canceller**, **FFB Helpers**. More modules can be added later.

---

## 1. Tech stack decision

**Chosen: C# / .NET 10 (LTS) + WPF**, single x64 process.

| Concern | Solution in .NET | Why it beats the alternatives |
|---|---|---|
| Read-only shared memory | `MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read)` + `[StructLayout(Sequential, Pack=4)]` structs read with `accessor.Read<T>()` | `OpenExisting` **cannot create** a mapping. Python's `mmap.mmap(-1, n, tagname)` calls `CreateFileMapping` and silently **creates** a wrong-sized map when the game isn't running, which is the exact failure mode we must avoid. |
| DirectInput / HID reading | `Vortice.DirectInput` (maintained SharpDX successor), background + non-exclusive, polled on a dedicated thread at 250–500 Hz | Coexists with AC EVO's exclusive FFB acquisition. Gives raw button indices for paddles, H-gates and button boxes. |
| Global keyboard | `WH_KEYBOARD_LL` hook on a dedicated message-loop thread, `LLKHF_INJECTED` filtering | Passive, and filters out our own injected keys. |
| Input injection | `SendInput` with **scan codes** (`KEYEVENTF_SCANCODE`), plus **vJoy** native `vJoyInterface.dll` via `[LibraryImport]` | Scan codes are what DirectInput games read. vJoy works regardless of focus and can **hold** buttons, which H-pattern direct-slot shifting needs. |
| Click-through overlay | WPF `Window` (`AllowsTransparency`, `Topmost`, `ShowActivated=false`) + extended styles `WS_EX_LAYERED \| WS_EX_TRANSPARENT \| WS_EX_NOACTIVATE \| WS_EX_TOOLWINDOW` | Native, simple, no web runtime. Works over borderless or windowed game modes (not exclusive fullscreen). |
| Timing | `CreateWaitableTimerExW(CREATE_WAITABLE_TIMER_HIGH_RESOLUTION)` tick loop | Stable 60–500 Hz without busy-spinning a core. |
| AI-agent iteration | Strong typing + compiler + xUnit + NetArchTest | Gemini gets immediate, precise feedback. Architecture rules are *enforced by tests*, not just documented. |

Rejected options:
- **Python + PySide6:** GIL jitter at 120 Hz+, the mmap creation trap, fragile packaging.
- **Rust + Tauri:** excellent runtime, but immature DirectInput crates, heavier webview overlays, and slower agent iteration.
- **C++/Qt:** unnecessary complexity.

**Approved packages** (`Directory.Packages.props`, latest stable): `Microsoft.Extensions.Hosting`, `CommunityToolkit.Mvvm`, `Vortice.DirectInput`, `Microsoft.Windows.CsWin32`, `Serilog.Extensions.Hosting`, `Serilog.Sinks.File`, `ScottPlot.WPF`, `xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`, `NetArchTest.Rules`.
**External runtime:** vJoy 2.1.9.1+ driver (optional; required for direct-slot H-pattern output, gate passthrough and focus-independent output). `vJoyInterface.dll` (x64) is copied from the vJoy install dir into `lib/vjoy/`.

---

## 2. Directory tree

```
EvoCompanion/
├─ AGENTS.md  ARCHITECTURE.md  EvoCompanion.sln  global.json  build.ps1
├─ Directory.Build.props          # net10.0, nullable, warnaserror, LangVersion latest
├─ Directory.Packages.props       # central package versions (approved list only)
├─ docs/
│  ├─ PLAN.md  CHANGELOG.md
│  ├─ specs/  TCU.md  BLINKER.md  FFB.md
│  └─ acevo/  README.md  <official shared-memory header>  FIELD_VERIFICATION.md
├─ lib/vjoy/                      # vJoyInterface.dll (x64), user-supplied
├─ src/
│  ├─ EvoCompanion.Core/                    # net10.0 — NO Windows deps
│  │  ├─ Telemetry/   TelemetryFrame.cs SessionInfo.cs GameStatus.cs WheelQuad.cs
│  │  │               IndicatorState.cs HighRateSample.cs ITelemetrySource.cs TelemetrySourceState.cs
│  │  ├─ Input/       RawInputEvent.cs IRawInputSource.cs LogicalInputDef.cs LogicalInputEvent.cs
│  │  │               InputBinding.cs IInputState.cs InputRouter.cs
│  │  ├─ Actions/     LogicalActionDef.cs ActionRequest.cs ActionFeedback.cs IActionSink.cs
│  │  │               OutputBinding.cs IOutputEmitter.cs IActionGate.cs ActionDispatcher.cs NullEmitter.cs
│  │  ├─ Modules/     IModule.cs IModuleRegistrar.cs IModuleContext.cs TickContext.cs ModuleDescriptor.cs
│  │  │               IDiagnosticsSink.cs DiagnosticsHub.cs ModuleHost.cs
│  │  ├─ Bus/         SpscRing.cs TelemetryHub.cs
│  │  ├─ Timing/      IClock.cs ManualClock.cs ITickTimer.cs TickLoop.cs
│  │  ├─ Config/      IConfigStore.cs JsonConfigStore.cs AppSettings.cs BindingsFile.cs CarProfile.cs
│  │  │               ProfileManager.cs ISettingsView.cs SettingsLayering.cs
│  │  └─ Util/        Ema.cs RingBuffer.cs Debouncer.cs PiecewiseLinear.cs RateLimiter.cs
│  ├─ EvoCompanion.Telemetry.Mock/          # net10.0
│  │  ├─ MockTelemetrySource.cs MockDrivetrain.cs ScenarioBuilder.cs
│  │  ├─ Scenarios/   IScenario.cs CruiseScenario.cs LapScenario.cs SteeringSweepScenario.cs
│  │  │               FfbSpikeScenario.cs WheelspinScenario.cs KickdownScenario.cs
│  │  └─ Recording/   TelemetryRecorder.cs ReplayTelemetrySource.cs  (JSONL traces)
│  ├─ EvoCompanion.Telemetry.AcEvo/         # net10.0-windows
│  │  ├─ Interop/     AcEvoPhysics.cs AcEvoGraphics.cs AcEvoStatic.cs AcEvoConstants.cs
│  │  ├─ GameProcessWatcher.cs SharedMemoryReader.cs AcEvoFrameMapper.cs
│  │  └─ AcEvoTelemetrySource.cs AcEvoAdapterOptions.cs
│  ├─ EvoCompanion.Input.Windows/           # net10.0-windows (CsWin32)
│  │  ├─ NativeMethods.txt HighResolutionTickTimer.cs
│  │  ├─ DirectInput/ DirectInputListener.cs DeviceCatalog.cs
│  │  ├─ Keyboard/    LowLevelKeyboardHook.cs
│  │  └─ Output/      SendInputEmitter.cs VJoyNative.cs VJoyEmitter.cs ForegroundGate.cs
│  ├─ EvoCompanion.UI.Abstractions/         # net10.0-windows, UseWPF
│  │  └─ IModuleUiFactory.cs IModuleUiContext.cs OverlayWidgetDef.cs
│  ├─ EvoCompanion.Modules.Tcu/             # net10.0-windows, UseWPF
│  │  ├─ TcuModule.cs
│  │  ├─ Logic/  TcuSettings.cs ShiftCurves.cs SignalConditioner.cs GearRatioLearner.cs SlipDetector.cs
│  │  │          KickdownDetector.cs DrivingHolds.cs ShiftPlanner.cs OverrideStateMachine.cs
│  │  │          ShiftExecutor.cs TcuDiagnostics.cs
│  │  └─ UI/     TcuUiFactory.cs TcuSettingsView.xaml TcuDiagnosticsView.xaml TcuViewModel.cs GearWidget.xaml
│  ├─ EvoCompanion.Modules.Blinker/
│  │  ├─ BlinkerModule.cs
│  │  ├─ Logic/  BlinkerSettings.cs SteeringAngleProvider.cs IndicatorTracker.cs BlinkerStateMachine.cs BlinkerDiagnostics.cs
│  │  └─ UI/     BlinkerUiFactory.cs BlinkerSettingsView.xaml BlinkerViewModel.cs IndicatorWidget.xaml
│  ├─ EvoCompanion.Modules.Ffb/
│  │  ├─ FfbModule.cs
│  │  ├─ Logic/  FfbSettings.cs ClipMonitor.cs SampleGate.cs ImpactDetector.cs HampelFilter.cs
│  │  │          DelayedCommitBuffer.cs RobustHistogram.cs AutoGainAdvisor.cs GainNudger.cs FfbDiagnostics.cs
│  │  └─ UI/     FfbUiFactory.cs FfbSettingsView.xaml FfbDiagnosticsView.xaml FfbViewModel.cs ClipBarWidget.xaml
│  └─ EvoCompanion.App/                     # net10.0-windows WPF exe (composition root)
│     ├─ App.xaml Bootstrapper.cs ModuleCatalog.cs
│     ├─ Services/  TelemetryService.cs ModuleThreadService.cs InputService.cs ShutdownGuard.cs
│     ├─ Shell/     MainWindow.xaml ShellViewModel.cs DashboardPage BindingsPage TelemetryPage LogPage
│     └─ Overlay/   OverlayWindow.cs OverlayManager.cs ClickThroughHelper.cs
├─ tools/
│  ├─ EvoCompanion.Probe/      # console: read-only live dump + field verification helper
│  └─ EvoCompanion.DevHost/    # console: runs modules headless vs Mock/Replay, prints actions
└─ tests/
   ├─ EvoCompanion.Core.Tests/  EvoCompanion.Telemetry.Tests/  EvoCompanion.Architecture.Tests/
   ├─ EvoCompanion.Modules.Tcu.Tests/  EvoCompanion.Modules.Blinker.Tests/  EvoCompanion.Modules.Ffb.Tests/
   └─ TestData/traces/*.jsonl   # recorded real-game traces for regression (golden tests)
```

---

## 3. Runtime topology & threading

```mermaid
flowchart LR
  subgraph T1["Telemetry thread (250-500 Hz)"]
    W[GameProcessWatcher] --> R[SharedMemoryReader RO]
    R --> M[AcEvoFrameMapper]
  end
  MOCK[Mock / Replay source] -.alt.-> HUB
  M --> HUB[TelemetryHub: latest frame + HighRate SpscRing]
  subgraph T2["Input threads"]
    DI[DirectInputListener 250-500 Hz]
    KB[LL Keyboard Hook]
  end
  DI --> RQ[(Channel RawInputEvent)]
  KB --> RQ
  RQ --> IR[InputRouter: bindings to logical inputs]
  subgraph T3["Module thread (60-120 Hz TickLoop)"]
    HOST[ModuleHost] --> A[TCU]
    HOST --> B[Blinker]
    HOST --> C[FFB]
  end
  HUB --> HOST
  IR --> HOST
  A & B & C --> SINK[IActionSink queue]
  subgraph T4["Dispatcher thread"]
    SINK --> D[ActionDispatcher: gates, timing, hold/pulse]
    D --> E1[SendInputEmitter]
    D --> E2[VJoyEmitter]
  end
  A & B & C --> DIAG[DiagnosticsHub immutable snapshots]
  DIAG --> UI[WPF UI thread 30 Hz: tabs + overlays]
```

- **Telemetry thread:** polls physics every tick. It reads `packetId` before and after the struct copy and retries if they differ (torn-read guard). It drops unchanged `packetId`s, writes `HighRateSample`s to the `SpscRing`, and replaces the latest `TelemetryFrame`. It reads graphics at ~60 Hz and static only on session change.
- **Module thread:** each tick builds a `TickContext` with the latest frame, drained logical input events, high-rate samples since the last tick, action feedback, `Time` and `Dt`. Modules are invoked in registration order. Exceptions are isolated per module (S8).
- **Dispatcher thread:** owns all output timing (pulse durations, hold/release, multi-step sequences) so modules never sleep.
- **UI thread:** pulls diagnostics snapshots at 30 Hz. It never blocks other threads.
- **Fast path:** `InputRouter` may forward selected logical inputs directly to the dispatcher for H-gate passthrough (`OutputBinding.Passthrough`). This gives about 1 ms latency without going through the module tick.

---

## 4. Normalized telemetry model (Core)

```csharp
public enum GameStatus { NotRunning, Menu, Live, Paused, Replay }
public readonly record struct WheelQuad<T>(T FL, T FR, T RL, T RR);
public enum IndicatorState { Off, Left, Right, Hazard }

public sealed record TelemetryFrame
{
    public long Sequence { get; init; }          // physics packetId
    public double Timestamp { get; init; }       // monotonic seconds
    public GameStatus Status { get; init; }
    public bool IsFresh { get; init; }           // packet advanced within last 250 ms
    public int Gear { get; init; }               // -1 R, 0 N, 1..n (A3)
    public float Rpm { get; init; }
    public float MaxRpm { get; init; }           // live currentMaxRpm if > 0, else static maxRpm
    public float SpeedKmh { get; init; }
    public float Throttle { get; init; }         // 0..1
    public float Brake { get; init; }            // 0..1
    public float Clutch { get; init; }           // 0..1 (1 = fully depressed)
    public float SteerNormalized { get; init; }  // -1..1, + right
    public float? SteerDegrees { get; init; }    // null if car steering lock unknown
    public float LatG { get; init; }  public float LongG { get; init; }  public float VertG { get; init; }
    public WheelQuad<float> WheelSlip { get; init; }
    public bool AbsActive { get; init; }  public bool TcActive { get; init; }  public bool InPit { get; init; }
    public float FinalFf { get; init; }          // normalized, sign preserved
    public IndicatorState? Indicators { get; init; } // null = not exposed by game
}
public sealed record SessionInfo(string CarId, string CarDisplayName, string TrackId,
    float StaticMaxRpm, int? MaxGear, float? SteerLockDeg);
public readonly record struct HighRateSample(double Timestamp, long Sequence, float FinalFf,
    float LatG, float LongG, float VertG, float SpeedKmh, float Brake);
```

`ITelemetrySource` (implemented by `AcEvoTelemetrySource`, `MockTelemetrySource`, `ReplayTelemetrySource`):
```csharp
public interface ITelemetrySource : IAsyncDisposable {
    string Name { get; }
    TelemetrySourceState State { get; }               // Waiting, Connected, Faulted
    event Action<SessionInfo>? SessionChanged;
    Task StartAsync(TelemetryHub hub, CancellationToken ct);
}
```

---

## 5. Module contract

```csharp
public sealed record ModuleDescriptor(string Id, string DisplayName, Version Version, string Description);

public interface IModule {
    ModuleDescriptor Descriptor { get; }
    void Register(IModuleRegistrar r);                  // declare inputs/actions/settings/needs (once, at startup)
    void Start(IModuleContext ctx);                     // module thread
    void OnSessionChanged(SessionInfo session);         // car change -> profile already layered in ctx.Settings
    void OnSettingsChanged();                           // re-read ctx.Settings
    void OnTick(in TickContext tick);                   // hot path, module thread
    void Stop();                                        // must call ctx.Actions.ReleaseAll()
}

public interface IModuleRegistrar {
    void DeclareInput(LogicalInputDef def);   // e.g. ("tcu.paddle_up", "Paddle Up", InputKind.Button)
    void DeclareAction(LogicalActionDef def); // e.g. ("tcu.shift_up", "Shift Up", ActionKind.Pulse, defaultPulseMs: 40)
    void DeclareSettings<T>(string section) where T : class, new();   // section = module id
    void RequestHighRateSamples();            // fills TickContext.HighRate
}

public readonly struct TickContext {
    public double Time { get; init; }  public double Dt { get; init; }
    public TelemetryFrame Frame { get; init; }  public SessionInfo? Session { get; init; }
    public IReadOnlyList<LogicalInputEvent> Inputs { get; init; }    // since last tick, ordered
    public IInputState InputState { get; init; }                     // held buttons / axes by logical id
    public IReadOnlyList<HighRateSample> HighRate { get; init; }     // empty unless requested
    public IReadOnlyList<ActionFeedback> Feedback { get; init; }     // results of this module's actions
}

public interface IModuleContext {
    IActionSink Actions { get; }        // Pulse(id, ms?), Hold(id), Release(id), SetAxis(id, v), ReleaseAll() -> request ids
    IDiagnosticsSink Diagnostics { get; } // Publish<T>(T immutableSnapshot) + Notify(level, text)
    ISettingsView Settings { get; }     // Get<T>() layered: defaults <- global <- car profile
    ISettingsWriter SettingsWriter { get; } // persist car-scoped values (learned ratios, FFB gain notes)
    ILogger Logger { get; }
}
```

UI side (`UI.Abstractions`, WPF):
```csharp
public interface IModuleUiFactory {
    string ModuleId { get; }
    FrameworkElement CreateSettingsView(IModuleUiContext ctx);
    FrameworkElement CreateDiagnosticsView(IModuleUiContext ctx);
    IReadOnlyList<OverlayWidgetDef> OverlayWidgets { get; } // (Id, DisplayName, Func<IModuleUiContext, FrameworkElement>, defaultSize)
}
```

**Registration is static and explicit** in `App/ModuleCatalog.cs`:
`catalog.Add<TcuModule, TcuUiFactory>(); catalog.Add<BlinkerModule, BlinkerUiFactory>(); catalog.Add<FfbModule, FfbUiFactory>();`
To add a future module: create `src/EvoCompanion.Modules.<Name>` with the same `Logic/` + `UI/` layout, add one line to the catalog, add a test project. Core does not change.

---

## 6. Input & output model

- **Logical inputs** (declared by modules) are bound by the user in `bindings.json` to physical sources: `{ "kind":"DirectInputButton", "deviceGuid":"…", "button":12 }`, `{ "kind":"Key", "scanCode":75, "extended":false }`, `{ "kind":"DirectInputAxis", "deviceGuid":"…", "axis":"X", "invert":false }`. `InputRouter` turns `RawInputEvent`s into `LogicalInputEvent(Id, Pressed|Released|AxisValue, Timestamp)`.
- **Logical actions** (declared by modules) are bound to outputs: `Key(scanCode, holdMs)`, `VJoyButton(device, button)`, `VJoyAxis(device, axis)`, or `Passthrough(sourceInputId → vJoyButton)`.
- **ActionDispatcher gates**, in order: master enable → kill switch → `Status == Live && IsFresh` → (Key outputs only) foreground process is the game → per-action rate limit. Every request returns `ActionFeedback(RequestId, Sent|Dropped(reason))`.
- Shared physical controls are fine. Paddles can be bound **both** in game and in our app: the game performs the shift, and our app only *observes* it.

---

## 7. Config & profiles

`%APPDATA%\EvoCompanion\`
- `settings.json`: app settings (tick rate, telemetry source, overlay layout, game exe names, module enable flags) plus global module sections.
- `bindings.json`: logical input/action bindings.
- `cars/<carId>.json`: `{ "schemaVersion":1, "carId":"…", "modules": { "tcu": {…}, "blinker": {…}, "ffb": {…} } }`. Holds per-car overrides and learned data (gear ratios, max gear, FFB gain notes).
- **Layering:** `record defaults ← settings.json module section ← cars/<carId>.json module section`, merged per JSON property. A car profile is auto-created on first `SessionChanged` with an empty `modules` object.
- `carId` = static car model string, trimmed, lower-cased, invalid filename chars replaced by `_`.

---

## 8. Overlay

`OverlayManager` creates one `OverlayWindow` per enabled widget. It applies click-through extended styles in `SourceInitialized`, refreshes at 30 Hz from diagnostics snapshots, and supports an "Edit layout" mode that temporarily removes `WS_EX_TRANSPARENT` (only allowed while the game is not `Live`). Positions are saved in `settings.json`. Note for users: overlays require AC EVO to run **borderless/windowed**.
