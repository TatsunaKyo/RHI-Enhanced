using System.Globalization;
using Microsoft.VisualBasic.FileIO;

namespace RenoDXCommander.Enhanced;

public sealed record CaptureSummary(
    string Application, string ProcessId, string SwapChain, int Rows,
    double? EstimatedRenderedFps, double? PresentedFps, double? DisplayedFps, int? IdentifiedGeneratedFrames,
    double? MeanFrameTimeMs, double? RenderedOnePercentLow, double? DisplayP95FrameTimeMs,
    double? GpuBusyMs, double? CpuBusyMs, double? ClickToPhotonMs, double? PcLatencyMs)
{
    public FrameMeasurements Measurements() => new(EstimatedRenderedFps, DisplayedFps, RenderedOnePercentLow,
        GpuBusyMs, CpuBusyMs, InputToPhotonMs: ClickToPhotonMs, RenderedFpsEstimated: EstimatedRenderedFps.HasValue);
}

public sealed record CaptureComparison(CaptureSummary Baseline, CaptureSummary Candidate)
{
    public double? EstimatedRenderedFpsChange => Candidate.EstimatedRenderedFps - Baseline.EstimatedRenderedFps;
    public double? DisplayedFpsChange => Candidate.DisplayedFps - Baseline.DisplayedFps;
    public double? ClickToPhotonMsChange => Candidate.ClickToPhotonMs - Baseline.ClickToPhotonMs;
}

public static class PresentMonCapture
{
    private const int MaxRows = 1_000_000;

    public static CaptureSummary Analyze(string file, string? process = null, string? swapChain = null)
    {
        using var stream = File.OpenRead(file);
        using var parser = new TextFieldParser(stream) { HasFieldsEnclosedInQuotes = true };
        parser.SetDelimiters(",");
        var header = parser.ReadFields() ?? throw new InvalidDataException("PresentMon CSV is empty.");
        int Column(params string[] labels)
        {
            foreach (var label in labels)
            {
                int index = Array.FindIndex(header, h => h.Equals(label, StringComparison.OrdinalIgnoreCase));
                if (index >= 0) return index;
            }
            return -1;
        }

        int application = Column("Application"), pid = Column("ProcessID"), swap = Column("SwapChainAddress");
        int kind = Column("FrameType"), interval = Column("FrameTime", "MsBetweenAppStart");
        int present = Column("MsBetweenPresents"), display = Column("DisplayedTime", "MsBetweenDisplayChange");
        int timestamp = Column("CPUStartTime", "CPUStartQPCTime", "CPUStartTimeInMs", "CPUStartQPCTimeInMs");
        int timestampSeconds = Column("CPUStartTimeInSeconds");
        int gpuBusy = Column("GPUBusy", "MsGPUBusy"), cpuBusy = Column("CPUBusy", "MsCPUBusy");
        int click = Column("ClickToPhotonLatency", "MsClickToPhotonLatency"), pc = Column("MsPCLatency");
        if (application < 0 || pid < 0 || swap < 0 || (interval < 0 && present < 0 && display < 0))
            throw new InvalidDataException("Expected a PresentMon CSV with Application, ProcessID, SwapChainAddress and frame interval columns.");

        var groups = new Dictionary<(string Application, string Pid, string Swap), FrameSeries>();
        for (int rows = 0; !parser.EndOfData; rows++)
        {
            if (rows >= MaxRows) throw new InvalidDataException("Capture exceeds one million rows. Use a shorter capture.");
            var row = parser.ReadFields();
            if (row == null) continue;
            if (row.Length != header.Length)
                throw new InvalidDataException($"PresentMon CSV row {rows + 2} has the wrong number of columns.");
            string name = row[application];
            if (process != null && !name.Equals(process, StringComparison.OrdinalIgnoreCase)) continue;
            if (swapChain != null && !row[swap].Equals(swapChain, StringComparison.OrdinalIgnoreCase)) continue;
            var identity = (name, row[pid], row[swap]);
            if (!groups.TryGetValue(identity, out var series)) groups[identity] = series = new FrameSeries();

            string type = kind < 0 ? "" : row[kind];
            bool generated = type is "Intel XeSS-FG" or "AMD AFMF";
            bool repeated = type == "Repeated";
            series.Rows++;
            Add(series.Display, Positive(row, display));
            if (generated)
            {
                series.Generated++;
                continue;
            }
            if (repeated || (type.Length > 0 && type != "Application")) continue;

            Add(series.Presents, Positive(row, present));
            Add(series.GpuBusy, Positive(row, gpuBusy));
            Add(series.CpuBusy, Positive(row, cpuBusy));
            Add(series.Click, Positive(row, click));
            Add(series.PcLatency, Positive(row, pc));

            double? ms = NonNegative(row, timestamp) ?? NonNegative(row, timestampSeconds) * 1000;
            if (ms.HasValue && type == "Application")
                series.AppStarts.Add(ms.Value);
            if (!ms.HasValue && type == "Application")
                Add(series.AppIntervals, Positive(row, interval));
        }

        if (groups.Count == 0) throw new InvalidDataException("No matching process and swap chain in this capture.");
        if (process == null && groups.Keys.Select(g => g.Application).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
            throw new InvalidDataException("This capture contains several applications. Select a process name.");

        var chosen = groups.OrderByDescending(g => g.Value.Display.Count).ThenByDescending(g => g.Value.Rows).First();
        var (key, values) = (chosen.Key, chosen.Value);
        var appStarts = values.AppStarts.Order().ToArray();
        var appIntervals = appStarts.Length >= 2
            ? appStarts.Zip(appStarts.Skip(1), (a, b) => b - a).ToArray()
            : values.AppIntervals.ToArray();

        return new(key.Application, key.Pid, key.Swap, values.Rows, Rate(appIntervals), Rate(values.Presents),
            Rate(values.Display), values.Generated > 0 ? values.Generated : null, Mean(appIntervals),
            appIntervals.Length >= 100 ? Rate(appIntervals.OrderDescending().Take((int)Math.Ceiling(appIntervals.Length * 0.01)).ToArray()) : null,
            Percentile(values.Display, 0.95), Mean(values.GpuBusy), Mean(values.CpuBusy), Mean(values.Click), Mean(values.PcLatency));
    }

    public static CaptureComparison Compare(string baseline, string candidate, string? process = null)
    {
        var before = Analyze(baseline, process);
        var after = Analyze(candidate, process);
        if (!before.Application.Equals(after.Application, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The selected captures are from different applications.");
        return new(before, after);
    }

    private sealed class FrameSeries
    {
        public int Rows;
        public int Generated;
        public HashSet<double> AppStarts { get; } = new();
        public List<double> AppIntervals { get; } = new();
        public List<double> Display { get; } = new();
        public List<double> Presents { get; } = new();
        public List<double> GpuBusy { get; } = new();
        public List<double> CpuBusy { get; } = new();
        public List<double> Click { get; } = new();
        public List<double> PcLatency { get; } = new();
    }

    private static double? NonNegative(string[] row, int i) =>
        i >= 0 && double.TryParse(row[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var n) &&
        double.IsFinite(n) && n >= 0 ? n : null;

    private static double? Positive(string[] row, int i) => NonNegative(row, i) is > 0 and var n ? n : null;
    private static void Add(List<double> values, double? value) { if (value.HasValue) values.Add(value.Value); }
    private static double? Mean(IReadOnlyCollection<double> values) => values.Count == 0 ? null : values.Average();
    private static double? Rate(IReadOnlyCollection<double> intervals) =>
        Mean(intervals) is double average && average > 0 ? 1000.0 / average : null;
    private static double? Percentile(List<double> values, double p) =>
        values.Count == 0 ? null : values.Order().ElementAt((int)Math.Ceiling(values.Count * p) - 1);
}
