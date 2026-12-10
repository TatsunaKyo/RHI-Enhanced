using RenoDXCommander.Enhanced;
using Xunit;

namespace RHI.Enhanced.Tests;

public sealed class FramePolicyTests
{
    private static readonly DisplayTiming Vrr154 = new(154, true, 48, 154);
    private static readonly FrameEnvironment Ready = new(GraphicsApi.DirectX12, RtxGeneration.Rtx50, true, true);
    private static readonly FrameSelection Aeon = new(Generator: FrameGenerator.AeonSr, ExternalSettingsConfirmed: true);
    private static readonly FrameMeasurements Stable = new(100, 146, 70, 5, 3);

    [Fact]
    public void AeonLimiterCapsRealFramesAt154Hz()
    {
        var plan = FramePolicy.Recommend(Vrr154, Aeon, Ready, Stable);
        Assert.Equal(148, plan.DisplayedTarget);
        Assert.Equal(74, plan.BaseTarget);
        Assert.Equal(74, plan.LimiterFps);
        Assert.Equal(LimiterStage.BeforeGeneration, plan.LimiterStage);
        Assert.True(plan.CanApplyAeon);
        string ini = AeonFrameSettings.Write("[AeonSR]\nNeuralRender=0\nSpatialJitter=1\n", plan);
        Assert.Equal("74", AeonConfig.ReadValue(ini, "FrameGenerationLimit"));
        Assert.Equal("1", AeonConfig.ReadValue(ini, "FrameGeneration"));
        Assert.Equal("2", AeonConfig.ReadValue(ini, "FrameGenerationMultiplier"));
        Assert.Equal("0", AeonConfig.ReadValue(ini, "NeuralRender"));
        Assert.Equal("1", AeonConfig.ReadValue(ini, "LowLatency"));
    }

    [Fact]
    public void DifferentLimitStagesUseDifferentValues()
    {
        var post = FramePolicy.Recommend(Vrr154, Aeon with
        {
            Limiter = FrameLimiter.DisplayCommander, LimiterStage = LimiterStage.AfterGeneration,
        }, Ready, Stable);
        Assert.Equal(post.DisplayedTarget, post.LimiterFps);
        Assert.False(post.CanApplyAeon);
        var pre = FramePolicy.Recommend(Vrr154, Aeon with
        {
            Limiter = FrameLimiter.ReLimiter, LimiterStage = LimiterStage.BeforeGeneration,
        }, Ready, Stable);
        Assert.Equal(147, pre.DisplayedTarget);
        Assert.Equal(73, pre.LimiterFps);
        Assert.False(pre.CanApplyAeon);
    }

    [Fact]
    public void ReflexPreventsASecondCapAndKeepsDriverTargetUnknown()
    {
        var plan = FramePolicy.Recommend(Vrr154, Aeon with
        {
            Generator = FrameGenerator.NativeDlss, VSync = true, ReflexAutoLimitConfirmed = true,
            Limiter = FrameLimiter.Driver, ActiveLimiters = [FrameLimiter.Driver],
        }, Ready, Stable);
        Assert.Equal(FrameLimiter.Reflex, plan.Limiter);
        Assert.Null(plan.LimiterFps);
        Assert.Contains(FrameAdvice.ReflexControlsCap, plan.Advice);
        Assert.Contains(FrameAdvice.ConflictingLimiters, plan.Advice);
    }

    [Fact]
    public void UnknownLimiterStageSuppressesTheWriteTarget()
    {
        var plan = FramePolicy.Recommend(Vrr154, Aeon with { Limiter = FrameLimiter.Driver }, Ready, Stable);
        Assert.Equal(LimiterStage.Unknown, plan.LimiterStage);
        Assert.Null(plan.LimiterFps);
        Assert.Contains(FrameAdvice.UnknownLimiterStage, plan.Advice);
    }

    [Fact]
    public void UnsafeFrameGenerationCombinationsCannotApply()
    {
        var plan = FramePolicy.Recommend(Vrr154, Aeon with
        {
            Limiter = FrameLimiter.AeonSr,
            ActiveGenerators = [FrameGenerator.NativeDlss, FrameGenerator.Hsf],
            ActiveLimiters = [FrameLimiter.Driver],
            ReprojectionActive = true,
        }, Ready, Stable);
        Assert.Contains(FrameAdvice.ConflictingGenerators, plan.Advice);
        Assert.Contains(FrameAdvice.ConflictingLimiters, plan.Advice);
        Assert.Contains(FrameAdvice.ReprojectionConflict, plan.Advice);
        Assert.False(plan.CanApplyAeon);
        Assert.False(FramePolicy.Recommend(Vrr154, Aeon, Ready with { Protected = true }, Stable).CanApplyAeon);
    }

    [Fact]
    public void ProfilesUseBaseFpsPacingAndHardwarePressure()
    {
        var slow = Stable with { RenderedFps = 50 };
        Assert.Equal(FrameGenerator.None, FramePolicy.Recommend(Vrr154, Aeon, Ready, slow).Generator);
        Assert.Equal(FrameGenerator.AeonSr,
            FramePolicy.Recommend(Vrr154, Aeon with { Profile = FrameProfile.MaximumMotionClarity }, Ready, slow).Generator);
        Assert.Equal(FrameGenerator.None, FramePolicy.Recommend(Vrr154,
            Aeon with { Profile = FrameProfile.MinimumLatency }, Ready, Stable).Generator);
        Assert.Equal(FrameGenerator.None, FramePolicy.Recommend(Vrr154, Aeon, Ready).Generator);
        var busy = FramePolicy.Recommend(Vrr154, Aeon, Ready, Stable with { GpuUtilizationPercent = 99 });
        Assert.Contains(FrameAdvice.GpuSaturated, busy.Advice);
        Assert.Equal(FrameGenerator.None, busy.Generator);
        var custom = FramePolicy.Recommend(Vrr154, Aeon with { Profile = FrameProfile.Custom, CustomDisplayedCap = 130 }, Ready);
        Assert.Equal(65, custom.LimiterFps);
        Assert.True(custom.CanApplyAeon);
    }

    [Fact]
    public void FreeRunningPolicyCannotStackOnAnExternalLimiter()
    {
        var request = Aeon with { Limiter = FrameLimiter.None, ActiveLimiters = [FrameLimiter.Driver] };
        var plan = FramePolicy.Recommend(Vrr154, request, Ready, Stable);
        Assert.Contains(FrameAdvice.ConflictingLimiters, plan.Advice);
        Assert.Null(plan.LimiterFps);
        Assert.False(plan.CanApplyAeon);
    }

    [Fact]
    public void VerifiedReflexCapNeverGetsAnotherLimiter()
    {
        var plan = FramePolicy.Recommend(new DisplayTiming(154, false),
            Aeon with { ReflexAutoLimitConfirmed = true }, Ready, Stable);
        Assert.Equal(FrameLimiter.Reflex, plan.Limiter);
        Assert.Null(plan.LimiterFps);
        Assert.False(plan.CanApplyAeon);
        Assert.False(plan.AeonLowLatency);
    }

    [Fact]
    public void InvalidDisplayTimingAndUnsupportedHardwareAreReported()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FramePolicy.Recommend(new(double.NaN, false), Aeon, Ready));
        var plan = FramePolicy.Recommend(Vrr154, Aeon with { Generator = FrameGenerator.NativeDlssMulti },
            Ready with { Rtx = RtxGeneration.Rtx30 }, Stable);
        Assert.Contains(FrameAdvice.UnsupportedGenerator, plan.Advice);
        Assert.False(plan.CanApplyAeon);
    }
}
