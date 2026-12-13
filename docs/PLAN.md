# PLAN.md — Phased execution plan (Gemini-ready)

**How to use this plan**
1. Do the milestones strictly in order. Start a **fresh Gemini session per milestone** and paste the *Standard preamble* plus that milestone's prompt.
2. Gemini must finish with `./build.ps1` green. You then run the **Acceptance** checks yourself, including any 🎮 manual checks in-game, and commit (`git commit -m "M<n>: …"`). Do not start the next milestone until it passes.
3. If Gemini proposes changing a Core contract, reject it unless this plan says so. Add a note to `docs/CHANGELOG.md`.

**Standard preamble (prepend to every prompt):**
```text
You are working in the EvoCompanion repository (C# / .NET 10 / WPF). Before writing code, read AGENTS.md and
ARCHITECTURE.md in full, plus every spec file named below. Follow them exactly; they override this prompt if
they conflict (stop and tell me if so). Only create/edit the files listed for this milestone. Do not invent
AC EVO struct layouts or field names. Finish by running ./build.ps1, paste the test summary, append one line
to docs/CHANGELOG.md, and list any // VERIFY: items you introduced.
```

| # | Milestone | Depends on game? |
|---|---|---|
| M0 | Repo bootstrap + guardrail tests | no |
| M1 | Core contracts & utilities | no |
| M2 | Core runtime: hub, module host, tick loop, diagnostics | no |
| M3 | Input routing & action dispatcher (platform-agnostic) | no |
| M4 | Config & per-car profiles | no |
| M5 | Mock telemetry, scenarios, record/replay, DevHost | no |
| M6 | AC EVO read-only telemetry adapter + Probe | 🎮 |
| M7 | Windows hardware input listener | 🎮 |
| M8 | Output emitters (SendInput, vJoy), timer, kill switch | 🎮 |
| M9 | WPF app shell | no |
| M10 | TCU 1: curves, ratio learner, planner core, sequential executor | no |
| M11 | TCU 2: holds, slip, kickdown, braking, selector | no |
| M12 | TCU 3: override SM, H-shifter modes, direct-slot, UI | 🎮 |
| M13 | Blinker canceller | 🎮 |
| M14 | FFB 1: clipping monitor + outlier pipeline + UI | 🎮 |
| M15 | FFB 2: auto-gain advisor + nudger + wizard | 🎮 |
| M16 | Click-through overlay system + widgets | 🎮 |
| M17 | Hardening, soak tests, packaging | 🎮 |

---

## M0 — Repo bootstrap + guardrail tests
**Files:** `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `EvoCompanion.sln`, `build.ps1`, `.gitignore`, all `.csproj` files under `src/`, `tools/`, `tests/` (per ARCHITECTURE §2), `src/*/AssemblyMarker.cs`, `src/EvoCompanion.App/{App.xaml,App.xaml.cs,MainWindow.xaml,MainWindow.xaml.cs}`, `tests/EvoCompanion.Architecture.Tests/{LayeringTests.cs,ForbiddenApiTests.cs,PureLogicTests.cs,OutputIsolationTests.cs,RepoPaths.cs}`, `docs/CHANGELOG.md`.

```text
Milestone M0: create the solution skeleton exactly per ARCHITECTURE.md §2. Specs: none.
- global.json pins the .NET 10 SDK (rollForward latestFeature). Directory.Build.props: Nullable enable,
  ImplicitUsings enable, LangVersion latest, TreatWarningsAsErrors true, PlatformTarget x64.
  Directory.Packages.props: ManagePackageVersionsCentrally=true with ONLY the approved packages from
  ARCHITECTURE.md §1 at latest stable versions.
- TFMs: Core, Telemetry.Mock = net10.0. Telemetry.AcEvo, Input.Windows = net10.0-windows.
  UI.Abstractions, Modules.* = net10.0-windows with UseWPF. App = WPF exe. tools/* = net10.0-windows console.
  tests/* = net10.0-windows xUnit.
- ProjectReferences must follow AGENTS.md A1 exactly. Each src project gets an empty
  `public static class AssemblyMarker {}`.
- build.ps1: `dotnet build -c Release -warnaserror` then
  `dotnet test -c Release --no-build --filter "Category!=Manual"`; exit non-zero on failure.
- Architecture tests:
  1. LayeringTests (NetArchTest, via AssemblyMarker types): Core depends on none of System.Windows*,
     Microsoft.Win32*, Vortice*, EvoCompanion.Telemetry.*, EvoCompanion.Input.*, EvoCompanion.Modules.*,
     EvoCompanion.App. Each Modules.* assembly does not depend on Telemetry.AcEvo, Telemetry.Mock,
     Input.Windows, App, or any other Modules.* assembly.
  2. ForbiddenApiTests: find the repo root by walking up to EvoCompanion.sln, scan every *.cs under src/
     and tools/, fail with file:line for any token in AGENTS.md S1.
  3. PureLogicTests: scan src/EvoCompanion.Modules.*/Logic/**/*.cs for System.Windows, DllImport,
     LibraryImport, DateTime.Now, DateTime.UtcNow, Stopwatch, Thread.Sleep, Task.Delay.
  4. OutputIsolationTests: tokens "SendInput" and "vJoyInterface" may only appear in *.cs files under
     src/EvoCompanion.Input.Windows/Output/.
- App shows an empty MainWindow titled "EvoCompanion".
```
**Acceptance**
- `./build.ps1` is green, and `dotnet run --project src/EvoCompanion.App` opens a window.
- Temporarily add `var m = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateOrOpen("x", 1);` to any src file. `ForbiddenApiTests` must fail and name the file. Revert.
- Temporarily add `using System.Windows;` to a file in `Modules.Tcu/Logic/`. `PureLogicTests` must fail. Revert.

---

## M1 — Core contracts & utilities
**Files:** `src/EvoCompanion.Core/Telemetry/*`, `Modules/{IModule,IModuleRegistrar,IModuleContext,TickContext,ModuleDescriptor,IDiagnosticsSink}.cs`, `Input/{RawInputEvent,IRawInputSource,LogicalInputDef,LogicalInputEvent,InputBinding,IInputState}.cs`, `Actions/{LogicalActionDef,ActionRequest,ActionFeedback,IActionSink,OutputBinding,IOutputEmitter,IActionGate}.cs`, `Config/{ISettingsView,ISettingsWriter}.cs`, `Timing/{IClock,ManualClock,ITickTimer}.cs`, `Bus/SpscRing.cs`, `Util/{Ema,RingBuffer,TimedSeries,Debouncer,PiecewiseLinear,RateLimiter}.cs`, `tests/EvoCompanion.Core.Tests/Util/*Tests.cs`, `tests/EvoCompanion.Core.Tests/Bus/SpscRingTests.cs`.

```text
Milestone M1: implement the Core contract types exactly as written in ARCHITECTURE.md §4, §5 and §6
(names, members, units, gear convention). Specs: none.
Types to define:
- InputKind{Button,Axis}; LogicalInputDef(Id, DisplayName, Kind); LogicalInputEvent(Id, Type{Pressed,Released,Axis},
  Value, Timestamp); IInputState{ bool IsHeld(string id); float? Axis(string id); }
- RawInputEvent(SourceKind{DirectInputButton,DirectInputAxis,DirectInputPov,Key}, DeviceId, Index, Value, Timestamp)
- InputBinding: abstract record with DirectInputButton(DeviceId, Button), DirectInputAxis(DeviceId, Axis, Invert,
  Deadzone), Key(ScanCode, Extended).
- ActionKind{Pulse,Hold,Axis}; LogicalActionDef(Id, DisplayName, Kind, DefaultPulseMs=40);
  ActionFeedback(RequestId, ActionId, Result{Sent,Dropped}, Reason, Timestamp);
  IActionSink{ long Pulse(string id,int? ms=null); long Hold(string id); long Release(string id);
  long SetAxis(string id,float v); void ReleaseAll(); }
- OutputBinding: KeyOutput(ScanCode, Extended), VJoyButtonOutput(Device, Button), VJoyAxisOutput(Device, Axis),
  PassthroughOutput(SourceInputId, Device, Button).
- IOutputEmitter{ KeyDown/KeyUp(scan,ext); SetVJoyButton(dev,btn,bool); SetVJoyAxis(dev,axis,float); ReleaseAll(); bool IsAvailable }
- IActionGate{ bool Allows(OutputBinding b, out string reason); }
- IClock{ double Now {get;} } (monotonic seconds); ManualClock with Advance(double).
- ISettingsView{ T Get<T>(string section) where T: class, new(); int Version {get;} };
  ISettingsWriter{ void SetCarValue(string section, string key, System.Text.Json.Nodes.JsonNode? value); }
Utilities (pure, allocation-free in Update paths):
- Ema(tau): Update(x, dt) with alpha = 1 - exp(-dt/tau); first sample initializes.
- PiecewiseLinear(float[] xs, float[] ys): strictly increasing xs required (throw at construction),
  clamped at ends.
- RingBuffer<T>(capacity): overwrite-oldest, indexer from newest.
- TimedSeries(capacitySeconds, maxSamples): Add(t, v), ValueAt(t) with linear interpolation; returns the oldest
  value if t is older than the buffer.
- Debouncer(stableSeconds): Update(bool raw, double now) -> stable state.
- RateLimiter(minInterval): TryAcquire(now).
- SpscRing<T>(capacity power of two): lock-free single-producer/single-consumer. TryWrite (overwrites oldest
  and increments Overflow counter when full), DrainTo(List<T>).
Write unit tests for every utility, including edge cases (dt=0, empty buffers, overflow, ring wrap-around) and a
2-thread SpscRing stress test (1e6 items, order preserved, no loss when capacity is sufficient).
```
**Acceptance:** green build; every utility has ≥ 3 tests; the SpscRing stress test passes 10 consecutive runs (`dotnet test --filter SpscRing` in a loop).

---

## M2 — Core runtime: hub, module host, tick loop, diagnostics
**Files:** `Core/Bus/TelemetryHub.cs`, `Core/Modules/{ModuleHost,ModuleRegistrar,ModuleContext,DiagnosticsHub}.cs`, `Core/Timing/TickLoop.cs`, `tests/EvoCompanion.Core.Tests/Modules/*`, `tests/EvoCompanion.Core.Tests/Timing/TickLoopTests.cs`, `tests/EvoCompanion.Core.Tests/Fakes/{FakeModule,FakeActionSink}.cs`.

```text
Milestone M2: implement the module runtime described in ARCHITECTURE.md §3 and §5. Specs: none.
- TelemetryHub: Publish(TelemetryFrame) (latest-wins, Volatile), Latest, PublishSession(SessionInfo) raising
  SessionChanged, PushHighRate(in HighRateSample) into an SpscRing (capacity 4096), DrainHighRate(List<HighRateSample>).
- ModuleRegistrar collects input/action/settings declarations. Validation (throws at startup): ids must be
  prefixed "<moduleId>." and globally unique.
- ModuleHost(IClock, TelemetryHub, IActionSink factory, DiagnosticsHub, ISettingsView provider, ILoggerFactory):
  Add(IModule), StartAll(), Tick() builds TickContext (Time, Dt, latest frame, session, the module's declared input
  events only, input state, high-rate samples only if requested, feedback for actions owned by that module) and
  calls OnTick in registration order. EnqueueInput(LogicalInputEvent), EnqueueFeedback(ActionFeedback).
  OnSessionChanged / OnSettingsChanged are delivered on the next Tick, before OnTick.
- Fault isolation (AGENTS.md S8): catch per module per callback. After 3 exceptions within 10 s: call Stop(),
  call that module's sink ReleaseAll(), mark it Faulted, publish a notification. Other modules continue.
- DiagnosticsHub: Publish<T>(moduleId, T snapshot) latest-wins per (moduleId, typeof T); TryGet<T>(moduleId);
  Notify(moduleId, level, text) into a bounded queue (256) with DrainNotifications.
- TickLoop(ITickTimer timer, IClock clock, double hz, Action tick): Run(CancellationToken) on the caller's thread;
  measures actual Hz and max tick duration (exposed as properties). Provide a deterministic RunTicks(n) for tests
  using ManualClock.
Tests with FakeModule: ordering, Dt correctness, input filtering per module, high-rate opt-in, feedback routing by
action-id prefix, session/settings callbacks before OnTick, fault isolation (3 throws -> faulted + ReleaseAll called,
other module still ticks), registration validation errors.
```
**Acceptance:** green build; fault-isolation and filtering tests present and passing.

---

## M3 — Input routing & action dispatcher (platform-agnostic)
**Files:** `Core/Input/{InputRouter,InputStateStore,BindingLearner}.cs`, `Core/Actions/{ActionDispatcher,ActionSinkForModule,NullEmitter,Gates/MasterEnableGate,Gates/KillSwitchGate,Gates/GameLiveGate,Gates/ForegroundGate,IForegroundProbe}.cs`, tests under `tests/EvoCompanion.Core.Tests/{Input,Actions}/`.

```text
Milestone M3: implement ARCHITECTURE.md §6. Specs: none.
- InputRouter(bindings: Dictionary<string logicalId, List<InputBinding>>): Route(RawInputEvent) -> zero or more
  LogicalInputEvent (one raw event may feed several logical ids). Axis: apply invert + deadzone and normalize
  to -1..1. Maintains InputStateStore (IInputState). Exposes PassthroughRequested(logicalId, pressed) for logical
  ids that have a PassthroughOutput configured (fast path).
- BindingLearner: given a RawInputEvent stream, returns the first button/key press, or an axis that moved
  > 0.5 of travel from its start value. Ignore axes that move < 0.5 (pedal noise).
- ActionDispatcher(IClock, IOutputEmitter, IReadOnlyList<IActionGate>, output bindings map, action defs):
  - Thread-safe Enqueue(ActionRequest) via Channel. Deterministic Pump() processes the queue and due scheduled
    releases using IClock (unit tests call Pump; M8 wraps it in a thread).
  - Pulse = down now, up at now + ms. Hold/Release track held outputs. SetAxis passes through.
  - Gate order: MasterEnable -> KillSwitch -> GameLive(Status==Live && IsFresh) -> Foreground (KeyOutput only)
    -> per-action RateLimiter (min 30 ms between Pulses of the same action).
  - Every request yields ActionFeedback (Sent or Dropped+reason) through an event.
  - ReleaseAll(): releases every held key/button and resets axes to neutral, and must be idempotent.
    Engaging the kill switch calls ReleaseAll.
  - Actions with no binding -> Dropped("Unbound").
- ActionSinkForModule: IActionSink that stamps request ids and forwards to the dispatcher. ReleaseAll releases only
  that module's held outputs.
- NullEmitter records calls (useful for DevHost/tests).
Tests: routing fan-out, axis normalization, deadzone, learner rules, pulse timing with ManualClock (down at t,
up at t+40 ms), each gate dropping with the correct reason, foreground gate only affecting KeyOutput, rate limit,
per-module ReleaseAll isolation, kill switch release, unbound action.
```
**Acceptance:** green build; a test proves a Pulse with game not Live is `Dropped("GameNotLive")` and no emitter call happens.

---

## M4 — Config & per-car profiles
**Files:** `Core/Config/{IConfigStore,JsonConfigStore,AppSettings,BindingsFile,CarProfile,ProfileManager,SettingsLayering,LayeredSettingsView,CarIdNormalizer}.cs`, `tests/EvoCompanion.Core.Tests/Config/*`.

```text
Milestone M4: implement ARCHITECTURE.md §7 and AGENTS.md A9. Specs: none.
- JsonConfigStore(rootDir): Load<T>(relativePath) and Save<T>(relativePath, T). Atomic writes (temp file + File.Move
  overwrite). Every root object has schemaVersion. Unknown fields ignored. Malformed JSON -> back up the file
  as *.bad-<timestamp>, return defaults, log a warning. Never throws to callers.
- AppSettings (record): TickHz=120 (clamp 30..240), TelemetrySource{AcEvo,Mock,Replay}, MockScenario, ReplayPath,
  GameExeNames=["AssettoCorsaEVO"] // VERIFY, EnabledModules, OverlayLayout dictionary, Modules (JsonObject of
  global module sections), KillSwitchEnabled=true.
- BindingsFile: logical input id -> InputBinding list; logical action id -> OutputBinding. Polymorphic JSON with
  a "kind" discriminator.
- CarIdNormalizer: trim, lower-invariant, invalid filename chars -> '_', empty -> "unknown".
- ProfileManager: LoadOrCreate(carId) on session change, SetCarValue(section,key,node) with debounced save (1 s,
  flushed on Dispose).
- SettingsLayering: deep-merge JsonObjects (later wins per property; arrays replace). LayeredSettingsView:
  Get<T>(section) = deserialize(defaults(new T()) <- global section <- car section). Cached until Version changes
  (on settings edit or car change).
Tests (temp directories): round-trips, malformed file recovery, unknown fields, layering precedence (defaults <
global < car), array replacement, car id normalization, debounced save flush on Dispose, schemaVersion presence.
```
**Acceptance:** green build; open a generated `cars/*.json` and confirm it is human-readable (indented).

---

## M5 — Mock telemetry, scenarios, record/replay, DevHost
**Files:** `src/EvoCompanion.Telemetry.Mock/**` (per ARCHITECTURE §2 + `MockGameLoopbackEmitter.cs`, `MockGameCommand.cs`), `tools/EvoCompanion.DevHost/{Program.cs,DevHostOptions.cs,EchoModule.cs}`, `tests/EvoCompanion.Telemetry.Tests/Mock/*`.

```text
Milestone M5: build the synthetic telemetry stack so all modules can be developed without AC EVO. Specs: read
TCU.md §2, BLINKER.md §1, FFB.md §3 (only to know which signals must be simulated).
- MockDrivetrain (deterministic, seeded): gear ratios [3.6,2.2,1.6,1.25,1.0,0.82], final drive 3.9, tyre radius
  0.33 m, idle 900, maxRpm 7500, limiter cut. rpm = speed-derived when clutch is engaged. Simple accel model:
  torque(rpm)*throttle*ratio - drag - brake*decel. Shifts take 80 ms (gear goes to N during the shift, as in real
  telemetry). Reverse supported. Emits normalized TelemetryFrame values (gear -1/0/1..n).
- Lateral G = v^2 / R from scenario curvature. SteerDegrees from scenario. FinalFf = gain * (aligning-torque proxy
  from latG + noise + scripted spikes). Indicators state is kept by the mock game.
- MockGameLoopbackEmitter: IOutputEmitter that maps configured KeyOutput/VJoyButtonOutput -> MockGameCommand
  {ShiftUp, ShiftDown, Slot(n), IndicatorLeftToggle, IndicatorRightToggle, HazardToggle, FfbGainUp, FfbGainDown}
  and applies them to the mock game. This makes closed-loop tests possible.
- Scenarios (IScenario: Evaluate(t) -> driver inputs + events): Cruise, Kickdown, Lap (straights, braking zones,
  corners with radius), SteeringSweep, FfbSpike (impacts + kerb spikes), Wheelspin (injected rpm flare at
  constant speed).
- ScenarioBuilder (fluent, for unit tests): .At(hz).Hold(seconds, f => f with {...}).Ramp(...) -> List<TelemetryFrame>
  with exact timestamps.
- MockTelemetrySource (ITelemetrySource): runs the scenario + drivetrain in real time or as fast as possible
  (virtual clock). Publishes SessionInfo("mock_car", ...), frames, and high-rate samples at 333 Hz.
- TelemetryRecorder: JSONL (line 1 = header with SessionInfo + schemaVersion, then one frame per line).
  ReplayTelemetrySource replays it with a speed factor.
- DevHost console: --source mock|replay --scenario <name> --file <path> --modules <list> --seconds N --fast
  --record <path>. Runs ModuleHost + ActionDispatcher(NullEmitter or MockGameLoopbackEmitter) on a ManualClock
  when --fast. Prints a 1 Hz summary line and every action. Includes EchoModule (logs gear changes) for now.
Tests: drivetrain rpm/speed consistency per gear, shift delay, determinism (same seed -> identical frames),
loopback ShiftUp changes gear, record -> replay round trip equality, FfbSpike produces the scripted impacts.
```
**Acceptance:** `dotnet run --project tools/EvoCompanion.DevHost -- --scenario lap --seconds 60 --fast --record lap.jsonl` completes in < 5 s, and replaying `lap.jsonl` prints the same gear changes.

---

## M6 — AC EVO read-only telemetry adapter + Probe 🎮
**Before you start (you, not Gemini):** put the **official** AC EVO shared-memory header/documentation into `docs/acevo/` (see `docs/acevo/README.md`).
**Files:** `src/EvoCompanion.Telemetry.AcEvo/**`, `tools/EvoCompanion.Probe/{Program.cs,LiveTable.cs}`, `tests/EvoCompanion.Telemetry.Tests/AcEvo/*`, `docs/acevo/FIELD_VERIFICATION.md` (template only).

```text
Milestone M6: implement the AC EVO adapter. Read AGENTS.md S1-S3 and A2-A3 twice. Source of truth for the
structs: the official header in docs/acevo/. Do NOT guess any field; if something is missing, stop and ask.
- Interop/: translate the physics, graphics and static structs to C# blittable structs
  ([StructLayout(Sequential, Pack=<per header>)], `fixed` buffers for arrays/strings; AllowUnsafeBlocks only in
  this project). Add AcEvoConstants with map names and documented struct sizes. Add a unit test asserting
  Unsafe.SizeOf<T>() equals the documented size.
- GameProcessWatcher: polls Process.GetProcessesByName for AppSettings.GameExeNames at 1 Hz (dispose Process
  objects), raises Started/Exited with PIDs.
- SharedMemoryReader(names from AcEvoAdapterOptions): only after Started, call
  MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read) and
  CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read). FileNotFoundException -> retry in 1 s (log at Debug
  once). If accessor.Capacity < struct size -> State=Faulted("layout mismatch"), never read. On Exited -> dispose.
  Torn-read guard: read packetId, copy struct, re-read packetId, retry up to 3 times.
- AcEvoTelemetrySource: telemetry thread with ITickTimer at AcEvoAdapterOptions.PollHz (default 333). Physics every
  tick, graphics every 1/60 s, static on connect and when car/track strings change. Dedup by physics packetId.
  Push HighRateSample for every new packet; publish a TelemetryFrame every tick; IsFresh = packet changed in the
  last 250 ms.
- AcEvoFrameMapper (pure static): raw -> TelemetryFrame/SessionInfo. Gear = raw - 1 (A3). MaxRpm = currentMaxRpm > 0
  ? currentMaxRpm : static maxRpm. Status from the graphics status enum. Options for VERIFY items: SteerSign,
  SteerIsNormalized, AccGAxisMap (lat/long/vert index + sign), FfbScale, IndicatorFieldsAvailable. Indicators =
  null unless available.
- Probe console: prints connection state + a live table at 10 Hz (gear raw/normalized, rpm, maxRpm, speed, pedals,
  steer, accG[0..2], wheelSlip, finalFF, indicator fields, status, packetId rate). --record <file.jsonl> uses
  TelemetryRecorder. Must start fine BEFORE the game (shows "Waiting for AssettoCorsaEVO…").
- Tests: mapper gear table (raw 0->-1, 1->0, 2->1, 7->6), maxRpm fallback, steer sign option, accG mapping, car id
  normalization, status mapping. Reader test: create a test-only named mapping inside the TEST project with a unique
  name (Local\evocompanion_test_<guid>), point options at it, verify reads, torn-read retry and the capacity-mismatch
  fault. Creating mappings is allowed only in tests/.
```
**Acceptance**
- 🎮 Start Probe **before** AC EVO, then launch the game. The game starts normally, Probe connects when you're on track, and any other telemetry apps you use (e.g. SimHub) still work.
- 🎮 Start Probe **after** the game. It connects within 1 s.
- 🎮 Fill in `docs/acevo/FIELD_VERIFICATION.md` using Probe: steer sign and scale, accG axes, gear raw values in R/N/1st, finalFF scale (and pre/post-gain: change in-game FFB gain while holding a steady corner), wheel-slip magnitudes, indicator fields, exe name. Put the verified values into `AcEvoAdapterOptions` defaults.
- 🎮 Record 3 traces into `tests/TestData/traces/`: `cruise_city.jsonl`, `hotlap.jsonl`, `crash_kerbs.jsonl`.

---

## M7 — Windows hardware input listener 🎮
**Files:** `src/EvoCompanion.Input.Windows/{NativeMethods.txt,HiddenWindow.cs}`, `DirectInput/{DirectInputListener,DeviceCatalog}.cs`, `Keyboard/LowLevelKeyboardHook.cs`, `tools/EvoCompanion.Probe/InputMode.cs`, `tests/EvoCompanion.Core.Tests/Input/RouterIntegrationTests.cs`.

```text
Milestone M7: passive hardware input (AGENTS.md S4, S6). Specs: none.
- HiddenWindow: message-only-capable hidden top-level window (CsWin32) providing an HWND for DirectInput
  cooperative level in console tools. The App will pass its main HWND instead (IWindowHandleProvider).
- DeviceCatalog: enumerate DeviceClass.GameControl attached devices via Vortice.DirectInput; skip any whose product
  name contains "vJoy"; expose (InstanceGuid, ProductName, button count, axes present).
- DirectInputListener (IRawInputSource): per device SetCooperativeLevel(hwnd, Background | NonExclusive) ONLY,
  SetDataFormat<RawJoystickState>, Acquire. Dedicated thread polling at 500 Hz (ITickTimer). Diff against the last
  state: emit RawInputEvent for button edges, POV changes and axis changes > 0.002 normalized. On input-lost errors
  try Acquire again; re-enumerate every 2 s if any device was lost. Never create effects. Never call
  SetCooperativeLevel with Exclusive.
- LowLevelKeyboardHook (IRawInputSource): dedicated thread with SetWindowsHookEx(WH_KEYBOARD_LL) + GetMessage loop.
  Keep the delegate in a field. In the callback: if LLKHF_INJECTED is set -> CallNextHookEx immediately; otherwise
  TryWrite a RawInputEvent(Key, scanCode | extended flag) to a bounded Channel (DropOldest) and CallNextHookEx.
  No logging or allocation besides the event struct.
- Probe --inputs: lists devices, then prints raw events live (to help users find button indices).
- Tests (non-manual): router integration feeding synthetic RawInputEvents. Manual-category tests that enumerate
  real devices.
```
**Acceptance**
- 🎮 With AC EVO running and FFB active, `Probe --inputs` shows paddle, H-gate and button-box presses. **In-game FFB stays fully working**, and paddles still shift in game.
- 🎮 Typing in another window shows key events. Keys sent by `SendInput` (later M8) are **not** shown.

---

## M8 — Output emitters, high-res timer, kill switch 🎮
**Files:** `src/EvoCompanion.Input.Windows/HighResolutionTickTimer.cs`, `Output/{SendInputEmitter,VJoyNative,VJoyEmitter,CompositeEmitter,Win32ForegroundProbe}.cs`, `src/EvoCompanion.Core/Actions/DispatcherRunner.cs`, `tools/EvoCompanion.Probe/OutputTestMode.cs`, `tests/EvoCompanion.Core.Tests/Actions/DispatcherRunnerTests.cs`.

```text
Milestone M8: output side (AGENTS.md S5, S7, S8). Specs: none.
- HighResolutionTickTimer (ITickTimer): CreateWaitableTimerExW with CREATE_WAITABLE_TIMER_HIGH_RESOLUTION.
  Fallback: timeBeginPeriod(1) + Sleep. Must call timeEndPeriod on dispose.
- SendInputEmitter: KEYEVENTF_SCANCODE (+ KEYEVENTF_EXTENDEDKEY when Extended), key down and key up as separate
  calls. Tracks held keys for ReleaseAll.
- VJoyNative: [LibraryImport("vJoyInterface.dll")] for vJoyEnabled, GetVJDStatus, AcquireVJD, RelinquishVJD,
  SetBtn, SetAxis, ResetVJD, GetVJDButtonNumber, GetVJDAxisExist. VJoyEmitter: lazy init; DllNotFoundException or
  !vJoyEnabled -> IsAvailable=false (feedback Dropped("vJoyUnavailable")), never crash. Axis 0..1 -> 0x1..0x8000.
  Releases buttons and centers axes on ReleaseAll/Dispose.
- CompositeEmitter routes KeyOutput -> SendInput, VJoy* -> vJoy.
- Win32ForegroundProbe (IForegroundProbe): GetForegroundWindow -> GetWindowThreadProcessId, compared against
  the game PIDs from GameProcessWatcher.
- DispatcherRunner (Core): dedicated thread that calls ActionDispatcher.Pump() using ITickTimer at 1000 Hz; on
  Dispose -> ReleaseAll.
- Probe --test-output <actionKind> <binding>: pulses a key or vJoy button every 2 s, so it can be bound in AC EVO's
  controls menu.
Tests: DispatcherRunner releases on dispose and stops cleanly (with fake timer). Hardware tests: Manual category.
```
**Acceptance**
- 🎮 AC EVO controls menu detects the vJoy button pulse from `Probe --test-output` and lets you bind it.
- 🎮 A keyboard pulse shifts gear in game while the game is focused. With another window focused, feedback shows `Dropped(NotForeground)`.
- Killing Probe with Ctrl+C while a vJoy button is held releases it (check with vJoy Monitor).

---

## M9 — WPF app shell
**Files:** `src/EvoCompanion.App/**` (Bootstrapper, ModuleCatalog, Services/*, Shell/*), `src/EvoCompanion.UI.Abstractions/*`, `tests/EvoCompanion.Core.Tests/Modules/ModuleCatalogTests.cs`.

```text
Milestone M9: composition root and desktop shell (ARCHITECTURE.md §3, §5, §8; AGENTS.md S7, S8). Specs: none.
- UI.Abstractions: IModuleUiFactory, IModuleUiContext (DiagnosticsHub access, settings get/save for the module
  section at global or current-car scope, current SessionInfo), OverlayWidgetDef.
- Bootstrapper: Generic Host + Serilog (rolling file in %APPDATA%\EvoCompanion\logs + in-memory ring sink for the
  Log page). Single-instance mutex.
- Services: TelemetryService (picks AcEvo/Mock/Replay from AppSettings; switchable at runtime), InputService
  (DirectInput + keyboard -> InputRouter -> ModuleHost.EnqueueInput; passthrough fast path -> dispatcher),
  ModuleThreadService (TickLoop + ModuleHost on a dedicated AboveNormal thread), DispatcherService
  (DispatcherRunner + gates; core logical inputs "core.kill_switch" and "core.master_toggle"), ShutdownGuard
  (ProcessExit + UnhandledException + DispatcherUnhandledException -> ReleaseAll, flush profiles).
- ModuleCatalog.Add<TModule,TUiFactory>(), empty for now. Modules can be enabled/disabled in settings.
- Shell pages (MVVM, CommunityToolkit): Dashboard (source state, game status, car, actual tick Hz, max tick ms,
  dropped actions, vJoy availability, master enable toggle, kill switch state), Telemetry (live values, 30 Hz),
  Bindings (all declared inputs/actions grouped by module; "Learn" via BindingLearner with 10 s timeout; clear;
  output binding editor), Modules (one tab per module: Settings + Diagnostics views from the factory), Log.
- UI refresh: one DispatcherTimer at 30 Hz pulling snapshots. Never block on other threads.
Tests: catalog registration, and enable/disable flag respected (pure logic parts).
```
**Acceptance:** the app runs in Mock mode with no game; Telemetry page animates; idle CPU < 2 %; Learn binding captures a wheel button; closing the app while a test Hold is active releases it.

---

## M10 — TCU 1: curves, ratio learner, planner core, sequential executor
**Files:** `src/EvoCompanion.Modules.Tcu/TcuModule.cs`, `Logic/{TcuSettings,ShiftCurves,SignalConditioner,GearRatioLearner,ShiftPlanner,ShiftExecutor,TcuDiagnostics}.cs`, `tests/EvoCompanion.Modules.Tcu.Tests/{ShiftCurvesTests,GearRatioLearnerTests,ShiftPlannerCoreTests,ShiftExecutorTests,ClosedLoopTests}.cs`, `tools/EvoCompanion.DevHost/Program.cs` (register TCU).

```text
Milestone M10: implement docs/specs/TCU.md sections 1, 2, 3, 4, 5 (rules 1, 2, 3, 6, 7 only), 9 (sequential
output only), 12 and 13. Leave holds, kickdown, braking and selector logic as clearly marked extension points
(they arrive in M11). The module stays in a simple Auto state for now (no override SM).
- All defaults must equal the spec tables. TcuSettings is a record with per-mode sub-records.
- Logic classes are pure (AGENTS.md A4) and take TickContext/frames + settings.
- TcuModule wires: Register (declare inputs/actions/settings), OnTick -> conditioner -> learner -> planner ->
  executor -> diagnostics snapshot. Learned ratios are persisted through ISettingsWriter (section "tcu",
  key "learnedRatios").
Tests (ScenarioBuilder + ManualClock + FakeActionSink):
- ShiftCurves values at all breakpoints and interpolated midpoints; invalid U-D gap clamped.
- Learner: steady 1.2 s -> valid within 1 %; CV > 3 % -> invalid; clutch pressed or just-shifted -> no learning.
- Planner: Comfort, L=0.3 constant accel -> upshift when r within ±0.02 of U(0.3); upshift blocked when
  r_proj(g+1) < D(L)+H_up; downshift blocked when r_proj(g-1) > rOverRev; limiter guard after 0.15 s.
- Anti-hunting: throttle oscillating 0.45<->0.55 at 1 Hz at constant speed on a shift boundary for 20 s -> ≤ 1 shift.
- Executor: pulse emitted, waits for gear confirmation, timeout -> abort; two failed UPs at the same gear -> Gmax
  learned; multi-step spacing ≥ interPulse after confirmation.
- ClosedLoop (Telemetry.Mock drivetrain + loopback): Cruise to 90 km/h in Comfort ends in ≥ 5th gear with no
  opposite-direction shifts within 1.0 s of each other.
```
**Acceptance:** green build; `DevHost --scenario cruise --modules tcu --fast` shows a sensible upshift sequence; diagnostics show learned K per gear.

---

## M11 — TCU 2: holds, slip, kickdown, braking, selector
**Files:** `Logic/{DrivingHolds,SlipDetector,KickdownDetector}.cs`, edits to `ShiftPlanner.cs`, `TcuSettings.cs`, `TcuModule.cs`, tests `{HoldsTests,SlipDetectorTests,KickdownTests,BrakingDownshiftTests,SelectorTests,ClosedLoopLapTests}.cs`.

```text
Milestone M11: implement docs/specs/TCU.md sections 5 (rules 3, 4, 5), 6, 7 and 8 into the existing planner.
Do not change behavior covered by M10 tests.
Tests:
- Lift-off: throttle 0.8 -> 0.1 in 0.1 s at r just above U(0.1) -> no upshift for liftHold; early release when
  throttle > 0.3 for 0.3 s and not cornering.
- Cornering: |LatG|=0.5 mid-corner with throttle lift -> no upshift; upshift allowed 0.6 s after cornering ends;
  limiter guard still works in a corner.
- Slip: constant speed + rpm flare of +25 % -> no upshift, r_eff used; release hysteresis 0.3 s; drift mode
  holds gear and disables the limiter guard.
- Kickdown: table-driven target selection per mode (maxSkip respected, r_proj ≤ rKickdown); no kickdown when even
  g-1 would exceed rKickdown (money-shift protection); re-arm only after T < 0.6.
- Braking: from 6th at 200 km/h hard braking -> sequential downshifts, each ≥ 0.25 s apart, never r_proj >
  rOverRev; ABS active defers unless r < D(0).
- Stop: rolling to < 8 km/h ends in 1st, never N. Standing start N -> 1 with D. R requires speed < 3 and brake ≥ 0.2.
- ClosedLoopLap (Lap scenario, Sport): zero upshifts while |LatG| ≥ 0.35 (except limiter guard), and zero
  opposite-direction shift pairs within 1.0 s.
```
**Acceptance:** green build; `DevHost --scenario lap --modules tcu --fast` shows braking downshifts and no mid-corner upshifts. Replay `tests/TestData/traces/hotlap.jsonl` (open loop) and confirm the decision log looks plausible.

---

## M12 — TCU 3: override state machine, H-shifter modes, direct-slot, UI 🎮
**Files:** `Logic/OverrideStateMachine.cs`, edits to `ShiftExecutor.cs`, `ShiftPlanner.cs`, `TcuSettings.cs`, `TcuModule.cs`; `UI/{TcuUiFactory,TcuViewModel,TcuSettingsView.xaml,TcuDiagnosticsView.xaml,GearWidget.xaml}`; `src/EvoCompanion.App/ModuleCatalog.cs` (add TCU); tests `{OverrideStateMachineTests,HShifterModeTests,DirectSlotTests,GoldenTraceTests}.cs`.

```text
Milestone M12: implement docs/specs/TCU.md sections 9 (direct-slot), 10 and 11, plus the UI.
- OverrideStateMachine exactly per the §10 table. Auto shifts are emitted only in Auto. Entering Suspended aborts
  the executor and calls ReleaseAll.
- H-shifter modes: Off | AutoYield | Prnd. Prnd gate->selector mapping is configurable (default per §11), and
  neutral behavior is HoldLast | Neutral.
- Direct-slot output: Hold/Release of tcu.slot_* with exactly one slot held at a time. Passthrough support is
  configuration-only: document that the App binds gate inputs to PassthroughOutput while in YieldH. The module
  just stops driving slots and releases its held slot when yielding.
- Experimental virtual clutch / blip: settings flags exist but are disabled and greyed out with a warning.
- UI: Settings (mode presets, editable U/D curve tables with validation, timing table, output mode, H-shifter
  mode + gate mapping, manual timeout, binding-conflict checkbox + warning). Diagnostics (state, selector, gear,
  holds, last decision reason; ScottPlot live chart of r with U(L)/D(L) lines, 10 s window, 30 Hz). GearWidget
  overlay def ("D4", "M3", "S5", YieldH = "H").
Tests: every row of the §10 table; unexpected gear change without pending -> ManualTemp; manual timeout blocked
while cornering; AutoYield enter/resume (0.3 s); Prnd mapping incl. R safety; direct-slot never holds 2 slots;
Suspended releases everything. GoldenTraceTests: for each trace in tests/TestData/traces (skip if none) run the
planner open-loop and assert no opposite-direction decisions within 1.0 s and no upshift decision while
|LatG| ≥ 0.35 except limiter guard.
```
**Acceptance:** 🎮 In-game, run the checklist below:
- Paddle car, Sport: natural upshifts, downshifts under braking, kickdown overtakes.
- Paddle press → ManualTemp, back to Auto after 8 s.
- H-shifter AutoYield: engaging a gate yields; neutral resumes.
- Prnd selector works.
- **VERIFY** whether AC EVO accepts sequential input while an H-shifter is configured, and note the answer in FIELD_VERIFICATION.md.

---

## M13 — Blinker canceller 🎮
**Files:** `src/EvoCompanion.Modules.Blinker/**`, `src/EvoCompanion.App/ModuleCatalog.cs`, `tests/EvoCompanion.Modules.Blinker.Tests/*`, DevHost registration.

```text
Milestone M13: implement docs/specs/BLINKER.md completely (Logic + UI + IndicatorWidget overlay def).
Tests (ScenarioBuilder/SteeringSweep + ManualClock + FakeActionSink), one test per item:
- Right turn to 90° then unwind -> exactly 1 cancel_right, emitted when s crosses θret.
- Lane change at 10° (comfort off) -> no emit. Comfort on at 80 km/h -> emit after comfortDuration.
  Comfort on at 30 km/h -> no emit.
- Hazard on at any point -> no emit while hazard is active.
- Left -> Right switch -> no emit; then a right turn cancels right only.
- Shadow mode: never retries; shadow toggles per the §2 table including hazard rules; resync input.
- Telemetry mode: retry once when unconfirmed and fresh; no retry when telemetry is stale; warn after exhaust.
- Cooldown blocks emits for 0.35 s. armDwell 0.10 s rejects a 50 ms spike past θarm.
- Lock scaling: lockDeg 540 -> θarm 30°, θret 10.8°; clamps applied.
- No steering source -> Inactive, never emits.
- Property-style test: 1000 random steering/indicator sequences (seeded) never violate the §4 invariants.
```
**Acceptance:** 🎮 In game:
- A 90° junction turn cancels automatically.
- A motorway lane change doesn't cancel (comfort off), or cancels after 3 s (comfort on).
- Hazards are never touched.
- Rapid L→R switching never leaves a blinker stuck on.

---

## M14 — FFB 1: clipping monitor + outlier pipeline + UI 🎮
**Files:** `src/EvoCompanion.Modules.Ffb/{FfbModule.cs,Logic/{FfbSettings,IFfbHelper,ClipMonitor,SampleGate,ImpactDetector,DelayedCommitBuffer,HampelFilter,RobustHistogram,FfbDiagnostics}.cs,UI/{FfbUiFactory,FfbViewModel,FfbSettingsView.xaml,FfbDiagnosticsView.xaml,ClipBarWidget.xaml}}`, `ModuleCatalog.cs`, `tests/EvoCompanion.Modules.Ffb.Tests/*`.

```text
Milestone M14: implement docs/specs/FFB.md sections 1, 2, 3, 6, 7, 8 (no advisor/nudger yet; leave stubs).
The module consumes TickContext.HighRate (it calls RequestHighRateSamples).
Tests:
- ClipMonitor: known synthetic stream -> exact clipFrac; peak hold 1.5 s then decay 0.5/s; instant = 50 ms max.
- SampleGate reasons counted.
- ImpactDetector: each trigger condition individually; exclusion window drops samples 0.5 s BEFORE and 2.0 s
  AFTER the impact (via DelayedCommitBuffer).
- Hampel: removes a single 1-sample spike, keeps a sustained 300 ms plateau.
- RobustHistogram: percentiles within ±1 bin of a sorted-array reference; exponential forgetting half-life.
- FfbSpike scenario: filtered P99 within ±0.02 of the spike-free ground truth; unfiltered P99 is clearly higher.
- Replay tests/TestData/traces/crash_kerbs.jsonl (skip if missing): impacts are detected and excluded.
UI: live bar (instant + peakHold + red zone), clip % (5 s/session), histogram chart, rejected-sample breakdown.
```
**Acceptance:** 🎮 A lap with a deliberate wall tap shows the impact as excluded; the clip % matches what you feel (clipping in high-load corners).

---

## M15 — FFB 2: auto-gain advisor + nudger + wizard 🎮
**Files:** `Logic/{AutoGainAdvisor,GainNudger}.cs`, edits to `FfbModule.cs`, `FfbSettings.cs`, `UI/*` (add `CalibrationWizardView.xaml`), tests `{AutoGainAdvisorTests,GainNudgerTests,ClosedLoopGainTests}.cs`.

```text
Milestone M15: implement docs/specs/FFB.md sections 4 and 5 and per-car persistence (section 6).
- Advisor supports both signalIsPostGain modes exactly per the formulas. Confidence formula per spec.
- Nudger off by default. Apply conditions, limits, 150 ms spacing, histogram reset after apply, persistence.
- Wizard (non-modal, only usable while not Live or in pit): step 1 enter current in-game gain; step 2 calibrate
  step size (press ffb.gain_up N times via the app, user types the new in-game value); step 3 confirm
  signalIsPostGain from FIELD_VERIFICATION defaults.
Tests:
- Formulas: table-driven for clip-heavy, under-driven and converged cases, plus clamps.
- Nudger: never acts while speed ≥ 5 and not in pit without apply_now; ≤ 5 presses; ±30 % session cap; floors and
  ceilings; requires 2 consistent recommendations and confidence ≥ 0.6.
- ClosedLoopGain (mock game in post-gain mode, true P99 = 1.3 at gain 100 %): repeated advisor+nudger cycles
  converge to P99 in [0.88, 0.95] and clipFrac ≤ 0.5 % within 6 cycles, never overshooting below 0.80.
```
**Acceptance:** 🎮 After 3 laps on a new car, the recommendation is stable (±2 %). Semi-auto in the pit lane applies it via hotkeys, and the in-game value matches the app's tracked value.

---

## M16 — Click-through overlay system + widgets 🎮
**Files:** `src/EvoCompanion.App/Overlay/{OverlayWindow,OverlayManager,ClickThroughHelper,OverlayLayout}.cs`, Shell overlay settings page, `tests/EvoCompanion.Core.Tests/Config/OverlayLayoutTests.cs`.

```text
Milestone M16: implement ARCHITECTURE.md §8 and AGENTS.md S7.
- ClickThroughHelper: a pure function computing extended styles (Normal vs EditLayout), plus applying them in
  SourceInitialized via CsWin32 GetWindowLongPtr/SetWindowLongPtr. WS_EX_LAYERED|WS_EX_TRANSPARENT|
  WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW in Normal; EditLayout removes only WS_EX_TRANSPARENT and is refused while
  the game is Live.
- OverlayWindow: AllowsTransparency, WindowStyle None, Topmost, ShowActivated false, ShowInTaskbar false;
  hosts the widget from OverlayWidgetDef; 30 Hz refresh from DiagnosticsHub; opacity and scale settings.
- OverlayManager: creates/destroys windows per enabled widget, persists position/size per widget id in AppSettings,
  supports multi-monitor (per-monitor DPI aware), and hides all overlays when the game is not running (setting).
- Widgets already defined by modules: GearWidget (TCU), IndicatorWidget (Blinker), ClipBarWidget (FFB).
Tests: style-flag function, layout persistence round trip, edit-mode refusal while Live.
```
**Acceptance:** 🎮 With AC EVO in borderless mode:
- Overlays are visible.
- Mouse clicks pass through, and the game never loses focus (keep steering and pressing keys while overlays update).
- No taskbar or Alt-Tab entries.
- Edit mode is blocked while Live.

---

## M17 — Hardening, soak tests, packaging 🎮
**Files:** `tests/EvoCompanion.Core.Tests/Soak/*`, `src/EvoCompanion.App/Shell/FirstRunWizard*`, `build/publish.ps1`, `docs/LIVE_VALIDATION.md`, `README.md`.

```text
Milestone M17: hardening.
- Soak test (Category=Soak, run by publish.ps1, not build.ps1): DevHost-style virtual clock, Lap scenario, all
  3 modules, 10 virtual hours. Assert zero module faults, zero exceptions, dispatcher queue never > 64, and stable
  managed memory (GC.GetTotalMemory after full GC grows < 5 MB between hour 1 and hour 10).
- Perf test (Category=Manual): average ModuleHost.Tick with 3 modules < 0.3 ms, p99 < 1 ms on synthetic frames.
- First-run wizard: choose telemetry source, detect vJoy, detect devices, guided binding of paddles/blinker
  keys/FFB hotkeys, and a reminder to enable in-game auto-clutch for H-pattern direct-slot.
- publish.ps1: dotnet publish App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true; copy
  lib/vjoy/vJoyInterface.dll if present; zip the output.
- docs/LIVE_VALIDATION.md: the consolidated 🎮 checklist from M6-M16. README.md: install/usage/safety notes
  (read-only telemetry, no game modification, overlays need borderless).
```
**Acceptance:** soak + perf pass; the published single exe runs on a clean Windows user profile; the full `LIVE_VALIDATION.md` checklist passes in-game.

---

## Adding a future module (drift analytics, HUDs, pit/fuel…)
Prompt template:
```text
Create module "<id>" following ARCHITECTURE.md §5 exactly: new project src/EvoCompanion.Modules.<Name> with
Logic/ (pure) and UI/, a matching test project, one line in App/ModuleCatalog.cs, DevHost registration.
Spec: docs/specs/<NAME>.md. Do not modify Core. If a new normalized telemetry field is needed, STOP and propose the
TelemetryFrame + AcEvoFrameMapper change as a separate milestone.
```
