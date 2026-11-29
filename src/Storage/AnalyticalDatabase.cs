using System.Globalization;
using System.Text.Json;
using DuckDB.NET.Data;
using WorldArchaeologist.Core;

namespace WorldArchaeologist.Storage;

public sealed class AnalyticalDatabase : IDisposable
{
    private readonly DuckDBConnection _conn;
    public string DatabasePath { get; }
    public string ParquetRootDir { get; }

    public AnalyticalDatabase(string dbPath, string parquetRootDir, int threads = 2, string memoryLimit = "4GB")
    {
        DatabasePath = Path.GetFullPath(dbPath);
        ParquetRootDir = Path.GetFullPath(parquetRootDir);
        Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
        Directory.CreateDirectory(ParquetRootDir);

        _conn = new DuckDBConnection($"Data Source={DatabasePath}");
        _conn.Open();

        ExecuteNonQuery($"SET threads = {Math.Max(1, threads)};");
        ExecuteNonQuery($"SET memory_limit = '{memoryLimit}';");
    }

    public DuckDBConnection Connection => _conn;

    public void InitializeSchema(string schemaSqlPath)
    {
        var sql = File.ReadAllText(schemaSqlPath);
        ExecuteNonQuery(sql);
    }

    public void ExecuteNonQuery(string sql)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    public T? ExecuteScalar<T>(string sql)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = sql;
        var val = cmd.ExecuteScalar();
        if (val == null || val is DBNull) return default;
        return (T)Convert.ChangeType(val, typeof(T), CultureInfo.InvariantCulture);
    }

    public List<Dictionary<string, object?>> QueryRows(string sql)
    {
        var list = new List<Dictionary<string, object?>>();
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = sql;
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < reader.FieldCount; i++)
            {
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }
            list.Add(row);
        }
        return list;
    }

    public bool HasValidCheckpoint(string checkpointKey, string sourceStamp)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT parquet_dir FROM extraction_checkpoints WHERE checkpoint_key = $1 AND source_hash_or_stamp = $2;";
        cmd.Parameters.Add(new DuckDBParameter(checkpointKey));
        cmd.Parameters.Add(new DuckDBParameter(sourceStamp));
        var res = cmd.ExecuteScalar() as string;
        return !string.IsNullOrEmpty(res) && Directory.Exists(res);
    }

    public void SaveCheckpoint(string checkpointKey, string sourceStamp, string parquetDir, long rowCount, long elapsedMs)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = @"
            INSERT OR REPLACE INTO extraction_checkpoints
            (checkpoint_key, source_hash_or_stamp, parquet_dir, row_count, elapsed_ms, completed_at)
            VALUES ($1, $2, $3, $4, $5, CURRENT_TIMESTAMP);";
        cmd.Parameters.Add(new DuckDBParameter(checkpointKey));
        cmd.Parameters.Add(new DuckDBParameter(sourceStamp));
        cmd.Parameters.Add(new DuckDBParameter(parquetDir));
        cmd.Parameters.Add(new DuckDBParameter(rowCount));
        cmd.Parameters.Add(new DuckDBParameter(elapsedMs));
        cmd.ExecuteNonQuery();
    }

    public void SaveInstallation(GameInstallation inst)
    {
        using (var cmd = _conn.CreateCommand())
        {
            cmd.CommandText = @"
                INSERT OR REPLACE INTO installations
                (installation_id, game_code, discovery_source, install_path, data_path, executable_path, executable_version,
                 steam_build_id, has_anniversary_full_pack, free_cc_plugin_count, external_mod_count, loose_override_count, discovered_at)
                VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10, $11, $12, $13);";
            cmd.Parameters.Add(new DuckDBParameter(inst.InstallationId));
            cmd.Parameters.Add(new DuckDBParameter(inst.GameCode));
            cmd.Parameters.Add(new DuckDBParameter(inst.DiscoverySource));
            cmd.Parameters.Add(new DuckDBParameter(inst.InstallPath));
            cmd.Parameters.Add(new DuckDBParameter(inst.DataPath));
            cmd.Parameters.Add(new DuckDBParameter(inst.ExecutablePath));
            cmd.Parameters.Add(new DuckDBParameter(inst.ExecutableVersion));
            cmd.Parameters.Add(new DuckDBParameter(inst.SteamBuildId ?? ""));
            cmd.Parameters.Add(new DuckDBParameter(inst.HasAnniversaryFullPack));
            cmd.Parameters.Add(new DuckDBParameter(inst.FreeCcPluginCount));
            cmd.Parameters.Add(new DuckDBParameter(inst.ExternalModCount));
            cmd.Parameters.Add(new DuckDBParameter(inst.LooseOverrideCount));
            cmd.Parameters.Add(new DuckDBParameter(inst.DiscoveredAt.UtcDateTime));
            cmd.ExecuteNonQuery();
        }

        using var tx = _conn.BeginTransaction();
        foreach (var sf in inst.SourceFiles)
        {
            using var cmd = _conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                INSERT OR REPLACE INTO source_files
                (installation_id, relative_path, file_kind, content_layer, size_bytes, last_modified_utc, sha256_hash)
                VALUES ($1, $2, $3, $4, $5, $6, $7);";
            cmd.Parameters.Add(new DuckDBParameter(inst.InstallationId));
            cmd.Parameters.Add(new DuckDBParameter(sf.RelativePath));
            cmd.Parameters.Add(new DuckDBParameter(sf.FileKind));
            cmd.Parameters.Add(new DuckDBParameter(sf.ContentLayer));
            cmd.Parameters.Add(new DuckDBParameter(sf.SizeBytes));
            cmd.Parameters.Add(new DuckDBParameter(sf.LastModifiedUtc.UtcDateTime));
            cmd.Parameters.Add(new DuckDBParameter(sf.Sha256Hash ?? ""));
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public void SavePluginMetadata(
        string pluginName,
        string fileKind,
        string contentLayer,
        int canonicalOrder,
        long sizeBytes,
        string sha256Hash,
        bool isLightMaster,
        IReadOnlyList<string> masters,
        long headerRecordCount)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = @"
            INSERT OR REPLACE INTO plugins
            (plugin_name, file_kind, content_layer, canonical_load_order, size_bytes, sha256_hash, is_light_master, master_list_json, header_record_count, extracted_at)
            VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, CURRENT_TIMESTAMP);";
        cmd.Parameters.Add(new DuckDBParameter(pluginName));
        cmd.Parameters.Add(new DuckDBParameter(fileKind));
        cmd.Parameters.Add(new DuckDBParameter(contentLayer));
        cmd.Parameters.Add(new DuckDBParameter(canonicalOrder));
        cmd.Parameters.Add(new DuckDBParameter(sizeBytes));
        cmd.Parameters.Add(new DuckDBParameter(sha256Hash));
        cmd.Parameters.Add(new DuckDBParameter(isLightMaster));
        cmd.Parameters.Add(new DuckDBParameter(JsonSerializer.Serialize(masters)));
        cmd.Parameters.Add(new DuckDBParameter(headerRecordCount));
        cmd.ExecuteNonQuery();
    }

    public void MaterializeParquetTables()
    {
        string[] tableNames =
        [
            "records",
            "worldspaces",
            "cells",
            "terrain_cells",
            "terrain_samples",
            "navmeshes",
            "locations",
            "regions",
            "base_objects",
            "instances",
            "lights",
            "weathers",
            "npc_definitions",
            "npc_factions",
            "npc_packages",
            "npc_package_links",
            "npc_relationships",
            "factions",
            "quests",
            "quest_stages",
            "quest_objectives",
            "quest_dependencies",
            "recipes",
            "archives",
            "archive_files",
            "meshes",
            "textures",
            "asset_dependencies"
        ];

        foreach (var table in tableNames)
        {
            var dir = Path.Combine(ParquetRootDir, table);
            if (!Directory.Exists(dir)) continue;
            var files = Directory.GetFiles(dir, "*.parquet");
            if (files.Length == 0) continue;

            var glob = Path.Combine(dir, "*.parquet").Replace('\\', '/').Replace("'", "''");
            ExecuteNonQuery($"CREATE OR REPLACE TABLE {table} AS SELECT * FROM read_parquet('{glob}', union_by_name=true);");
        }

        // Create explicit record_overrides view if records exists
        var hasRecords = ExecuteScalar<long>("SELECT COUNT(*) FROM information_schema.tables WHERE table_name = 'records';");
        if (hasRecords > 0)
        {
            ExecuteNonQuery(@"
                CREATE OR REPLACE VIEW record_overrides AS
                SELECT
                    FormKey AS form_key,
                    RecordType AS record_type,
                    EditorId AS editor_id,
                    OriginPlugin AS origin_plugin,
                    SourcePlugin AS override_plugin,
                    LoadOrderIndex AS load_order_index,
                    IsDeleted AS is_deleted,
                    IsInitiallyDisabled AS is_initially_disabled
                FROM records
                WHERE IsOverride = true;
            ");
        }
    }

    public void RecordRunStart(string runId, string installationId, string scope, string domain, ArchaeologistConfig cfg)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = @"
            INSERT OR REPLACE INTO analysis_runs
            (run_id, installation_id, scope, domain, started_at, status, tool_version, config_json)
            VALUES ($1, $2, $3, $4, CURRENT_TIMESTAMP, 'RUNNING', '0.1.0', $5);";
        cmd.Parameters.Add(new DuckDBParameter(runId));
        cmd.Parameters.Add(new DuckDBParameter(installationId));
        cmd.Parameters.Add(new DuckDBParameter(scope));
        cmd.Parameters.Add(new DuckDBParameter(domain));
        cmd.Parameters.Add(new DuckDBParameter(JsonSerializer.Serialize(cfg)));
        cmd.ExecuteNonQuery();
    }

    public void RecordRunComplete(string runId, string status, long elapsedMs, double peakMemoryMb)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = @"
            UPDATE analysis_runs
            SET completed_at = CURRENT_TIMESTAMP,
                status = $1,
                elapsed_ms = $2,
                peak_memory_mb = $3
            WHERE run_id = $4;";
        cmd.Parameters.Add(new DuckDBParameter(status));
        cmd.Parameters.Add(new DuckDBParameter(elapsedMs));
        cmd.Parameters.Add(new DuckDBParameter(peakMemoryMb));
        cmd.Parameters.Add(new DuckDBParameter(runId));
        cmd.ExecuteNonQuery();
    }

    public void SaveMetricObservations(IEnumerable<MetricObservation> observations)
    {
        using var tx = _conn.BeginTransaction();
        foreach (var m in observations)
        {
            using var cmd = _conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                INSERT OR REPLACE INTO metric_observations
                (run_id, metric_id, metric_name, domain, scope, definition, unit, source, method, formula,
                 observation_count, exclusions, limitations, epistemic_category, numeric_value, text_value, distribution_json, recorded_at)
                VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10, $11, $12, $13, $14, $15, $16, $17, CURRENT_TIMESTAMP);";
            cmd.Parameters.Add(new DuckDBParameter(m.RunId));
            cmd.Parameters.Add(new DuckDBParameter(m.MetricId));
            cmd.Parameters.Add(new DuckDBParameter(m.MetricName));
            cmd.Parameters.Add(new DuckDBParameter(m.Domain));
            cmd.Parameters.Add(new DuckDBParameter(m.Scope));
            cmd.Parameters.Add(new DuckDBParameter(m.Definition));
            cmd.Parameters.Add(new DuckDBParameter(m.Unit));
            cmd.Parameters.Add(new DuckDBParameter(m.Source));
            cmd.Parameters.Add(new DuckDBParameter(m.Method));
            cmd.Parameters.Add(new DuckDBParameter(m.Formula ?? ""));
            cmd.Parameters.Add(new DuckDBParameter(m.ObservationCount));
            cmd.Parameters.Add(new DuckDBParameter(m.Exclusions));
            cmd.Parameters.Add(new DuckDBParameter(m.Limitations));
            cmd.Parameters.Add(new DuckDBParameter(m.EpistemicCategory.ToString()));
            if (m.NumericValue.HasValue && !double.IsNaN(m.NumericValue.Value) && !double.IsInfinity(m.NumericValue.Value))
                cmd.Parameters.Add(new DuckDBParameter(m.NumericValue.Value));
            else
                cmd.Parameters.Add(new DuckDBParameter(DBNull.Value));
            cmd.Parameters.Add(new DuckDBParameter(m.TextValue ?? ""));
            cmd.Parameters.Add(new DuckDBParameter(m.DistributionJson ?? ""));
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public void Dispose() => _conn.Dispose();
}
