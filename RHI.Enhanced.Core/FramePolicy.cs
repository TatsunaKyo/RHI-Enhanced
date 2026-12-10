namespace RenoDXCommander.Enhanced;

public enum FrameProfile { MinimumLatency, Balanced, MaximumMotionClarity, Custom }
public enum FrameGenerator
{
    Automatic, None, AeonSr, NativeDlss, NativeDlssMulti, NativeFsr, NativeXeSs, OptiScaler, SmoothMotion,
    Hsf, RtxEncore, UniversalMfg, AmdFluidMotion,
}
public enum FrameLimiter { Automatic, None, AeonSr, Game, ReLimiter, DisplayCommander, Driver, Reflex }
public enum LimiterStage { Unknown, BeforeGeneration, AfterGeneration }
public enum FrameAdvice
{
    PreferRenderedFrames, NeedRenderedData, LowBaseRate, UnstableBaseRate, GpuSaturated, VramPressure,
    EstimatedCpuBound, EstimatedGpuBound, ElevatedInputLatency, DisplayVrrRangeUnknown, BelowVrrRange,
    ConflictingGenerators, ConflictingLimiters, ReprojectionConflict, UnknownLimiterStage, ReflexControlsCap,
    UnsupportedGenerator, HardwareSchedulingOff, ProtectedGame, ConfirmExternalSettings, FreeRunning,
    AboveDisplayTarget, FixedRefreshWithoutSync,
}

public sealed record DisplayTiming(double RefreshHz, bool Vrr, double? VrrMinimum = null, double? VrrMaximum = null);
public sealed record FrameMeasurements(
    double? RenderedFps = null, double? DisplayedFps = null, double? RenderedOnePercentLow = null,
    double? GpuBusyMs = null, double? CpuBusyMs = null, double? GpuUtilizationPercent = null,
    double? VramUsedPercent = null, double? InputToPhotonMs = null, bool RenderedFpsEstimated = false);

public sealed record FrameSelection(
    FrameProfile Profile = FrameProfile.Balanced,
    FrameGenerator Generator = FrameGenerator.Automatic,
    int Multiplier = 2,
    FrameLimiter Limiter = FrameLimiter.Automatic,
    LimiterStage LimiterStage = LimiterStage.Unknown,
    bool ReflexAutoLimitConfirmed = false,
    bool VSync = false,
    bool ReprojectionActive = false,
    int? CustomDisplayedCap = null,
    IReadOnlyList<FrameGenerator>? ActiveGenerators = null,
    IReadOnlyList<FrameLimiter>? ActiveLimiters = null,
    bool ExternalSettingsConfirmed = false,
    bool AeonLowLatency = true);

public sealed record FrameEnvironment(
    GraphicsApi Api, RtxGeneration Rtx, bool AeonInstalled,
    bool NativeDlssFgAvailable,
    bool Protected = false, bool? HardwareScheduling = null, bool HasCompetingInjector = false);

public sealed record FramePlan(
    FrameGenerator Generator, int Multiplier, FrameLimiter Limiter, LimiterStage LimiterStage,
    int DisplayedTarget, double BaseTarget, int? LimiterFps, bool CanApplyAeon, IReadOnlyList<FrameAdvice> Advice,
    bool AeonLowLatency = false);

public static class FramePolicy
{
    private const double PresentationHeadroomMs = 0.25;

    public static FramePlan Recommend(DisplayTiming display, FrameSelection selection,
        FrameEnvironment game, FrameMeasurements? telemetry = null)
    {
        Validate(display, selection);
        var advisory = new List<FrameAdvice>();
        var activeGenerators = (selection.ActiveGenerators ?? []).Where(IsGenerator).Distinct().ToArray();
        var activeLimiters = (selection.ActiveLimiters ?? [])
            .Where(l => l is not (FrameLimiter.None or FrameLimiter.Automatic)).Distinct().ToArray();

        var generator = ChooseGenerator(selection, game, activeGenerators);
        if (selection.Profile == FrameProfile.MinimumLatency && generator != FrameGenerator.None)
        {
            advisory.Add(FrameAdvice.PreferRenderedFrames);
            generator = FrameGenerator.None;
        }
        if (generator != FrameGenerator.None && !PotentiallySupported(generator, game, selection.Multiplier))
        {
            advisory.Add(FrameAdvice.UnsupportedGenerator);
            generator = FrameGenerator.None;
        }

        bool generatorConflict = activeGenerators.Length > 1 || (IsGenerator(generator) &&
            (activeGenerators.Any(g => g != generator) || (generator == FrameGenerator.AeonSr && game.HasCompetingInjector)));
        if (generatorConflict) advisory.Add(FrameAdvice.ConflictingGenerators);
        if (generator != FrameGenerator.None && selection.ReprojectionActive)
            advisory.Add(FrameAdvice.ReprojectionConflict);
        if (game.Protected) advisory.Add(FrameAdvice.ProtectedGame);
        if (!selection.ExternalSettingsConfirmed) advisory.Add(FrameAdvice.ConfirmExternalSettings);

        var limiter = ChooseLimiter(selection, generator, activeLimiters);
        int target = DisplayedCeiling(display, selection, limiter);
        var measured = telemetry ?? new();
        AddTelemetryAdvice(measured, advisory);
        if (Positive(measured.DisplayedFps) is double observed && observed > target * 1.03)
            advisory.Add(FrameAdvice.AboveDisplayTarget);
        if (IsGenerator(generator) && selection.Profile is FrameProfile.Balanced or FrameProfile.MaximumMotionClarity)
        {
            double required = selection.Profile == FrameProfile.Balanced ? 55 : 45;
            double? rendered = Positive(measured.RenderedFps);
            double possibleBase = Math.Min(rendered.GetValueOrDefault(), (double)target / selection.Multiplier);
            if (!rendered.HasValue) advisory.Add(FrameAdvice.NeedRenderedData);
            else if (possibleBase < required) advisory.Add(FrameAdvice.LowBaseRate);
            else if ((Positive(measured.RenderedOnePercentLow) is double low && low < required * 0.75) ||
                     advisory.Contains(FrameAdvice.GpuSaturated) || advisory.Contains(FrameAdvice.VramPressure) ||
                     (selection.Profile == FrameProfile.Balanced && advisory.Contains(FrameAdvice.ElevatedInputLatency)))
                advisory.Add(FrameAdvice.UnstableBaseRate);

            if (advisory.Any(a => a is FrameAdvice.NeedRenderedData or FrameAdvice.LowBaseRate or FrameAdvice.UnstableBaseRate))
                generator = FrameGenerator.None;
        }

        if (generator == FrameGenerator.None && limiter == FrameLimiter.AeonSr)
        {
            limiter = ChooseLimiter(selection with { Limiter = FrameLimiter.Automatic }, generator, activeLimiters);
            target = DisplayedCeiling(display, selection, limiter);
        }

        int multiplier = IsGenerator(generator) ? selection.Multiplier : 1;
        double baseTarget = (double)target / multiplier;
        if (multiplier > 1 && !display.Vrr && !selection.VSync)
            advisory.Add(FrameAdvice.FixedRefreshWithoutSync);
        if (display.Vrr && (!display.VrrMinimum.HasValue || !display.VrrMaximum.HasValue))
            advisory.Add(FrameAdvice.DisplayVrrRangeUnknown);
        if (display.Vrr && display.VrrMinimum is double minimum &&
            Math.Min(target, Math.Floor(baseTarget) * multiplier) < minimum)
            advisory.Add(FrameAdvice.BelowVrrRange);
        if (IsGenerator(generator) && game.HardwareScheduling == false &&
            generator is FrameGenerator.NativeDlss or FrameGenerator.NativeDlssMulti or FrameGenerator.SmoothMotion)
            advisory.Add(FrameAdvice.HardwareSchedulingOff);

        bool competingLimiters = activeLimiters.Length > 1 || activeLimiters.Any(l =>
            l != limiter && !(limiter == FrameLimiter.None && l == FrameLimiter.AeonSr));
        if (competingLimiters) advisory.Add(FrameAdvice.ConflictingLimiters);

        LimiterStage stage = ResolveStage(limiter, selection, multiplier);
        int? cap = null;
        if (limiter == FrameLimiter.Reflex) advisory.Add(FrameAdvice.ReflexControlsCap);
        else if (limiter == FrameLimiter.None) advisory.Add(FrameAdvice.FreeRunning);
        else if (stage == LimiterStage.Unknown) advisory.Add(FrameAdvice.UnknownLimiterStage);
        else if (!competingLimiters && !generatorConflict && !advisory.Contains(FrameAdvice.ReprojectionConflict))
            cap = stage == LimiterStage.BeforeGeneration ? (int)Math.Floor(baseTarget) : target;

        bool mayApply = generator == FrameGenerator.AeonSr && game.AeonInstalled && !game.Protected &&
            selection.ExternalSettingsConfirmed && !generatorConflict && !selection.ReprojectionActive &&
            !competingLimiters && !advisory.Contains(FrameAdvice.BelowVrrRange) &&
            (limiter == FrameLimiter.None || (limiter == FrameLimiter.AeonSr && cap is >= 1 and <= 240));
        return new(generator, multiplier, limiter, stage, target, baseTarget, cap, mayApply, advisory,
            generator == FrameGenerator.AeonSr && selection.AeonLowLatency && game.Api != GraphicsApi.Vulkan &&
            !selection.ReflexAutoLimitConfirmed);
    }

    private static FrameGenerator ChooseGenerator(FrameSelection selection, FrameEnvironment game, FrameGenerator[] active)
    {
        if (selection.Generator != FrameGenerator.Automatic) return selection.Generator;
        if (active.Length == 1) return active[0];
        if (game.NativeDlssFgAvailable && PotentiallySupported(FrameGenerator.NativeDlss, game, selection.Multiplier))
            return FrameGenerator.NativeDlss;
        return game.AeonInstalled && !game.HasCompetingInjector && !game.Protected
            ? FrameGenerator.AeonSr : FrameGenerator.None;
    }

    private static bool IsGenerator(FrameGenerator generator) =>
        generator is not (FrameGenerator.Automatic or FrameGenerator.None);

    private static bool PotentiallySupported(FrameGenerator generator, FrameEnvironment game, int multiplier) => generator switch
    {
        FrameGenerator.AeonSr => game.AeonInstalled && game.Api != GraphicsApi.Unknown,
        FrameGenerator.NativeDlss => game.NativeDlssFgAvailable && game.Rtx >= RtxGeneration.Rtx40 &&
            game.Api is (GraphicsApi.DirectX12 or GraphicsApi.Vulkan) && multiplier == 2,
        FrameGenerator.NativeDlssMulti => game.NativeDlssFgAvailable && game.Rtx >= RtxGeneration.Rtx50 &&
            game.Api is (GraphicsApi.DirectX12 or GraphicsApi.Vulkan) && multiplier is >= 2 and <= 6,
        FrameGenerator.SmoothMotion => game.Rtx >= RtxGeneration.Rtx40 &&
            game.Api is (GraphicsApi.DirectX11 or GraphicsApi.DirectX12 or GraphicsApi.Vulkan) && multiplier == 2,
        FrameGenerator.NativeXeSs => game.Api == GraphicsApi.DirectX12 && multiplier >= 2,
        FrameGenerator.NativeFsr => game.Api is (GraphicsApi.DirectX12 or GraphicsApi.Vulkan) && multiplier == 2,
        _ => game.Api != GraphicsApi.Unknown,
    };

    private static FrameLimiter ChooseLimiter(FrameSelection selection,
        FrameGenerator generator, FrameLimiter[] active)
    {
        if (selection.ReflexAutoLimitConfirmed)
            return FrameLimiter.Reflex;
        if (selection.Limiter != FrameLimiter.Automatic && selection.Limiter != FrameLimiter.Reflex)
            return selection.Limiter;
        if (active.Length == 1) return active[0];
        if (generator == FrameGenerator.AeonSr) return FrameLimiter.AeonSr;
        return FrameLimiter.Game;
    }

    private static LimiterStage ResolveStage(FrameLimiter limiter, FrameSelection selection, int multiplier)
    {
        if (limiter is FrameLimiter.AeonSr or FrameLimiter.Game) return LimiterStage.BeforeGeneration;
        if (limiter is FrameLimiter.None or FrameLimiter.Reflex) return LimiterStage.Unknown;
        if (multiplier == 1) return LimiterStage.BeforeGeneration;
        return selection.Limiter == limiter ? selection.LimiterStage : LimiterStage.Unknown;
    }

    private static int DisplayedCeiling(DisplayTiming display, FrameSelection selection, FrameLimiter limiter)
    {
        double top = display.Vrr ? Math.Min(display.RefreshHz, display.VrrMaximum ?? display.RefreshHz) : display.RefreshHz;
        double target = !display.Vrr ? top : limiter == FrameLimiter.ReLimiter
            ? top - top * top / 3600.0 : 1000.0 / (1000.0 / top + PresentationHeadroomMs);
        if (selection.Profile == FrameProfile.Custom && selection.CustomDisplayedCap is int custom)
            target = Math.Min(target, custom);
        return (int)Math.Floor(target);
    }

    private static void AddTelemetryAdvice(FrameMeasurements data, List<FrameAdvice> advisory)
    {
        double? rendered = Positive(data.RenderedFps);
        double? gpuBusy = Positive(data.GpuBusyMs);
        double? cpuBusy = Positive(data.CpuBusyMs);

        if (data.GpuUtilizationPercent is >= 95 and <= 100 ||
            (gpuBusy is double gpuMs && rendered is double fps && gpuMs * fps >= 940))
            advisory.Add(FrameAdvice.GpuSaturated);
        if (data.VramUsedPercent is >= 90 and <= 100) advisory.Add(FrameAdvice.VramPressure);
        if (gpuBusy is double gpu && cpuBusy is double cpu)
        {
            if (gpu > cpu * 1.15) advisory.Add(FrameAdvice.EstimatedGpuBound);
            else if (cpu > gpu * 1.15) advisory.Add(FrameAdvice.EstimatedCpuBound);
        }
        if (Positive(data.InputToPhotonMs) is >= 75) advisory.Add(FrameAdvice.ElevatedInputLatency);
    }

    private static double? Positive(double? value) => value is double n && double.IsFinite(n) && n > 0 ? n : null;

    private static void Validate(DisplayTiming display, FrameSelection selection)
    {
        static bool InvalidRate(double? hz) => hz.HasValue && (!double.IsFinite(hz.Value) || hz.Value is < 20 or > 1000);
        if (InvalidRate(display.RefreshHz) || InvalidRate(display.VrrMinimum) || InvalidRate(display.VrrMaximum) ||
            display.VrrMinimum > (display.VrrMaximum ?? display.RefreshHz) ||
            display.VrrMinimum > display.RefreshHz)
            throw new ArgumentOutOfRangeException(nameof(display), "Enter a valid refresh rate and VRR range in Hz.");
        if (!Enum.IsDefined(selection.Profile) || !Enum.IsDefined(selection.Generator) ||
            !Enum.IsDefined(selection.Limiter) || !Enum.IsDefined(selection.LimiterStage) ||
            selection.Multiplier is < 2 or > 6 || selection.CustomDisplayedCap is < 20 or > 1000 ||
            selection.ActiveGenerators?.Any(g => !Enum.IsDefined(g)) == true ||
            selection.ActiveLimiters?.Any(l => !Enum.IsDefined(l)) == true)
            throw new ArgumentOutOfRangeException(nameof(selection), "Invalid frame profile, multiplier, limiter or FPS cap.");
    }
}
