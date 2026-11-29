using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Archives;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;
using Mutagen.Bethesda.Strings;
using Noggog;
using WorldArchaeologist.Core;
using WorldArchaeologist.Normalization;
using WorldArchaeologist.Storage;

namespace WorldArchaeologist.Extractors.Skyrim;

public sealed class MasterSymbolLookup
{
    public Dictionary<string, string> Keywords { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Races { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Classes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Factions { get; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class SkyrimPluginExtractor
{
    private readonly SemanticClassifier _classifier;
    private readonly AnalyticalDatabase _db;

    public SkyrimPluginExtractor(AnalyticalDatabase db, SemanticClassifier classifier)
    {
        _db = db;
        _classifier = classifier;
    }

    public static string FormatKey(FormKey fk) =>
        fk.IsNull ? "" : $"{fk.ModKey.FileName}:{fk.ID:X6}";

    public static string? FormatNullableKey(FormKey? fk) =>
        fk is { IsNull: false } v ? FormatKey(v) : null;

    private string PrepareLocalStringsCache(string dataPath)
    {
        var stringsCacheDir = Path.Combine(Path.GetDirectoryName(_db.ParquetRootDir)!, "cache", "strings");
        Directory.CreateDirectory(stringsCacheDir);
        var sentinel = Path.Combine(stringsCacheDir, "dragonborn_english.strings");
        if (File.Exists(sentinel))
            return stringsCacheDir;

        foreach (var bsaFile in Directory.EnumerateFiles(dataPath, "*.bsa", SearchOption.TopDirectoryOnly))
        {
            var fn = Path.GetFileName(bsaFile);
            if (!fn.Contains("Interface", StringComparison.OrdinalIgnoreCase) && !fn.StartsWith("cc", StringComparison.OrdinalIgnoreCase) && !fn.StartsWith("_Resource", StringComparison.OrdinalIgnoreCase))
                continue;
            try
            {
                var reader = Archive.CreateReader(GameRelease.SkyrimSE, new FilePath(bsaFile));
                foreach (var af in reader.Files)
                {
                    var ext = Path.GetExtension(af.Path).ToLowerInvariant();
                    if (ext is ".strings" or ".dlstrings" or ".ilstrings")
                    {
                        var outPath = Path.Combine(stringsCacheDir, Path.GetFileName(af.Path));
                        if (!File.Exists(outPath))
                            File.WriteAllBytes(outPath, af.GetBytes());
                    }
                }
            }
            catch
            {
                // Ignore non-strings archives
            }
        }
        return stringsCacheDir;
    }

    public async Task ExtractPluginsAsync(
        string dataPath,
        IReadOnlyList<string> orderedPlugins,
        bool reuseCache,
        CancellationToken ct = default)
    {
        var symbols = new MasterSymbolLookup();
        var stringsDir = PrepareLocalStringsCache(dataPath);
        var readParams = new BinaryReadParameters
        {
            StringsParam = new StringsReadParameters
            {
                StringsFolderOverride = new DirectoryPath(stringsDir),
                TargetLanguage = Language.English
            }
        };

        // Pre-populate symbol dictionary in canonical order so cross-plugin references (e.g. DLC -> Skyrim.esm keywords/races/classes) always resolve
        for (int idx = 0; idx < orderedPlugins.Count; idx++)
        {
            var pluginName = orderedPlugins[idx];
            var pluginPath = Path.Combine(dataPath, pluginName);
            if (!File.Exists(pluginPath)) continue;

            using var mod = SkyrimMod.CreateFromBinaryOverlay(
                new ModPath(ModKey.FromFileName(pluginName), pluginPath),
                SkyrimRelease.SkyrimSE,
                readParams);

            foreach (var kw in mod.Keywords)
                if (!string.IsNullOrEmpty(kw.EditorID)) symbols.Keywords[FormatKey(kw.FormKey)] = kw.EditorID;
            foreach (var rc in mod.Races)
                if (!string.IsNullOrEmpty(rc.EditorID)) symbols.Races[FormatKey(rc.FormKey)] = rc.EditorID;
            foreach (var cl in mod.Classes)
                if (!string.IsNullOrEmpty(cl.EditorID)) symbols.Classes[FormatKey(cl.FormKey)] = cl.EditorID;
            foreach (var fc in mod.Factions)
                if (!string.IsNullOrEmpty(fc.EditorID)) symbols.Factions[FormatKey(fc.FormKey)] = fc.EditorID;
        }

        // Now extract each plugin cleanly with checkpointing
        for (int idx = 0; idx < orderedPlugins.Count; idx++)
        {
            ct.ThrowIfCancellationRequested();
            var pluginName = orderedPlugins[idx];
            var pluginPath = Path.Combine(dataPath, pluginName);
            if (!File.Exists(pluginPath)) continue;

            var fi = new FileInfo(pluginPath);
            var sha256 = SkyrimInstallationDiscoverer.ComputeSha256(pluginPath);
            var checkpointKey = $"plugin:{pluginName.ToLowerInvariant()}";
            var canonicalOrder = ContentScopeResolver.OfficialPluginOrder.TryGetValue(pluginName, out var ordInfo)
                ? ordInfo.CanonicalOrder
                : 100 + idx;
            var layer = ContentScopeResolver.ClassifyFileContentLayer(pluginName);

            using var mod = SkyrimMod.CreateFromBinaryOverlay(
                new ModPath(ModKey.FromFileName(pluginName), pluginPath),
                SkyrimRelease.SkyrimSE,
                readParams);

            var masters = mod.ModHeader.MasterReferences.Select(m => m.Master.FileName.String).ToList();
            bool isLight = (mod.ModHeader.Flags & SkyrimModHeader.HeaderFlag.Small) != 0 ||
                           pluginName.EndsWith(".esl", StringComparison.OrdinalIgnoreCase);

            _db.SavePluginMetadata(
                pluginName,
                Path.GetExtension(pluginName).TrimStart('.').ToUpperInvariant(),
                layer,
                canonicalOrder,
                fi.Length,
                sha256,
                isLight,
                masters,
                mod.ModHeader.Stats.NumRecords);

            var slug = SanitizeSlug(pluginName);
            var sentinelFile = Path.Combine(_db.ParquetRootDir, "records", $"{slug}.parquet");
            if (reuseCache && _db.HasValidCheckpoint(checkpointKey, sha256) && File.Exists(sentinelFile))
            {
                Console.WriteLine($"  [cache-hit] {pluginName} (SHA-256 {sha256[..12]}...) reused.");
                continue;
            }

            Console.WriteLine($"  [extracting] {pluginName} (order={canonicalOrder}, HEDR={mod.ModHeader.Stats.NumRecords:N0})...");
            var sw = Stopwatch.StartNew();

            long totalRows = await ExtractSinglePluginAsync(mod, pluginName, canonicalOrder, slug, symbols, ct);

            sw.Stop();
            _db.SaveCheckpoint(checkpointKey, sha256, _db.ParquetRootDir, totalRows, sw.ElapsedMilliseconds);
            Console.WriteLine($"  [done] {pluginName} -> {totalRows:N0} normalized rows written in {sw.ElapsedMilliseconds:N0} ms.");
        }
    }

    private async Task<long> ExtractSinglePluginAsync(
        ISkyrimModDisposableGetter mod,
        string sourcePlugin,
        int loadOrder,
        string slug,
        MasterSymbolLookup symbols,
        CancellationToken ct)
    {
        var records = new List<RecordRow>(65536);
        var worldspaces = new List<WorldspaceRow>();
        var cells = new List<CellRow>(16384);
        var terrainCells = new List<TerrainCellRow>(12000);
        var terrainSamples = new List<TerrainSampleRow>(200000);
        var navmeshes = new List<NavmeshRow>(16384);
        var locations = new List<LocationRow>(1024);
        var regions = new List<RegionRow>(256);
        var baseObjects = new List<BaseObjectRow>(32768);
        var instances = new List<InstanceRow>(262144);
        var lights = new List<LightRow>(1024);
        var weathers = new List<WeatherRow>(128);
        var npcDefs = new List<NpcDefinitionRow>(8192);
        var npcFactions = new List<NpcFactionRow>(16384);
        var npcPackages = new List<NpcPackageRow>(8192);
        var npcPkgLinks = new List<NpcPackageLinkRow>(16384);
        var npcRels = new List<NpcRelationshipRow>(2048);
        var factions = new List<FactionRow>(1024);
        var quests = new List<QuestRow>(2048);
        var questStages = new List<QuestStageRow>(8192);
        var questObjectives = new List<QuestObjectiveRow>(4096);
        var questDeps = new List<QuestDependencyRow>(8192);
        var recipes = new List<RecipeRow>(2048);
        var assetDeps = new List<AssetDependencyRow>(32768);

        var typeSigCache = new Dictionary<Type, string>();

        // 1. All MajorRecords inventory (exact signature census + override tracking)
        foreach (var rec in mod.EnumerateMajorRecords())
        {
            var fk = FormatKey(rec.FormKey);
            var origin = rec.FormKey.ModKey.FileName.String;
            bool isOrigin = origin.Equals(sourcePlugin, StringComparison.OrdinalIgnoreCase);
            uint rawFlags = (uint)rec.MajorRecordFlagsRaw;
            bool isDeleted = rec.IsDeleted || (rawFlags & 0x00000020u) != 0;
            bool isPersistent = (rawFlags & 0x00000400u) != 0;
            bool isDisabled = (rawFlags & 0x00000800u) != 0;
            var regType = rec.Registration.GetType();
            if (!typeSigCache.TryGetValue(regType, out var recType))
            {
                const System.Reflection.BindingFlags flags =
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Static |
                    System.Reflection.BindingFlags.Instance;
                var fld = regType.GetField("TriggeringRecordType", flags);
                var prop = regType.GetProperty("TriggeringRecordType", flags);
                object? rawRt = fld != null
                    ? fld.GetValue(fld.IsStatic ? null : rec.Registration)
                    : prop?.GetValue(prop.GetMethod?.IsStatic == true ? null : rec.Registration);
                recType = rawRt is RecordType rt ? rt.Type : rec.Registration.Name;
                typeSigCache[regType] = recType;
            }

            records.Add(new RecordRow(
                fk,
                origin,
                sourcePlugin,
                loadOrder,
                recType,
                rec.EditorID,
                isOrigin,
                !isOrigin,
                isDeleted,
                isDisabled,
                isPersistent,
                rawFlags));
        }

        // 2. Locations & Regions
        foreach (var loc in mod.Locations)
        {
            var fk = FormatKey(loc.FormKey);
            var kws = ResolveKeywordsCsv(loc.Keywords, symbols);
            locations.Add(new LocationRow(
                fk,
                loc.FormKey.ModKey.FileName.String,
                sourcePlugin,
                loadOrder,
                loc.EditorID,
                loc.Name != null && !string.IsNullOrWhiteSpace(loc.Name.String),
                FormatNullableKey(loc.ParentLocation.FormKeyNullable),
                kws,
                FormatNullableKey(loc.WorldLocationMarkerRef.FormKeyNullable),
                loc.WorldLocationRadius.HasValue ? SkyrimUnits.GuToMeters(loc.WorldLocationRadius.Value) : null,
                FormatNullableKey(loc.HorseMarkerRef.FormKeyNullable)));
        }

        foreach (var reg in mod.Regions)
        {
            var fk = FormatKey(reg.FormKey);
            var ed = reg.EditorID ?? "";
            bool isBorder = ed.Contains("Border", StringComparison.OrdinalIgnoreCase);
            double totalAreaKm2 = 0.0;
            double totalPerimKm = 0.0;
            int polyCount = 0;
            List<List<double[]>>? savedPolys = isBorder || reg.RegionAreas.Count <= 8 ? new() : null;

            foreach (var area in reg.RegionAreas)
            {
                if (area.RegionPointListData is not { Count: >= 3 } pts) continue;
                polyCount++;
                double shoelace = 0.0;
                double perim = 0.0;
                var polyCoords = savedPolys != null ? new List<double[]>(pts.Count) : null;
                for (int i = 0; i < pts.Count; i++)
                {
                    var p0 = pts[i];
                    var p1 = pts[(i + 1) % pts.Count];
                    double x0 = SkyrimUnits.GuToMeters(p0.X), y0 = SkyrimUnits.GuToMeters(p0.Y);
                    double x1 = SkyrimUnits.GuToMeters(p1.X), y1 = SkyrimUnits.GuToMeters(p1.Y);
                    shoelace += (x0 * y1) - (x1 * y0);
                    double dx = x1 - x0, dy = y1 - y0;
                    perim += Math.Sqrt(dx * dx + dy * dy);
                    polyCoords?.Add([Math.Round(x0, 2), Math.Round(y0, 2)]);
                }
                totalAreaKm2 += Math.Abs(shoelace) * 0.5 / 1_000_000.0;
                totalPerimKm += perim / 1000.0;
                if (polyCoords != null) savedPolys!.Add(polyCoords);
            }

            regions.Add(new RegionRow(
                fk,
                reg.FormKey.ModKey.FileName.String,
                sourcePlugin,
                loadOrder,
                reg.EditorID,
                FormatNullableKey(reg.Worldspace.FormKeyNullable),
                isBorder,
                polyCount,
                totalAreaKm2,
                totalPerimKm,
                reg.Weather?.Weathers?.Count ?? 0,
                reg.Sounds?.Sounds?.Count ?? 0,
                reg.Grasses?.Grasses?.Count ?? 0,
                savedPolys is { Count: > 0 } ? JsonSerializer.Serialize(savedPolys) : null));
        }

        // 3. Interior Cells
        foreach (var blk in mod.Cells.Records)
        foreach (var sub in blk.SubBlocks)
        foreach (var cell in sub.Cells)
        {
            ExtractCellAndContents(cell, null, true, sourcePlugin, loadOrder, cells, terrainCells, terrainSamples, navmeshes, instances, -200.025);
        }

        // 4. Worldspaces + TopCell + Exterior SubCells
        foreach (var wrld in mod.Worldspaces)
        {
            var wKey = FormatKey(wrld.FormKey);
            double defLandM = wrld.LandDefaults?.DefaultLandHeight != null
                ? SkyrimUnits.GuToMeters(wrld.LandDefaults.DefaultLandHeight)
                : SkyrimUnits.GuToMeters(-2048f);
            double defWaterM = wrld.LandDefaults?.DefaultWaterHeight != null
                ? SkyrimUnits.GuToMeters(wrld.LandDefaults.DefaultWaterHeight)
                : SkyrimUnits.SeaLevelMeters;

            worldspaces.Add(new WorldspaceRow(
                wKey,
                wrld.FormKey.ModKey.FileName.String,
                sourcePlugin,
                loadOrder,
                wrld.EditorID,
                wrld.Name != null && !string.IsNullOrWhiteSpace(wrld.Name.String),
                FormatNullableKey(wrld.Parent?.Worldspace.FormKeyNullable),
                FormatNullableKey(wrld.Climate.FormKeyNullable),
                FormatNullableKey(wrld.Water.FormKeyNullable),
                FormatNullableKey(wrld.LodWater.FormKeyNullable),
                defLandM,
                defWaterM,
                FormatNullableKey(wrld.InteriorLighting.FormKeyNullable)));

            if (wrld.TopCell != null)
            {
                ExtractCellAndContents(wrld.TopCell, wKey, false, sourcePlugin, loadOrder, cells, terrainCells, terrainSamples, navmeshes, instances, defWaterM);
            }

            foreach (var blk in wrld.SubCells)
            foreach (var sub in blk.Items)
            foreach (var cell in sub.Items)
            {
                ExtractCellAndContents(cell, wKey, false, sourcePlugin, loadOrder, cells, terrainCells, terrainSamples, navmeshes, instances, defWaterM);
            }
        }

        // 5. Base Objects & Asset Dependencies
        ExtractBaseObjects(mod, sourcePlugin, loadOrder, symbols, baseObjects, lights, weathers, assetDeps);

        // 6. NPCs, Packages, Factions, Relationships
        ExtractPopulationAndAi(mod, sourcePlugin, loadOrder, symbols, npcDefs, npcFactions, npcPackages, npcPkgLinks, npcRels, factions);

        // 7. Quests, Story Manager, Dialogues, Scenes
        ExtractQuestsAndNarrative(mod, sourcePlugin, loadOrder, quests, questStages, questObjectives, questDeps);

        // 8. Economy / Constructible Recipes
        foreach (var cobj in mod.ConstructibleObjects)
        {
            var fk = FormatKey(cobj.FormKey);
            var ingList = new List<object>();
            if (cobj.Items != null)
            {
                foreach (var it in cobj.Items)
                {
                    var itemKey = FormatNullableKey(it.Item.Item.FormKeyNullable);
                    if (itemKey != null)
                        ingList.Add(new { item = itemKey, count = it.Item.Count });
                }
            }
            recipes.Add(new RecipeRow(
                fk,
                cobj.FormKey.ModKey.FileName.String,
                sourcePlugin,
                loadOrder,
                cobj.EditorID,
                FormatNullableKey(cobj.WorkbenchKeyword.FormKeyNullable),
                FormatNullableKey(cobj.CreatedObject.FormKeyNullable),
                cobj.CreatedObjectCount ?? 1,
                ingList.Count,
                JsonSerializer.Serialize(ingList),
                cobj.Conditions.Count));
        }

        // Persist all non-empty tables to Parquet
        string P(string table) => Path.Combine(_db.ParquetRootDir, table, $"{slug}.parquet");
        await ParquetDatasetWriter.WriteAsync(records, P("records"), ct);
        await ParquetDatasetWriter.WriteAsync(worldspaces, P("worldspaces"), ct);
        await ParquetDatasetWriter.WriteAsync(cells, P("cells"), ct);
        await ParquetDatasetWriter.WriteAsync(terrainCells, P("terrain_cells"), ct);
        await ParquetDatasetWriter.WriteAsync(terrainSamples, P("terrain_samples"), ct);
        await ParquetDatasetWriter.WriteAsync(navmeshes, P("navmeshes"), ct);
        await ParquetDatasetWriter.WriteAsync(locations, P("locations"), ct);
        await ParquetDatasetWriter.WriteAsync(regions, P("regions"), ct);
        await ParquetDatasetWriter.WriteAsync(baseObjects, P("base_objects"), ct);
        await ParquetDatasetWriter.WriteAsync(instances, P("instances"), ct);
        await ParquetDatasetWriter.WriteAsync(lights, P("lights"), ct);
        await ParquetDatasetWriter.WriteAsync(weathers, P("weathers"), ct);
        await ParquetDatasetWriter.WriteAsync(npcDefs, P("npc_definitions"), ct);
        await ParquetDatasetWriter.WriteAsync(npcFactions, P("npc_factions"), ct);
        await ParquetDatasetWriter.WriteAsync(npcPackages, P("npc_packages"), ct);
        await ParquetDatasetWriter.WriteAsync(npcPkgLinks, P("npc_package_links"), ct);
        await ParquetDatasetWriter.WriteAsync(npcRels, P("npc_relationships"), ct);
        await ParquetDatasetWriter.WriteAsync(factions, P("factions"), ct);
        await ParquetDatasetWriter.WriteAsync(quests, P("quests"), ct);
        await ParquetDatasetWriter.WriteAsync(questStages, P("quest_stages"), ct);
        await ParquetDatasetWriter.WriteAsync(questObjectives, P("quest_objectives"), ct);
        await ParquetDatasetWriter.WriteAsync(questDeps, P("quest_dependencies"), ct);
        await ParquetDatasetWriter.WriteAsync(recipes, P("recipes"), ct);
        await ParquetDatasetWriter.WriteAsync(assetDeps, P("asset_dependencies"), ct);

        return records.Count + instances.Count + terrainSamples.Count;
    }

    private static void ExtractCellAndContents(
        ICellGetter cell,
        string? worldspaceKey,
        bool isInterior,
        string sourcePlugin,
        int loadOrder,
        List<CellRow> cells,
        List<TerrainCellRow> terrainCells,
        List<TerrainSampleRow> terrainSamples,
        List<NavmeshRow> navmeshes,
        List<InstanceRow> instances,
        double defaultWorldWaterM)
    {
        var cKey = FormatKey(cell.FormKey);
        int? gx = cell.Grid?.Point.X;
        int? gy = cell.Grid?.Point.Y;
        bool hasWater = (cell.Flags & Cell.Flag.HasWater) != 0;
        bool isPublic = (cell.Flags & Cell.Flag.PublicArea) != 0;
        bool showSky = (cell.Flags & Cell.Flag.ShowSky) != 0;
        bool cantWait = ((int)cell.Flags & 0x00080000) != 0;

        double? waterM = null;
        if (cell.WaterHeight.HasValue && cell.WaterHeight.Value < 1e30f && cell.WaterHeight.Value > -1e30f)
            waterM = SkyrimUnits.GuToMeters(cell.WaterHeight.Value);
        else if (hasWater && !isInterior)
            waterM = defaultWorldWaterM;

        var ltg = cell.Lighting;
        cells.Add(new CellRow(
            cKey,
            cell.FormKey.ModKey.FileName.String,
            sourcePlugin,
            loadOrder,
            cell.EditorID,
            isInterior,
            isPublic,
            hasWater,
            showSky,
            cantWait,
            worldspaceKey,
            gx,
            gy,
            FormatNullableKey(cell.Location.FormKeyNullable),
            FormatNullableKey(cell.Owner.FormKeyNullable),
            FormatNullableKey(cell.LightingTemplate.FormKeyNullable),
            FormatNullableKey(cell.ImageSpace.FormKeyNullable),
            FormatNullableKey(cell.AcousticSpace.FormKeyNullable),
            FormatNullableKey(cell.Music.FormKeyNullable),
            waterM,
            ltg?.AmbientColor.R,
            ltg?.AmbientColor.G,
            ltg?.AmbientColor.B,
            ltg?.DirectionalColor.R,
            ltg?.DirectionalColor.G,
            ltg?.DirectionalColor.B,
            ltg?.FogNearColor.R,
            ltg?.FogNearColor.G,
            ltg?.FogNearColor.B,
            ltg != null ? SkyrimUnits.GuToMeters(ltg.FogNear) : null,
            ltg != null ? SkyrimUnits.GuToMeters(ltg.FogFar) : null,
            ltg != null ? SkyrimUnits.GuToMeters(ltg.FogClipDistance) : null,
            ltg != null ? SkyrimUnits.GuToMeters(ltg.LightFadeBegin) : null,
            ltg != null ? SkyrimUnits.GuToMeters(ltg.LightFadeEnd) : null));

        // Landscape heightmap (LAND)
        if (!isInterior && worldspaceKey != null && gx.HasValue && gy.HasValue && cell.Landscape is { } land && land.VertexHeightMap is { } vhgt)
        {
            ExtractLandscape(land, vhgt, worldspaceKey, gx.Value, gy.Value, waterM ?? defaultWorldWaterM, sourcePlugin, loadOrder, terrainCells, terrainSamples);
        }

        // NavMeshes (NAVM)
        foreach (var nav in cell.NavigationMeshes)
        {
            if (nav.Data is not { } nd) continue;
            var verts = nd.Vertices;
            var tris = nd.Triangles;
            double totalArea3d = 0.0;
            double totalArea2d = 0.0;
            int prefCount = 0;
            double prefArea2d = 0.0;
            int waterTriCount = 0;
            double minZ = double.MaxValue, maxZ = double.MinValue;
            double sumX = 0.0, sumY = 0.0;

            for (int vIdx = 0; vIdx < verts.Count; vIdx++)
            {
                var v = verts[vIdx];
                double zm = SkyrimUnits.GuToMeters(v.Z);
                if (zm < minZ) minZ = zm;
                if (zm > maxZ) maxZ = zm;
                sumX += SkyrimUnits.GuToMeters(v.X);
                sumY += SkyrimUnits.GuToMeters(v.Y);
            }

            for (int tIdx = 0; tIdx < tris.Count; tIdx++)
            {
                var tri = tris[tIdx];
                int i0 = tri.Vertices.X, i1 = tri.Vertices.Y, i2 = tri.Vertices.Z;
                if (i0 < 0 || i1 < 0 || i2 < 0 || i0 >= verts.Count || i1 >= verts.Count || i2 >= verts.Count)
                    continue;

                var a = verts[i0];
                var b = verts[i1];
                var c = verts[i2];

                double ux = SkyrimUnits.GuToMeters(b.X - a.X);
                double uy = SkyrimUnits.GuToMeters(b.Y - a.Y);
                double uz = SkyrimUnits.GuToMeters(b.Z - a.Z);
                double vx = SkyrimUnits.GuToMeters(c.X - a.X);
                double vy = SkyrimUnits.GuToMeters(c.Y - a.Y);
                double vz = SkyrimUnits.GuToMeters(c.Z - a.Z);

                double cx = uy * vz - uz * vy;
                double cy = uz * vx - ux * vz;
                double cz = ux * vy - uy * vx;

                double area3d = 0.5 * Math.Sqrt(cx * cx + cy * cy + cz * cz);
                double area2d = 0.5 * Math.Abs(cz);
                totalArea3d += area3d;
                totalArea2d += area2d;

                if ((tri.Flags & NavmeshTriangle.Flag.Preferred) != 0)
                {
                    prefCount++;
                    prefArea2d += area2d;
                }
                if ((tri.Flags & NavmeshTriangle.Flag.Water) != 0)
                {
                    waterTriCount++;
                }
            }

            if (verts.Count == 0) { minZ = 0; maxZ = 0; }
            double cxM = verts.Count > 0 ? sumX / verts.Count : 0.0;
            double cyM = verts.Count > 0 ? sumY / verts.Count : 0.0;

            navmeshes.Add(new NavmeshRow(
                FormatKey(nav.FormKey),
                nav.FormKey.ModKey.FileName.String,
                sourcePlugin,
                loadOrder,
                cKey,
                worldspaceKey,
                isInterior,
                gx ?? (!isInterior && verts.Count > 0 ? (int)Math.Floor((cxM * SkyrimUnits.GameUnitsPerMeter) / 4096.0) : null),
                gy ?? (!isInterior && verts.Count > 0 ? (int)Math.Floor((cyM * SkyrimUnits.GameUnitsPerMeter) / 4096.0) : null),
                verts.Count,
                tris.Count,
                totalArea3d,
                totalArea2d,
                prefCount,
                prefArea2d,
                waterTriCount,
                nd.DoorTriangles.Count,
                nd.EdgeLinks.Count,
                minZ,
                maxZ,
                cxM,
                cyM));
        }

        // Placed Instances (Persistent + Temporary)
        ExtractPlacedGroup(cell.Persistent, true, cKey, worldspaceKey, isInterior, gx, gy, sourcePlugin, loadOrder, instances);
        ExtractPlacedGroup(cell.Temporary, false, cKey, worldspaceKey, isInterior, gx, gy, sourcePlugin, loadOrder, instances);
    }

    private static void ExtractLandscape(
        ILandscapeGetter land,
        ILandscapeVertexHeightMapGetter vhgt,
        string worldspaceKey,
        int gx,
        int gy,
        double waterM,
        string sourcePlugin,
        int loadOrder,
        List<TerrainCellRow> terrainCells,
        List<TerrainSampleRow> terrainSamples)
    {
        Span<double> heightsM = stackalloc double[33 * 33];
        var hm = vhgt.HeightMap;
        float rowOffset = vhgt.Offset * 8f;
        double minH = double.MaxValue, maxH = double.MinValue, sumH = 0.0, sumH2 = 0.0;
        int submerged = 0;

        for (int y = 0; y < 33; y++)
        {
            rowOffset += hm[0, y] * 8f;
            float hGu = rowOffset;
            for (int x = 0; x < 33; x++)
            {
                if (x > 0) hGu += hm[x, y] * 8f;
                double hmVal = SkyrimUnits.GuToMeters(hGu);
                heightsM[y * 33 + x] = hmVal;
                if (hmVal < minH) minH = hmVal;
                if (hmVal > maxH) maxH = hmVal;
                sumH += hmVal;
                sumH2 += hmVal * hmVal;
                if (hmVal < waterM) submerged++;
            }
        }

        const int N = 33 * 33;
        double meanH = sumH / N;
        double varH = Math.Max(0.0, (sumH2 / N) - (meanH * meanH));
        double stdH = Math.Sqrt(varH);

        // Vertex spacing = 4096 / 32 = 128 GU = 1.8288 meters!
        const double stepM = 128.0 * SkyrimUnits.MetersPerGameUnit; // 1.8288 m
        Span<double> slopes = stackalloc double[31 * 31];
        int sCount = 0;
        double sumSlope = 0.0, maxSlope = 0.0, sumTri = 0.0;

        for (int y = 1; y < 32; y++)
        {
            for (int x = 1; x < 32; x++)
            {
                double hc = heightsM[y * 33 + x];
                double dzdx = (heightsM[y * 33 + (x + 1)] - heightsM[y * 33 + (x - 1)]) / (2.0 * stepM);
                double dzdy = (heightsM[(y + 1) * 33 + x] - heightsM[(y - 1) * 33 + x]) / (2.0 * stepM);
                double slopeDeg = Math.Atan(Math.Sqrt(dzdx * dzdx + dzdy * dzdy)) * (180.0 / Math.PI);
                slopes[sCount++] = slopeDeg;
                sumSlope += slopeDeg;
                if (slopeDeg > maxSlope) maxSlope = slopeDeg;

                // Terrain Ruggedness Index (mean abs diff from 4 neighbors)
                double tri = (Math.Abs(hc - heightsM[y * 33 + (x - 1)]) +
                              Math.Abs(hc - heightsM[y * 33 + (x + 1)]) +
                              Math.Abs(hc - heightsM[(y - 1) * 33 + x]) +
                              Math.Abs(hc - heightsM[(y + 1) * 33 + x])) * 0.25;
                sumTri += tri;
            }
        }

        slopes[..sCount].Sort();
        double p90Slope = slopes[(int)(sCount * 0.90)];

        terrainCells.Add(new TerrainCellRow(
            FormatKey(land.FormKey),
            land.FormKey.ModKey.FileName.String,
            sourcePlugin,
            loadOrder,
            worldspaceKey,
            gx,
            gy,
            minH,
            maxH,
            meanH,
            stdH,
            sumSlope / sCount,
            p90Slope,
            maxSlope,
            sumTri / sCount,
            waterM,
            (double)submerged / N,
            land.Layers.Count));

        // Sample 4x4 interior grid per cell (every 8 vertices = 14.63 m DEM grid!) for fast LOS & topographic contours
        double cellOriginXM = gx * SkyrimUnits.CellSizeMeters;
        double cellOriginYM = gy * SkyrimUnits.CellSizeMeters;
        for (int sy = 4; sy < 32; sy += 8)
        {
            for (int sx = 4; sx < 32; sx += 8)
            {
                double zM = heightsM[sy * 33 + sx];
                double dzdx = (heightsM[sy * 33 + (sx + 1)] - heightsM[sy * 33 + (sx - 1)]) / (2.0 * stepM);
                double dzdy = (heightsM[(sy + 1) * 33 + sx] - heightsM[(sy - 1) * 33 + sx]) / (2.0 * stepM);
                double sDeg = Math.Atan(Math.Sqrt(dzdx * dzdx + dzdy * dzdy)) * (180.0 / Math.PI);
                terrainSamples.Add(new TerrainSampleRow(
                    sourcePlugin,
                    loadOrder,
                    worldspaceKey,
                    gx,
                    gy,
                    cellOriginXM + sx * stepM,
                    cellOriginYM + sy * stepM,
                    zM,
                    sDeg,
                    zM < waterM));
            }
        }
    }

    private static void ExtractPlacedGroup(
        IReadOnlyList<IPlacedGetter> group,
        bool groupPersistent,
        string cellKey,
        string? worldspaceKey,
        bool isInterior,
        int? cellGx,
        int? cellGy,
        string sourcePlugin,
        int loadOrder,
        List<InstanceRow> instances)
    {
        for (int i = 0; i < group.Count; i++)
        {
            var placed = group[i];
            uint rawFlags = (uint)placed.MajorRecordFlagsRaw;
            bool isDeleted = (rawFlags & 0x00000020u) != 0;
            bool isPersistent = groupPersistent || (rawFlags & 0x00000400u) != 0;
            bool isDisabled = (rawFlags & 0x00000800u) != 0;

            if (placed is IPlacedObjectGetter refr)
            {
                var baseKey = FormatNullableKey(refr.Base.FormKeyNullable) ?? "";
                var pos = refr.Placement?.Position ?? default;
                var rot = refr.Placement?.Rotation ?? default;
                int? gx = cellGx ?? (!isInterior ? (int)Math.Floor(pos.X / 4096.0) : null);
                int? gy = cellGy ?? (!isInterior ? (int)Math.Floor(pos.Y / 4096.0) : null);

                string? refTypeKey = refr.LocationRefTypes is { Count: > 0 } lrt
                    ? FormatNullableKey(lrt[0].FormKeyNullable)
                    : null;

                string? destDoorKey = refr.TeleportDestination != null
                    ? FormatNullableKey(refr.TeleportDestination.Door.FormKey)
                    : null;

                bool isMapMarker = refr.MapMarker != null;
                string? markerType = refr.MapMarker?.Type.ToString();
                bool canTravel = refr.MapMarker != null && (refr.MapMarker.Flags & MapMarker.Flag.CanTravelTo) != 0;
                bool markerVis = refr.MapMarker != null && (refr.MapMarker.Flags & MapMarker.Flag.Visible) != 0;

                instances.Add(new InstanceRow(
                    FormatKey(refr.FormKey),
                    refr.FormKey.ModKey.FileName.String,
                    sourcePlugin,
                    loadOrder,
                    "REFR",
                    baseKey,
                    cellKey,
                    worldspaceKey,
                    isInterior,
                    gx,
                    gy,
                    SkyrimUnits.GuToMeters(pos.X),
                    SkyrimUnits.GuToMeters(pos.Y),
                    SkyrimUnits.GuToMeters(pos.Z),
                    rot.X,
                    rot.Y,
                    rot.Z,
                    refr.Scale ?? 1.0f,
                    isPersistent,
                    isDisabled,
                    isDeleted,
                    FormatNullableKey(refr.Owner.FormKeyNullable),
                    refTypeKey,
                    FormatNullableKey(refr.EncounterZone.FormKeyNullable),
                    refr.Lock?.Level.ToString(),
                    destDoorKey,
                    null, // Resolved in SQL via JOIN on TeleportDestDoorKey -> instances.CellKey!
                    isMapMarker,
                    markerType,
                    canTravel,
                    markerVis));
            }
            else if (placed is IPlacedNpcGetter achr)
            {
                var baseKey = FormatNullableKey(achr.Base.FormKeyNullable) ?? "";
                var pos = achr.Placement?.Position ?? default;
                var rot = achr.Placement?.Rotation ?? default;
                int? gx = cellGx ?? (!isInterior ? (int)Math.Floor(pos.X / 4096.0) : null);
                int? gy = cellGy ?? (!isInterior ? (int)Math.Floor(pos.Y / 4096.0) : null);

                string? refTypeKey = achr.LocationRefTypes is { Count: > 0 } lrt
                    ? FormatNullableKey(lrt[0].FormKeyNullable)
                    : null;

                instances.Add(new InstanceRow(
                    FormatKey(achr.FormKey),
                    achr.FormKey.ModKey.FileName.String,
                    sourcePlugin,
                    loadOrder,
                    "ACHR",
                    baseKey,
                    cellKey,
                    worldspaceKey,
                    isInterior,
                    gx,
                    gy,
                    SkyrimUnits.GuToMeters(pos.X),
                    SkyrimUnits.GuToMeters(pos.Y),
                    SkyrimUnits.GuToMeters(pos.Z),
                    rot.X,
                    rot.Y,
                    rot.Z,
                    achr.Scale ?? 1.0f,
                    isPersistent,
                    isDisabled,
                    isDeleted,
                    FormatNullableKey(achr.Owner.FormKeyNullable),
                    refTypeKey,
                    FormatNullableKey(achr.EncounterZone.FormKeyNullable),
                    null,
                    null,
                    null,
                    false,
                    null,
                    false,
                    false));
            }
        }
    }

    private void ExtractBaseObjects(
        ISkyrimModDisposableGetter mod,
        string sourcePlugin,
        int loadOrder,
        MasterSymbolLookup symbols,
        List<BaseObjectRow> list,
        List<LightRow> lights,
        List<WeatherRow> weathers,
        List<AssetDependencyRow> deps)
    {
        void AddObj(
            IMajorRecordGetter rec,
            string recType,
            bool hasName,
            string? rawModel,
            double? weight,
            int? value,
            string interaction,
            bool playable,
            bool manipulable,
            bool questItem,
            IObjectBoundsGetter? obnd,
            string kws,
            string? subType = null,
            double? extraNum = null)
        {
            var fk = FormatKey(rec.FormKey);
            var mp = SkyrimUnits.NormalizeAssetPath(rawModel, "meshes");
            var cls = _classifier.ClassifyObject(fk, recType, rec.EditorID, mp, kws, subType, questItem);
            double? bw = null, bd = null, bh = null;
            if (obnd != null)
            {
                bw = Math.Abs(SkyrimUnits.GuToMeters(obnd.Second.X - obnd.First.X));
                bd = Math.Abs(SkyrimUnits.GuToMeters(obnd.Second.Y - obnd.First.Y));
                bh = Math.Abs(SkyrimUnits.GuToMeters(obnd.Second.Z - obnd.First.Z));
            }

            list.Add(new BaseObjectRow(
                fk,
                rec.FormKey.ModKey.FileName.String,
                sourcePlugin,
                loadOrder,
                recType,
                rec.EditorID,
                hasName,
                mp,
                cls.Family,
                cls.Subfamily,
                cls.ModularKitFamily,
                cls.ModularPieceRole,
                cls.RuleId,
                cls.Confidence,
                weight,
                value,
                interaction,
                playable,
                manipulable,
                questItem,
                bw,
                bd,
                bh,
                kws,
                subType,
                extraNum));

            if (!string.IsNullOrEmpty(mp))
                deps.Add(new AssetDependencyRow("record_to_mesh", sourcePlugin, fk, mp, "Model"));
        }

        foreach (var r in mod.Statics)
            AddObj(r, "STAT", false, r.Model?.File.GivenPath, null, null, "Static", false, false, false, r.ObjectBounds, "");
        foreach (var r in mod.MoveableStatics)
            AddObj(r, "MSTT", r.Name?.String is { Length: > 0 }, r.Model?.File.GivenPath, null, null, "MovablePhysics", false, true, false, r.ObjectBounds, "");
        foreach (var r in mod.MiscItems)
            AddObj(r, "MISC", r.Name?.String is { Length: > 0 }, r.Model?.File.GivenPath, r.Weight, (int)r.Value, "PickupPhysics", true, true, ((uint)r.MajorRecordFlagsRaw & 0x400u) != 0, r.ObjectBounds, ResolveKeywordsCsv(r.Keywords, symbols));
        foreach (var r in mod.Furniture)
            AddObj(r, "FURN", r.Name?.String is { Length: > 0 }, r.Model?.File.GivenPath, null, null, "UseMarker", true, false, false, r.ObjectBounds, ResolveKeywordsCsv(r.Keywords, symbols), r.WorkbenchData?.BenchType.ToString());
        foreach (var r in mod.Containers)
            AddObj(r, "CONT", r.Name?.String is { Length: > 0 }, r.Model?.File.GivenPath, r.Weight, null, "Container", true, false, false, r.ObjectBounds, "", null, r.Items?.Count ?? 0);
        foreach (var r in mod.Doors)
            AddObj(r, "DOOR", r.Name?.String is { Length: > 0 }, r.Model?.File.GivenPath, null, null, "Door", true, false, false, r.ObjectBounds, "");
        foreach (var r in mod.Activators)
            AddObj(r, "ACTI", r.Name?.String is { Length: > 0 }, r.Model?.File.GivenPath, null, null, "Activate", true, false, false, r.ObjectBounds, ResolveKeywordsCsv(r.Keywords, symbols));
        foreach (var r in mod.Trees)
            AddObj(r, "TREE", r.Name?.String is { Length: > 0 }, r.Model?.File.GivenPath, null, null, r.Ingredient.IsNull ? "StaticTree" : "HarvestableTree", false, false, false, r.ObjectBounds, "");
        foreach (var r in mod.Florae)
            AddObj(r, "FLOR", r.Name?.String is { Length: > 0 }, r.Model?.File.GivenPath, null, null, "HarvestableFlora", true, false, false, r.ObjectBounds, "");
        foreach (var r in mod.Grasses)
            AddObj(r, "GRAS", false, r.Model?.File.GivenPath, null, null, "ProceduralGrass", false, false, false, r.ObjectBounds, "", null, r.Density);
        foreach (var r in mod.Weapons)
        {
            bool nonPlayable = (r.MajorFlags & Weapon.MajorFlag.NonPlayable) != 0 || (r.Data != null && (r.Data.Flags & WeaponData.Flag.NonPlayable) != 0);
            AddObj(r, "WEAP", r.Name?.String is { Length: > 0 }, r.Model?.File.GivenPath, r.BasicStats?.Weight, (int?)(r.BasicStats?.Value), "EquipPickup", !nonPlayable, true, false, r.ObjectBounds, ResolveKeywordsCsv(r.Keywords, symbols), r.Data?.AnimationType.ToString(), r.BasicStats?.Damage);
        }
        foreach (var r in mod.Ammunitions)
        {
            bool nonPlayable = (r.Flags & Ammunition.Flag.NonPlayable) != 0;
            AddObj(r, "AMMO", r.Name?.String is { Length: > 0 }, r.Model?.File.GivenPath, r.Weight, (int)r.Value, "EquipPickup", !nonPlayable, true, false, r.ObjectBounds, ResolveKeywordsCsv(r.Keywords, symbols), "Ammo", r.Damage);
        }
        foreach (var r in mod.Armors)
        {
            bool nonPlayable = (r.MajorFlags & Armor.MajorFlag.NonPlayable) != 0 || (r.BodyTemplate != null && (r.BodyTemplate.Flags & BodyTemplate.Flag.NonPlayable) != 0);
            string armSub = r.BodyTemplate?.ArmorType.ToString() ?? "Clothing";
            var kws = ResolveKeywordsCsv(r.Keywords, symbols);
            if (kws.Contains("Jewelry", StringComparison.OrdinalIgnoreCase)) armSub = "Jewelry";
            else if (kws.Contains("Shield", StringComparison.OrdinalIgnoreCase)) armSub = "Shield";
            AddObj(r, "ARMO", r.Name?.String is { Length: > 0 }, r.WorldModel?.Male?.Model?.File.GivenPath ?? r.WorldModel?.Female?.Model?.File.GivenPath, r.Weight, (int)r.Value, "EquipPickup", !nonPlayable, true, false, r.ObjectBounds, kws, armSub, r.ArmorRating);
        }
        foreach (var r in mod.ArmorAddons)
            AddObj(r, "ARMA", false, r.WorldModel?.Male?.File.GivenPath ?? r.WorldModel?.Female?.File.GivenPath, null, null, "SkinnedAddon", false, false, false, null, "");
        foreach (var r in mod.Ingestibles)
        {
            string alchSub = "Potion";
            if ((r.Flags & Ingestible.Flag.FoodItem) != 0)
                alchSub = (r.ConsumeSound.FormKeyNullable != null && (r.EditorID ?? "").Contains("Wine", StringComparison.OrdinalIgnoreCase) || (r.EditorID ?? "").Contains("Mead", StringComparison.OrdinalIgnoreCase) || (r.EditorID ?? "").Contains("Ale", StringComparison.OrdinalIgnoreCase)) ? "Drink" : "Food";
            else if ((r.Flags & Ingestible.Flag.Poison) != 0)
                alchSub = "Poison";
            AddObj(r, "ALCH", r.Name?.String is { Length: > 0 }, r.Model?.File.GivenPath, r.Weight, (int)r.Value, "ConsumePickup", true, true, false, r.ObjectBounds, ResolveKeywordsCsv(r.Keywords, symbols), alchSub, r.Effects.Count);
        }
        foreach (var r in mod.Ingredients)
            AddObj(r, "INGR", r.Name?.String is { Length: > 0 }, r.Model?.File.GivenPath, r.Weight, (int)r.Value, "ConsumePickup", true, true, false, r.ObjectBounds, ResolveKeywordsCsv(r.Keywords, symbols), "Ingredient", r.Effects.Count);
        foreach (var r in mod.Books)
        {
            string bkSub = "LoreBook";
            if (r.Teaches is IBookSkillGetter) bkSub = "SkillBook";
            else if (r.Teaches is IBookSpellGetter) bkSub = "SpellTome";
            else if ((r.EditorID ?? "").Contains("DLC2BookDungeon", StringComparison.OrdinalIgnoreCase) || (r.EditorID ?? "").Contains("BlackBook", StringComparison.OrdinalIgnoreCase)) bkSub = "BlackBook";
            else if (r.Type == Book.BookType.NoteOrScroll || (r.EditorID ?? "").Contains("Note", StringComparison.OrdinalIgnoreCase) || (r.EditorID ?? "").Contains("Letter", StringComparison.OrdinalIgnoreCase) || (r.EditorID ?? "").Contains("Journal", StringComparison.OrdinalIgnoreCase)) bkSub = "NoteOrJournal";

            int textLen = r.BookText?.String?.Length ?? 0;
            AddObj(r, "BOOK", r.Name?.String is { Length: > 0 }, r.Model?.File.GivenPath, r.Weight, (int)r.Value, "ReadPickup", true, true, false, r.ObjectBounds, ResolveKeywordsCsv(r.Keywords, symbols), bkSub, textLen);
        }
        foreach (var r in mod.TextureSets)
        {
            var fk = FormatKey(r.FormKey);
            AddObj(r, "TXST", false, null, null, null, "TextureSet", false, false, false, r.ObjectBounds, "");
            void AddTx(string? p, string slot)
            {
                var np = SkyrimUnits.NormalizeAssetPath(p, "textures");
                if (!string.IsNullOrEmpty(np))
                    deps.Add(new AssetDependencyRow("txst_to_texture", sourcePlugin, fk, np, slot));
            }
            AddTx(r.Diffuse?.GivenPath, "Diffuse");
            AddTx(r.NormalOrGloss?.GivenPath, "Normal");
            AddTx(r.EnvironmentMaskOrSubsurfaceTint?.GivenPath, "EnvMaskOrSubsurface");
            AddTx(r.GlowOrDetailMap?.GivenPath, "GlowOrDetail");
            AddTx(r.Height?.GivenPath, "Height");
            AddTx(r.Environment?.GivenPath, "Environment");
            AddTx(r.Multilayer?.GivenPath, "Multilayer");
            AddTx(r.BacklightMaskOrSpecular?.GivenPath, "BacklightOrSpec");
        }
        foreach (var r in mod.Spells)
            AddObj(r, "SPEL", r.Name?.String is { Length: > 0 }, null, null, (int)r.BaseCost, "CastSpell", true, false, false, r.ObjectBounds, ResolveKeywordsCsv(r.Keywords, symbols), r.Type.ToString(), r.Effects.Count);
        foreach (var r in mod.ObjectEffects)
            AddObj(r, "ENCH", r.Name?.String is { Length: > 0 }, null, null, (int)r.EnchantmentCost, "Enchantment", true, false, false, r.ObjectBounds, "", r.EnchantType.ToString(), r.Effects.Count);
        foreach (var r in mod.Shouts)
            AddObj(r, "SHOU", r.Name?.String is { Length: > 0 }, null, null, null, "Shout", r.Name?.String is { Length: > 0 }, false, false, null, "", "Shout", r.WordsOfPower.Count);
        foreach (var r in mod.GameSettings)
        {
            double? gVal = r switch
            {
                IGameSettingFloatGetter gf => gf.Data,
                IGameSettingIntGetter gi => gi.Data,
                _ => null
            };
            AddObj(r, "GMST", false, null, null, null, "EngineSetting", false, false, false, null, "", r.EditorID, gVal);
        }

        // Lights (LIGH)
        foreach (var r in mod.Lights)
        {
            var fk = FormatKey(r.FormKey);
            var mp = SkyrimUnits.NormalizeAssetPath(r.Model?.File.GivenPath, "meshes");
            bool canCarry = (r.Flags & Light.Flag.CanBeCarried) != 0;
            AddObj(r, "LIGH", r.Name?.String is { Length: > 0 }, r.Model?.File.GivenPath, r.Weight, (int)r.Value, canCarry ? "CarryLight" : "LightEmitter", canCarry, canCarry, false, r.ObjectBounds, "", null, SkyrimUnits.GuToMeters(r.Radius));

            bool omniShadow = (r.Flags & Light.Flag.ShadowOmnidirectional) != 0;
            bool hemiShadow = (r.Flags & Light.Flag.ShadowHemisphere) != 0;
            bool spotShadow = (r.Flags & Light.Flag.ShadowSpotlight) != 0;
            bool castsShadow = omniShadow || hemiShadow || spotShadow;
            string lType = spotShadow || r.Flags.ToString().Contains("Spot", StringComparison.OrdinalIgnoreCase) ? "Spotlight"
                         : hemiShadow ? "ShadowHemisphere"
                         : omniShadow ? "ShadowOmnidirectional"
                         : "Omnidirectional";

            lights.Add(new LightRow(
                fk,
                r.FormKey.ModKey.FileName.String,
                sourcePlugin,
                loadOrder,
                r.EditorID,
                mp,
                lType,
                SkyrimUnits.GuToMeters(r.Radius),
                r.Color.R,
                r.Color.G,
                r.Color.B,
                r.FadeValue,
                r.FOV,
                SkyrimUnits.GuToMeters(r.NearClip),
                castsShadow,
                (r.Flags & Light.Flag.Flicker) != 0 || (r.Flags & Light.Flag.FlickerSlow) != 0,
                (r.Flags & Light.Flag.Pulse) != 0 || (r.Flags & Light.Flag.PulseSlow) != 0,
                (r.Flags & Light.Flag.PortalStrict) != 0,
                canCarry,
                r.Time,
                r.Weight,
                (int)r.Value,
                r.Flags.ToString()));
        }

        // Weathers (WTHR) & Climates (CLMT)
        foreach (var w in mod.Weathers)
        {
            weathers.Add(new WeatherRow(
                FormatKey(w.FormKey),
                w.FormKey.ModKey.FileName.String,
                sourcePlugin,
                loadOrder,
                "WTHR",
                w.EditorID,
                w.Flags.ToString(),
                w.WindSpeed.Value,
                w.WindDirection,
                SkyrimUnits.GuToMeters(w.FogDistanceDayNear),
                SkyrimUnits.GuToMeters(w.FogDistanceDayFar),
                SkyrimUnits.GuToMeters(w.FogDistanceNightNear),
                SkyrimUnits.GuToMeters(w.FogDistanceNightFar),
                0,
                0,
                JsonSerializer.Serialize(new { soundCount = w.Sounds.Count, cloudLayers = w.Clouds.Count })));
        }
        foreach (var c in mod.Climates)
        {
            weathers.Add(new WeatherRow(
                FormatKey(c.FormKey),
                c.FormKey.ModKey.FileName.String,
                sourcePlugin,
                loadOrder,
                "CLMT",
                c.EditorID,
                "Climate",
                0,
                0,
                0,
                0,
                0,
                0,
                c.SunriseBegin.Hour * 60 + c.SunriseBegin.Minute,
                c.SunsetEnd.Hour * 60 + c.SunsetEnd.Minute,
                JsonSerializer.Serialize(new { weatherTypes = c.WeatherTypes?.Count ?? 0, moons = c.Moons.ToString(), phaseLen = c.PhaseLength })));
        }
    }

    private static void ExtractPopulationAndAi(
        ISkyrimModDisposableGetter mod,
        string sourcePlugin,
        int loadOrder,
        MasterSymbolLookup symbols,
        List<NpcDefinitionRow> npcDefs,
        List<NpcFactionRow> npcFactions,
        List<NpcPackageRow> npcPackages,
        List<NpcPackageLinkRow> npcPkgLinks,
        List<NpcRelationshipRow> npcRels,
        List<FactionRow> factions)
    {
        foreach (var f in mod.Factions)
        {
            bool isVendor = (f.Flags & Faction.FactionFlag.Vendor) != 0;
            bool tracksCrime = (f.Flags & Faction.FactionFlag.TrackCrime) != 0;
            bool hidden = (f.Flags & Faction.FactionFlag.HiddenFromPC) != 0;
            factions.Add(new FactionRow(
                FormatKey(f.FormKey),
                f.FormKey.ModKey.FileName.String,
                sourcePlugin,
                loadOrder,
                f.EditorID,
                f.Name?.String is { Length: > 0 },
                isVendor,
                FormatNullableKey(f.MerchantContainer.FormKeyNullable),
                f.VendorValues?.StartHour,
                f.VendorValues?.EndHour,
                f.VendorLocation?.Radius != null ? SkyrimUnits.GuToMeters(f.VendorLocation.Radius) : null,
                f.VendorValues?.OnlyBuysStolenItems ?? false,
                tracksCrime,
                hidden));
        }

        foreach (var rel in mod.Relationships)
        {
            npcRels.Add(new NpcRelationshipRow(
                FormatKey(rel.FormKey),
                rel.FormKey.ModKey.FileName.String,
                sourcePlugin,
                loadOrder,
                rel.EditorID,
                FormatKey(rel.Parent.FormKey),
                FormatKey(rel.Child.FormKey),
                rel.Rank.ToString(),
                FormatNullableKey(rel.AssociationType.FormKeyNullable),
                (rel.Flags & Relationship.Flag.Secret) != 0));
        }

        foreach (var pkg in mod.Packages)
        {
            var fk = FormatKey(pkg.FormKey);
            bool isScheduled = pkg.ScheduleHour >= 0 || pkg.ScheduleDayOfWeek != Package.DayOfWeek.Any || pkg.ScheduleMonth >= 0 || pkg.ScheduleDate > 0;
            var procs = string.Join(",", pkg.ProcedureTree.Select(p => p.ProcedureType).Where(s => !string.IsNullOrEmpty(s)).Distinct());
            var intr = pkg.InterruptOverride.ToString();
            var cat = SemanticClassifier.ClassifyAiPackage(pkg.EditorID, procs, intr, isScheduled);

            // Inspect Package Data dictionary for target references (beds, furniture, locations) without exporting text
            string? targetSummary = null;
            if (pkg.Data.Count > 0)
            {
                var summaries = new List<string>();
                foreach (var kv in pkg.Data)
                {
                    if (kv.Value is IAPackageTargetGetter pt)
                        summaries.Add(pt.GetType().Name.Replace("BinaryOverlay", ""));
                    else if (kv.Value is PackageDataLocation pdl && pdl.Location?.Target != null)
                        summaries.Add("Loc:" + pdl.Location.Target.GetType().Name.Replace("BinaryOverlay", ""));
                }
                if (summaries.Count > 0)
                    targetSummary = string.Join(";", summaries.Take(5));
            }

            npcPackages.Add(new NpcPackageRow(
                fk,
                pkg.FormKey.ModKey.FileName.String,
                sourcePlugin,
                loadOrder,
                pkg.EditorID,
                FormatNullableKey(pkg.OwnerQuest.FormKeyNullable),
                cat,
                intr,
                isScheduled,
                pkg.ScheduleMonth,
                (int)pkg.ScheduleDayOfWeek,
                pkg.ScheduleHour,
                pkg.ScheduleMinute,
                pkg.ScheduleDurationInMinutes,
                pkg.Conditions.Count,
                (pkg.Flags & Package.Flag.MustComplete) != 0,
                (pkg.Flags & Package.Flag.OncePerDay) != 0,
                procs,
                targetSummary));
        }

        foreach (var npc in mod.Npcs)
        {
            var fk = FormatKey(npc.FormKey);
            var cfg = npc.Configuration;
            var flags = cfg.Flags;
            bool hasName = npc.Name?.String is { Length: > 0 };
            bool isUnique = (flags & NpcConfiguration.Flag.Unique) != 0;
            bool isEssential = (flags & NpcConfiguration.Flag.Essential) != 0;
            bool isProtected = (flags & NpcConfiguration.Flag.Protected) != 0;
            bool isRespawn = (flags & NpcConfiguration.Flag.Respawn) != 0;
            bool isSummonable = (flags & NpcConfiguration.Flag.Summonable) != 0;
            bool isGhost = (flags & NpcConfiguration.Flag.IsGhost) != 0;
            bool isFemale = (flags & NpcConfiguration.Flag.Female) != 0;
            bool usesTemplate = cfg.TemplateFlags != 0 && !npc.Template.IsNull;

            var raceKey = FormatKey(npc.Race.FormKey);
            symbols.Races.TryGetValue(raceKey, out var raceEd);
            var classKey = FormatKey(npc.Class.FormKey);
            symbols.Classes.TryGetValue(classKey, out var classEd);

            bool isChild = (raceEd ?? "").Contains("Child", StringComparison.OrdinalIgnoreCase);
            string npcCat = ClassifyNpcBiologicalCategory(raceEd ?? "");

            var facEds = new List<string>(npc.Factions.Count);
            foreach (var rp in npc.Factions)
            {
                var fKey = FormatKey(rp.Faction.FormKey);
                npcFactions.Add(new NpcFactionRow(fk, sourcePlugin, loadOrder, fKey, rp.Rank));
                if (symbols.Factions.TryGetValue(fKey, out var fed))
                    facEds.Add(fed);
            }

            for (int pIdx = 0; pIdx < npc.Packages.Count; pIdx++)
            {
                var pKey = FormatNullableKey(npc.Packages[pIdx].FormKeyNullable);
                if (pKey != null)
                    npcPkgLinks.Add(new NpcPackageLinkRow(fk, sourcePlugin, loadOrder, pIdx, pKey));
            }

            var (sector, prof) = SemanticClassifier.ClassifyNpcProfession(npc.EditorID, classEd, raceEd, isChild, facEds);

            bool isPcMult = cfg.Level is IPcLevelMultGetter;
            double lvlVal = cfg.Level switch
            {
                INpcLevelGetter nl => nl.Level,
                IPcLevelMultGetter pm => pm.LevelMult,
                _ => 1.0
            };

            npcDefs.Add(new NpcDefinitionRow(
                fk,
                npc.FormKey.ModKey.FileName.String,
                sourcePlugin,
                loadOrder,
                "NPC_",
                npc.EditorID,
                hasName,
                isUnique,
                isEssential,
                isProtected,
                isRespawn,
                isSummonable,
                isGhost,
                isFemale,
                isChild,
                raceKey,
                raceEd,
                npcCat,
                classKey,
                classEd,
                sector,
                prof,
                FormatNullableKey(npc.CrimeFaction.FormKeyNullable),
                FormatNullableKey(npc.DefaultOutfit.FormKeyNullable),
                FormatNullableKey(npc.Voice.FormKeyNullable),
                FormatNullableKey(npc.CombatStyle.FormKeyNullable),
                isPcMult,
                lvlVal,
                cfg.CalcMinLevel,
                cfg.CalcMaxLevel,
                npc.Packages.Count,
                npc.Factions.Count,
                npc.Items?.Count ?? 0,
                npc.ActorEffect?.Count ?? 0,
                usesTemplate));
        }

        foreach (var lvln in mod.LeveledNpcs)
        {
            npcDefs.Add(new NpcDefinitionRow(
                FormatKey(lvln.FormKey),
                lvln.FormKey.ModKey.FileName.String,
                sourcePlugin,
                loadOrder,
                "LVLN",
                lvln.EditorID,
                false,
                false,
                false,
                false,
                true,
                false,
                false,
                false,
                false,
                null,
                null,
                "LeveledList",
                null,
                null,
                "Lista Nivelada",
                "Spawn Dinâmico (LVLN)",
                null,
                null,
                null,
                null,
                false,
                0,
                0,
                0,
                0,
                0,
                lvln.Entries?.Count ?? 0,
                0,
                false));
        }
    }

    private static string ClassifyNpcBiologicalCategory(string raceEd)
    {
        var r = raceEd.ToLowerInvariant();
        if (r.Contains("dragon") && !r.Contains("priest")) return "Dragon";
        if (r.Contains("draugr") || r.Contains("skeleton") || r.Contains("dragonpriest") || r.Contains("ghost") || r.Contains("wisp") || r.Contains("shade")) return "Undead";
        if (r.Contains("dwarven")) return "Automaton";
        if (r.Contains("wolf") || r.Contains("bear") || r.Contains("deer") || r.Contains("elk") || r.Contains("fox") || r.Contains("goat") || r.Contains("cow") || r.Contains("horse") || r.Contains("dog") || r.Contains("chicken") || r.Contains("hare") || r.Contains("sabrecat") || r.Contains("skeever") || r.Contains("slaughterfish") || r.Contains("mudcrab") || r.Contains("horker") || r.Contains("mammoth") || r.Contains("hawk")) return "Animal";
        if (r.Contains("nord") || r.Contains("imperial") || r.Contains("breton") || r.Contains("redguard") || r.Contains("darkelf") || r.Contains("highelf") || r.Contains("woodelf") || r.Contains("orc") || r.Contains("khajiit") || r.Contains("argonian") || r.Contains("elder") || r.Contains("snowelf") || r.Contains("dremora") || r.Contains("afflicted")) return "Humanoid";
        return "Creature";
    }

    private static void ExtractQuestsAndNarrative(
        ISkyrimModDisposableGetter mod,
        string sourcePlugin,
        int loadOrder,
        List<QuestRow> quests,
        List<QuestStageRow> stages,
        List<QuestObjectiveRow> objectives,
        List<QuestDependencyRow> deps)
    {
        // Count scenes & dialogue topics per quest without reading proprietary text!
        var sceneCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var sc in mod.Scenes)
        {
            var qk = FormatNullableKey(sc.Quest.FormKeyNullable);
            if (qk != null) sceneCounts[qk] = sceneCounts.GetValueOrDefault(qk) + 1;
        }

        var topicCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var infoCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var dt in mod.DialogTopics)
        {
            var qk = FormatNullableKey(dt.Quest.FormKeyNullable);
            if (qk != null)
            {
                topicCounts[qk] = topicCounts.GetValueOrDefault(qk) + 1;
                infoCounts[qk] = infoCounts.GetValueOrDefault(qk) + dt.Responses.Count;
            }
        }

        // Story Manager Quest Nodes -> Quest bindings
        foreach (var smqn in mod.StoryManagerQuestNodes)
        {
            var nodeKey = FormatKey(smqn.FormKey);
            foreach (var qe in smqn.Quests)
            {
                var qk = FormatNullableKey(qe.Quest.FormKeyNullable);
                if (qk != null)
                    deps.Add(new QuestDependencyRow(qk, sourcePlugin, "StoryManagerNode", nodeKey, smqn.EditorID));
            }
        }

        foreach (var q in mod.Quests)
        {
            var fk = FormatKey(q.FormKey);
            bool hasName = q.Name?.String is { Length: > 0 };
            bool startEnabled = (q.Flags & Quest.Flag.StartGameEnabled) != 0;
            bool runOnce = (q.Flags & Quest.Flag.RunOnce) != 0;
            bool repStages = (q.Flags & Quest.Flag.AllowRepeatedStages) != 0;
            string? evtCode = q.Event.HasValue ? q.Event.Value.Type : null;
            string qtRaw = q.Type.ToString();

            int locAliases = 0, refAliases = 0;
            foreach (var al in q.Aliases)
            {
                if (al.Type == QuestAlias.TypeEnum.Location) locAliases++;
                else refAliases++;

                if (al.ForcedReference.FormKeyNullable is { IsNull: false } fr)
                    deps.Add(new QuestDependencyRow(fk, sourcePlugin, "ForcedReferenceAlias", FormatKey(fr), al.Name));
                if (al.SpecificLocation.FormKeyNullable is { IsNull: false } sl)
                    deps.Add(new QuestDependencyRow(fk, sourcePlugin, "SpecificLocationAlias", FormatKey(sl), al.Name));
            }

            // Inspect quest conditions for prerequisite quests (GetQuestCompleted, GetStageDone, GetStage, GetQuestRunning)
            void ScanConds(IEnumerable<IConditionGetter> conds, string ctx)
            {
                foreach (var c in conds)
                {
                    if (c.Data is IGetStageDoneConditionDataGetter gsd && gsd.Quest.Link.FormKeyNullable is { IsNull: false } q1 && FormatKey(q1) != fk)
                        deps.Add(new QuestDependencyRow(fk, sourcePlugin, "PrerequisiteQuest", FormatKey(q1), $"{ctx}:StageDone({gsd.Stage})"));
                    else if (c.Data is IGetQuestCompletedConditionDataGetter gqc && gqc.Quest.Link.FormKeyNullable is { IsNull: false } q2 && FormatKey(q2) != fk)
                        deps.Add(new QuestDependencyRow(fk, sourcePlugin, "PrerequisiteQuest", FormatKey(q2), $"{ctx}:QuestCompleted"));
                    else if (c.Data is IGetStageConditionDataGetter gs && gs.Quest.Link.FormKeyNullable is { IsNull: false } q3 && FormatKey(q3) != fk)
                        deps.Add(new QuestDependencyRow(fk, sourcePlugin, "PrerequisiteQuest", FormatKey(q3), $"{ctx}:GetStage"));
                }
            }
            ScanConds(q.DialogConditions, "Dialog");
            ScanConds(q.EventConditions, "Event");

            foreach (var st in q.Stages)
            {
                int condCnt = 0;
                bool hasComp = false, hasFail = false;
                foreach (var le in st.LogEntries)
                {
                    condCnt += le.Conditions.Count;
                    if ((le.Flags & QuestLogEntry.Flag.CompleteQuest) != 0) hasComp = true;
                    if ((le.Flags & QuestLogEntry.Flag.FailQuest) != 0) hasFail = true;
                    ScanConds(le.Conditions, $"Stage{st.Index}");
                }
                stages.Add(new QuestStageRow(fk, sourcePlugin, loadOrder, st.Index, st.LogEntries.Count, hasComp, hasFail, condCnt));
            }

            foreach (var obj in q.Objectives)
            {
                var targetAliases = string.Join(",", obj.Targets.Select(t => t.AliasID.ToString(CultureInfo.InvariantCulture)));
                objectives.Add(new QuestObjectiveRow(fk, sourcePlugin, loadOrder, obj.Index, obj.Targets.Count, targetAliases));
            }

            var (qCat, isPlayable, isRadiant, isWe, motive) = SemanticClassifier.ClassifyQuest(
                q.EditorID, hasName, qtRaw, q.Stages.Count, q.Objectives.Count, runOnce, evtCode);

            quests.Add(new QuestRow(
                fk,
                q.FormKey.ModKey.FileName.String,
                sourcePlugin,
                loadOrder,
                q.EditorID,
                hasName,
                qtRaw,
                qCat,
                isPlayable,
                isRadiant,
                isWe,
                startEnabled,
                runOnce,
                repStages,
                q.Priority,
                q.Stages.Count,
                q.Objectives.Count,
                q.Aliases.Count,
                locAliases,
                refAliases,
                q.DialogConditions.Count + q.EventConditions.Count,
                sceneCounts.GetValueOrDefault(fk),
                topicCounts.GetValueOrDefault(fk),
                infoCounts.GetValueOrDefault(fk),
                q.VirtualMachineAdapter != null && q.VirtualMachineAdapter.Scripts.Count > 0,
                evtCode,
                motive));
        }
    }

    private static string ResolveKeywordsCsv(IReadOnlyList<IFormLinkGetter<IKeywordGetter>>? kws, MasterSymbolLookup symbols)
    {
        if (kws is not { Count: > 0 }) return "";
        var list = new List<string>(kws.Count);
        for (int i = 0; i < kws.Count; i++)
        {
            var k = FormatKey(kws[i].FormKey);
            list.Add(symbols.Keywords.TryGetValue(k, out var ed) ? ed : k);
        }
        return string.Join(",", list);
    }

    public static string SanitizeSlug(string name) =>
        string.Concat(name.Select(ch => char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : '_'));
}
