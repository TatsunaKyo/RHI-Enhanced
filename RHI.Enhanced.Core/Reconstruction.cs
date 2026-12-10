namespace RenoDXCommander.Enhanced;

public enum ReconstructionBackend { Native, AeonSr, Dlss5Aio }
public enum ReconstructionAlgorithm { Dlss, Fsr, XeSs }
public enum QualityMode { Native, UltraQuality, Quality, Balanced, Performance, UltraPerformance }
public enum GraphicsApi { Unknown, DirectX9, DirectX10, DirectX11, DirectX12, Vulkan, OpenGL }
public enum ExecutableArchitecture { Unknown, X86, X64, Arm64 }
public enum RtxGeneration { Unknown, Rtx20, Rtx30, Rtx40, Rtx50, Newer }
public enum WorkloadEffect { NativeIntegration, NativeResolutionAa, PostProcessing, GameRenderScale }
public enum DlssPreset { Default = 0, J = 10, K = 11, L = 12, M = 13 }

public sealed record GraphicsHardware(
    bool? Direct3D12,
    int? ShaderModel,
    RtxGeneration Rtx,
    string? DriverVersion,
    bool X64Windows,
    bool MultipleAdapters = false);

public sealed record ReconstructionSettings(
    ReconstructionAlgorithm Algorithm = ReconstructionAlgorithm.Fsr,
    QualityMode Quality = QualityMode.Native,
    DlssPreset Preset = DlssPreset.Default,
    double Sharpness = 0.25,
    bool Jitter = true,
    bool KeepInterface = true,
    bool UseGameRenderScale = false,
    bool NeuralRendering = false);

public sealed record GameCapabilities(
    GraphicsApi Api,
    ExecutableArchitecture Architecture,
    GraphicsHardware Hardware,
    bool AddonReShade,
    bool Protected,
    bool OfflineConfirmed,
    bool NativeReconstructionAvailable,
    bool LocalNeuralRuntime,
    bool ConflictingPresentation = false);

public enum ReconstructionBlock
{
    ProtectedGame, OfflineConfirmation, UnsupportedArchitecture, UnsupportedApi,
    AddonReShadeRequired, Direct3D12Required, ShaderModelRequired, RtxRequired,
    DriverUnknown, NeuralRuntimeRequired, GameRenderScaleUnsupported,
    ConflictingPresentation, NativeIntegrationUnavailable, AioRequiresPrivateNeuralRuntime,
}

public sealed record ReconstructionAvailability(WorkloadEffect Effect, IReadOnlyList<ReconstructionBlock> Blocks)
{
    public bool CanApply => Blocks.Count == 0;
}

public static class Reconstruction
{
    public static ReconstructionBackend Recommend(GameCapabilities game) => game.NativeReconstructionAvailable
        ? ReconstructionBackend.Native : ReconstructionBackend.AeonSr;

    public static ReconstructionAlgorithm RecommendedAlgorithm(GraphicsHardware hardware) =>
        hardware.Rtx != RtxGeneration.Unknown && hardware.DriverVersion != null
            ? ReconstructionAlgorithm.Dlss : ReconstructionAlgorithm.Fsr;

    public static ReconstructionAvailability Check(
        GameCapabilities game, ReconstructionBackend backend, ReconstructionSettings settings)
    {
        Validate(settings);
        if (backend == ReconstructionBackend.Native)
            return new(WorkloadEffect.NativeIntegration,
                game.NativeReconstructionAvailable ? [] : [ReconstructionBlock.NativeIntegrationUnavailable]);

        var blocks = new List<ReconstructionBlock>();
        if (game.Protected) blocks.Add(ReconstructionBlock.ProtectedGame);
        if (!game.OfflineConfirmed) blocks.Add(ReconstructionBlock.OfflineConfirmation);
        if (!game.Hardware.X64Windows || game.Architecture is not (ExecutableArchitecture.X86 or ExecutableArchitecture.X64))
            blocks.Add(ReconstructionBlock.UnsupportedArchitecture);
        if (game.Api == GraphicsApi.Unknown || !Enum.IsDefined(game.Api))
            blocks.Add(ReconstructionBlock.UnsupportedApi);
        if (!game.AddonReShade) blocks.Add(ReconstructionBlock.AddonReShadeRequired);
        if (game.ConflictingPresentation) blocks.Add(ReconstructionBlock.ConflictingPresentation);
        if (backend == ReconstructionBackend.Dlss5Aio)
        {
            blocks.Add(ReconstructionBlock.AioRequiresPrivateNeuralRuntime);
            return new(WorkloadEffect.PostProcessing, blocks);
        }
        if (backend != ReconstructionBackend.AeonSr)
            throw new ArgumentOutOfRangeException(nameof(backend));

        if (game.Hardware.Direct3D12 == false)
            blocks.Add(ReconstructionBlock.Direct3D12Required);
        if (settings.Algorithm == ReconstructionAlgorithm.XeSs && game.Hardware.ShaderModel is < 64)
            blocks.Add(ReconstructionBlock.ShaderModelRequired);
        if (settings.Algorithm == ReconstructionAlgorithm.Dlss || settings.NeuralRendering)
        {
            if (game.Hardware.Rtx == RtxGeneration.Unknown) blocks.Add(ReconstructionBlock.RtxRequired);
            if (!Version.TryParse(game.Hardware.DriverVersion, out _)) blocks.Add(ReconstructionBlock.DriverUnknown);
        }
        if (settings.NeuralRendering && (!game.LocalNeuralRuntime ||
            game.Hardware.Rtx is not (RtxGeneration.Rtx50 or RtxGeneration.Newer)))
            blocks.Add(ReconstructionBlock.NeuralRuntimeRequired);
        if (settings.UseGameRenderScale && (game.Api is not (GraphicsApi.DirectX10 or GraphicsApi.DirectX11)
            || settings.Quality == QualityMode.Native))
            blocks.Add(ReconstructionBlock.GameRenderScaleUnsupported);

        var effect = settings.Quality == QualityMode.Native ? WorkloadEffect.NativeResolutionAa
            : settings.UseGameRenderScale ? WorkloadEffect.GameRenderScale : WorkloadEffect.PostProcessing;
        return new(effect, blocks);
    }

    public static void Validate(ReconstructionSettings settings)
    {
        if (!Enum.IsDefined(settings.Algorithm) || !Enum.IsDefined(settings.Quality) ||
            !Enum.IsDefined(settings.Preset) || !double.IsFinite(settings.Sharpness) ||
            settings.Sharpness is < 0 or > 3)
            throw new ArgumentException("Invalid AeonSR algorithm, quality, preset, or sharpness.", nameof(settings));
    }
}
