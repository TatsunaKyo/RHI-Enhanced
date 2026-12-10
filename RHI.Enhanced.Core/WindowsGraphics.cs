using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace RenoDXCommander.Enhanced;

public static class WindowsGraphics
{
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
