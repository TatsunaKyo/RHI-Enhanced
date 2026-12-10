using RenoDXCommander.Enhanced;
using Xunit;

namespace RHI.Enhanced.Tests;

public sealed class PresentMonTests
{
    [Fact]
    public void V2MetricsKeepSimulationOutputAndLatencySeparate()
    {
        using var folder = new TestFolder();
        string file = Path.Combine(folder.Path, "capture.csv");
        File.WriteAllText(file, """
Application,ProcessID,SwapChainAddress,FrameType,CPUStartTime,FrameTime,DisplayedTime,GPUBusy,CPUBusy,ClickToPhotonLatency,MsPCLatency
"Game, DX.exe",4,0x01,Application,0,20,10,7,3,NA,NA
"Game, DX.exe",4,0x01,Intel XeSS-FG,0,0,10,0,0,NA,NA
"Game, DX.exe",4,0x01,Application,20,20,10,9,5,21,34
"Game, DX.exe",4,0x01,Intel XeSS-FG,20,0,10,0,0,NA,NA
"Game, DX.exe",4,0x99,Application,4,0,NA,NA,NA,NA,NA
""");
        var summary = PresentMonCapture.Analyze(file);
        Assert.Equal("0x01", summary.SwapChain);
        Assert.Equal(50, summary.EstimatedRenderedFps);
        Assert.True(summary.Measurements().RenderedFpsEstimated);
        Assert.Equal(100, summary.DisplayedFps);
        Assert.Equal(2, summary.IdentifiedGeneratedFrames);
        Assert.Equal(8, summary.GpuBusyMs);
        Assert.Equal(21, summary.ClickToPhotonMs);
        Assert.Equal(34, summary.PcLatencyMs);
        Assert.Null(summary.RenderedOnePercentLow);
    }

    [Fact]
    public void V1CaptureDoesNotFabricateRenderRateOrInputLatency()
    {
        using var folder = new TestFolder();
        string file = Path.Combine(folder.Path, "legacy.csv");
        File.WriteAllText(file, """
Application,ProcessID,SwapChainAddress,MsBetweenPresents,MsBetweenDisplayChange,MsUntilDisplayed
game.exe,8,1,16,16,8
game.exe,8,1,16,NA,12
""");
        var summary = PresentMonCapture.Analyze(file);
        Assert.Equal(62.5, summary.PresentedFps);
        Assert.Null(summary.EstimatedRenderedFps);
        Assert.Null(summary.ClickToPhotonMs);
        Assert.Null(summary.IdentifiedGeneratedFrames);
    }

    [Fact]
    public void ComparisonsRejectWrongProcessesAndReturnMeasuredDeltas()
    {
        using var folder = new TestFolder();
        var before = Path.Combine(folder.Path, "before.csv");
        var after = Path.Combine(folder.Path, "after.csv");
        const string header = "Application,ProcessID,SwapChainAddress,FrameType,CPUStartTime,FrameTime,DisplayedTime\n";
        File.WriteAllText(before, header + "test.exe,1,1,Application,0,20,20\ntest.exe,1,1,Application,20,20,20\n");
        File.WriteAllText(after, header + "test.exe,2,2,Application,0,10,10\ntest.exe,2,2,Application,10,10,10\n");
        var result = PresentMonCapture.Compare(before, after);
        Assert.Equal(50, result.EstimatedRenderedFpsChange);
        Assert.Equal(50, result.DisplayedFpsChange);
        File.AppendAllText(after, "other.exe,3,3,Application,10,10,10\n");
        Assert.Throws<InvalidDataException>(() => PresentMonCapture.Compare(before, after));
        Assert.Equal(50, PresentMonCapture.Compare(before, after, "test.exe").DisplayedFpsChange);
    }
}
