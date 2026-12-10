using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RenoDXCommander.Enhanced;
using RenoDXCommander.Models;
using RenoDXCommander.Services;
using static RenoDXCommander.Services.Localization;

namespace RenoDXCommander.ViewModels;

internal sealed record EnhancedGame(
    string Executable, string Directory, GameCapabilities Capabilities, AeonInstallation Installer);

internal sealed record EnhancedReconstructionPreference(
    ReconstructionSettings Settings, string? OfflineExecutable = null, bool PreferNative = false);

public partial class MainViewModel
{
    private readonly Lazy<GraphicsHardware> _enhancedHardware = new(ReadEnhancedHardware);

    internal static string EnhancedSettingsFolder => "EnhancedSettings";

    internal Task<EnhancedGame> InspectEnhancedGameAsync(GameCardViewModel card)
    {
        string installPath = card.InstallPath ?? "";
        if (!Directory.Exists(installPath))
            throw new InvalidOperationException(L("This game has no install folder."));

        var gameRoot = card.DetectedGame?.InstallPath;
        bool detectedProtection = card.IsDxvkBlacklisted || card.IsVacProtected ||
            (Manifest?.DxvkBlacklist?.Contains(card.GameName, StringComparer.OrdinalIgnoreCase) == true);
        bool hasAddonReShade = card.IsRsInstalled && !card.UseNormalReShade;
        bool dxvk = card.IsDxvkInstalled;
        bool luma = card.IsLumaInstalled;
        bool vulkan = card.RequiresVulkanInstall;
        bool hasOptiScaler = card.IsOsInstalled;
        bool hasNative = card.HasDlssUpscaler && !hasOptiScaler;
        var api = vulkan ? GraphicsApi.Vulkan : ParseEnhancedApi(card.GraphicsApi);
        var preference = ReadEnhancedReconstructionPreference(card);
        _gameNameService.LaunchExeOverrides.TryGetValue(card.GameName, out var userExe);
        string? configuredExe = Manifest?.LaunchExeOverrides?.GetValueOrDefault(card.GameName);
        string? deployedReShade = card.RsRecord?.InstallPath;
        string? rsName = card.RsRecord?.InstalledAs ?? card.RsInstalledFile;
        return Task.Run(() =>
        {
            string? executable = File.Exists(userExe) ? userExe :
                !string.IsNullOrEmpty(configuredExe) && File.Exists(Path.Combine(installPath, configuredExe))
                    ? Path.Combine(installPath, configuredExe) : _peHeaderService.FindGameExe(installPath);
            if (executable == null)
                throw new InvalidOperationException(L("RHI couldn't identify the game executable. Set the launch executable in Game Settings."));
            executable = Path.GetFullPath(executable);
            if (!InsideEnhancedRoot(installPath, executable) &&
                (string.IsNullOrEmpty(gameRoot) || !InsideEnhancedRoot(gameRoot, executable)))
                throw new InvalidOperationException(L("The selected executable is outside the game folder."));

            string folder = Path.GetDirectoryName(executable)!;
            var hardware = _enhancedHardware.Value;
            var architecture = WindowsGraphics.ReadArchitecture(executable);
            string ini = Path.Combine(folder, vulkan || string.IsNullOrEmpty(rsName)
                ? "ReShade.ini" : Path.GetFileNameWithoutExtension(rsName) + ".ini");
            bool localReShade = vulkan || (string.IsNullOrEmpty(deployedReShade) ||
                string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(deployedReShade)),
                    folder, StringComparison.OrdinalIgnoreCase)) && !string.IsNullOrEmpty(rsName) &&
                WindowsGraphics.ReadArchitecture(Path.Combine(folder, Path.GetFileName(rsName))) == architecture;

            // ReShade can use the regular INI or an INI named after its proxy. Inspect both.
            bool localAddons = GameSafety.UsesLocalReShadeAddons(ini) &&
                GameSafety.UsesLocalReShadeAddons(Path.Combine(folder, "ReShade.ini"));
            bool protectedGame = detectedProtection || GameSafety.HasProtectionMarkers(installPath) ||
                (!string.IsNullOrEmpty(gameRoot) && Directory.Exists(gameRoot) && gameRoot != installPath &&
                    GameSafety.HasProtectionMarkers(gameRoot)) ||
                (folder != installPath && GameSafety.HasProtectionMarkers(folder));
            bool competing = dxvk || luma || FrameWarpService.IsInstalledIn(folder) ||
                File.Exists(Path.Combine(folder, "standalone-dlssnr.addon64")) ||
                File.Exists(Path.Combine(folder, "standalone-dlssnr.addon32")) ||
                (vulkan && File.Exists(Path.Combine(folder, "dxgi.dll")));
            var capabilities = new GameCapabilities(api, architecture, hardware, hasAddonReShade && localReShade,
                protectedGame, string.Equals(preference.OfflineExecutable, executable, StringComparison.OrdinalIgnoreCase),
                hasNative || (!hasOptiScaler && File.Exists(Path.Combine(folder, "nvngx_dlss.dll"))),
                WindowsGraphics.ReadArchitecture(Path.Combine(folder, "runtime", "nvngx_dlssnr.dll")) == ExecutableArchitecture.X64,
                competing || !localAddons);
            return new EnhancedGame(executable, folder, capabilities, new AeonInstallation(folder));
        });
    }

    internal async Task<InstallationStatus> ApplyEnhancedReconstructionAsync(
        GameCardViewModel card, ReconstructionSettings settings, bool tune = false, IProgress<double>? progress = null)
    {
        var game = await InspectEnhancedGameAsync(card);
        var availability = Reconstruction.Check(game.Capabilities, ReconstructionBackend.AeonSr, settings);
        if (!availability.CanApply)
            throw new InvalidOperationException(string.Join(Environment.NewLine, availability.Blocks.Select(EnhancedBlockText)));
        if (card.IsRunning) throw new InvalidOperationException(L("The game is running. Close it first."));
        return await Task.Run(async () =>
        {
            GameSafety.RequireClosed(game.Executable);
            var status = game.Installer.GetStatus();
            if (status is InstallationStatus.Installed or InstallationStatus.Suspended)
            {
                if (!tune) game.Installer.Configure(game.Capabilities, settings);
            }
            else
            {
                var archive = await AeonRelease.DownloadAsync(RhiPaths.Combine("enhanced-cache"), progress);
                GameSafety.RequireClosed(game.Executable);
                game.Installer.Install(archive, game.Capabilities, settings, installedByTune: tune);
            }
            return game.Installer.GetStatus();
        });
    }

    internal EnhancedReconstructionPreference ReadEnhancedReconstructionPreference(GameCardViewModel card)
    {
        var fallback = ReadEnhancedGlobalReconstruction();
        return ReadEnhancedSettings<EnhancedReconstructionPreference>(EnhancedPreferencePath(card))
            ?? new EnhancedReconstructionPreference(fallback);
    }

    internal ReconstructionSettings ReadEnhancedGlobalReconstruction()
    {
        var hardware = _enhancedHardware.IsValueCreated ? _enhancedHardware.Value : null;
        return ReadEnhancedSettings<ReconstructionSettings>(RhiPaths.Combine(EnhancedSettingsFolder, "global.json"))
            ?? new ReconstructionSettings(Algorithm: hardware == null ? ReconstructionAlgorithm.Fsr
                : Reconstruction.RecommendedAlgorithm(hardware));
    }

    internal void SaveEnhancedGlobalReconstruction(ReconstructionSettings settings) =>
        SaveEnhancedSettings(RhiPaths.Combine(EnhancedSettingsFolder, "global.json"),
            settings with { UseGameRenderScale = false, NeuralRendering = false });

    internal void SaveEnhancedReconstructionPreference(GameCardViewModel card, EnhancedReconstructionPreference preference) =>
        SaveEnhancedSettings(EnhancedPreferencePath(card), preference);

    private static string EnhancedPreferencePath(GameCardViewModel card) => EnhancedGameSettingsPath(card, "sr");

    internal static string EnhancedGameSettingsPath(GameCardViewModel card, string suffix)
    {
        string key = GameKey.FromCard(card.GameName, card.Source).ToKey().ToUpperInvariant();
        string file = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))) + "." + suffix + ".json";
        return RhiPaths.Combine(EnhancedSettingsFolder, file);
    }

    internal static T? ReadEnhancedSettings<T>(string path) where T : class
    {
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(path)); }
        catch (JsonException ex) { throw new InvalidDataException(L("An RHI Enhanced settings file is invalid."), ex); }
    }

    internal static void SaveEnhancedSettings<T>(string path, T settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        AeonInstallation.WriteAtomically(path, JsonSerializer.SerializeToUtf8Bytes(settings));
    }

    private static bool InsideEnhancedRoot(string root, string executable) =>
        executable.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    internal static GraphicsApi ParseEnhancedApi(GraphicsApiType api) =>
        Enum.TryParse<GraphicsApi>(api.ToString(), out var found) ? found : GraphicsApi.Unknown;

    private static GraphicsHardware ReadEnhancedHardware()
    {
        var (d3d12, shaderModel) = WindowsGraphics.CheckDefaultDirect3D12Adapter();
        var adapters = GpuInfoService.GetNvidiaAdapters();
        var nvidia = adapters.OrderByDescending(g => g.Family).FirstOrDefault();
        var tier = nvidia?.Family switch
        {
            GpuFamily.Rtx20 => RtxGeneration.Rtx20,
            GpuFamily.Rtx30 => RtxGeneration.Rtx30,
            GpuFamily.Rtx40 => RtxGeneration.Rtx40,
            GpuFamily.Rtx50 => RtxGeneration.Rtx50,
            GpuFamily.Newer => RtxGeneration.Newer,
            _ => RtxGeneration.Unknown,
        };
        return new(d3d12, shaderModel, tier, nvidia?.DriverVersion,
            RuntimeInformation.OSArchitecture == Architecture.X64, MultipleAdapters: adapters.Count > 1);
    }

    internal static string EnhancedBlockText(ReconstructionBlock block) => block switch
    {
        ReconstructionBlock.ProtectedGame => L("RHI detected anti-cheat protection. Experimental installation is blocked."),
        ReconstructionBlock.OfflineConfirmation => L("Confirm this game is unprotected and will be played offline."),
        ReconstructionBlock.UnsupportedArchitecture => L("AeonSR needs an x86 or x64 game on x64 Windows."),
        ReconstructionBlock.UnsupportedApi => L("Set a supported rendering API in Game Settings."),
        ReconstructionBlock.AddonReShadeRequired => L("Install matching ReShade with add-on support beside the game executable or select RHI's Vulkan layer."),
        ReconstructionBlock.Direct3D12Required => L("AeonSR needs a Direct3D 12-capable GPU even when the game uses another API."),
        ReconstructionBlock.ShaderModelRequired => L("XeSS requires Direct3D 12 Shader Model 6.4 or newer."),
        ReconstructionBlock.RtxRequired => L("No compatible NVIDIA RTX GPU was detected."),
        ReconstructionBlock.DriverUnknown => L("RHI could not read the NVIDIA driver version."),
        ReconstructionBlock.NeuralRuntimeRequired => L("Neural Rendering requires an RTX 50-series or newer GPU and a separately obtained, compatible 64-bit runtime."),
        ReconstructionBlock.GameRenderScaleUnsupported => L("Game render scale requires a compatible DirectX 10 or 11 game and a reduced-resolution quality mode."),
        ReconstructionBlock.ConflictingPresentation => L("A conflicting presentation component or custom ReShade add-on path was detected."),
        ReconstructionBlock.NativeIntegrationUnavailable => L("RHI could not identify a native reconstruction integration. Check the game's graphics settings."),
        ReconstructionBlock.AioRequiresPrivateNeuralRuntime => L("DLSS5 ReShade AIO v2.2.4 requires the private Neural Rendering runtime even with Neural Rendering off."),
        _ => throw new ArgumentOutOfRangeException(nameof(block)),
    };
}
