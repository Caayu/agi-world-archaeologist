namespace WorldArchaeologist.Core;

/// <summary>
/// Strict separation of content layers and load-order scopes (Section 6).
/// </summary>
public enum ContentScope
{
    Vanilla,            // 1. Skyrim.esm only
    BaseUpdate,         // 2. Skyrim.esm + Update.esm
    Dawnguard,          // 3. Skyrim.esm + Update.esm + Dawnguard.esm
    Hearthfires,        // 4. Skyrim.esm + Update.esm + HearthFires.esm
    Dragonborn,         // 5. Skyrim.esm + Update.esm + Dragonborn.esm
    OfficialDlc,        // 6. Special Edition with official expansions (5 ESMs)
    FreeCreationClub,   // 7. OfficialDlc + _ResourcePack.esl + 4 free SE 1.6+ creations
    AnniversaryUpgrade, // 8. Full Anniversary Upgrade CC pack (only if present)
    ExternalMods        // 9. External mods (only if explicitly selected)
}

public static class ContentScopeResolver
{
    public static readonly IReadOnlyDictionary<string, (string Layer, int CanonicalOrder)> OfficialPluginOrder =
        new Dictionary<string, (string Layer, int CanonicalOrder)>(StringComparer.OrdinalIgnoreCase)
        {
            ["Skyrim.esm"] = ("vanilla", 0),
            ["Update.esm"] = ("update", 1),
            ["Dawnguard.esm"] = ("dawnguard", 2),
            ["HearthFires.esm"] = ("hearthfires", 3),
            ["Dragonborn.esm"] = ("dragonborn", 4),
            ["_ResourcePack.esl"] = ("resourcepack", 5),
            ["ccBGSSSE001-Fish.esm"] = ("free_cc", 6),
            ["ccQDRSSE001-SurvivalMode.esl"] = ("free_cc", 7),
            ["ccBGSSSE037-Curios.esl"] = ("free_cc", 8),
            ["ccBGSSSE025-AdvDSGS.esm"] = ("free_cc", 9),
        };

    public static readonly HashSet<string> BaseSkyrimArchives = new(StringComparer.OrdinalIgnoreCase)
    {
        "Skyrim - Meshes0.bsa",
        "Skyrim - Meshes1.bsa",
        "Skyrim - Textures0.bsa",
        "Skyrim - Textures1.bsa",
        "Skyrim - Textures2.bsa",
        "Skyrim - Textures3.bsa",
        "Skyrim - Textures4.bsa",
        "Skyrim - Textures5.bsa",
        "Skyrim - Textures6.bsa",
        "Skyrim - Textures7.bsa",
        "Skyrim - Textures8.bsa",
        "Skyrim - Sounds.bsa",
        "Skyrim - Voices_en0.bsa",
        "Skyrim - Animations.bsa",
        "Skyrim - Interface.bsa",
        "Skyrim - Misc.bsa",
        "Skyrim - Shaders.bsa"
    };

    public static ContentScope ParseScope(string text) =>
        text.Trim().ToLowerInvariant() switch
        {
            "vanilla" or "skyrim-esm" => ContentScope.Vanilla,
            "base-update" or "update" => ContentScope.BaseUpdate,
            "dawnguard" => ContentScope.Dawnguard,
            "hearthfires" or "hearthfire" => ContentScope.Hearthfires,
            "dragonborn" => ContentScope.Dragonborn,
            "official-dlc" or "se" or "special-edition" => ContentScope.OfficialDlc,
            "free-cc" or "ae-free" or "all-official" => ContentScope.FreeCreationClub,
            "anniversary" or "anniversary-upgrade" => ContentScope.AnniversaryUpgrade,
            "mods" or "external-mods" => ContentScope.ExternalMods,
            _ => throw new ArgumentException($"Unknown content scope '{text}'. Valid scopes: vanilla, base-update, dawnguard, hearthfires, dragonborn, official-dlc, free-cc, anniversary-upgrade, external-mods.")
        };

    public static string ToCliSlug(this ContentScope scope) =>
        scope switch
        {
            ContentScope.Vanilla => "vanilla",
            ContentScope.BaseUpdate => "base-update",
            ContentScope.Dawnguard => "dawnguard",
            ContentScope.Hearthfires => "hearthfires",
            ContentScope.Dragonborn => "dragonborn",
            ContentScope.OfficialDlc => "official-dlc",
            ContentScope.FreeCreationClub => "free-cc",
            ContentScope.AnniversaryUpgrade => "anniversary-upgrade",
            ContentScope.ExternalMods => "external-mods",
            _ => "vanilla"
        };

    public static IReadOnlyList<string> GetAllowedPlugins(ContentScope scope, IEnumerable<string> availablePlugins, bool allowExternalMods = false)
    {
        var avail = new HashSet<string>(availablePlugins, StringComparer.OrdinalIgnoreCase);
        List<string> desired = scope switch
        {
            ContentScope.Vanilla => ["Skyrim.esm"],
            ContentScope.BaseUpdate => ["Skyrim.esm", "Update.esm"],
            ContentScope.Dawnguard => ["Skyrim.esm", "Update.esm", "Dawnguard.esm"],
            ContentScope.Hearthfires => ["Skyrim.esm", "Update.esm", "HearthFires.esm"],
            ContentScope.Dragonborn => ["Skyrim.esm", "Update.esm", "Dragonborn.esm"],
            ContentScope.OfficialDlc => ["Skyrim.esm", "Update.esm", "Dawnguard.esm", "HearthFires.esm", "Dragonborn.esm"],
            ContentScope.FreeCreationClub =>
            [
                "Skyrim.esm", "Update.esm", "Dawnguard.esm", "HearthFires.esm", "Dragonborn.esm",
                "_ResourcePack.esl", "ccBGSSSE001-Fish.esm", "ccQDRSSE001-SurvivalMode.esl",
                "ccBGSSSE037-Curios.esl", "ccBGSSSE025-AdvDSGS.esm"
            ],
            ContentScope.AnniversaryUpgrade => availablePlugins
                .Where(p => OfficialPluginOrder.ContainsKey(p) || p.StartsWith("cc", StringComparison.OrdinalIgnoreCase))
                .ToList(),
            ContentScope.ExternalMods => allowExternalMods
                ? availablePlugins.ToList()
                : throw new InvalidOperationException("ExternalMods scope requires explicit --include-mods authorization."),
            _ => ["Skyrim.esm"]
        };

        return desired.Where(avail.Contains).ToList();
    }

    public static IReadOnlyList<string> GetAllowedArchives(ContentScope scope, IEnumerable<string> availableArchives)
    {
        var avail = new HashSet<string>(availableArchives, StringComparer.OrdinalIgnoreCase);
        if (scope is ContentScope.Vanilla or ContentScope.BaseUpdate or ContentScope.Dawnguard or ContentScope.Hearthfires or ContentScope.Dragonborn or ContentScope.OfficialDlc)
        {
            // Note: In Skyrim SE, DLC assets (Dawnguard/HearthFires/Dragonborn) are packed inside Skyrim - Meshes0/1.bsa and Textures0..8.bsa!
            return BaseSkyrimArchives.Where(avail.Contains).ToList();
        }

        if (scope == ContentScope.FreeCreationClub)
        {
            var list = new List<string>(BaseSkyrimArchives);
            list.AddRange([
                "_ResourcePack.bsa",
                "ccBGSSSE001-Fish.bsa",
                "ccQDRSSE001-SurvivalMode.bsa",
                "ccBGSSSE037-Curios.bsa",
                "ccBGSSSE025-AdvDSGS.bsa"
            ]);
            return list.Where(avail.Contains).ToList();
        }

        return availableArchives.ToList();
    }

    public static string ClassifyFileContentLayer(string fileName)
    {
        if (OfficialPluginOrder.TryGetValue(fileName, out var info))
            return info.Layer;
        if (BaseSkyrimArchives.Contains(fileName))
            return "se_base_archive";
        if (fileName.Equals("_ResourcePack.bsa", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("MarketplaceTextures.bsa", StringComparison.OrdinalIgnoreCase))
            return "resourcepack";
        if (fileName.StartsWith("ccBGSSSE001-Fish", StringComparison.OrdinalIgnoreCase) ||
            fileName.StartsWith("ccQDRSSE001-SurvivalMode", StringComparison.OrdinalIgnoreCase) ||
            fileName.StartsWith("ccBGSSSE037-Curios", StringComparison.OrdinalIgnoreCase) ||
            fileName.StartsWith("ccBGSSSE025-AdvDSGS", StringComparison.OrdinalIgnoreCase))
            return "free_cc";
        if (fileName.StartsWith("cc", StringComparison.OrdinalIgnoreCase))
            return "anniversary_cc";
        return "external_mod";
    }
}
