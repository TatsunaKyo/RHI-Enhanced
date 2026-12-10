using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;

namespace RenoDXCommander.Enhanced;

public static class WindowsGraphics
{
    // Desktop and laptop GeForce: "RTX 4070", "RTX 4070 Laptop GPU", "RTX 5090 D", "RTX 3050 Ti"
    private static readonly Regex GeForceNumber = new(@"\bRTX\s*(\d{2})(\d{2})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// The generation for a card name from Windows. Workstation names say their architecture
    /// ("RTX 6000 Ada Generation", "RTX PRO 6000 Blackwell", "RTX A4000" = Ampere, "Quadro RTX 5000" /
    /// "TITAN RTX" = Turing), GeForce names their series number.
    /// </summary>
    public static RtxGeneration NvidiaGeneration(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return RtxGeneration.Unknown;
        var n = name.Trim();
        bool Has(string s) => n.Contains(s, StringComparison.OrdinalIgnoreCase);

        if (!Has("RTX")) return RtxGeneration.Unknown;              // GTX, MX, older Quadro, other brands
        if (Has("Blackwell")) return RtxGeneration.Rtx50;
        if (Has(" Ada")) return RtxGeneration.Rtx40;               // "RTX 2000 Ada Generation"
        if (Regex.IsMatch(n, @"\bRTX\s*A\d{3,4}\b", RegexOptions.IgnoreCase)) return RtxGeneration.Rtx30; // Ampere workstation
        if (Has("Quadro RTX") || Has("TITAN RTX")) return RtxGeneration.Rtx20;

        var m = GeForceNumber.Match(n);
        if (!m.Success) return RtxGeneration.Unknown;
        return int.Parse(m.Groups[1].Value) switch
        {
            20 => RtxGeneration.Rtx20,
            30 => RtxGeneration.Rtx30,
            40 => RtxGeneration.Rtx40,
            50 => RtxGeneration.Rtx50,
            > 50 and < 100 => RtxGeneration.Newer,
            _ => RtxGeneration.Unknown,
        };
    }

    public static ExecutableArchitecture ReadArchitecture(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var pe = new PEReader(stream);
            if (pe.PEHeaders.PEHeader == null) return ExecutableArchitecture.Unknown;
            return pe.PEHeaders.CoffHeader.Machine switch
            {
                Machine.I386 => ExecutableArchitecture.X86,
                Machine.Amd64 => ExecutableArchitecture.X64,
                Machine.Arm64 => ExecutableArchitecture.Arm64,
                _ => ExecutableArchitecture.Unknown,
            };
        }
        catch (Exception ex) when (ex is IOException or BadImageFormatException or UnauthorizedAccessException)
        {
            return ExecutableArchitecture.Unknown;
        }
    }

    [SupportedOSPlatform("windows")]
    public static (bool? Available, int? ShaderModel) CheckDefaultDirect3D12Adapter()
    {
        var id = new Guid("189819f1-1db6-4b57-be54-1821339b85f7"); // ID3D12Device
        try
        {
            if (D3D12CreateDevice(IntPtr.Zero, 0xB000, ref id, out var device) < 0 || device == IntPtr.Zero)
                return (false, null);

            try
            {
                var vtable = Marshal.ReadIntPtr(device);
                var check = Marshal.GetDelegateForFunctionPointer<CheckFeatureSupport>(
                    Marshal.ReadIntPtr(vtable, 13 * IntPtr.Size));
                foreach (var requested in new[] { 0x66, 0x64, 0x60, 0x51 })
                {
                    uint supported = (uint)requested;
                    if (check(device, 7, ref supported, sizeof(uint)) >= 0)
                        return (true, (int)(supported >> 4) * 10 + (int)(supported & 0xF));
                }
                return (true, null);
            }
            finally
            {
                Marshal.Release(device);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return (false, null);
        }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("d3d12.dll", ExactSpelling = true)]
    private static extern int D3D12CreateDevice(IntPtr adapter, uint minimumFeatureLevel, ref Guid iid, out IntPtr device);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CheckFeatureSupport(IntPtr self, uint feature, ref uint data, uint dataSize);
}
