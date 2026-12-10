using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RenoDXCommander.Enhanced;
using RenoDXCommander.ViewModels;
using static RenoDXCommander.Services.Localization;

namespace RenoDXCommander;

public partial class DetailPanelBuilder
{
    private void BuildIntelligentFrameManagement(GameCardViewModel card, StackPanel body)
    {
        body.Children.Add(MakeExtrasSeparator(L("Intelligent Frame Management"), _window.ExperimentalContainer));
        var contents = new StackPanel { Spacing = 8, Margin = new Thickness(0, 6, 0, 6) };
        contents.Children.Add(EnhancedText(L("Plan a single frame generator and frame cap. Compare PresentMon captures to check the result.")));
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var plan = new Button { Content = L("Recommend settings") };
        var benchmark = new Button { Content = L("Compare benchmarks") };
        actions.Children.Add(plan);
        actions.Children.Add(benchmark);
        contents.Children.Add(actions);
        var status = EnhancedText("");
        contents.Children.Add(status);
        body.Children.Add(contents);

        async Task RunAsync(Func<XamlRoot, Task> action)
        {
            if (plan.XamlRoot is not { } root) return;
            plan.IsEnabled = benchmark.IsEnabled = false;
            status.Text = "";
            try { await action(root); }
            catch (Exception ex) when (EnhancedOperationError(ex) || ex is Microsoft.VisualBasic.FileIO.MalformedLineException)
            {
                status.Text = ex.Message;
            }
            finally { plan.IsEnabled = benchmark.IsEnabled = true; }
        }

        plan.Click += async (_, _) => await RunAsync(async root =>
        {
            var vm = _window.ViewModel;
            var game = await vm.InspectEnhancedGameAsync(card);
            var facts = await vm.ReadEnhancedFrameFactsAsync(card, game);
            var selection = await ShowEnhancedFrameDialogAsync(card, game, facts, root);
            if (selection == null) return;
            MainViewModel.SaveEnhancedFramePreference(card, selection.Value.Preference);
            if (selection.Value.Apply)
            {
                // Re-read active injectors and driver state just before making a change.
                game = await vm.InspectEnhancedGameAsync(card);
                facts = await vm.ReadEnhancedFrameFactsAsync(card, game);
                var settings = MergeFrameFacts(selection.Value.Preference.Selection, facts);
                var recommended = FramePolicy.Recommend(selection.Value.Preference.Display!, settings, facts.Environment,
                    selection.Value.Preference.Data);
                await Task.Run(() =>
                {
                    GameSafety.RequireClosed(game.Executable);
                    if (recommended.Generator == FrameGenerator.None && facts.AeonGenerationEnabled)
                        AeonFrameSettings.Disable(game.Installer, game.Capabilities.Architecture);
                    else
                        AeonFrameSettings.Apply(game.Installer, game.Capabilities, recommended);
                });
                status.Text = L("AeonSR frame settings applied. Restart the game to test them.");
            }
        });

        benchmark.Click += async (_, _) => await RunAsync(async root =>
        {
            var game = await _window.ViewModel.InspectEnhancedGameAsync(card);
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(_window);
            string? before = await Task.Run(() => PickPresentMonCapture(hwnd, L("Select baseline PresentMon CSV")));
            if (before == null) return;
            string? after = await Task.Run(() => PickPresentMonCapture(hwnd, L("Select candidate PresentMon CSV")));
            if (after == null) return;
            var comparison = await Task.Run(() => PresentMonCapture.Compare(before, after, Path.GetFileName(game.Executable)));
            var columns = new StackPanel { Spacing = 12 };
            columns.Children.Add(EnhancedText(L("Baseline")));
            columns.Children.Add(EnhancedText(EnhancedCaptureText(comparison.Baseline)));
            columns.Children.Add(EnhancedText(L("Candidate")));
            columns.Children.Add(EnhancedText(EnhancedCaptureText(comparison.Candidate)));
            columns.Children.Add(EnhancedText(L("Candidate change · Rendered FPS {0} · Displayed FPS {1} · Click-to-photon {2} ms",
                EnhancedDelta(comparison.EstimatedRenderedFpsChange), EnhancedDelta(comparison.DisplayedFpsChange),
                EnhancedDelta(comparison.ClickToPhotonMsChange))));
            var outcome = await DialogService.ShowSafeAsync(new ContentDialog
            {
                XamlRoot = root, Title = L("PresentMon benchmark comparison"),
                Content = new ScrollViewer { Content = columns, MaxHeight = 460 },
                PrimaryButtonText = L("Use candidate measurements"),
                CloseButtonText = L("Close"), DefaultButton = ContentDialogButton.Close,
            });
            if (outcome == ContentDialogResult.Primary)
            {
                var current = MainViewModel.ReadEnhancedFramePreference(card);
                MainViewModel.SaveEnhancedFramePreference(card, current with { Data = comparison.Candidate.Measurements() });
                status.Text = L("Candidate data saved for this game's recommendations.");
            }
        });
    }

    private static FrameSelection MergeFrameFacts(FrameSelection settings, EnhancedFrameFacts facts) => settings with
    {
        ActiveGenerators = [.. (settings.ActiveGenerators ?? []).Concat(facts.ActiveGenerators).Distinct()],
        ActiveLimiters = [.. (settings.ActiveLimiters ?? []).Concat(facts.ActiveLimiters).Distinct()],
        ReprojectionActive = settings.ReprojectionActive || facts.ReprojectionInstalled,
    };

    private static async Task<(EnhancedFramePreference Preference, bool Apply)?> ShowEnhancedFrameDialogAsync(
        GameCardViewModel card, EnhancedGame game, EnhancedFrameFacts facts, XamlRoot root)
    {
        var saved = MainViewModel.ReadEnhancedFramePreference(card);
        var data = saved.Data ?? new();
        var original = saved.Selection;
        var defaults = saved.Display;
        var panel = new StackPanel { Spacing = 8 };
        var profile = EnhancedChoice(L("Optimization profile"), new (FrameProfile, string)[]
        {
            (FrameProfile.MinimumLatency, L("Minimum Latency")), (FrameProfile.Balanced, L("Balanced")),
            (FrameProfile.MaximumMotionClarity, L("Maximum Motion Clarity")), (FrameProfile.Custom, L("Custom")),
        }, original.Profile);
        var generator = EnhancedChoice(L("Frame generation to evaluate"),
            Enum.GetValues<FrameGenerator>().Select(g => (g, EnhancedGeneratorLabel(g))), original.Generator);
        var external = EnhancedChoice(L("Confirmed active external frame generation"),
            Enum.GetValues<FrameGenerator>().Where(g => g is not (FrameGenerator.Automatic or FrameGenerator.AeonSr))
                .Select(g => (g, EnhancedGeneratorLabel(g))), original.ActiveGenerators?.FirstOrDefault() ?? FrameGenerator.None);
        var limiter = EnhancedChoice(L("Limiter to evaluate"),
            Enum.GetValues<FrameLimiter>().Where(l => l != FrameLimiter.Reflex).Select(l => (l, EnhancedLimiterLabel(l))), original.Limiter);
        var stage = EnhancedChoice(L("Verified stage of the selected external limiter"), new (LimiterStage, string)[]
        {
            (LimiterStage.Unknown, L("Unknown")), (LimiterStage.BeforeGeneration, L("Before frame generation")),
            (LimiterStage.AfterGeneration, L("After frame generation")),
        }, original.LimiterStage);
        var refresh = EnhancedNumber(L("Refresh rate (Hz)"), defaults?.RefreshHz ??
            (facts.RefreshRates.Length == 1 ? facts.RefreshRates[0] : null), 20, 1000);
        var vrr = new CheckBox { Content = L("VRR, G-SYNC or FreeSync is enabled"), IsChecked = defaults?.Vrr ?? false };
        var min = EnhancedNumber(L("VRR minimum (Hz)"), defaults?.VrrMinimum, 20, 1000);
        var max = EnhancedNumber(L("VRR maximum (Hz)"), defaults?.VrrMaximum, 20, 1000);
        var mult = EnhancedNumber(L("Frame generation multiplier"), original.Multiplier, 2, 6);
        var rendered = EnhancedNumber(L("Base rendered FPS"), data.RenderedFps, 1, 2000);
        var displayed = EnhancedNumber(L("Displayed FPS"), data.DisplayedFps, 1, 2000);
        var vram = EnhancedNumber(L("VRAM budget used (%)"), data.VramUsedPercent, 0, 100);
        var utilization = EnhancedNumber(L("GPU utilization (%)"), data.GpuUtilizationPercent, 0, 100);
        var custom = EnhancedNumber(L("Custom displayed cap"), original.CustomDisplayedCap, 20, 1000);
        var vsync = new CheckBox { Content = L("VSync is enabled"), IsChecked = original.VSync };
        var reflex = new CheckBox { Content = L("I verified that Reflex is already limiting this game's frame rate"), IsChecked = original.ReflexAutoLimitConfirmed };
        var lowLatency = new CheckBox { Content = L("Use AeonSR low latency when supported"), IsChecked = original.AeonLowLatency };
        var warp = new CheckBox { Content = L("Reprojection is active"), IsChecked = original.ReprojectionActive || facts.ReprojectionInstalled };
        var confirmed = new CheckBox { Content = L("I checked the game's and other tools' active generators and limiters"), IsChecked = false };
        var activeBoxes = new[] { FrameLimiter.Game, FrameLimiter.ReLimiter, FrameLimiter.DisplayCommander, FrameLimiter.Driver }
            .Select(l => (Limiter: l, Box: new CheckBox
            {
                Content = EnhancedLimiterLabel(l), IsChecked = original.ActiveLimiters?.Contains(l) == true ||
                    facts.ActiveLimiters.Contains(l), IsEnabled = !facts.ActiveLimiters.Contains(l),
            })).ToArray();
        var recommendation = EnhancedText("");
        var defaultButton = new Button { Content = L("Save as global defaults") };
        var defaultMessage = EnhancedText("");
        var advanced = new StackPanel { Spacing = 6 };
        foreach (var control in new UIElement[]
        {
            external, displayed, utilization, vram, vrr, min, max, vsync, reflex, warp, lowLatency, limiter, stage, custom,
            EnhancedText(L("Other active frame limiters")),
        })
            advanced.Children.Add(control);
        foreach (var (_, box) in activeBoxes) advanced.Children.Add(box);
        advanced.Children.Add(defaultButton);
        advanced.Children.Add(defaultMessage);

        foreach (var control in new UIElement[]
        {
            EnhancedText(facts.InstalledComponents.Length == 0 ? L("No managed frame components detected.") :
                L("Detected components · {0}", string.Join(", ", facts.InstalledComponents))),
            EnhancedText(facts.RefreshRates.Length == 0 ? L("Display refresh could not be detected.") :
                L("Detected refresh rates · {0} Hz", string.Join(", ", facts.RefreshRates.Select(r => r.ToString("0.##"))))),
            profile, generator, mult, refresh, rendered, confirmed,
            new Expander { Header = L("Advanced settings"), Content = advanced, HorizontalAlignment = HorizontalAlignment.Stretch },
            recommendation,
        })
            panel.Children.Add(control);

        var dialog = new ContentDialog
        {
            XamlRoot = root, Title = L("Intelligent Frame Management"),
            Content = new ScrollViewer { Content = panel, MaxHeight = 600 },
            PrimaryButtonText = L("Apply to AeonSR"), SecondaryButtonText = L("Save preferences"),
            CloseButtonText = L("Cancel"), DefaultButton = ContentDialogButton.Close,
        };

        EnhancedFramePreference Inputs()
        {
            var ext = EnhancedSelection<FrameGenerator>(external);
            return new EnhancedFramePreference(new FrameSelection(
                EnhancedSelection<FrameProfile>(profile), EnhancedSelection<FrameGenerator>(generator),
                (int)Math.Round(EnhancedNumberValue(mult) ?? 2), EnhancedSelection<FrameLimiter>(limiter),
                EnhancedSelection<LimiterStage>(stage), reflex.IsChecked == true, vsync.IsChecked == true, warp.IsChecked == true,
                (int?)EnhancedNumberValue(custom), ext == FrameGenerator.None ? [] : [ext],
                activeBoxes.Where(o => o.Box.IsChecked == true && o.Box.IsEnabled).Select(o => o.Limiter).ToArray(),
                confirmed.IsChecked == true, lowLatency.IsChecked == true),
                EnhancedNumberValue(refresh) is double hz ? new DisplayTiming(hz, vrr.IsChecked == true,
                    vrr.IsChecked == true ? EnhancedNumberValue(min) : null, vrr.IsChecked == true ? EnhancedNumberValue(max) : null) : null,
                data with
                {
                    RenderedFps = EnhancedNumberValue(rendered), DisplayedFps = EnhancedNumberValue(displayed),
                    VramUsedPercent = EnhancedNumberValue(vram), GpuUtilizationPercent = EnhancedNumberValue(utilization),
                    RenderedFpsEstimated = data.RenderedFpsEstimated && EnhancedNumberValue(rendered) == data.RenderedFps,
                });
        }

        void Refresh()
        {
            var wanted = Inputs();
            stage.IsEnabled = wanted.Selection.Limiter is FrameLimiter.ReLimiter or FrameLimiter.DisplayCommander or FrameLimiter.Driver;
            min.IsEnabled = max.IsEnabled = vrr.IsChecked == true;
            lowLatency.IsEnabled = game.Capabilities.Api != GraphicsApi.Vulkan && reflex.IsChecked != true;
            custom.IsEnabled = wanted.Selection.Profile == FrameProfile.Custom;
            dialog.IsPrimaryButtonEnabled = false;
            dialog.IsSecondaryButtonEnabled = true;
            if (wanted.Display == null)
            {
                recommendation.Text = L("Enter the refresh rate of the monitor the game uses.");
                return;
            }

            try
            {
                var plan = FramePolicy.Recommend(wanted.Display, MergeFrameFacts(wanted.Selection, facts),
                    facts.Environment, wanted.Data);
                string target = plan.Limiter == FrameLimiter.Reflex ? L("Reflex controls the actual cap") :
                    plan.LimiterFps.HasValue ? L("{0} FPS via {1}, {2}", plan.LimiterFps, EnhancedLimiterLabel(plan.Limiter),
                        plan.LimiterStage == LimiterStage.AfterGeneration ? L("after generation") : L("before generation")) :
                    L("No cap value recommended");
                recommendation.Text = L("{0} · Display planning target {1} FPS · Base target {2:0.##} FPS",
                    EnhancedGeneratorLabel(plan.Generator), plan.DisplayedTarget, plan.BaseTarget) + "\n" + target;
                if (plan.Advice.Count > 0)
                    recommendation.Text += "\n" + string.Join("\n", plan.Advice.Select(EnhancedAdviceText));
                if (wanted.Data?.DisplayedFps is double observed)
                    recommendation.Text += "\n" + L("Supplied displayed FPS {0:0.##}", observed);
                if (wanted.Data?.RenderedFpsEstimated == true)
                    recommendation.Text += "\n" + L("Base FPS is an estimate from PresentMon application timestamps.");
                bool disable = facts.AeonGenerationEnabled && plan.Generator == FrameGenerator.None;
                dialog.PrimaryButtonText = disable ? L("Turn off AeonSR frame generation") : L("Apply to AeonSR");
                dialog.IsPrimaryButtonEnabled = !card.IsRunning &&
                    (disable || (game.Capabilities.OfflineConfirmed && game.Capabilities.AddonReShade && plan.CanApplyAeon));
            }
            catch (ArgumentException ex)
            {
                recommendation.Text = ex.Message;
                dialog.IsSecondaryButtonEnabled = false;
            }
        }

        foreach (var choice in new[] { profile, generator, external, limiter, stage })
            choice.SelectionChanged += (_, _) => Refresh();
        foreach (var number in new[] { refresh, min, max, mult, rendered, displayed, utilization, vram, custom })
            number.ValueChanged += (_, _) => Refresh();
        foreach (var toggle in new[] { vrr, vsync, reflex, warp, lowLatency, confirmed }.Concat(activeBoxes.Select(o => o.Box)))
        {
            toggle.Checked += (_, _) => Refresh();
            toggle.Unchecked += (_, _) => Refresh();
        }
        defaultButton.Click += (_, _) =>
        {
            try
            {
                MainViewModel.SaveEnhancedFrameDefaults(Inputs().Selection);
                defaultMessage.Text = L("Global frame defaults saved.");
            }
            catch (Exception ex) when (EnhancedOperationError(ex)) { defaultMessage.Text = ex.Message; }
        };
        Refresh();
        var result = await DialogService.ShowSafeAsync(dialog);
        return result is ContentDialogResult.Primary or ContentDialogResult.Secondary
            ? (Inputs(), result == ContentDialogResult.Primary) : null;
    }

    private static NumberBox EnhancedNumber(string header, double? value, double minimum, double maximum) => new()
    {
        Header = header, Value = value ?? double.NaN, Minimum = minimum, Maximum = maximum,
        SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
    };

    private static double? EnhancedNumberValue(NumberBox box) => double.IsFinite(box.Value) ? box.Value : null;

    private static string? PickPresentMonCapture(IntPtr hwnd, string title)
    {
        var dialog = new NativeInterop.OpenFileName
        {
            hwndOwner = hwnd, filter = L("PresentMon CSV (*.csv)") + "\0*.csv\0\0", filterIndex = 1,
            file = new string('\0', 32768), maxFile = 32768, title = title, flags = 0x00081000,
        };
        dialog.structSize = Marshal.SizeOf(dialog);
        return NativeInterop.GetOpenFileName(ref dialog) ? dialog.file.TrimEnd('\0') : null;
    }

    private static string EnhancedCaptureText(CaptureSummary capture) => string.Join("\n",
        L("{0} · PID {1} · Swap chain {2}", capture.Application, capture.ProcessId, capture.SwapChain),
        L("Rendered FPS estimate {0} · Presented FPS {1} · Displayed FPS {2}",
            EnhancedMetric(capture.EstimatedRenderedFps), EnhancedMetric(capture.PresentedFps), EnhancedMetric(capture.DisplayedFps)),
        L("Identified generated frames {0} · Mean render frame time {1} ms · Rendered 1% low {2}",
            EnhancedMetric(capture.IdentifiedGeneratedFrames), EnhancedMetric(capture.MeanFrameTimeMs), EnhancedMetric(capture.RenderedOnePercentLow)),
        L("Display frame time p95 {0} ms · GPU Busy {1} ms · CPU Busy {2} ms",
            EnhancedMetric(capture.DisplayP95FrameTimeMs), EnhancedMetric(capture.GpuBusyMs), EnhancedMetric(capture.CpuBusyMs)),
        L("Click-to-photon telemetry {0} ms · PC latency telemetry {1} ms",
            EnhancedMetric(capture.ClickToPhotonMs), EnhancedMetric(capture.PcLatencyMs)));

    private static string EnhancedMetric(double? number) => number?.ToString("0.##", CultureInfo.CurrentCulture) ?? L("Unavailable");
    private static string EnhancedDelta(double? number) => number?.ToString("+0.##;-0.##;0", CultureInfo.CurrentCulture) ?? L("Unavailable");

    private static string EnhancedGeneratorLabel(FrameGenerator generator) => generator switch
    {
        FrameGenerator.Automatic => L("Automatic"),
        FrameGenerator.None => L("No frame generation"),
        FrameGenerator.AeonSr => "AeonSR",
        FrameGenerator.NativeDlss => L("Native DLSS Frame Generation"),
        FrameGenerator.NativeDlssMulti => L("Native DLSS Multi Frame Generation"),
        FrameGenerator.NativeFsr => L("Native FSR Frame Generation"),
        FrameGenerator.NativeXeSs => L("Native XeSS Frame Generation"),
        FrameGenerator.OptiScaler => "OptiScaler",
        FrameGenerator.SmoothMotion => "NVIDIA Smooth Motion",
        FrameGenerator.Hsf => "HSF",
        FrameGenerator.RtxEncore => "RTX Encore",
        FrameGenerator.UniversalMfg => "Universal MFG Unlocker",
        FrameGenerator.AmdFluidMotion => "AMD Fluid Motion Frames",
        _ => generator.ToString(),
    };

    private static string EnhancedLimiterLabel(FrameLimiter limiter) => limiter switch
    {
        FrameLimiter.Automatic => L("Automatic"), FrameLimiter.None => L("No limiter"),
        FrameLimiter.Game => L("In-game render cap"), FrameLimiter.Driver => L("Driver frame cap"),
        FrameLimiter.AeonSr => "AeonSR", FrameLimiter.ReLimiter => "ReLimiter",
        FrameLimiter.DisplayCommander => "Display Commander", FrameLimiter.Reflex => "NVIDIA Reflex",
        _ => limiter.ToString(),
    };

    private static string EnhancedAdviceText(FrameAdvice advice) => advice switch
    {
        FrameAdvice.PreferRenderedFrames => L("Minimum Latency prioritizes real rendered frames."),
        FrameAdvice.NeedRenderedData => L("Supply a real rendered FPS measurement before recommending generation."),
        FrameAdvice.LowBaseRate => L("The estimated base rate is below this profile's minimum."),
        FrameAdvice.UnstableBaseRate => L("Frame times, resource pressure, or latency make generation a poor fit for this profile."),
        FrameAdvice.GpuSaturated => L("GPU load is high. Leave processing headroom before enabling generation."),
        FrameAdvice.VramPressure => L("The reported VRAM budget is nearly full."),
        FrameAdvice.EstimatedCpuBound => L("CPU Busy is higher than GPU Busy. The capture suggests a CPU bottleneck."),
        FrameAdvice.EstimatedGpuBound => L("GPU Busy is higher than CPU Busy. The capture suggests a GPU bottleneck."),
        FrameAdvice.ElevatedInputLatency => L("The supplied click-to-photon data shows high latency."),
        FrameAdvice.DisplayVrrRangeUnknown => L("The display's VRR range is incomplete."),
        FrameAdvice.BelowVrrRange => L("The target falls below the confirmed VRR operating range."),
        FrameAdvice.ConflictingGenerators => L("A competing frame generator or injector is active or installed."),
        FrameAdvice.ConflictingLimiters => L("More than one limiter would be active. Select one limiter."),
        FrameAdvice.ReprojectionConflict => L("Disable reprojection before enabling frame generation."),
        FrameAdvice.UnknownLimiterStage => L("This limiter's stage is unknown in the selected pipeline. Verify it before setting a cap."),
        FrameAdvice.ReflexControlsCap => L("Keep Reflex's verified automatic cap and disable redundant limiters."),
        FrameAdvice.UnsupportedGenerator => L("This frame-generation option does not match the detected API, hardware or multiplier."),
        FrameAdvice.HardwareSchedulingOff => L("Hardware-accelerated GPU scheduling is off. Check the selected generator's requirements."),
        FrameAdvice.ProtectedGame => L("RHI detected anti-cheat protection. Experimental installation is blocked."),
        FrameAdvice.ConfirmExternalSettings => L("Confirm external settings before applying AeonSR frame generation."),
        FrameAdvice.FixedRefreshWithoutSync => L("Fixed refresh with VSync off can show tearing. Check presentation in the game."),
        FrameAdvice.AboveDisplayTarget => L("Observed displayed FPS exceeds the planning target. Check the active cap and display route."),
        FrameAdvice.FreeRunning => L("The selected configuration runs without a managed cap."),
        _ => advice.ToString(),
    };
}
