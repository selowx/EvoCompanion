using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Input;
using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Blinker.Logic;

namespace EvoCompanion.Modules.Blinker;

public sealed class BlinkerModule : IModule
{
    public const string ModuleId = "blinker";
    public const string CancelLeftActionId = "blinker.cancel_left";
    public const string CancelRightActionId = "blinker.cancel_right";

    private readonly IndicatorTracker _tracker = new();
    private readonly BlinkerStateMachine _stateMachine = new();

    private IModuleContext? _ctx;
    private BlinkerSettings _settings = new();
    private float? _estimatedSteerLockDeg;
    private long _pendingCancelRequestId;
    private BlinkerDirection _pendingCancelDirection = BlinkerDirection.None;

    public ModuleDescriptor Descriptor { get; } = new(
        ModuleId,
        "Auto Turn Indicator Canceller",
        new Version(1, 0, 0),
        "Self-cancelling turn signal stalk simulation with telemetry and shadow tracking.");

    public void Register(IModuleRegistrar r)
    {
        r.DeclareInput(new LogicalInputDef(IndicatorTracker.LeftInputId, "Left Indicator Button", InputKind.Button));
        r.DeclareInput(new LogicalInputDef(IndicatorTracker.RightInputId, "Right Indicator Button", InputKind.Button));
        r.DeclareInput(new LogicalInputDef(IndicatorTracker.HazardInputId, "Hazard Lights Button", InputKind.Button));
        r.DeclareInput(new LogicalInputDef(IndicatorTracker.ResyncInputId, "Resync Indicator Shadow", InputKind.Button));
        r.DeclareInput(new LogicalInputDef(SteeringAngleProvider.SteerAxisInputId, "Hardware Steering Axis", InputKind.Axis));

        r.DeclareAction(new LogicalActionDef(CancelLeftActionId, "Cancel Left Indicator", ActionKind.Pulse, 60));
        r.DeclareAction(new LogicalActionDef(CancelRightActionId, "Cancel Right Indicator", ActionKind.Pulse, 60));

        r.DeclareSettings<BlinkerSettings>(ModuleId);
    }

    public void Start(IModuleContext ctx)
    {
        _ctx = ctx;
        ReloadSettings();
    }

    public void OnSettingsChanged()
    {
        ReloadSettings();
    }

    public void OnSessionChanged(SessionInfo session)
    {
        _stateMachine.Reset();
        _tracker.Reset();
        _estimatedSteerLockDeg = null;
        _pendingCancelRequestId = 0;
        _pendingCancelDirection = BlinkerDirection.None;
        ReloadSettings();
    }

    public void OnTick(in TickContext ctx)
    {
        if (_ctx is null)
        {
            return;
        }

        // Reconcile dropped cancel pulses (e.g. KillSwitch / Foreground / Unbound)
        if (_pendingCancelRequestId != 0 && ctx.Feedback.Count > 0)
        {
            for (var i = 0; i < ctx.Feedback.Count; i++)
            {
                var fb = ctx.Feedback[i];
                if (fb.RequestId != _pendingCancelRequestId)
                {
                    continue;
                }

                _pendingCancelRequestId = 0;
                if (fb.Result == ActionResult.Dropped)
                {
                    _stateMachine.NotifyEmitDropped();
                    _tracker.RevertSelfCancel(_pendingCancelDirection);
                }

                _pendingCancelDirection = BlinkerDirection.None;
                break;
            }
        }

        var frame = ctx.Frame;
        if (frame.Status == GameStatus.Live &&
            frame.IsFresh &&
            frame.SteerDegrees.HasValue &&
            float.IsFinite(frame.SteerDegrees.Value) &&
            float.IsFinite(frame.SteerNormalized) &&
            MathF.Abs(frame.SteerNormalized) >= 0.20f)
        {
            var rawLock = 2.0f * MathF.Abs(frame.SteerDegrees.Value) / MathF.Abs(frame.SteerNormalized);
            if (rawLock is >= 180.0f and <= 1800.0f)
            {
                _estimatedSteerLockDeg = _estimatedSteerLockDeg.HasValue
                    ? _estimatedSteerLockDeg.Value + (rawLock - _estimatedSteerLockDeg.Value) * 0.15f
                    : rawLock;
            }
        }

        _tracker.Update(ctx.Inputs, frame, _settings);
        var steer = SteeringAngleProvider.Resolve(frame, ctx.Session, ctx.InputState, _settings, _estimatedSteerLockDeg);
        var result = _stateMachine.Step(
            ctx.Time,
            frame,
            steer,
            _tracker.TrackedState,
            _tracker.ActiveSource,
            _settings);

        if (result.EmitCancel != BlinkerDirection.None)
        {
            var actionId = result.EmitCancel == BlinkerDirection.Left
                ? CancelLeftActionId
                : CancelRightActionId;
            _pendingCancelRequestId = _ctx.Actions.Pulse(actionId, _settings.CancelPulseMs);
            _pendingCancelDirection = result.EmitCancel;
            _tracker.NotifySelfCancel(result.EmitCancel);
        }

        if (result.WarnUnconfirmed)
        {
            _ctx.Diagnostics.Notify(NotificationLevel.Warning, "cancel not confirmed");
        }

        var signedProgress = SteeringAngleProvider.SignedProgress(steer.AngleDeg, _stateMachine.Direction);
        _ctx.Diagnostics.Publish(new BlinkerDiagnostics(
            _stateMachine.State,
            _stateMachine.Direction,
            _tracker.TrackedState,
            steer.AngleDeg,
            signedProgress,
            steer.ArmThresholdDeg,
            steer.ReturnThresholdDeg,
            steer.Available,
            steer.UnavailableReason,
            _tracker.ActiveSource,
            _stateMachine.LastEmitTime,
            _stateMachine.EmitCount));
    }

    public void Stop()
    {
        _stateMachine.Reset();
        _tracker.Reset();
        _estimatedSteerLockDeg = null;
        _pendingCancelRequestId = 0;
        _pendingCancelDirection = BlinkerDirection.None;
        _ctx = null;
    }

    private void ReloadSettings()
    {
        if (_ctx is null)
        {
            return;
        }

        _settings = _ctx.Settings.Get<BlinkerSettings>(ModuleId).Clamp();
    }
}
