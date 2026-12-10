using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;

namespace RenoDXCommander.Enhanced;

public static class AeonRelease
{
    public const string Version = "v1.4.0";
    public const string FileName = "AeonSR-v1.4.0.zip";
    public const long Length = 161_190_987;
    public const string Hash = "C60BD3D6D7EA5117744FAEEF264C71C659BB39E34EA38A816BB4695E56089CBA";
    public const string Source = "https://github.com/BarbatosAWLS/AeonSR/releases/download/v1.4.0/" + FileName;

    private static readonly string[] SharedFiles =
    [
        "AeonSR.addonfx", "AeonSRHost.exe", "AeonSRPrebuild.exe",
        "Licenses/AeonSR_LICENSE.txt", "Licenses/AMD_FidelityFX_LICENSE.md",
        "Licenses/Intel_XeSS_LICENSE.txt", "Licenses/NVIDIA_DLSS_LICENSE.txt",
        "Licenses/THIRD-PARTY-NOTICES.md", "ngxshim/nvngx.dll", "runtime/D3D12Core.dll",
        "runtime/amd_fidelityfx_framegeneration_dx12.dll", "runtime/amd_fidelityfx_loader_dx12.dll",
        "runtime/amd_fidelityfx_upscaler_dx12.dll", "runtime/libxell.dll", "runtime/libxess.dll",
        "runtime/libxess_dx11.dll", "runtime/libxess_fg.dll", "runtime/nvngx_dlss.dll", "runtime/nvngx_dlssg.dll",
    ];

    public static string Addon(ExecutableArchitecture architecture) => architecture switch
    {
        ExecutableArchitecture.X86 => "AeonSR.addon32",
        ExecutableArchitecture.X64 => "AeonSR.addon64",
        _ => throw new ArgumentOutOfRangeException(nameof(architecture)),
    };

    internal static string[] PathsFor(ExecutableArchitecture architecture) => [.. SharedFiles, Addon(architecture)];

    public static void Verify(string archiveFile)
    {
        using var stream = OpenVerified(archiveFile);
    }

    internal static FileStream OpenVerified(string archiveFile)
    {
        var stream = File.Open(archiveFile, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (stream.Length != Length || FileHash(stream) != Hash)
                throw new InvalidDataException("AeonSR archive does not match the pinned official SHA-256 and length.");
            stream.Position = 0;
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    public static async Task<string> DownloadAsync(string cacheDirectory, IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(cacheDirectory);
        string cached = Path.Combine(cacheDirectory, FileName);
        if (File.Exists(cached))
        {
            try
            {
                Verify(cached);
                return cached;
            }
            catch (InvalidDataException)
            {
                // A failed verification can be repaired from the same official release.
            }
        }

        string temporary = cached + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            using var handler = new HttpClientHandler { AllowAutoRedirect = false };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(10) };
            using var response = await OpenDownloadAsync(client, cancellationToken).ConfigureAwait(false);
            if (response.Content.Headers.ContentLength is long length && length != Length)
                throw new InvalidDataException("The official download returned an unexpected length.");

            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            {
                var buffer = new byte[128 * 1024];
                long total = 0;
                long lastProgress = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) != 0)
                {
                    total += read;
                    if (total > Length) throw new InvalidDataException("The download exceeded the pinned asset size.");
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    if (total - lastProgress < 1024 * 1024) continue;
                    progress?.Report((double)total / Length);
                    lastProgress = total;
                }
            }

            Verify(temporary);
            File.Move(temporary, cached, overwrite: true);
            progress?.Report(1);
            return cached;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static async Task<HttpResponseMessage> OpenDownloadAsync(HttpClient client, CancellationToken token)
    {
        var uri = new Uri(Source);
        for (int hop = 0; hop < 5; hop++)
        {
            if (uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                uri.IdnHost is not ("github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                throw new HttpRequestException("The AeonSR release redirected to an unexpected download origin.");

            var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Redirect or
                HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            {
                using (response)
                {
                    uri = new Uri(uri, response.Headers.Location ??
                        throw new HttpRequestException("The release redirect did not specify a destination."));
                }
                continue;
            }

            if (response.IsSuccessStatusCode) return response;
            using (response) response.EnsureSuccessStatusCode();
        }
        throw new HttpRequestException("Too many redirects for the AeonSR release asset.");
    }

    internal static OwnedAsset[] Extract(Stream zip, string staging, ExecutableArchitecture architecture)
    {
        var paths = PathsFor(architecture);
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true);
        var entries = archive.Entries.ToDictionary(e => e.FullName, StringComparer.OrdinalIgnoreCase);
        var assets = new List<OwnedAsset>(paths.Length);

        foreach (var name in paths)
        {
            if (!entries.TryGetValue(name, out var entry) || entry.Length is <= 0 or > 192_000_000 ||
                ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                throw new InvalidDataException($"Missing or invalid AeonSR release entry: {name}");

            var destination = Path.Combine(staging, name);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination);
            assets.Add(new(name, FileHash(destination)));
        }
        return [.. assets];
    }

    internal static string FileHash(string file)
    {
        using var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        return FileHash(stream);
    }

    internal static string FileHash(Stream stream) => Convert.ToHexString(SHA256.HashData(stream));
}
