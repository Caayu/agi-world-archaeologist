namespace WorldArchaeologist.Core;

public sealed class ArchaeologistConfig
{
    public string Game { get; set; } = "skyrim-se";
    public string? GameDirectory { get; set; }
    public string OutputDirectory { get; set; } = "data";
    public string ReportsDirectory { get; set; } = "reports";
    public int MaxConcurrency { get; set; } = 2;
    public bool LowPriorityProcess { get; set; } = true;
    public string DuckDbMemoryLimit { get; set; } = "4GB";
    public int DuckDbThreads { get; set; } = 2;
    public bool EnableCacheReuse { get; set; } = true;
    public bool ComputeBsaFullSha256 { get; set; } = false;
    public bool IncludeExternalMods { get; set; } = false;
    public string ClassificationOverridesPath { get; set; } = "config/classification_overrides.json";
}

public sealed record SourceFileEntry(
    string RelativePath,
    string FileKind,
    string ContentLayer,
    long SizeBytes,
    DateTimeOffset LastModifiedUtc,
    string? Sha256Hash
);

public sealed record GameInstallation(
    string InstallationId,
    string GameCode,
    string DiscoverySource,
    string InstallPath,
    string DataPath,
    string ExecutablePath,
    string ExecutableVersion,
    string? SteamBuildId,
    bool HasAnniversaryFullPack,
    int FreeCcPluginCount,
    int PaidCcPluginCount,
    int ExternalModCount,
    int LooseOverrideCount,
    IReadOnlyList<string> LoadOrderConfigFiles,
    IReadOnlyList<SourceFileEntry> SourceFiles,
    DateTimeOffset DiscoveredAt
);

public sealed record ProvenanceManifest(
    string ManifestVersion,
    string RunId,
    DateTimeOffset GeneratedAtUtc,
    GameInstallation Installation,
    string RequestedScope,
    IReadOnlyList<string> EffectivePlugins,
    IReadOnlyList<string> EffectiveArchives,
    IReadOnlyDictionary<string, string> ToolAndLibraryVersions,
    ArchaeologistConfig Configuration
);
