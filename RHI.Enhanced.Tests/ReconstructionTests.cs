using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using RenoDXCommander.Enhanced;
using Xunit;

namespace RHI.Enhanced.Tests;

public sealed class ReconstructionTests
{
    internal static readonly GameCapabilities Supported = new(GraphicsApi.DirectX11, ExecutableArchitecture.X64,
        new GraphicsHardware(true, 66, RtxGeneration.Rtx40, "32.0.15.9100", true),
        AddonReShade: true, Protected: false, OfflineConfirmed: true, NativeReconstructionAvailable: true,
        LocalNeuralRuntime: false);

    [Fact]
    public void NativeIsPreferredButAeonCanBeSelectedExplicitly()
    {
        Assert.Equal(ReconstructionBackend.Native, Reconstruction.Recommend(Supported));
        Assert.Equal(ReconstructionBackend.AeonSr,
            Reconstruction.Recommend(Supported with { NativeReconstructionAvailable = false }));
        Assert.True(Reconstruction.Check(Supported, ReconstructionBackend.AeonSr,
            new(ReconstructionAlgorithm.Dlss)).CanApply);
    }

    [Theory]
    [InlineData(GraphicsApi.DirectX9)]
    [InlineData(GraphicsApi.DirectX10)]
    [InlineData(GraphicsApi.DirectX11)]
    [InlineData(GraphicsApi.DirectX12)]
    [InlineData(GraphicsApi.Vulkan)]
    [InlineData(GraphicsApi.OpenGL)]
    public void KnownApiSupportsThePackagedX86Host(GraphicsApi api)
    {
        var result = Reconstruction.Check(Supported with { Api = api, Architecture = ExecutableArchitecture.X86 },
            ReconstructionBackend.AeonSr, new(ReconstructionAlgorithm.Fsr));
        Assert.True(result.CanApply);
        Assert.Equal(WorkloadEffect.NativeResolutionAa, result.Effect);
    }

    [Fact]
    public void RequiresKnownOfflineArchitectureAndAddonSupport()
    {
        var result = Reconstruction.Check(Supported with
        {
            Protected = true, OfflineConfirmed = false, Architecture = ExecutableArchitecture.Arm64,
            Api = GraphicsApi.Unknown, AddonReShade = false, ConflictingPresentation = true,
        }, ReconstructionBackend.AeonSr, new());
        Assert.Contains(ReconstructionBlock.ProtectedGame, result.Blocks);
        Assert.Contains(ReconstructionBlock.OfflineConfirmation, result.Blocks);
        Assert.Contains(ReconstructionBlock.UnsupportedArchitecture, result.Blocks);
        Assert.Contains(ReconstructionBlock.UnsupportedApi, result.Blocks);
        Assert.Contains(ReconstructionBlock.AddonReShadeRequired, result.Blocks);
        Assert.Contains(ReconstructionBlock.ConflictingPresentation, result.Blocks);
    }

    [Fact]
    public void PreventsUnsupportedHardwareAndAioPrivateDependency()
    {
        var unsupported = Supported with { Hardware = new(false, 60, RtxGeneration.Unknown, null, true) };
        var dlss = Reconstruction.Check(unsupported, ReconstructionBackend.AeonSr, new(ReconstructionAlgorithm.Dlss));
        Assert.Contains(ReconstructionBlock.Direct3D12Required, dlss.Blocks);
        Assert.Contains(ReconstructionBlock.RtxRequired, dlss.Blocks);
        Assert.Contains(ReconstructionBlock.DriverUnknown, dlss.Blocks);
        var xess = Reconstruction.Check(unsupported, ReconstructionBackend.AeonSr, new(ReconstructionAlgorithm.XeSs));
        Assert.Contains(ReconstructionBlock.ShaderModelRequired, xess.Blocks);
        Assert.Contains(ReconstructionBlock.AioRequiresPrivateNeuralRuntime,
            Reconstruction.Check(Supported, ReconstructionBackend.Dlss5Aio, new()).Blocks);
    }

    [Fact]
    public void NeuralRuntimeIsOptionalForDlssAndQualityDoesNotImplyGameScaling()
    {
        var quality = new ReconstructionSettings(ReconstructionAlgorithm.Dlss, QualityMode.Quality);
        var post = Reconstruction.Check(Supported, ReconstructionBackend.AeonSr, quality);
        Assert.True(post.CanApply);
        Assert.Equal(WorkloadEffect.PostProcessing, post.Effect);
        var scaled = Reconstruction.Check(Supported, ReconstructionBackend.AeonSr, quality with { UseGameRenderScale = true });
        Assert.True(scaled.CanApply);
        Assert.Equal(WorkloadEffect.GameRenderScale, scaled.Effect);
        Assert.Contains(ReconstructionBlock.GameRenderScaleUnsupported,
            Reconstruction.Check(Supported with { Api = GraphicsApi.Vulkan }, ReconstructionBackend.AeonSr,
                quality with { UseGameRenderScale = true }).Blocks);
        Assert.Contains(ReconstructionBlock.NeuralRuntimeRequired,
            Reconstruction.Check(Supported, ReconstructionBackend.AeonSr, quality with { NeuralRendering = true }).Blocks);
    }

    [Fact]
    public void IniUsesPinnedValuesAndKeepsOverlaySettings()
    {
        const string input = "[AeonSR]\r\n; keep this\r\nBackend=2\r\nUpscaler=1\r\nUpscaler=2\r\nFrameGeneration=1\r\nShowOsd=1\r\n";
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var chosen = new ReconstructionSettings(ReconstructionAlgorithm.Dlss, QualityMode.Balanced,
                DlssPreset.K, Sharpness: 0.75, Jitter: false);
            var ini = AeonConfig.WriteReconstruction(input, chosen, true);
            Assert.Contains("Upscaler=0\n", ini);
            Assert.DoesNotContain("Backend=", ini);
            Assert.Equal(1, ini.Split('\n').Count(l => l.StartsWith("Upscaler=")));
            Assert.Contains("UpscaleMode=3\n", ini);
            Assert.Contains("RenderPreset=11\n", ini);
            Assert.Contains("Sharpness=0.75\n", ini);
            Assert.Contains("SpatialJitter=0\n", ini);
            Assert.Contains("NeuralRender=0\n", ini);
            Assert.Contains("FrameGeneration=0\n", ini);
            Assert.Contains("ShowOsd=1\n", ini);
            Assert.True(AeonConfig.IsEnabled(AeonConfig.WriteReconstruction(input, chosen, false), "FrameGeneration"));
            Assert.Equal(chosen, JsonSerializer.Deserialize<ReconstructionSettings>(JsonSerializer.Serialize(chosen)));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Theory]
    [InlineData("NVIDIA GeForce RTX 4070 Laptop GPU", RtxGeneration.Rtx40)]
    [InlineData("NVIDIA RTX PRO 6000 Blackwell", RtxGeneration.Rtx50)]
    [InlineData("NVIDIA RTX A4000", RtxGeneration.Rtx30)]
    [InlineData("NVIDIA Quadro RTX 4000", RtxGeneration.Rtx20)]
    [InlineData("NVIDIA GeForce GTX 1080 Ti", RtxGeneration.Unknown)]
    [InlineData("AMD Radeon RX 9070 XT", RtxGeneration.Unknown)]
    public void ClassifiesDirectlyFromTheAdapterName(string name, RtxGeneration generation) =>
        Assert.Equal(generation, WindowsGraphics.NvidiaGeneration(name));

    [Fact]
    public void PeAndProtectionDetectionRejectUnknownInput()
    {
        using var root = new TestFolder();
        var exe = Path.Combine(root.Path, "dummy.exe");
        File.WriteAllText(exe, "not a PE file");
        Assert.Equal(ExecutableArchitecture.Unknown, WindowsGraphics.ReadArchitecture(exe));
        Assert.False(GameSafety.HasProtectionMarkers(root.Path));
        string marker = Path.Combine(root.Path, "Tools", "EasyAntiCheat");
        Directory.CreateDirectory(marker);
        Assert.True(GameSafety.HasProtectionMarkers(root.Path));
        var ini = Path.Combine(root.Path, "ReShade.ini");
        File.WriteAllText(ini, "[ADDON]\nAddonPath=shared-addons\n");
        Assert.False(GameSafety.UsesLocalReShadeAddons(ini));
    }
}

public sealed class AeonInstallationTests
{
    [Fact]
    public void InstallConfigureSuspendRestoreAndRollback()
    {
        using var root = new TestFolder();
        using var zip = FakeArchive();
        string ini = Path.Combine(root.Path, AeonConfig.FileName);
        byte[] original = Encoding.UTF8.GetBytes("[AeonSR]\r\nShowOsd=1\r\n");
        File.WriteAllBytes(ini, original);
        var install = new AeonInstallation(root.Path);
        var settings = new ReconstructionSettings(ReconstructionAlgorithm.Dlss);
        var capabilities = ReconstructionTests.Supported;

        Assert.Equal(InstallationStatus.Absent, install.GetStatus());
        install.InstallVerified(zip, capabilities.Architecture, settings, true);
        Assert.Equal(InstallationStatus.Installed, install.GetStatus());
        Assert.True(AeonConfig.IsEnabled(install.ReadConfig(), "ShowOsd"));
        install.Configure(capabilities, settings with { Quality = QualityMode.Quality });
        Assert.Equal("2", AeonConfig.ReadValue(install.ReadConfig(), "UpscaleMode"));

        install.SetSuspended(true);
        Assert.Equal(InstallationStatus.Suspended, install.GetStatus());
        Assert.False(File.Exists(Path.Combine(root.Path, "AeonSR.addon64")));
        Assert.Throws<InvalidOperationException>(() => install.SetSuspended(false, capabilities with { Protected = true }));
        install.SetSuspended(false, capabilities);
        Assert.Equal(InstallationStatus.Installed, install.GetStatus());
        File.WriteAllText(Path.Combine(root.Path, "game.cfg"), "keep");
        install.Rollback(onlyIfInstalledByTune: true);

        Assert.Equal(InstallationStatus.Absent, install.GetStatus());
        Assert.Equal(original, File.ReadAllBytes(ini));
        Assert.Equal("keep", File.ReadAllText(Path.Combine(root.Path, "game.cfg")));
        Assert.True(File.Exists(Path.Combine(root.Path, ".rhi-enhanced", "aeonsr.previous.ini")));
        Assert.False(File.Exists(Path.Combine(root.Path, "runtime", "nvngx_dlss.dll")));
    }

    [Fact]
    public void MissingAssetDoesNotCreateAnInstall()
    {
        using var root = new TestFolder();
        var install = new AeonInstallation(root.Path);
        using var badZip = FakeArchive("runtime/libxess.dll");
        Assert.Throws<InvalidDataException>(() => install.InstallVerified(badZip, ExecutableArchitecture.X64, new()));
        Assert.Equal(InstallationStatus.Absent, install.GetStatus());
        Assert.False(File.Exists(Path.Combine(root.Path, AeonConfig.FileName)));
    }

    [Fact]
    public void ForeignFilesAreNeverOverwrittenOrRemoved()
    {
        using var root = new TestFolder();
        var install = new AeonInstallation(root.Path);
        string file = Path.Combine(root.Path, "AeonSR.addon64");
        File.WriteAllText(file, "foreign add-on");
        using var zip = FakeArchive();
        Assert.Throws<IOException>(() => install.InstallVerified(zip, ExecutableArchitecture.X64, new()));
        Assert.Equal("foreign add-on", File.ReadAllText(file));
        Assert.Equal(InstallationStatus.Absent, install.GetStatus());
        File.Delete(file);

        zip.Position = 0;
        install.InstallVerified(zip, ExecutableArchitecture.X64, new());
        install.Rollback(onlyIfInstalledByTune: true);
        Assert.Equal(InstallationStatus.Installed, install.GetStatus());

        File.WriteAllText(file, "changed");
        Assert.Throws<IOException>(() => install.Rollback());
        Assert.Equal("changed", File.ReadAllText(file));
        Assert.True(File.Exists(Path.Combine(root.Path, "runtime", "nvngx_dlss.dll")));
    }

    [Fact]
    public void ConfigurationAndRemovalRejectLinkedDestination()
    {
        if (OperatingSystem.IsWindows()) return; // Windows symlinks require developer mode or elevation.
        using var root = new TestFolder();
        using var outside = new TestFolder();
        Directory.CreateSymbolicLink(Path.Combine(root.Path, "runtime"), outside.Path);
        using var zip = FakeArchive();
        var install = new AeonInstallation(root.Path);
        Assert.Throws<IOException>(() => install.InstallVerified(zip, ExecutableArchitecture.X64, new()));
        Assert.Empty(Directory.GetFileSystemEntries(outside.Path));
    }

    [Fact]
    public void PinnedPackageRejectsWrongDigest()
    {
        using var root = new TestFolder();
        string archive = Path.Combine(root.Path, AeonRelease.FileName);
        using (var stream = File.Create(archive)) stream.SetLength(AeonRelease.Length);
        Assert.Throws<InvalidDataException>(() => AeonRelease.Verify(archive));
    }

    [Fact]
    public void X86InstallsOnlyItsAddonAndLeavesPreexistingDirectories()
    {
        using var root = new TestFolder();
        string licenses = Path.Combine(root.Path, "Licenses");
        Directory.CreateDirectory(licenses);
        var install = new AeonInstallation(root.Path);
        using var zip = FakeArchive(architecture: ExecutableArchitecture.X86);
        install.InstallVerified(zip, ExecutableArchitecture.X86, new());
        Assert.True(File.Exists(Path.Combine(root.Path, "AeonSR.addon32")));
        Assert.False(File.Exists(Path.Combine(root.Path, "AeonSR.addon64")));
        Assert.True(File.Exists(Path.Combine(root.Path, "AeonSRHost.exe")));
        install.Rollback();
        Assert.True(Directory.Exists(licenses));
        Assert.False(Directory.Exists(Path.Combine(root.Path, "runtime")));
    }

    [Fact]
    public void InterruptedReceiptCanResumeWithTheSameConfiguration()
    {
        using var root = new TestFolder();
        using var staging = new TestFolder();
        using var zip = FakeArchive();
        var paths = AeonRelease.Extract(zip, staging.Path, ExecutableArchitecture.X64);
        var settings = new ReconstructionSettings(Algorithm: ReconstructionAlgorithm.XeSs);
        string initial = AeonConfig.WriteReconstruction(null, settings, true);
        var configHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(initial)));
        var receipt = new AeonReceipt(AeonRelease.Version, ExecutableArchitecture.X64, paths, null, configHash);
        string privateDir = Path.Combine(root.Path, ".rhi-enhanced");
        Directory.CreateDirectory(privateDir);
        File.WriteAllText(Path.Combine(privateDir, "aeonsr.json"), JsonSerializer.Serialize(receipt));
        File.Copy(Path.Combine(staging.Path, "AeonSR.addonfx"), Path.Combine(root.Path, "AeonSR.addonfx"));

        var install = new AeonInstallation(root.Path);
        Assert.Equal(InstallationStatus.RecoveryRequired, install.GetStatus());
        zip.Position = 0;
        Assert.Throws<InvalidOperationException>(() => install.InstallVerified(zip, ExecutableArchitecture.X64, new()));
        Assert.False(File.Exists(Path.Combine(root.Path, "AeonSR.addon64")));
        zip.Position = 0;
        install.InstallVerified(zip, ExecutableArchitecture.X64, settings);
        Assert.Equal(InstallationStatus.Installed, install.GetStatus());
        Assert.Equal("2", AeonConfig.ReadValue(install.ReadConfig(), "Upscaler"));
        install.Rollback();
        Assert.Equal(InstallationStatus.Absent, install.GetStatus());
    }

    private static MemoryStream FakeArchive(string? omit = null, ExecutableArchitecture architecture = ExecutableArchitecture.X64)
    {
        var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var file in AeonRelease.PathsFor(architecture).Where(f => f != omit))
            {
                using var writer = new StreamWriter(zip.CreateEntry(file).Open());
                writer.Write(file);
            }
        buffer.Position = 0;
        return buffer;
    }
}

internal sealed class TestFolder : IDisposable
{
    internal string Path { get; } = Directory.CreateTempSubdirectory("rhi-enhanced-test-").FullName;

    public void Dispose() => Directory.Delete(Path, true);
}
