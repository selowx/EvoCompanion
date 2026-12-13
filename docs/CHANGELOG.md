# Changelog

- Architecture: AGENTS.md, ARCHITECTURE.md, docs/specs/*, docs/PLAN.md created.
- M0: Created solution skeleton, central package versions, build script, WPF shell stub, and architecture guardrail tests (7/7 passed).
- M1: Implemented Core contracts (Telemetry, Input, Actions, Modules, Timing, Config), SpscRing, and pure utilities (35/35 tests passed; 10/10 SpscRing stress runs passed).
- M2: Implemented TelemetryHub, ModuleHost with fault isolation, ModuleRegistrar, DiagnosticsHub, and TickLoop (46/46 tests passed).
- M3: Implemented InputRouter, BindingLearner, ActionDispatcher, ActionSinkForModule, NullEmitter, and all action gates (60/60 tests passed).
- M4: Implemented JsonConfigStore, AppSettings, BindingsFile, CarProfile, ProfileManager, SettingsLayering, LayeredSettingsView, and CarIdNormalizer (73/73 tests passed).
- M5: Implemented MockDrivetrain, MockGameLoopbackEmitter, scenarios, ScenarioBuilder, JSONL recorder/replay, and DevHost CLI (80/80 tests passed).
- M6: Implemented read-only AC EVO shared memory adapter (Interop structs from wrapper.hpp, GameProcessWatcher, SharedMemoryReader, AcEvoFrameMapper, AcEvoTelemetrySource) and Probe tool (96/96 tests passed).
- M7: Implemented passive Windows input listeners (HiddenWindow, DeviceCatalog excluding vJoy, DirectInputListener, LowLevelKeyboardHook ignoring LLKHF_INJECTED) and Probe --inputs mode (102/102 tests passed).
- M8: Implemented HighResolutionTickTimer, SendInputEmitter, VJoyNative/VJoyEmitter, CompositeEmitter, Win32ForegroundProbe, DispatcherRunner, and Probe --test-output mode (104/104 tests passed).
- M9: Implemented UI.Abstractions contracts and WPF App Shell (Bootstrapper, Serilog + in-memory log sink, single-instance mutex, Telemetry/Input/Dispatcher/ModuleThread/ShutdownGuard services, Dashboard/Telemetry/Bindings/Modules/Log tabs) (106/106 tests passed).
- M10: Implemented TCU core logic (TcuSettings, ShiftCurves, SignalConditioner, GearRatioLearner, ShiftPlanner core rules, sequential ShiftExecutor, TcuDiagnostics, TcuModule) and DevHost TCU registration (119/119 tests passed).
- M11: Implemented TCU holds (cornering, lift-off), SlipDetector (wheelspin + drift mode), KickdownDetector (multi-gear skip + money-shift guard), braking downshifts (with ABS/stall guard), and selector/standing-start rules (135/135 tests passed).
- M12: Implemented TCU OverrideStateMachine, H-shifter AutoYield/Prnd modes, direct-slot Hold/Release output, TCU WPF Settings/Diagnostics/GearWidget UI, App ModuleCatalog registration, and GoldenTraceTests (143/143 tests passed).
- M13: Implemented Auto Turn Indicator Canceller module (SteeringAngleProvider, IndicatorTracker telemetry+shadow, BlinkerStateMachine, WPF Settings/Diagnostics/IndicatorWidget UI, App/DevHost registration, and 1000-sequence safety property tests) (157/157 tests passed).
- M14: Implemented FFB ClipMonitor, SampleGate, ImpactDetector (configurable VertGBaseline default 0.0g), DelayedCommitBuffer, HampelFilter, RobustHistogram, FFB WPF Settings/Diagnostics/ClipBarWidget UI, and App/DevHost registration (169/169 tests passed).
- M15: Implemented FFB AutoGainAdvisor (post-gain & pre-gain formulas + confidence), GainNudger (safe-moment, ±30% session cap, 150 ms spacing, histogram reset & car profile persistence), non-modal CalibrationWizardView, and ClosedLoopGainTests (186/186 tests passed).
- M16: Implemented click-through overlay system (ClickThroughHelper via CsWin32, OverlayLayout, OverlayWindow, OverlayManager, PerMonitorV2 DPI manifest, Shell Overlays tab, and OverlayLayoutTests) (191/191 tests passed).
