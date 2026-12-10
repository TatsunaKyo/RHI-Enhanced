using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using Microsoft.Win32;
using RenoDXCommander.Enhanced;

namespace RhiEnhanced.Tool;

internal sealed record GameProfile(
    string? GameName,
    string? Executable,
    string? GameRoot = null,
    GraphicsApi Api = GraphicsApi.Unknown,
    bool OfflineUnprotected = false,
    bool ReShadeWithAddons = false,
    bool NativeReconstruction = false,
    bool NativeDlssFrameGeneration = false,
    ReconstructionSettings? Reconstruction = null,
    DisplayTiming? Display = null,
    FrameSelection? Frame = null,
    FrameMeasurements? Measurements = null);

[SupportedOSPlatform("windows")]
internal sealed record WindowsGame(
    string Executable, GameCapabilities Capabilities, AeonInstallation Installation,
    InstallationStatus Status, bool CompetingFrameComponents)
{
    public FramePlan Plan(GameProfile profile)
    {
        var settings = profile.Frame ?? new FrameSelection();
        var display = profile.Display ?? throw new InvalidDataException("Set display timing in the profile.");
        bool installed = Status == InstallationStatus.Installed;
        var active = (settings.ActiveGenerators ?? []).ToList();
        if (installed && AeonConfig.IsEnabled(Installation.ReadConfig(), "FrameGeneration"))
            active.Add(FrameGenerator.AeonSr);
        using var drivers = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers");
        bool? hags = drivers?.GetValue("HwSchMode") switch { 2 => true, 1 => false, _ => null };
        var facts = new FrameEnvironment(Capabilities.Api, Capabilities.Hardware.Rtx, installed,
            profile.NativeDlssFrameGeneration,
            Capabilities.Protected, hags, CompetingFrameComponents || Capabilities.ConflictingPresentation);
        return FramePolicy.Recommend(display, settings with { ActiveGenerators = active }, facts, profile.Measurements);
    }

    public static WindowsGame Inspect(GameProfile profile)
    {
        if (string.IsNullOrWhiteSpace(profile.GameName))
            throw new InvalidDataException("Set GameName to the game's full name.");
        string executable = ResolveExecutable(profile, requirePresent: true);
        string directory = Path.GetDirectoryName(executable)!;
        string root = profile.GameRoot == null ? directory : Path.GetFullPath(profile.GameRoot);
        string relative = Path.GetRelativePath(root, executable);
        if (Path.IsPathRooted(relative) || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            !Directory.Exists(root))
            throw new InvalidDataException("GameRoot must be a parent of the executable.");
        var architecture = WindowsGraphics.ReadArchitecture(executable);
        var hardware = ReadHardware();
        bool protectedGame = ListedAsProtected(profile.GameName, Path.GetFileNameWithoutExtension(executable)) ||
            GameSafety.HasProtectionMarkers(root) || (root != directory && GameSafety.HasProtectionMarkers(directory));
        var proxy = profile.Api switch
        {
            GraphicsApi.DirectX9 => "d3d9.dll",
            GraphicsApi.DirectX10 or GraphicsApi.DirectX11 or GraphicsApi.DirectX12 => "dxgi.dll",
            GraphicsApi.OpenGL => "opengl32.dll",
            _ => null,
        };
        bool confirmedReShade = profile.ReShadeWithAddons;
        if (profile.Api == GraphicsApi.Vulkan)
            confirmedReShade &= HasVulkanReShade(architecture) && File.Exists(Path.Combine(directory, "ReShade.ini"));
        else if (proxy != null)
            confirmedReShade &= IsReShadeBinary(Path.Combine(directory, proxy), architecture);
        else
            confirmedReShade = false;

        bool conflicting = !GameSafety.UsesLocalReShadeAddons(Path.Combine(directory, "ReShade.ini")) ||
            (proxy != null && !GameSafety.UsesLocalReShadeAddons(Path.Combine(directory, Path.ChangeExtension(proxy, ".ini")))) ||
            (profile.Api == GraphicsApi.Vulkan && File.Exists(Path.Combine(directory, "dxgi.dll"))) ||
            Directory.EnumerateFiles(directory, "standalone-dlssnr.addon*").Any();
        bool competingFrameComponents = Directory.EnumerateFileSystemEntries(directory).Select(Path.GetFileName)
            .Any(name => name != null && (
                name.StartsWith("HSF.", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("FrameWarp.", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("OptiScaler", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("RTXEncore", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Rtx40Mfg", StringComparison.OrdinalIgnoreCase)));

        var caps = new GameCapabilities(profile.Api, architecture, hardware, confirmedReShade,
            protectedGame, profile.OfflineUnprotected, profile.NativeReconstruction,
            WindowsGraphics.ReadArchitecture(Path.Combine(directory, "runtime", "nvngx_dlssnr.dll")) == ExecutableArchitecture.X64,
            conflicting);
        var installation = new AeonInstallation(directory);
        return new WindowsGame(executable, caps, installation, installation.GetStatus(), competingFrameComponents);
    }

    public static string ResolveExecutable(GameProfile profile, bool requirePresent)
    {
        if (string.IsNullOrWhiteSpace(profile.Executable) || !Path.IsPathFullyQualified(profile.Executable) ||
            !profile.Executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            (requirePresent && !File.Exists(profile.Executable)))
            throw new InvalidDataException("Set Executable to the absolute path to the real game executable.");
        return Path.GetFullPath(profile.Executable);
    }

    private static bool IsReShadeBinary(string file, ExecutableArchitecture architecture)
    {
        if (architecture is not (ExecutableArchitecture.X64 or ExecutableArchitecture.X86) ||
            WindowsGraphics.ReadArchitecture(file) != architecture)
            return false;
        var info = FileVersionInfo.GetVersionInfo(file);
        return info.ProductName?.Contains("ReShade", StringComparison.OrdinalIgnoreCase) == true ||
            info.FileDescription?.Contains("ReShade", StringComparison.OrdinalIgnoreCase) == true;
    }

    private static bool HasVulkanReShade(ExecutableArchitecture architecture)
    {
        var view = architecture == ExecutableArchitecture.X86 ? RegistryView.Registry32 : RegistryView.Registry64;
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        {
            using var registry = RegistryKey.OpenBaseKey(hive, view);
            using var layers = registry.OpenSubKey(@"SOFTWARE\Khronos\Vulkan\ImplicitLayers");
            if (layers == null) continue;
            foreach (var layer in layers.GetValueNames())
            {
                if (!Path.GetFileName(layer).Contains("ReShade", StringComparison.OrdinalIgnoreCase) ||
                    layers.GetValue(layer) is not 0 || !Path.IsPathFullyQualified(layer) || !File.Exists(layer))
                    continue;

                using var document = JsonDocument.Parse(File.ReadAllBytes(layer));
                if (!document.RootElement.TryGetProperty("layer", out var info) ||
                    !info.TryGetProperty("library_path", out var path) || path.GetString() is not { } library)
                    continue;
                if (IsReShadeBinary(Path.Combine(Path.GetDirectoryName(layer)!, library), architecture)) return true;
            }
        }
        return false;
    }

    private static bool ListedAsProtected(string name, string executable)
    {
        using var manifest = typeof(WindowsGame).Assembly.GetManifestResourceStream("RHI.Enhanced.UpstreamManifest")
            ?? throw new InvalidOperationException("The bundled RHI protection list is missing.");
        using var document = JsonDocument.Parse(manifest);
        return document.RootElement.GetProperty("dxvkBlacklist").EnumerateArray().Any(n =>
            string.Equals(n.GetString(), name, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(n.GetString(), executable, StringComparison.OrdinalIgnoreCase));
    }

    private static GraphicsHardware ReadHardware()
    {
        var (d3d12, shaderModel) = WindowsGraphics.CheckDefaultDirect3D12Adapter();
        RtxGeneration best = RtxGeneration.Unknown;
        string? driver = null;
        int count = 0;
        try
        {
            using var search = new ManagementObjectSearcher("SELECT Name, AdapterCompatibility, DriverVersion FROM Win32_VideoController");
            using var adapters = search.Get();
            foreach (var adapter in adapters)
            {
                using (adapter)
                {
                    count++;
                    if (adapter["AdapterCompatibility"] is not string vendor ||
                        !vendor.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
                        adapter["Name"] is not string name) continue;
                    var generation = WindowsGraphics.NvidiaGeneration(name);
                    if (generation <= best) continue;
                    best = generation;
                    driver = adapter["DriverVersion"] as string;
                }
            }
        }
        catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Windows did not report graphics driver details.");
        }
        return new(d3d12, shaderModel, best, driver, RuntimeInformation.OSArchitecture == Architecture.X64, count > 1);
    }
}
