using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RenoDXCommander.Enhanced;

public enum InstallationStatus { Absent, Installed, Suspended, RecoveryRequired }

internal sealed record OwnedAsset(string Path, string Hash);
internal sealed record AeonReceipt(
    string Version, ExecutableArchitecture Architecture, OwnedAsset[] Files,
    byte[]? OriginalConfig, string InitialConfigHash, bool Complete = false, bool Removing = false,
    bool InstalledByTune = false, string[]? CreatedDirectories = null);

public sealed class AeonInstallation
{
    private const string StateDirectory = ".rhi-enhanced";
    private const string ReceiptFile = "aeonsr.json";
    private const string SuspendedAddon = "aeonsr.suspended";
    private const string PreviousConfig = "aeonsr.previous.ini";
    private const int MaxReceiptBytes = 2 * 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    private readonly string _game;
    private readonly string _state;

    public AeonInstallation(string gameDirectory)
    {
        _game = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameDirectory));
        if (!Directory.Exists(_game))
            throw new DirectoryNotFoundException("The game directory does not exist.");
        _state = GamePath(StateDirectory);
    }

    public InstallationStatus GetStatus()
    {
        var receipt = ReadReceipt();
        if (receipt == null) return InstallationStatus.Absent;
        if (!receipt.Complete || receipt.Removing) return InstallationStatus.RecoveryRequired;

        bool enabled = File.Exists(GamePath(AeonRelease.Addon(receipt.Architecture)));
        bool suspended = File.Exists(StatePath(SuspendedAddon));
        if (enabled == suspended || !File.Exists(GamePath(AeonConfig.FileName)) || receipt.Files.Any(file =>
            file.Path != AeonRelease.Addon(receipt.Architecture) && !File.Exists(GamePath(file.Path))))
            return InstallationStatus.RecoveryRequired;
        return enabled ? InstallationStatus.Installed : InstallationStatus.Suspended;
    }

    public string? ReadConfig() => AeonConfig.ReadFile(GamePath(AeonConfig.FileName));

    public void Install(string archive, GameCapabilities capabilities, ReconstructionSettings settings,
        bool installedByTune = false)
    {
        var availability = Reconstruction.Check(capabilities, ReconstructionBackend.AeonSr, settings);
        if (!availability.CanApply)
            throw new InvalidOperationException(string.Join(", ", availability.Blocks));

        using var source = AeonRelease.OpenVerified(archive);
        InstallVerified(source, capabilities.Architecture, settings, installedByTune);
    }

    internal void InstallVerified(Stream archive, ExecutableArchitecture architecture, ReconstructionSettings settings,
        bool installedByTune = false)
    {
        using var held = HoldLock();
        var receipt = ReadReceipt();
        if (receipt?.Removing == true)
            throw new InvalidOperationException("Finish rollback before reinstalling AeonSR.");
        if (receipt != null && (receipt.Architecture != architecture || receipt.Version != AeonRelease.Version))
            throw new InvalidOperationException("Roll back the previous architecture or release before installing a different one.");

        string addon = AeonRelease.Addon(architecture);
        string otherAddon = AeonRelease.Addon(architecture == ExecutableArchitecture.X86
            ? ExecutableArchitecture.X64 : ExecutableArchitecture.X86);
        if (Occupied(GamePath(otherAddon)))
            throw new IOException("An unmanaged copy of AeonSR is present.");

        // One deterministic staging directory under the lock makes interrupted extraction retryable.
        string staging = StatePath("staging");
        ClearStaging(staging);
        Directory.CreateDirectory(staging);
        try
        {
            var files = AeonRelease.Extract(archive, staging, architecture);
            string configPath = GamePath(AeonConfig.FileName);
            string? existingConfig = AeonConfig.ReadFile(configPath);
            var configuration = Utf8.GetBytes(AeonConfig.WriteReconstruction(existingConfig, settings, receipt?.Complete != true));

            if (receipt == null)
            {
                foreach (var file in files)
                    if (Occupied(GamePath(file.Path)))
                        throw new IOException($"An unmanaged file occupies {file.Path}.");
                if (Occupied(StatePath(SuspendedAddon)))
                    throw new IOException("An unmanaged suspended add-on is present.");

                var original = existingConfig == null ? null : File.ReadAllBytes(configPath);
                var createdDirectories = files.Select(f => Path.GetDirectoryName(f.Path))
                    .OfType<string>().Where(d => d.Length > 0).Distinct()
                    .Where(d => !Directory.Exists(GamePath(d))).ToArray();
                receipt = new(AeonRelease.Version, architecture, files, original, Hash(configuration),
                    InstalledByTune: installedByTune, CreatedDirectories: createdDirectories);
                SaveReceipt(receipt);
            }
            else
            {
                if (!receipt.Files.SequenceEqual(files))
                    throw new InvalidDataException("AeonSR package and install receipt differ.");
                VerifyOwnedFiles(receipt);
                if (!receipt.Complete)
                {
                    EnsureOriginalOrInitialConfig(receipt, configPath);
                    // Preserve resumability if a retry uses different selections. Finish the
                    // original configuration first, then allow an ordinary configure operation.
                    if (receipt.InitialConfigHash != Hash(configuration))
                        throw new InvalidOperationException("Retry with the original settings or roll back the interrupted install.");
                }
            }

            foreach (var file in files.Where(f => f.Path != addon))
                CommitFile(staging, file.Path, GamePath(file.Path));
            if (receipt.Complete) SavePreviousConfig(configPath);
            WriteAtomically(configPath, configuration);
            if (!File.Exists(StatePath(SuspendedAddon)))
                CommitFile(staging, addon, GamePath(addon));

            SaveReceipt(receipt with { Complete = true });
        }
        finally
        {
            ClearStaging(staging);
        }
    }

    public void Configure(GameCapabilities capabilities, ReconstructionSettings settings)
    {
        var availability = Reconstruction.Check(capabilities, ReconstructionBackend.AeonSr, settings);
        if (!availability.CanApply)
            throw new InvalidOperationException(string.Join(", ", availability.Blocks));

        ChangeConfiguration(current => AeonConfig.WriteReconstruction(current, settings, false), capabilities.Architecture);
    }

    internal void ChangeConfiguration(Func<string, string> change, ExecutableArchitecture architecture)
    {
        using var held = HoldLock();
        var receipt = RequireReady();
        if (receipt.Architecture != architecture)
            throw new InvalidOperationException("The game executable architecture has changed.");
        VerifyOwnedFiles(receipt, requireAll: true);
        string path = GamePath(AeonConfig.FileName);
        string current = AeonConfig.ReadFile(path) ?? throw new IOException("AeonSR.ini is missing. Reinstall AeonSR first.");
        var updated = change(current);
        SavePreviousConfig(path);
        WriteAtomically(path, Utf8.GetBytes(updated));
    }

    public void SetSuspended(bool suspend, GameCapabilities? capabilities = null)
    {
        using var held = HoldLock();
        var receipt = RequireReady();
        string addon = GamePath(AeonRelease.Addon(receipt.Architecture));
        string suspended = StatePath(SuspendedAddon);
        if (!suspend && (capabilities == null || capabilities.Protected || !capabilities.OfflineConfirmed
            || !capabilities.AddonReShade || !capabilities.Hardware.X64Windows || capabilities.Hardware.Direct3D12 == false
            || capabilities.ConflictingPresentation || capabilities.Architecture != receipt.Architecture
            || capabilities.Api == GraphicsApi.Unknown))
            throw new InvalidOperationException("The current game is ineligible for restoring the AeonSR add-on.");
        VerifyOwnedFiles(receipt, requireAll: !suspend);
        string from = suspend ? addon : suspended;
        string to = suspend ? suspended : addon;
        if (File.Exists(to)) return;
        File.Move(from, to);
    }

    public void Rollback(bool onlyIfInstalledByTune = false)
    {
        using var held = HoldLock();
        var receipt = ReadReceipt();
        if (receipt == null || (onlyIfInstalledByTune && !receipt.InstalledByTune)) return;
        VerifyOwnedFiles(receipt);
        string activeAddon = GamePath(AeonRelease.Addon(receipt.Architecture));
        string configPath = GamePath(AeonConfig.FileName);
        if (!receipt.Complete) EnsureOriginalOrInitialConfig(receipt, configPath);

        SaveReceipt(receipt with { Removing = true });
        if (File.Exists(configPath) && !OriginalConfigAlreadyRestored(receipt, configPath))
            SavePreviousConfig(configPath);
        File.Delete(activeAddon);
        File.Delete(StatePath(SuspendedAddon));
        foreach (var file in receipt.Files.Where(f => f.Path != AeonRelease.Addon(receipt.Architecture)))
            File.Delete(GamePath(file.Path));

        if (receipt.OriginalConfig == null) File.Delete(configPath);
        else WriteAtomically(configPath, receipt.OriginalConfig);
        foreach (var directory in receipt.CreatedDirectories ?? [])
        {
            var full = GamePath(directory);
            if (Directory.Exists(full) && !Directory.EnumerateFileSystemEntries(full).Any())
                Directory.Delete(full);
        }
        ClearStaging(StatePath("staging"));
        File.Delete(StatePath(ReceiptFile));
    }

    private bool OriginalConfigAlreadyRestored(AeonReceipt receipt, string config) =>
        receipt.OriginalConfig != null && AeonRelease.FileHash(config) == Hash(receipt.OriginalConfig);

    private void EnsureOriginalOrInitialConfig(AeonReceipt receipt, string path)
    {
        if (File.Exists(path) && !OriginalConfigAlreadyRestored(receipt, path) &&
            AeonRelease.FileHash(path) != receipt.InitialConfigHash)
            throw new IOException("AeonSR.ini changed during an interrupted install. Save it elsewhere before recovering.");
    }

    private AeonReceipt RequireReady() => ReadReceipt() is { Complete: true, Removing: false } receipt
        ? receipt : throw new InvalidOperationException("AeonSR must be installed before changing its settings.");

    private FileStream HoldLock()
    {
        Directory.CreateDirectory(StatePath(""));
        return new FileStream(StatePath("deploy.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private AeonReceipt? ReadReceipt()
    {
        string path = StatePath(ReceiptFile);
        if (!File.Exists(path)) return null;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (stream.Length > MaxReceiptBytes)
            throw new InvalidDataException("AeonSR receipt is too large.");
        var receipt = JsonSerializer.Deserialize<AeonReceipt>(stream)
            ?? throw new InvalidDataException("Invalid AeonSR receipt.");
        if (receipt.Version != AeonRelease.Version || receipt.Architecture is not (ExecutableArchitecture.X86 or ExecutableArchitecture.X64) ||
            receipt.Files == null || !receipt.Files.Select(f => f.Path).SequenceEqual(AeonRelease.PathsFor(receipt.Architecture)) ||
            receipt.CreatedDirectories?.Any(d => d is not ("Licenses" or "ngxshim" or "runtime")) == true)
            throw new InvalidDataException("Unexpected file paths in the AeonSR receipt.");
        return receipt;
    }

    private void SaveReceipt(AeonReceipt receipt) => WriteAtomically(StatePath(ReceiptFile),
        JsonSerializer.SerializeToUtf8Bytes(receipt));

    private void SavePreviousConfig(string path)
    {
        if (File.Exists(path))
        {
            _ = AeonConfig.ReadFile(path);
            WriteAtomically(StatePath(PreviousConfig), File.ReadAllBytes(path));
        }
    }

    private void VerifyOwnedFiles(AeonReceipt receipt, bool requireAll = false)
    {
        string addon = AeonRelease.Addon(receipt.Architecture);
        string suspended = StatePath(SuspendedAddon);
        if (Occupied(suspended) && Occupied(GamePath(addon)))
            throw new IOException("Both enabled and suspended AeonSR add-on files exist.");

        foreach (var file in receipt.Files)
        {
            string path = file.Path == addon && File.Exists(suspended) ? suspended : GamePath(file.Path);
            if (File.Exists(path))
            {
                if (AeonRelease.FileHash(path) != file.Hash)
                    throw new IOException($"AeonSR file was changed outside RHI Enhanced: {file.Path}");
            }
            else if (requireAll || Directory.Exists(path))
                throw new IOException($"AeonSR file is missing or occupied: {file.Path}");
        }
    }

    private static void CommitFile(string staging, string relative, string destination)
    {
        if (File.Exists(destination)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Move(Path.Combine(staging, relative), destination);
    }

    private void ClearStaging(string staging)
    {
        if (!Directory.Exists(staging)) return;
        foreach (var entry in Directory.EnumerateFileSystemEntries(staging))
            CheckForLinks(entry, staging);
        // Deleting a junction or symlink as a directory entry does not delete its target.
        Directory.Delete(staging, recursive: true);
    }

    private string GamePath(string relative) => CheckedPath(_game, relative);
    private string StatePath(string relative) => CheckedPath(_state, relative);

    private static string CheckedPath(string root, string relative)
    {
        var full = Path.GetFullPath(Path.Combine(root, relative));
        if (full != root && !full.StartsWith(root + Path.DirectorySeparatorChar,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException("A managed AeonSR file path is outside the game folder.");

        CheckForLinks(full, stopAt: null);
        return full;
    }

    private static void CheckForLinks(string path, string? stopAt)
    {
        for (string? part = path; part != null && part != stopAt; part = Path.GetDirectoryName(part))
        {
            try
            {
                if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException($"AeonSR does not modify paths through a junction or symbolic link: {part}");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }

    private static bool Occupied(string path) => File.Exists(path) || Directory.Exists(path);
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    internal static void WriteAtomically(string path, byte[] bytes)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }
}
