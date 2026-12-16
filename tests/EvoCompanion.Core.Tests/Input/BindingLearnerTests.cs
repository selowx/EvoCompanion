using EvoCompanion.Core.Input;
using Xunit;

namespace EvoCompanion.Core.Tests.Input;

public sealed class BindingLearnerTests
{
    [Fact]
    public void TryFeed_KeyPress_LearnsKeyBinding()
    {
        var learner = new BindingLearner();

        // Release ignored
        Assert.False(learner.TryFeed(new RawInputEvent(RawInputSourceKind.Key, "kb", 30, 0f, 1.0), out _));

        // Press learned
        Assert.True(learner.TryFeed(new RawInputEvent(RawInputSourceKind.Key, "kb", 30, 1f, 1.1, Extended: true), out var binding));
        var kb = Assert.IsType<KeyInputBinding>(binding);
        Assert.Equal((ushort)30, kb.ScanCode);
        Assert.True(kb.Extended);
    }

    [Fact]
    public void TryFeed_DirectInputButtonPress_LearnsButtonBinding()
    {
        var learner = new BindingLearner();
        Assert.True(learner.TryFeed(new RawInputEvent(RawInputSourceKind.DirectInputButton, "dev1", 7, 1f, 1.0), out var binding));

        var db = Assert.IsType<DirectInputButtonBinding>(binding);
        Assert.Equal("dev1", db.DeviceId);
        Assert.Equal(7, db.Button);
    }

    [Fact]
    public void TryFeed_AxisNoiseUnderHalf_IgnoredUntilTravelExceedsHalf()
    {
        var learner = new BindingLearner();

        // Baseline -1.0
        Assert.False(learner.TryFeed(new RawInputEvent(RawInputSourceKind.DirectInputAxis, "pedals", 2, -1.0f, 1.0), out _));
        // Small noise +0.3 travel -> ignored
        Assert.False(learner.TryFeed(new RawInputEvent(RawInputSourceKind.DirectInputAxis, "pedals", 2, -0.7f, 1.1), out _));
        // Exactly 0.5 travel -> still ignored (> 0.5 required)
        Assert.False(learner.TryFeed(new RawInputEvent(RawInputSourceKind.DirectInputAxis, "pedals", 2, -0.5f, 1.2), out _));
        // Travel 0.6 -> learned!
        Assert.True(learner.TryFeed(new RawInputEvent(RawInputSourceKind.DirectInputAxis, "pedals", 2, -0.4f, 1.3), out var binding));

        var da = Assert.IsType<DirectInputAxisBinding>(binding);
        Assert.Equal("pedals", da.DeviceId);
        Assert.Equal(2, da.Axis);
    }

    [Fact]
    public void TryFeed_AllowCombos_SinglePressAndReleaseLearnsSingle_AndChordLearnsCombo()
    {
        var learner = new BindingLearner(allowCombos: true);

        // Single button: press does not commit yet; release commits DirectInputButtonBinding
        Assert.False(learner.TryFeed(new RawInputEvent(RawInputSourceKind.DirectInputButton, "moza", 15, 1f, 1.0), out _));
        Assert.Single(learner.CapturedParts);
        Assert.True(learner.TryFeed(new RawInputEvent(RawInputSourceKind.DirectInputButton, "moza", 15, 0f, 1.1), out var single));
        Assert.Equal(new DirectInputButtonBinding("moza", 15), single);

        // Multi-button combo: hold 15, press 13, release 13 -> commits ComboInputBinding([15, 13])
        Assert.False(learner.TryFeed(new RawInputEvent(RawInputSourceKind.DirectInputButton, "moza", 15, 1f, 2.0), out _));
        Assert.False(learner.TryFeed(new RawInputEvent(RawInputSourceKind.DirectInputButton, "moza", 13, 1f, 2.1), out _));
        Assert.Equal(2, learner.CapturedParts.Count);
        Assert.True(learner.TryFeed(new RawInputEvent(RawInputSourceKind.DirectInputButton, "moza", 13, 0f, 2.2), out var learned));

        var combo = Assert.IsType<ComboInputBinding>(learned);
        Assert.Equal(2, combo.Parts.Count);
        Assert.Equal(new DirectInputButtonBinding("moza", 15), combo.Parts[0]);
        Assert.Equal(new DirectInputButtonBinding("moza", 13), combo.Parts[1]);
    }
}
