namespace WorldArchaeologist.Normalization;

public static class SkyrimUnits
{
    // Exact Creation Engine scale: 128 Game Units = 6 feet = 2 yards = 1.8288 meters.
    public const double MetersPerGameUnit = 1.8288 / 128.0; // 0.0142875 m/GU (1.42875 cm)
    public const double GameUnitsPerMeter = 128.0 / 1.8288; // 69.9912510936133 GU/m
    public const double CellSizeGameUnits = 4096.0;
    public const double CellSizeMeters = CellSizeGameUnits * MetersPerGameUnit; // 58.5216 m
    public const double CellAreaSquareMeters = CellSizeMeters * CellSizeMeters; // 3424.77766656 m^2
    public const double CellAreaSquareKm = CellAreaSquareMeters / 1_000_000.0;
    public const double SeaLevelGameUnits = -14000.0;
    public const double SeaLevelMeters = SeaLevelGameUnits * MetersPerGameUnit; // -200.025 m

    public static double GuToMeters(double gu) => gu * MetersPerGameUnit;
    public static double GuToMeters(float gu) => gu * MetersPerGameUnit;
    public static double MetersToAboveSeaLevel(double zMeters) => zMeters - SeaLevelMeters;

    public static string? NormalizeAssetPath(string? rawPath, string defaultRootPrefix)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
            return null;

        var p = rawPath.Trim().Replace('/', '\\').TrimStart('\\').ToLowerInvariant();
        if (p.StartsWith("data\\", StringComparison.Ordinal))
            p = p[5..];

        if (!string.IsNullOrEmpty(defaultRootPrefix) &&
            !p.StartsWith(defaultRootPrefix + "\\", StringComparison.Ordinal))
        {
            p = defaultRootPrefix + "\\" + p;
        }

        return p;
    }

    public static (string TopFolder, string SubFolder) SplitAssetFolders(string normalizedPath)
    {
        var parts = normalizedPath.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return ("root", "root");
        if (parts.Length == 1) return (parts[0], "root");
        if (parts.Length == 2) return (parts[0], parts[1]);
        return (parts[1], parts.Length > 3 ? parts[2] : "root");
    }
}
