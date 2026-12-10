using System.Globalization;
using System.Text;

namespace RenoDXCommander.Enhanced;

public static class AeonConfig
{
    public const string FileName = "AeonSR.ini";
    private const int MaxConfigSize = 1024 * 1024;

    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static string? ReadFile(string path)
    {
        if (!File.Exists(path)) return null;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaxConfigSize)
            throw new InvalidDataException("AeonSR.ini exceeds the supported size.");
        using var reader = new StreamReader(stream, Utf8, detectEncodingFromByteOrderMarks: false);
        return reader.ReadToEnd();
    }

    public static string WriteReconstruction(string? current, ReconstructionSettings settings, bool firstInstall)
    {
        Reconstruction.Validate(settings);
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Enabled"] = "1",
            ["Upscaler"] = Number((int)settings.Algorithm),
            ["UpscaleMode"] = Number((int)settings.Quality),
            ["RenderPreset"] = Number((int)settings.Preset),
            ["Sharpness"] = settings.Sharpness.ToString("0.###", CultureInfo.InvariantCulture),
            ["SpatialJitter"] = Flag(settings.Jitter),
            ["KeepInterface"] = Flag(settings.KeepInterface),
            ["GameRenderScale"] = Flag(settings.UseGameRenderScale),
            ["NeuralRender"] = Flag(settings.NeuralRendering),
            ["OptiScalerUpscale"] = "0",
        };
        if (firstInstall)
        {
            values["FrameGeneration"] = "0";
            values["FrameGenerationLimit"] = "0";
            values["PaceToDisplay"] = "0";
            values["LowLatency"] = "0";
        }
        return Merge(current, values, ["Backend"]);
    }

    public static bool IsEnabled(string? current, string key) => ReadValue(current, key) is "1" or "true";

    public static string? ReadValue(string? current, string key)
    {
        string? value = null;
        foreach (var line in Lines(current))
        {
            var separator = line.IndexOf('=');
            if (separator > 0 && line.AsSpan(0, separator).SequenceEqual(key))
                value = line[(separator + 1)..];
        }
        return value;
    }

    // v1.4.0 reads exact, case-sensitive keys throughout this file. Update the keys we own
    // and leave all other entries available to the overlay.
    internal static string Merge(string? current, Dictionary<string, string> values, string[]? aliases = null)
    {
        var builder = new StringBuilder();
        var written = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in Lines(current ?? "[AeonSR]"))
        {
            var separator = line.IndexOf('=');
            var key = separator < 0 ? "" : line[..separator];
            if (aliases?.Contains(key, StringComparer.Ordinal) == true) continue;
            if (values.TryGetValue(key, out var value))
            {
                if (written.Add(key)) builder.Append(key).Append('=').Append(value).Append('\n');
            }
            else
            {
                builder.Append(line).Append('\n');
            }
        }
        foreach (var (key, value) in values)
            if (written.Add(key)) builder.Append(key).Append('=').Append(value).Append('\n');
        return builder.ToString();
    }

    private static IEnumerable<string> Lines(string? text)
    {
        using var reader = new StringReader((text ?? "").TrimStart('\uFEFF'));
        while (reader.ReadLine() is { } line) yield return line;
    }

    internal static string Flag(bool value) => value ? "1" : "0";
    internal static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
