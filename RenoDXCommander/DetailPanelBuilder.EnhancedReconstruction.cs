using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RenoDXCommander.Enhanced;
using RenoDXCommander.ViewModels;
using static RenoDXCommander.Services.Localization;

namespace RenoDXCommander;

public partial class DetailPanelBuilder
{
    private void BuildUniversalSuperResolution(GameCardViewModel card, StackPanel body)
    {
        body.Children.Add(MakeExtrasSeparator(L("Universal Super Resolution"), _window.ExperimentalContainer));
        var contents = new StackPanel { Spacing = 8, Margin = new Thickness(0, 6, 0, 6) };
        contents.Children.Add(EnhancedText(L("Use native reconstruction when your game supports it, or manage AeonSR for this game.")));
        var status = EnhancedText("");
        contents.Children.Add(status);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        contents.Children.Add(actions);
        body.Children.Add(contents);

        var manage = new Button { Content = L("Configure") };
        var safe = new Button { Content = L("Safe Launch mode") };
        var rollback = new Button { Content = L("Roll back AeonSR") };
        actions.Children.Add(manage);
        actions.Children.Add(safe);
        actions.Children.Add(rollback);
        safe.Visibility = rollback.Visibility = Visibility.Collapsed;

        void Display(InstallationStatus state)
        {
            status.Text = EnhancedInstallationText(state);
            safe.Visibility = state is InstallationStatus.Installed or InstallationStatus.Suspended
                ? Visibility.Visible : Visibility.Collapsed;
            safe.Content = state == InstallationStatus.Suspended ? L("Restore AeonSR") : L("Safe Launch mode");
            rollback.Visibility = state != InstallationStatus.Absent ? Visibility.Visible : Visibility.Collapsed;
        }

        // Game cards normally point to the folder where RHI installed ReShade. The
        // full check on every command resolves the executable, including launch overrides.
        try
        {
            var folder = EnhancedKnownFolder(card);
            Display(folder == null ? InstallationStatus.Absent : new AeonInstallation(folder).GetStatus());
        }
        catch (Exception ex) when (EnhancedOperationError(ex))
        {
            status.Text = ex.Message;
        }

        async Task RunAsync(Func<Task<InstallationStatus?>> action)
        {
            actions.IsHitTestVisible = false;
            manage.IsEnabled = safe.IsEnabled = rollback.IsEnabled = false;
            try
            {
                var state = await action();
                if (state.HasValue) Display(state.Value);
            }
            catch (Exception ex) when (EnhancedOperationError(ex))
            {
                status.Text = ex.Message;
            }
            finally
            {
                actions.IsHitTestVisible = true;
                manage.IsEnabled = safe.IsEnabled = rollback.IsEnabled = true;
            }
        }

        manage.Click += async (_, _) => await RunAsync(async () =>
        {
            var vm = _window.ViewModel;
            var game = await vm.InspectEnhancedGameAsync(card);
            var prefs = vm.ReadEnhancedReconstructionPreference(card);
            var state = await Task.Run(game.Installer.GetStatus);
            Display(state);
            var root = manage.XamlRoot;
            if (root == null) return null;
            var result = await ShowEnhancedReconstructionDialogAsync(card, game, prefs, state, root);
            if (result == null) return null;
            var (backend, preference, apply) = result.Value;
            vm.SaveEnhancedReconstructionPreference(card, preference);
            if (!apply) return state;

            if (backend == ReconstructionBackend.Native)
            {
                if (state == InstallationStatus.Installed)
                    await Task.Run(() =>
                    {
                        GameSafety.RequireClosed(game.Executable);
                        game.Installer.SetSuspended(true);
                    });
                return await Task.Run(game.Installer.GetStatus);
            }
            status.Text = L("Checking the pinned AeonSR package…");
            var progress = new Progress<double>(p => status.Text = L("Downloading AeonSR… {0:P0}", p));
            return await vm.ApplyEnhancedReconstructionAsync(card, preference.Settings, progress: progress);
        });

        safe.Click += async (_, _) => await RunAsync(async () =>
        {
            var game = await _window.ViewModel.InspectEnhancedGameAsync(card);
            return await Task.Run(() =>
            {
                GameSafety.RequireClosed(game.Executable);
                var state = game.Installer.GetStatus();
                if (state == InstallationStatus.Suspended)
                    game.Installer.SetSuspended(false, game.Capabilities);
                else
                    game.Installer.SetSuspended(true);
                return game.Installer.GetStatus();
            });
        });

        rollback.Click += async (_, _) => await RunAsync(async () =>
        {
            var game = await _window.ViewModel.InspectEnhancedGameAsync(card);
            await Task.Run(() =>
            {
                GameSafety.RequireClosed(game.Executable);
                game.Installer.Rollback();
            });
            return InstallationStatus.Absent;
        });
    }

    private async Task<(ReconstructionBackend Backend, EnhancedReconstructionPreference Preference, bool Apply)?>
        ShowEnhancedReconstructionDialogAsync(GameCardViewModel card, EnhancedGame game,
            EnhancedReconstructionPreference preference, InstallationStatus state, XamlRoot root)
    {
        var hardware = game.Capabilities.Hardware;
        var settings = preference.Settings;
        var vm = _window.ViewModel;
        var content = new StackPanel { Spacing = 9 };
        var backend = EnhancedChoice(L("Backend"), new (ReconstructionBackend, string)[]
        {
            (ReconstructionBackend.Native, L("Native game integration")),
            (ReconstructionBackend.AeonSr, "AeonSR " + AeonRelease.Version),
            (ReconstructionBackend.Dlss5Aio, "DLSS5 ReShade AIO v2.2.4"),
        }, preference.PreferNative || (state == InstallationStatus.Absent && game.Capabilities.NativeReconstructionAvailable &&
                !game.Capabilities.OfflineConfirmed) ? ReconstructionBackend.Native : ReconstructionBackend.AeonSr);
        var algorithm = EnhancedChoice(L("Reconstruction algorithm"), new (ReconstructionAlgorithm, string)[]
        {
            (ReconstructionAlgorithm.Dlss, "NVIDIA DLSS / DLAA"),
            (ReconstructionAlgorithm.Fsr, "AMD FSR"),
            (ReconstructionAlgorithm.XeSs, "Intel XeSS"),
        }, settings.Algorithm);
        var quality = EnhancedChoice(L("Quality mode"), new (QualityMode, string)[]
        {
            (QualityMode.Native, L("Native resolution")),
            (QualityMode.UltraQuality, L("Ultra Quality")),
            (QualityMode.Quality, L("Quality")),
            (QualityMode.Balanced, L("Balanced")),
            (QualityMode.Performance, L("Performance")),
            (QualityMode.UltraPerformance, L("Ultra Performance")),
        }, settings.Quality);
        var preset = EnhancedChoice(L("DLSS render preset"),
            Enum.GetValues<DlssPreset>().Select(p => (p, p == DlssPreset.Default ? L("NVIDIA Default") : p.ToString())),
            settings.Preset);
        var sharpness = new NumberBox
        {
            Header = L("Sharpness"), Value = settings.Sharpness, Minimum = 0, Maximum = 3,
            SmallChange = 0.05, LargeChange = 0.25, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
        };
        var jitter = new CheckBox { Content = L("Subpixel jitter"), IsChecked = settings.Jitter };
        var hud = new CheckBox { Content = L("Preserve the game interface where AeonSR can identify it"), IsChecked = settings.KeepInterface };
        var gameScale = new CheckBox { Content = L("Use the game's render scale where supported"), IsChecked = settings.UseGameRenderScale };
        var neural = new CheckBox { Content = L("Enable optional Neural Rendering"), IsChecked = settings.NeuralRendering };
        var offline = new CheckBox
        {
            Content = L("This game has no anti-cheat protection and I will play offline"),
            IsChecked = game.Capabilities.OfflineConfirmed,
            IsEnabled = !game.Capabilities.Protected,
        };
        var effects = EnhancedText("");
        var requirements = EnhancedText("");
        var useAsDefault = new Button { Content = L("Save as global defaults") };
        var globalMessage = EnhancedText("");
        foreach (var control in new UIElement[]
        {
            EnhancedText(L("Game API {0} · Executable {1} · NVIDIA driver {2}",
                game.Capabilities.Api, game.Capabilities.Architecture, hardware.DriverVersion ?? L("Unavailable"))),
            backend, effects, requirements, offline, algorithm, quality,
            new Expander
            {
                Header = L("Advanced settings"),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = new StackPanel
                {
                    Spacing = 7,
                    Children =
                    {
                        preset, sharpness, jitter, hud, gameScale, neural,
                        EnhancedText(L("AeonSR estimates motion from frames. Use its ReShade Add-ons tab for depth and motion diagnostics.")),
                        useAsDefault, globalMessage,
                    },
                },
            },
        })
            content.Children.Add(control);

        var dialog = new ContentDialog
        {
            Title = L("Universal Super Resolution"),
            XamlRoot = root,
            Content = new ScrollViewer { Content = content, MaxHeight = 600 },
            PrimaryButtonText = L("Install or apply"),
            SecondaryButtonText = L("Save preferences"),
            CloseButtonText = L("Cancel"),
            DefaultButton = ContentDialogButton.Close,
        };

        ReconstructionSettings ChosenSettings() => new(
            EnhancedSelection<ReconstructionAlgorithm>(algorithm),
            EnhancedSelection<QualityMode>(quality),
            EnhancedSelection<ReconstructionAlgorithm>(algorithm) == ReconstructionAlgorithm.Dlss
                ? EnhancedSelection<DlssPreset>(preset) : DlssPreset.Default,
            double.IsFinite(sharpness.Value) ? sharpness.Value : 0.25,
            jitter.IsChecked == true, hud.IsChecked == true, gameScale.IsEnabled && gameScale.IsChecked == true,
            neural.IsEnabled && neural.IsChecked == true);

        void Refresh()
        {
            var chosenBackend = EnhancedSelection<ReconstructionBackend>(backend);
            bool aeon = chosenBackend == ReconstructionBackend.AeonSr;
            algorithm.IsEnabled = quality.IsEnabled = offline.IsEnabled = aeon && !game.Capabilities.Protected;
            preset.IsEnabled = aeon && EnhancedSelection<ReconstructionAlgorithm>(algorithm) == ReconstructionAlgorithm.Dlss;
            gameScale.IsEnabled = aeon && game.Capabilities.Api is (GraphicsApi.DirectX10 or GraphicsApi.DirectX11) &&
                EnhancedSelection<QualityMode>(quality) != QualityMode.Native;
            neural.IsEnabled = aeon && game.Capabilities.LocalNeuralRuntime &&
                hardware.Rtx is (RtxGeneration.Rtx50 or RtxGeneration.Newer);
            sharpness.IsEnabled = jitter.IsEnabled = hud.IsEnabled = useAsDefault.IsEnabled = aeon;
            var available = Reconstruction.Check(game.Capabilities with { OfflineConfirmed = offline.IsChecked == true },
                chosenBackend, ChosenSettings());
            effects.Text = available.Effect switch
            {
                WorkloadEffect.NativeIntegration => L("Use the game's graphics settings for its motion vectors, depth, jitter and HUD."),
                WorkloadEffect.NativeResolutionAa => L("Temporal anti-aliasing at native resolution. Game render workload stays the same."),
                WorkloadEffect.GameRenderScale => L("Game workload can fall only if AeonSR finds and changes the game's actual render-scale target. Verify in the overlay."),
                _ => L("Reconstruction runs on the captured frame. Lowering its input inside the add-on does not reduce the game's render workload."),
            };
            requirements.Text = string.Join(Environment.NewLine, available.Blocks.Select(MainViewModel.EnhancedBlockText));
            if (hardware.MultipleAdapters)
                requirements.Text += "\n" + L("Several adapters were detected. Confirm the adapter and driver in the AeonSR overlay.");
            dialog.IsPrimaryButtonEnabled = available.CanApply && !card.IsRunning &&
                (chosenBackend != ReconstructionBackend.Native || state != InstallationStatus.RecoveryRequired);
            dialog.IsSecondaryButtonEnabled = chosenBackend != ReconstructionBackend.Dlss5Aio;
        }

        backend.SelectionChanged += (_, _) => Refresh();
        algorithm.SelectionChanged += (_, _) => Refresh();
        quality.SelectionChanged += (_, _) => Refresh();
        foreach (var toggle in new[] { gameScale, neural, offline })
        {
            toggle.Checked += (_, _) => Refresh();
            toggle.Unchecked += (_, _) => Refresh();
        }
        useAsDefault.Click += (_, _) =>
        {
            try
            {
                vm.SaveEnhancedGlobalReconstruction(ChosenSettings());
                globalMessage.Text = L("Global reconstruction defaults saved.");
            }
            catch (Exception ex) when (EnhancedOperationError(ex))
            {
                globalMessage.Text = ex.Message;
            }
        };
        Refresh();

        var outcome = await DialogService.ShowSafeAsync(dialog);
        if (outcome is not (ContentDialogResult.Primary or ContentDialogResult.Secondary)) return null;
        var selectedBackend = EnhancedSelection<ReconstructionBackend>(backend);
        return (selectedBackend, new(ChosenSettings(),
            offline.IsChecked == true && !game.Capabilities.Protected ? game.Executable : null,
            selectedBackend == ReconstructionBackend.Native), outcome == ContentDialogResult.Primary);
    }

    internal static ComboBox EnhancedChoice<T>(string header, IEnumerable<(T Value, string Label)> choices, T selected)
        where T : struct, Enum
    {
        var control = new ComboBox { Header = header, HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var choice in choices)
        {
            var item = new ComboBoxItem { Content = choice.Label, Tag = choice.Value };
            control.Items.Add(item);
            if (EqualityComparer<T>.Default.Equals(choice.Value, selected)) control.SelectedItem = item;
        }
        if (control.SelectedIndex == -1) control.SelectedIndex = 0;
        return control;
    }

    internal static T EnhancedSelection<T>(ComboBox box) where T : struct, Enum =>
        box.SelectedItem is ComboBoxItem { Tag: T value } ? value : default;

    private static TextBlock EnhancedText(string text) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12,
        Foreground = UIFactory.Brush(ResourceKeys.TextSecondaryBrush),
    };

    private static string EnhancedInstallationText(InstallationStatus status) => status switch
    {
        InstallationStatus.Installed => L("AeonSR {0} installed", AeonRelease.Version),
        InstallationStatus.Suspended => L("AeonSR suspended for the next launch"),
        InstallationStatus.RecoveryRequired => L("AeonSR changes need recovery. Apply the same settings or roll back."),
        _ => L("AeonSR is available to configure"),
    };

    private static bool EnhancedOperationError(Exception ex) =>
        ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or
            System.Net.Http.HttpRequestException or TaskCanceledException or System.Text.Json.JsonException;

    private string? EnhancedKnownFolder(GameCardViewModel card)
    {
        var vm = _window.ViewModel;
        string? executable = vm.ReadEnhancedReconstructionPreference(card).OfflineExecutable;
        if (File.Exists(executable)) return Path.GetDirectoryName(Path.GetFullPath(executable!));
        return Directory.Exists(card.InstallPath) ? card.InstallPath : null;
    }
}
