using System.Diagnostics;
using System.Text.Json;
using WorldArchaeologist.Analysis;
using WorldArchaeologist.Core;
using WorldArchaeologist.Extractors.Skyrim;
using WorldArchaeologist.Normalization;
using WorldArchaeologist.Reporting;
using WorldArchaeologist.Storage;

namespace WorldArchaeologist.Cli;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        try
        {
            return await RunAsync(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[ERROR] {ex.Message}");
            Console.Error.WriteLine(ex.StackTrace);
            return 1;
        }
    }

    private static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintUsage();
            return 0;
        }

        var command = args[0].ToLowerInvariant();
        var opts = ParseOptions(args.Skip(1).ToArray());

        var projectRoot = ResolveProjectRoot();
        var config = LoadConfig(projectRoot, opts);

        if (config.LowPriorityProcess)
        {
            try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
        }

        var dataRoot = Path.IsPathRooted(config.OutputDirectory)
            ? config.OutputDirectory
            : Path.Combine(projectRoot, config.OutputDirectory);
        var dbPath = Path.Combine(dataRoot, "archaeologist.duckdb");
        var parquetDir = Path.Combine(dataRoot, "parquet");
        var schemaPath = Path.Combine(projectRoot, "schemas", "001_analytical_schema.sql");

        if (command == "clean")
        {
            if (Directory.Exists(dataRoot))
            {
                Directory.Delete(dataRoot, recursive: true);
                Console.WriteLine($"[clean] Removed generated analytical data at '{dataRoot}'. Skyrim installation untouched.");
            }
            else
            {
                Console.WriteLine($"[clean] Nothing to clean at '{dataRoot}'.");
            }
            return 0;
        }

        if (command == "discover")
        {
            var inst = SkyrimInstallationDiscoverer.Discover(config.GameDirectory, config.ComputeBsaFullSha256);
            Console.WriteLine("=== AGI Research — World Archaeologist v0.1.1 | Installation Discovery ===");
            Console.WriteLine($"Installation ID   : {inst.InstallationId}");
            Console.WriteLine($"Discovery Source  : {inst.DiscoverySource}");
            Console.WriteLine($"Install Path      : {inst.InstallPath}");
            Console.WriteLine($"Data Path         : {inst.DataPath}");
            Console.WriteLine($"Executable        : {inst.ExecutableVersion} (Steam BuildID: {inst.SteamBuildId ?? "N/A"})");
            Console.WriteLine($"Source Files      : {inst.SourceFiles.Count} ({inst.SourceFiles.Count(f => f.FileKind == "plugin")} plugins, {inst.SourceFiles.Count(f => f.FileKind == "archive")} archives)");
            Console.WriteLine($"Free CC Plugins   : {inst.FreeCcPluginCount} | Paid AE CC: {inst.PaidCcPluginCount} (Full AE={inst.HasAnniversaryFullPack})");
            Console.WriteLine($"External Mods     : {inst.ExternalModCount} | Loose Asset Overrides: {inst.LooseOverrideCount}");
            return 0;
        }

        var scopeStr = opts.GetValueOrDefault("scope", "official-dlc");
        var scope = ContentScopeResolver.ParseScope(scopeStr);

        if (command == "inspect")
        {
            var inst = SkyrimInstallationDiscoverer.Discover(config.GameDirectory, config.ComputeBsaFullSha256);
            var runId = $"inspect-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}";
            var manifest = SkyrimInstallationDiscoverer.CreateProvenanceManifest(runId, inst, scope, config);
            var manifestPath = Path.Combine(dataRoot, "manifests", $"provenance_{scope.ToCliSlug()}.json");
            SkyrimInstallationDiscoverer.SaveProvenanceManifest(manifest, manifestPath);

            using var db = new AnalyticalDatabase(dbPath, parquetDir, config.DuckDbThreads, config.DuckDbMemoryLimit);
            db.InitializeSchema(schemaPath);
            db.SaveInstallation(inst);

            Console.WriteLine($"=== Provenance Manifest Saved: {manifestPath} ===");
            Console.WriteLine($"Requested Scope   : {scope.ToCliSlug()}");
            Console.WriteLine($"Effective Plugins : ({manifest.EffectivePlugins.Count}) {string.Join(", ", manifest.EffectivePlugins)}");
            Console.WriteLine($"Effective BSAs    : ({manifest.EffectiveArchives.Count}) {string.Join(", ", manifest.EffectiveArchives)}");
            foreach (var sf in inst.SourceFiles.Where(f => f.FileKind == "plugin"))
            {
                Console.WriteLine($"  - {sf.RelativePath,-38} | {sf.ContentLayer,-12} | {sf.SizeBytes,12:N0} B | SHA256={sf.Sha256Hash?[..16]}...");
            }
            return 0;
        }

        if (command == "status")
        {
            if (!File.Exists(dbPath))
            {
                Console.WriteLine($"[status] No local database found yet at '{dbPath}'. Run 'extract' first.");
                return 0;
            }
            using var db = new AnalyticalDatabase(dbPath, parquetDir, config.DuckDbThreads, config.DuckDbMemoryLimit);
            db.InitializeSchema(schemaPath);
            var checkpoints = db.QueryRows("SELECT checkpoint_key, row_count, elapsed_ms, completed_at FROM extraction_checkpoints ORDER BY completed_at;");
            Console.WriteLine($"=== Database Status: {dbPath} ===");
            Console.WriteLine($"Checkpoints Completed: {checkpoints.Count}");
            foreach (var cp in checkpoints)
                Console.WriteLine($"  - {cp["checkpoint_key"],-42} | rows={cp["row_count"],10} | {cp["elapsed_ms"],7} ms | {cp["completed_at"]}");

            var runs = db.QueryRows("SELECT run_id, scope, domain, status, elapsed_ms, peak_memory_mb FROM analysis_runs ORDER BY started_at DESC LIMIT 10;");
            Console.WriteLine($"Recent Runs: {runs.Count}");
            foreach (var r in runs)
                Console.WriteLine($"  - {r["run_id"],-28} | scope={r["scope"],-13} | domain={r["domain"],-10} | {r["status"],-9} | {r["elapsed_ms"]} ms | peak={r["peak_memory_mb"]:F1} MB");
            return 0;
        }

        if (command == "extract")
        {
            var sw = Stopwatch.StartNew();
            var inst = SkyrimInstallationDiscoverer.Discover(config.GameDirectory, config.ComputeBsaFullSha256);
            var runId = $"extract-{scope.ToCliSlug()}-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}";
            var manifest = SkyrimInstallationDiscoverer.CreateProvenanceManifest(runId, inst, scope, config);
            var manifestPath = Path.Combine(dataRoot, "manifests", $"provenance_{scope.ToCliSlug()}.json");
            SkyrimInstallationDiscoverer.SaveProvenanceManifest(manifest, manifestPath);

            using var db = new AnalyticalDatabase(dbPath, parquetDir, config.DuckDbThreads, config.DuckDbMemoryLimit);
            db.InitializeSchema(schemaPath);
            db.SaveInstallation(inst);
            db.RecordRunStart(runId, inst.InstallationId, scope.ToCliSlug(), "extract", config);

            Console.WriteLine($"=== Extracting Skyrim SE | Scope={scope.ToCliSlug()} | MaxConcurrency={config.MaxConcurrency} ===");
            var overridesFile = Path.Combine(projectRoot, config.ClassificationOverridesPath);
            var classifier = new SemanticClassifier(overridesFile);

            var pluginExtractor = new SkyrimPluginExtractor(db, classifier);
            await pluginExtractor.ExtractPluginsAsync(inst.DataPath, manifest.EffectivePlugins, config.EnableCacheReuse);

            bool skipArchives = opts.ContainsKey("skip-archives");
            if (!skipArchives)
            {
                var archiveExtractor = new SkyrimArchiveExtractor(db);
                await archiveExtractor.ExtractArchivesAsync(inst.DataPath, manifest.EffectiveArchives, config.MaxConcurrency, config.EnableCacheReuse);
            }

            Console.WriteLine("  [materializing] Registering columnar Parquet tables into DuckDB...");
            db.MaterializeParquetTables();

            sw.Stop();
            double peakMb = Process.GetCurrentProcess().PeakWorkingSet64 / (1024.0 * 1024.0);
            db.RecordRunComplete(runId, "COMPLETED", sw.ElapsedMilliseconds, peakMb);
            Console.WriteLine($"=== Extraction Complete in {sw.Elapsed.TotalSeconds:F2}s | Peak Working Set: {peakMb:F1} MiB ===");
            return 0;
        }

        if (command == "analyze")
        {
            var domain = opts.GetValueOrDefault("domain", "all").ToLowerInvariant();
            var sw = Stopwatch.StartNew();
            var runId = $"analyze-{domain}-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}";

            string instId = "unknown";
            using (var db = new AnalyticalDatabase(dbPath, parquetDir, config.DuckDbThreads, config.DuckDbMemoryLimit))
            {
                db.InitializeSchema(schemaPath);
                instId = db.ExecuteScalar<string>("SELECT installation_id FROM installations LIMIT 1;") ?? "skyrim-se";
                db.RecordRunStart(runId, instId, scope.ToCliSlug(), domain, config);
                var engine = new AnalysisEngine(db, projectRoot);
                await engine.RunDomainAsync(domain, scope, runId);

                // Ingest generated observations & analytical parquet tables into DuckDB
                IngestAnalyticalOutputsIntoDuckDb(db, projectRoot);

                sw.Stop();
                double peakMb = Process.GetCurrentProcess().PeakWorkingSet64 / (1024.0 * 1024.0);
                db.RecordRunComplete(runId, "COMPLETED", sw.ElapsedMilliseconds, peakMb);
                Console.WriteLine($"=== Analysis '{domain}' ({scope.ToCliSlug()}) completed in {sw.Elapsed.TotalSeconds:F2}s | Peak RAM: {peakMb:F1} MiB ===");
            }
            return 0;
        }

        if (command == "report")
        {
            var sw = Stopwatch.StartNew();
            var runId = $"report-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}";
            using var db = new AnalyticalDatabase(dbPath, parquetDir, config.DuckDbThreads, config.DuckDbMemoryLimit);
            db.InitializeSchema(schemaPath);
            var gen = new ReportGenerator(db, projectRoot);
            await gen.GenerateAllReportsAsync(scope, runId);
            IngestAnalyticalOutputsIntoDuckDb(db, projectRoot);
            IngestVerificationClaimsIntoDuckDb(db, projectRoot);
            sw.Stop();
            Console.WriteLine($"=== Reports & Dashboard generated in {sw.Elapsed.TotalSeconds:F2}s ===");
            return 0;
        }

        if (command == "validate")
        {
            using (var db = new AnalyticalDatabase(dbPath, parquetDir, config.DuckDbThreads, config.DuckDbMemoryLimit))
            {
                db.InitializeSchema(schemaPath);
                var status = RunValidationChecks(db, projectRoot);
                if (status != 0) return status;
            }
            var psi = new ProcessStartInfo
            {
                FileName = Path.Combine(projectRoot, ".venv", "Scripts", "python.exe"),
                WorkingDirectory = projectRoot,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add(Path.Combine(projectRoot, "analysis", "validate_outputs.py"));
            using var validation = Process.Start(psi) ?? throw new InvalidOperationException("Could not start cross-artifact validation.");
            try { validation.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
            await validation.WaitForExitAsync();
            return validation.ExitCode;
        }

        PrintUsage();
        return 1;
    }

    private static void IngestAnalyticalOutputsIntoDuckDb(AnalyticalDatabase db, string projectRoot)
    {
        var outDir = Path.Combine(projectRoot, "reports", "artifacts");
        if (!Directory.Exists(outDir)) return;

        var scopedDir = Path.Combine(outDir, "scopes");
        var analyticalFiles = Directory.Exists(scopedDir)
            ? Directory.EnumerateFiles(scopedDir, "*.parquet", SearchOption.AllDirectories)
            : Directory.EnumerateFiles(outDir, "*.parquet");
        foreach (var group in analyticalFiles.GroupBy(Path.GetFileNameWithoutExtension))
        {
            var tbl = group.Key;
            var paths = string.Join(",", group.Select(p => "'" + p.Replace('\\', '/').Replace("'", "''") + "'"));
            db.ExecuteNonQuery($"CREATE OR REPLACE TABLE {tbl} AS SELECT * FROM read_parquet([{paths}], union_by_name=true);");
        }

        var obsJson = Path.Combine(outDir, "metric_observations.json");
        if (File.Exists(obsJson))
        {
            var items = JsonSerializer.Deserialize<List<MetricObservation>>(
                File.ReadAllText(obsJson),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } });
            if (items is { Count: > 0 })
            {
                db.ExecuteNonQuery("DELETE FROM metric_observations;");
                db.SaveMetricObservations(items);
            }
        }
    }

    private static void IngestVerificationClaimsIntoDuckDb(AnalyticalDatabase db, string projectRoot)
    {
        var pq = Path.Combine(projectRoot, "reports", "artifacts", "verification_claims.parquet");
        if (File.Exists(pq))
        {
            var safe = pq.Replace('\\', '/').Replace("'", "''");
            db.ExecuteNonQuery($"CREATE OR REPLACE TABLE verification_claims AS SELECT * FROM read_parquet('{safe}');");
        }
    }

    private static int RunValidationChecks(AnalyticalDatabase db, string projectRoot)
    {
        Console.WriteLine("=== AGI World Archaeologist — Scientific Validation Suite ===");
        int failures = 0;

        void Check(string name, Func<(bool Ok, string Detail)> fn)
        {
            try
            {
                var (ok, detail) = fn();
                Console.WriteLine($"  [{(ok ? "PASS" : "FAIL")}] {name}: {detail}");
                if (!ok) failures++;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  [FAIL] {name}: {ex.Message}");
                failures++;
            }
        }

        Check("Skyrim.esm extracted & non-empty", () =>
        {
            var cnt = db.ExecuteScalar<long>("SELECT COUNT(*) FROM records WHERE SourcePlugin = 'Skyrim.esm';");
            return (cnt > 800_000, $"Skyrim.esm major records = {cnt:N0}");
        });

        Check("Overrides never counted as origin definitions", () =>
        {
            var bad = db.ExecuteScalar<long>("SELECT COUNT(*) FROM records WHERE IsOriginDefinition = true AND IsOverride = true;");
            var ov = db.ExecuteScalar<long>("SELECT COUNT(*) FROM records WHERE IsOverride = true;");
            return (bad == 0 && ov > 0, $"Overrides={ov:N0}, overlapping origin+override={bad}");
        });

        Check("Tamriel exterior cell grid integrity", () =>
        {
            var cnt = db.ExecuteScalar<long>("SELECT COUNT(*) FROM terrain_cells WHERE SourcePlugin = 'Skyrim.esm' AND WorldspaceKey = 'Skyrim.esm:00003C';");
            return (cnt == 11186, $"Tamriel LAND cells = {cnt:N0} (expected 11,186 = 119x94)");
        });

        Check("Throat of the World summit elevation consistency", () =>
        {
            var maxZM = db.ExecuteScalar<double>("SELECT MAX(MaxHeightM) FROM terrain_cells WHERE SourcePlugin = 'Skyrim.esm' AND WorldspaceKey = 'Skyrim.esm:00003C';");
            var asl = SkyrimUnits.MetersToAboveSeaLevel(maxZM);
            return (asl is > 760.0 and < 766.0, $"Max LAND Z = {maxZM:F2} m ({asl:F2} m above Sea of Ghosts)");
        });

        Check("NIF meshes & DDS textures extracted", () =>
        {
            var mCnt = db.ExecuteScalar<long>("SELECT COUNT(*) FROM meshes;");
            var tCnt = db.ExecuteScalar<long>("SELECT COUNT(*) FROM textures;");
            return (mCnt > 18000 && tCnt > 30000, $"Meshes={mCnt:N0}, Textures={tCnt:N0}");
        });

        Check("Dashboard HTML artifact exists & self-contained", () =>
        {
            var dash = Path.Combine(projectRoot, "reports", "skyrim_world_archaeology_atlas.html");
            bool ok = File.Exists(dash) && new FileInfo(dash).Length > 30_000;
            return (ok, ok ? $"{dash} ({new FileInfo(dash).Length / 1024:N0} KiB)" : "Not yet generated");
        });

        return failures == 0 ? 0 : 2;
    }

    private static string ResolveProjectRoot()
    {
        var cur = new DirectoryInfo(AppContext.BaseDirectory);
        while (cur != null)
        {
            if (File.Exists(Path.Combine(cur.FullName, "WorldArchaeologist.slnx")) || File.Exists(Path.Combine(cur.FullName, "WorldArchaeologist.sln")))
                return cur.FullName;
            cur = cur.Parent;
        }
        return Directory.GetCurrentDirectory();
    }

    private static ArchaeologistConfig LoadConfig(string projectRoot, Dictionary<string, string> opts)
    {
        var cfg = new ArchaeologistConfig();
        var cfgPath = opts.GetValueOrDefault("config") ?? Path.Combine(projectRoot, "config", "world-archaeologist.json");
        if (File.Exists(cfgPath))
        {
            var loaded = JsonSerializer.Deserialize<ArchaeologistConfig>(
                File.ReadAllText(cfgPath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (loaded != null) cfg = loaded;
        }

        if (opts.TryGetValue("game-dir", out var gd)) cfg.GameDirectory = gd;
        if (opts.TryGetValue("output", out var od)) cfg.OutputDirectory = od;
        if (opts.TryGetValue("concurrency", out var cc) && int.TryParse(cc, out int cVal)) cfg.MaxConcurrency = Math.Clamp(cVal, 1, 16);
        if (opts.ContainsKey("no-cache")) cfg.EnableCacheReuse = false;
        if (opts.ContainsKey("include-mods")) cfg.IncludeExternalMods = true;
        if (opts.ContainsKey("full-bsa-hash")) cfg.ComputeBsaFullSha256 = true;

        return cfg;
    }

    private static Dictionary<string, string> ParseOptions(string[] args)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (!a.StartsWith("--", StringComparison.Ordinal)) continue;
            var key = a[2..];
            if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                dict[key] = args[++i];
            }
            else
            {
                dict[key] = "true";
            }
        }
        return dict;
    }

    private static void PrintUsage()
    {
        Console.WriteLine(@"AGI Research — World Archaeologist v0.1.1
Usage:
  world-archaeologist discover [--game-dir <path>]
  world-archaeologist inspect --game skyrim-se [--scope <vanilla|base-update|dawnguard|hearthfires|dragonborn|official-dlc|free-cc>]
  world-archaeologist extract --game skyrim-se --scope <scope> [--concurrency 2] [--skip-archives] [--no-cache]
  world-archaeologist analyze --domain <assets|world|interiors|population|quests|lighting|dungeons|economy|all> [--scope <scope>]
  world-archaeologist report [--scope <scope>]
  world-archaeologist validate [--scope <scope>]
  world-archaeologist status
  world-archaeologist clean");
    }
}
