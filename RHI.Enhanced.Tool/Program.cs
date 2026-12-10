using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using RenoDXCommander.Enhanced;
using RhiEnhanced.Tool;

return await RunAsync(args);

static async Task<int> RunAsync(string[] args)
{
    var json = new JsonSerializerOptions
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    if (args.Length == 0 || args is ["--help"] or ["-h"])
    {
        Console.WriteLine("""
RHI Enhanced 0.1.0 experimental
  inspect profile.json
  install profile.json [AeonSR-v1.4.0.zip]
  rollback profile.json
  safe-launch profile.json
  restore profile.json
  frame-plan profile.json
  frame-apply profile.json
  frame-off profile.json
  compare baseline.csv candidate.csv [game.exe]
  verify AeonSR-v1.4.0.zip

Game commands require x64 Windows and a profile for an offline, unprotected game.
Safe Launch suspends the managed AeonSR add-on. Start the game using its normal launcher.
""");
        return 0;
    }

    try
    {
        if (args is ["verify", var zip])
        {
            AeonRelease.Verify(zip);
            Console.WriteLine($"Verified official AeonSR {AeonRelease.Version} SHA-256 {AeonRelease.Hash}");
            return 0;
        }
        if (args[0] == "compare" && args.Length is 3 or 4)
        {
            var result = PresentMonCapture.Compare(args[1], args[2], args.Length == 4 ? args[3] : null);
            Console.WriteLine(JsonSerializer.Serialize(result, json));
            return 0;
        }
        bool known = args[0] is "inspect" or "install" or "rollback" or "safe-launch" or "restore" or
            "frame-plan" or "frame-apply" or "frame-off";
        if (!known || (args.Length != 2 && !(args.Length == 3 && args[0] == "install")))
            throw new ArgumentException("Invalid command or arguments. Run with --help.");

        using var profileFile = File.OpenRead(args[1]);
        var profile = JsonSerializer.Deserialize<GameProfile>(profileFile, json)
            ?? throw new InvalidDataException("A game profile is required.");
        if (args[0] == "frame-plan")
        {
            var plan = OperatingSystem.IsWindows() && RuntimeInformation.OSArchitecture == Architecture.X64
                ? WindowsGame.Inspect(profile).Plan(profile)
                : FramePolicy.Recommend(profile.Display ?? throw new InvalidDataException("Set display timing in the profile."),
                    profile.Frame ?? new FrameSelection(), new FrameEnvironment(profile.Api, RtxGeneration.Unknown,
                        AeonInstalled: false, NativeDlssFgAvailable: false), profile.Measurements);
            Console.WriteLine(JsonSerializer.Serialize(plan, json));
            return 0;
        }

        if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("Game operations require x64 Windows.");

        if (args[0] is "rollback" or "safe-launch")
        {
            string executable = WindowsGame.ResolveExecutable(profile, requirePresent: false);
            var installation = new AeonInstallation(Path.GetDirectoryName(executable)!);
            GameSafety.RequireClosed(executable);
            if (args[0] == "rollback")
            {
                installation.Rollback();
                Console.WriteLine("Managed AeonSR files rolled back.");
            }
            else
            {
                installation.SetSuspended(true);
                Console.WriteLine("AeonSR suspended. Launch the game normally.");
            }
            return 0;
        }

        var game = WindowsGame.Inspect(profile);
        if (args[0] == "inspect")
        {
            var selected = Reconstruction.Recommend(game.Capabilities);
            var proposed = profile.Reconstruction ?? new ReconstructionSettings(
                Algorithm: Reconstruction.RecommendedAlgorithm(game.Capabilities.Hardware));
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                game.Status, game.Capabilities, PreferredBackend = selected,
                AeonSR = Reconstruction.Check(game.Capabilities, ReconstructionBackend.AeonSr, proposed),
                Dlss5Aio = Reconstruction.Check(game.Capabilities, ReconstructionBackend.Dlss5Aio, proposed),
            }, json));
            return 0;
        }

        GameSafety.RequireClosed(game.Executable);
        switch (args[0])
        {
            case "install":
            {
                var settings = profile.Reconstruction ?? new ReconstructionSettings(
                    Algorithm: Reconstruction.RecommendedAlgorithm(game.Capabilities.Hardware));
                var check = Reconstruction.Check(game.Capabilities, ReconstructionBackend.AeonSr, settings);
                if (!check.CanApply)
                    throw new InvalidOperationException(string.Join(", ", check.Blocks));
                if (game.Status is InstallationStatus.Installed or InstallationStatus.Suspended)
                    game.Installation.Configure(game.Capabilities, settings);
                else
                {
                    var archive = args.Length == 3 ? args[2] : await AeonRelease.DownloadAsync(
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RHI", "enhanced-cache"));
                    game = WindowsGame.Inspect(profile);
                    GameSafety.RequireClosed(game.Executable);
                    game.Installation.Install(archive, game.Capabilities, settings);
                }
                Console.WriteLine($"AeonSR {AeonRelease.Version}: {game.Installation.GetStatus()} ({check.Effect}).");
                break;
            }
            case "restore":
                game.Installation.SetSuspended(false, game.Capabilities);
                Console.WriteLine("AeonSR restored for the next launch.");
                break;
            case "frame-apply":
                AeonFrameSettings.Apply(game.Installation, game.Capabilities, game.Plan(profile));
                Console.WriteLine("AeonSR frame generation settings saved.");
                break;
            case "frame-off":
                AeonFrameSettings.Disable(game.Installation, game.Capabilities.Architecture);
                Console.WriteLine("AeonSR frame generation and its cap are off.");
                break;
        }
        return 0;
    }
    catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
        JsonException or InvalidOperationException or ArgumentException or NotSupportedException or HttpRequestException or
        TaskCanceledException or Microsoft.VisualBasic.FileIO.MalformedLineException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}
