using Microsoft.Extensions.DependencyInjection;
using RenoDXCommander.Enhanced;
using RenoDXCommander.Services;

namespace RenoDXCommander.ViewModels;

internal sealed record EnhancedFrameFacts(
    FrameEnvironment Environment, double[] RefreshRates, FrameGenerator[] ActiveGenerators,
    FrameLimiter[] ActiveLimiters, string[] InstalledComponents, bool ReprojectionInstalled, bool AeonGenerationEnabled);

internal sealed record EnhancedFramePreference(
    FrameSelection Selection, DisplayTiming? Display = null, FrameMeasurements? Data = null);

public partial class MainViewModel
{
    internal Task<EnhancedFrameFacts> ReadEnhancedFrameFactsAsync(GameCardViewModel card, EnhancedGame game)
    {
        bool optiScaler = card.IsOsInstalled;
        bool reLimiter = card.IsUlInstalled;
        bool displayCommander = card.IsDcInstalled;
        bool nativeFg = card.HasDlssg && !optiScaler;
        string? encore = GetRtxEncoreInstalledAs(card.GameName, card.Source ?? "");
        string? universal = GetRtx40MfgInstalledAs(card.GameName, card.Source ?? "");
        return Task.Run(() =>
        {
            var installed = new List<string>();
            var generators = new List<FrameGenerator>();
            var limiters = new List<FrameLimiter>();
            bool aeon = game.Installer.GetStatus() == InstallationStatus.Installed;
            bool aeonFg = aeon && AeonConfig.IsEnabled(game.Installer.ReadConfig(), "FrameGeneration");
            if (aeon) installed.Add("AeonSR");
            if (aeonFg) generators.Add(FrameGenerator.AeonSr);
            bool hsf = HsfService.IsInstalledIn(game.Directory, game.Capabilities.Architecture == ExecutableArchitecture.X86);
            bool rtxEncore = !string.IsNullOrEmpty(encore) &&
                App.Services.GetRequiredService<RtxEncoreService>().IsInstalledIn(game.Directory, encore);
            bool universalMfg = !string.IsNullOrEmpty(universal) &&
                App.Services.GetRequiredService<Rtx40MfgService>().IsInstalledIn(game.Directory, universal);
            bool reprojection = FrameWarpService.IsInstalledIn(game.Directory);
            bool smooth = _dlssPresetService.IsSupported &&
                _dlssPresetService.GetSmoothMotionEnable(card.GameName, game.Directory) == 1;
            if (smooth) { installed.Add("NVIDIA Smooth Motion"); generators.Add(FrameGenerator.SmoothMotion); }
            if (hsf) installed.Add("HSF");
            if (rtxEncore) installed.Add("RTX Encore");
            if (universalMfg) installed.Add("Universal MFG Unlocker");
            if (optiScaler) installed.Add("OptiScaler");
            if (reprojection) installed.Add("FrameWarp");
            if (reLimiter) installed.Add("ReLimiter");
            if (displayCommander) installed.Add("Display Commander");

            if (_dlssPresetService.IsSupported &&
                (_dlssPresetService.GetPerGameFpsLimit(card.GameName, game.Directory) ?? _dlssPresetService.GetGlobalFpsLimit()) > 0)
                limiters.Add(FrameLimiter.Driver);

            string ini = Path.Combine(game.Directory, "relimiter.ini");
            if (reLimiter && File.Exists(ini) &&
                AuxInstallService.ParseIni(File.ReadAllLines(ini)).TryGetValue("FrameLimiter", out var section) &&
                section.TryGetValue("target_fps", out var fps) && int.TryParse(fps, out int cap) && cap > 0)
                limiters.Add(FrameLimiter.ReLimiter);

            var env = new FrameEnvironment(game.Capabilities.Api, game.Capabilities.Hardware.Rtx,
                aeon, nativeFg,
                Protected: game.Capabilities.Protected, HardwareScheduling: FrameWarpService.IsHagsOn(),
                HasCompetingInjector: hsf || rtxEncore || universalMfg || optiScaler || game.Capabilities.ConflictingPresentation);
            return new EnhancedFrameFacts(env, HdrToggleService.GetActiveRefreshRates().Distinct().ToArray(),
                [.. generators], [.. limiters], [.. installed], reprojection, aeonFg);
        });
    }

    internal static EnhancedFramePreference ReadEnhancedFramePreference(GameCardViewModel card) =>
        ReadEnhancedSettings<EnhancedFramePreference>(EnhancedGameSettingsPath(card, "frames")) ??
        ReadEnhancedSettings<EnhancedFramePreference>(RhiPaths.Combine(EnhancedSettingsFolder, "frames-global.json")) ??
        new(new FrameSelection());

    internal static void SaveEnhancedFramePreference(GameCardViewModel card, EnhancedFramePreference preference) =>
        SaveEnhancedSettings(EnhancedGameSettingsPath(card, "frames"), preference);

    internal static void SaveEnhancedFrameDefaults(FrameSelection selection) =>
        SaveEnhancedSettings(RhiPaths.Combine(EnhancedSettingsFolder, "frames-global.json"),
            new EnhancedFramePreference(selection with
            {
                ExternalSettingsConfirmed = false, ActiveGenerators = null, ActiveLimiters = null,
                ReflexAutoLimitConfirmed = false, ReprojectionActive = false,
            }));
}
