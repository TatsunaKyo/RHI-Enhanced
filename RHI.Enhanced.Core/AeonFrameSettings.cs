namespace RenoDXCommander.Enhanced;

public static class AeonFrameSettings
{
    public static void Apply(AeonInstallation installation, GameCapabilities game, FramePlan plan)
    {
        if (installation.GetStatus() != InstallationStatus.Installed || !plan.CanApplyAeon ||
            plan.Generator != FrameGenerator.AeonSr || plan.Multiplier is < 2 or > 6 ||
            (plan.Limiter != FrameLimiter.None && (plan.Limiter != FrameLimiter.AeonSr ||
                plan.LimiterStage != LimiterStage.BeforeGeneration || plan.LimiterFps is not (>= 1 and <= 240))) ||
            game.Protected || !game.OfflineConfirmed || !game.AddonReShade || game.ConflictingPresentation ||
            game.Api == GraphicsApi.Unknown)
            throw new InvalidOperationException("The selected configuration cannot be applied to AeonSR.");
        installation.ChangeConfiguration(current => Write(current, plan), game.Architecture);
    }

    public static void Disable(AeonInstallation installation, ExecutableArchitecture architecture) =>
        installation.ChangeConfiguration(current => AeonConfig.Merge(current, new()
        {
            ["FrameGeneration"] = "0",
            ["FrameGenerationLimit"] = "0",
        }), architecture);

    internal static string Write(string current, FramePlan plan) => AeonConfig.Merge(current, new()
    {
        ["FrameGeneration"] = "1",
        ["FrameGenerator"] = "AeonSR",
        ["FrameGenerationMultiplier"] = AeonConfig.Number(plan.Multiplier),
        ["FrameGenerationLimit"] = AeonConfig.Number(plan.LimiterFps ?? 0),
        ["FrameGenerationExcess"] = "select",
        ["PaceToDisplay"] = "0",
        ["LowLatency"] = AeonConfig.Flag(plan.AeonLowLatency),
    });
}
