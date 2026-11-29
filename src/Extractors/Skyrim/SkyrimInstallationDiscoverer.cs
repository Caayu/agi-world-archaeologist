using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using WorldArchaeologist.Core;

namespace WorldArchaeologist.Extractors.Skyrim;

public static class SkyrimInstallationDiscoverer
{
    public static GameInstallation Discover(string? explicitGameDir = null, bool computeBsaFullSha256 = false)
    {
        var (installPath, source) = ResolveInstallDirectory(explicitGameDir);
        var dataPath = Path.Combine(installPath, "Data");
        if (!Directory.Exists(dataPath))
            throw new DirectoryNotFoundException($"Skyrim Special Edition Data directory not found at '{dataPath}'.");

        var exePath = Path.Combine(installPath, "SkyrimSE.exe");
        string exeVersion = "Unknown";
        if (File.Exists(exePath))
        {
            var vi = FileVersionInfo.GetVersionInfo(exePath);
            exeVersion = vi.FileVersion ?? vi.ProductVersion ?? "Unknown";
        }

        string? steamBuildId = TryReadSteamBuildId(installPath);

        var sourceFiles = new List<SourceFileEntry>();
        if (File.Exists(exePath))
        {
            var fi = new FileInfo(exePath);
            sourceFiles.Add(new SourceFileEntry(
                "SkyrimSE.exe",
                "executable",
                "engine",
                fi.Length,
                fi.LastWriteTimeUtc,
                ComputeSha256(exePath)));
        }

        var cccPath = Path.Combine(installPath, "Skyrim.ccc");
        if (File.Exists(cccPath))
        {
            var fi = new FileInfo(cccPath);
            sourceFiles.Add(new SourceFileEntry(
                "Skyrim.ccc",
                "config",
                "engine",
                fi.Length,
                fi.LastWriteTimeUtc,
                ComputeSha256(cccPath)));
        }

        int freeCcCount = 0;
        int paidCcCount = 0;
        int externalModCount = 0;

        foreach (var file in Directory.EnumerateFiles(dataPath, "*.*", SearchOption.TopDirectoryOnly).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext is not (".esm" or ".esl" or ".esp" or ".bsa" or ".ba2"))
                continue;

            var name = Path.GetFileName(file);
            var fi = new FileInfo(file);
            var layer = ContentScopeResolver.ClassifyFileContentLayer(name);
            var kind = ext is ".bsa" or ".ba2" ? "archive" : "plugin";

            if (kind == "plugin")
            {
                if (layer == "free_cc") freeCcCount++;
                else if (layer == "anniversary_cc") paidCcCount++;
                else if (layer == "external_mod") externalModCount++;
            }

            string? hash = kind == "plugin" || computeBsaFullSha256
                ? ComputeSha256(file)
                : ComputeFastArchiveFingerprint(file, fi.Length);

            sourceFiles.Add(new SourceFileEntry(
                Path.Combine("Data", name).Replace('\\', '/'),
                kind,
                layer,
                fi.Length,
                fi.LastWriteTimeUtc,
                hash));
        }

        // Count loose override files inside Data subdirectories (excluding standard Video/ bink files)
        int looseOverrides = 0;
        foreach (var subDir in Directory.EnumerateDirectories(dataPath))
        {
            var dirName = Path.GetFileName(subDir);
            if (dirName.Equals("Video", StringComparison.OrdinalIgnoreCase))
                continue;
            looseOverrides += Directory.EnumerateFiles(subDir, "*.*", SearchOption.AllDirectories).Count();
        }

        var loadOrderConfigs = new List<string>();
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrEmpty(localAppData))
        {
            var sseAppData = Path.Combine(localAppData, "Skyrim Special Edition");
            foreach (var cfgName in new[] { "Plugins.txt", "loadorder.txt" })
            {
                var p = Path.Combine(sseAppData, cfgName);
                if (File.Exists(p)) loadOrderConfigs.Add(p);
            }
        }
        if (File.Exists(cccPath)) loadOrderConfigs.Add(cccPath);

        var idHash = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{installPath.ToLowerInvariant()}|{exeVersion}|{steamBuildId}")))[..12].ToLowerInvariant();

        return new GameInstallation(
            InstallationId: $"skyrim-se-{idHash}",
            GameCode: "skyrim-se",
            DiscoverySource: source,
            InstallPath: Path.GetFullPath(installPath),
            DataPath: Path.GetFullPath(dataPath),
            ExecutablePath: Path.GetFullPath(exePath),
            ExecutableVersion: exeVersion,
            SteamBuildId: steamBuildId,
            HasAnniversaryFullPack: paidCcCount >= 50,
            FreeCcPluginCount: freeCcCount,
            PaidCcPluginCount: paidCcCount,
            ExternalModCount: externalModCount,
            LooseOverrideCount: looseOverrides,
            LoadOrderConfigFiles: loadOrderConfigs,
            SourceFiles: sourceFiles,
            DiscoveredAt: DateTimeOffset.UtcNow
        );
    }

    public static ProvenanceManifest CreateProvenanceManifest(
        string runId,
        GameInstallation installation,
        ContentScope scope,
        ArchaeologistConfig config)
    {
        var availablePlugins = installation.SourceFiles
            .Where(f => f.FileKind == "plugin")
            .Select(f => Path.GetFileName(f.RelativePath))
            .ToList();
        var availableArchives = installation.SourceFiles
            .Where(f => f.FileKind == "archive")
            .Select(f => Path.GetFileName(f.RelativePath))
            .ToList();

        var effectivePlugins = ContentScopeResolver.GetAllowedPlugins(scope, availablePlugins, config.IncludeExternalMods);
        var effectiveArchives = ContentScopeResolver.GetAllowedArchives(scope, availableArchives);

        var versions = new Dictionary<string, string>
        {
            ["WorldArchaeologist"] = "0.1.0",
            ["DotNetRuntime"] = Environment.Version.ToString(),
            ["Mutagen.Bethesda.Skyrim"] = typeof(Mutagen.Bethesda.Skyrim.ISkyrimModGetter).Assembly.GetName().Version?.ToString() ?? "0.54.4",
            ["Mutagen.Bethesda.Core"] = typeof(Mutagen.Bethesda.Archives.Archive).Assembly.GetName().Version?.ToString() ?? "0.54.4",
            ["NiflySharp"] = typeof(nifly.NifFile).Assembly.GetName().Version?.ToString() ?? "2.0.4",
            ["DuckDB.NET.Data.Full"] = typeof(DuckDB.NET.Data.DuckDBConnection).Assembly.GetName().Version?.ToString() ?? "1.5.6.1",
            ["Parquet.Net"] = typeof(Parquet.ParquetWriter).Assembly.GetName().Version?.ToString() ?? "6.1.0",
            ["PythonAnalysisEnv"] = "3.12.9 (uv isolated .venv: duckdb==1.5.6, numpy==2.2.3, scipy==1.15.2, pyarrow==19.0.1, networkx==3.4.2)"
        };

        return new ProvenanceManifest(
            ManifestVersion: "1.0",
            RunId: runId,
            GeneratedAtUtc: DateTimeOffset.UtcNow,
            Installation: installation,
            RequestedScope: scope.ToCliSlug(),
            EffectivePlugins: effectivePlugins,
            EffectiveArchives: effectiveArchives,
            ToolAndLibraryVersions: versions,
            Configuration: config
        );
    }

    public static void SaveProvenanceManifest(ProvenanceManifest manifest, string outputPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        var json = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(outputPath, json);
    }

    private static (string Path, string Source) ResolveInstallDirectory(string? explicitDir)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir))
        {
            if (Directory.Exists(explicitDir) && Directory.Exists(Path.Combine(explicitDir, "Data")))
                return (explicitDir, "ManualParameter");
            throw new DirectoryNotFoundException($"Provided --game-dir '{explicitDir}' does not contain a valid Skyrim SE Data folder.");
        }

        if (OperatingSystem.IsWindows())
        {
            // 1. Steam libraryfolders.vdf (AppID 489830)
            var steamPath = TryReadRegistryString(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath")
                            ?? TryReadRegistryString(RegistryHive.CurrentUser, @"Software\Valve\Steam", "SteamPath");
            if (!string.IsNullOrWhiteSpace(steamPath))
            {
                var vdfPath = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdfPath))
                {
                    var vdfText = File.ReadAllText(vdfPath);
                    foreach (Match m in Regex.Matches(vdfText, "\"path\"\\s+\"([^\"]+)\""))
                    {
                        var libRoot = m.Groups[1].Value.Replace("\\\\", "\\");
                        var candidate = Path.Combine(libRoot, "steamapps", "common", "Skyrim Special Edition");
                        if (Directory.Exists(Path.Combine(candidate, "Data")))
                            return (candidate, "SteamLibraryVdf(AppId:489830)");
                    }
                }

                var defaultSteam = Path.Combine(steamPath, "steamapps", "common", "Skyrim Special Edition");
                if (Directory.Exists(Path.Combine(defaultSteam, "Data")))
                    return (defaultSteam, "SteamDefaultLibrary");
            }

            // 2. Bethesda Registry
            var bethPath = TryReadRegistryString(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Bethesda Softworks\Skyrim Special Edition", "Installed Path")
                           ?? TryReadRegistryString(RegistryHive.LocalMachine, @"SOFTWARE\Bethesda Softworks\Skyrim Special Edition", "Installed Path");
            if (!string.IsNullOrWhiteSpace(bethPath) && Directory.Exists(Path.Combine(bethPath, "Data")))
                return (bethPath, "BethesdaRegistry");

            // 3. GOG Registry
            var gogPath = TryReadRegistryString(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\GOG.com\Games\1711230643", "path");
            if (!string.IsNullOrWhiteSpace(gogPath) && Directory.Exists(Path.Combine(gogPath, "Data")))
                return (gogPath, "GogRegistry(1711230643)");
        }

        throw new InvalidOperationException("Could not auto-discover Skyrim Special Edition installation via Steam/Bethesda/GOG registry. Specify --game-dir <path>.");
    }

    private static string? TryReadRegistryString(RegistryHive hive, string subKey, string valueName)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
            using var key = baseKey.OpenSubKey(subKey);
            return key?.GetValue(valueName)?.ToString();
        }
        catch
        {
            return null;
        }
    }

    private static string? TryReadSteamBuildId(string installPath)
    {
        try
        {
            var steamApps = Directory.GetParent(installPath)?.Parent?.FullName;
            if (steamApps == null) return null;
            var acf = Path.Combine(steamApps, "appmanifest_489830.acf");
            if (!File.Exists(acf)) return null;
            var text = File.ReadAllText(acf);
            var m = Regex.Match(text, "\"buildid\"\\s+\"(\\d+)\"");
            return m.Success ? m.Groups[1].Value : null;
        }
        catch
        {
            return null;
        }
    }

    public static string ComputeSha256(string filePath)
    {
        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024);
        var hash = SHA256.HashData(fs);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string ComputeFastArchiveFingerprint(string filePath, long length)
    {
        // Reads 64 KB head + 64 KB tail + length in read-only mode so provenance checks of 15 GB BSAs finish in <50 ms unless full SHA-256 is requested
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> lenBytes = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(lenBytes, length);
        sha.AppendData(lenBytes);

        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
        byte[] buf = new byte[65536];
        int n1 = fs.Read(buf, 0, buf.Length);
        if (n1 > 0) sha.AppendData(buf.AsSpan(0, n1));
        if (length > 65536 * 2)
        {
            fs.Seek(-65536, SeekOrigin.End);
            int n2 = fs.Read(buf, 0, buf.Length);
            if (n2 > 0) sha.AppendData(buf.AsSpan(0, n2));
        }

        return "fp64k:" + Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
    }
}
