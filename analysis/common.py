"""Common DuckDB, scope-filtering, statistical, and epistemic helpers for World Archaeologist v0.1."""
from __future__ import annotations

import json
import math
import os
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

import duckdb
import numpy as np
import pyarrow as pa
import pyarrow.parquet as pq

SCOPE_PLUGINS: dict[str, list[str]] = {
    "vanilla": ["Skyrim.esm"],
    "base-update": ["Skyrim.esm", "Update.esm"],
    "dawnguard": ["Skyrim.esm", "Update.esm", "Dawnguard.esm"],
    "hearthfires": ["Skyrim.esm", "Update.esm", "HearthFires.esm"],
    "dragonborn": ["Skyrim.esm", "Update.esm", "Dragonborn.esm"],
    "official-dlc": ["Skyrim.esm", "Update.esm", "Dawnguard.esm", "HearthFires.esm", "Dragonborn.esm"],
    "free-cc": [
        "Skyrim.esm",
        "Update.esm",
        "Dawnguard.esm",
        "HearthFires.esm",
        "Dragonborn.esm",
        "_ResourcePack.esl",
        "ccBGSSSE001-Fish.esm",
        "ccQDRSSE001-SurvivalMode.esl",
        "ccBGSSSE037-Curios.esl",
        "ccBGSSSE025-AdvDSGS.esm",
    ],
}

BASE_ARCHIVES = [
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
    "Skyrim - Shaders.bsa",
]

FREE_CC_ARCHIVES = BASE_ARCHIVES + [
    "_ResourcePack.bsa", "ccBGSSSE001-Fish.bsa", "ccQDRSSE001-SurvivalMode.bsa",
    "ccBGSSSE037-Curios.bsa", "ccBGSSSE025-AdvDSGS.bsa",
]


def configure_process() -> None:
    """Also bound direct Python entry points, not only CLI-spawned children."""
    for name in ("OMP_NUM_THREADS", "OPENBLAS_NUM_THREADS", "MKL_NUM_THREADS", "NUMEXPR_NUM_THREADS"):
        os.environ[name] = "2"
    if os.name == "nt":
        import ctypes
        from ctypes import wintypes
        kernel = ctypes.windll.kernel32
        kernel.GetCurrentProcess.restype = wintypes.HANDLE
        kernel.SetPriorityClass.argtypes = (wintypes.HANDLE, wintypes.DWORD)
        kernel.SetPriorityClass(kernel.GetCurrentProcess(), 0x4000)


configure_process()


def connect_parquet_views(parquet_dir: Path, scope: str) -> duckdb.DuckDBPyConnection:
    """Create an in-memory DuckDB connection bounded to 2 threads / 4GB with raw + effective Winning-Override views for `scope`."""
    con = duckdb.connect(":memory:")
    con.execute("SET threads = 2;")
    con.execute("SET memory_limit = '4GB';")

    if scope not in SCOPE_PLUGINS:
        raise ValueError(f"Unsupported analytical scope: {scope}")
    plugins = SCOPE_PLUGINS[scope]
    plugins_sql = ", ".join(f"'{p}'" for p in plugins)

    archives = FREE_CC_ARCHIVES if scope == "free-cc" else BASE_ARCHIVES
    arch_sql = ", ".join(f"'{a}'" for a in archives)
    archives_filter = f"ArchiveName IN ({arch_sql})"

    tables = [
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
        "asset_dependencies",
    ]

    for t in tables:
        t_dir = parquet_dir / t
        if t_dir.exists() and any(t_dir.glob("*.parquet")):
            glob_path = str(t_dir / "*.parquet").replace("\\", "/").replace("'", "''")
            con.execute(f"CREATE VIEW raw_{t} AS SELECT * FROM read_parquet('{glob_path}', union_by_name=true);")

    # Winning-override effective views strictly restricted to `plugins` in load order, excluding deleted records!
    def create_winning_view(view_name: str, raw_table: str, key_col: str = "FormKey", extra_where: str = "1=1") -> None:
        exists = con.execute(
            f"SELECT COUNT(*) FROM information_schema.tables WHERE table_name = 'raw_{raw_table}';"
        ).fetchone()[0]
        if not exists:
            return
        # Resolve tombstones in the complete record census BEFORE looking for a
        # specialized row. A deleted override can have no specialized payload.
        eligible = ""
        if raw_table != "records":
            eligible = """AND EXISTS (SELECT 1 FROM eff_records r
                WHERE r.FormKey = t.FormKey AND r.SourcePlugin = t.SourcePlugin
                AND NOT r.IsDeleted)"""
        materialization = "TEMP TABLE" if raw_table in ("records", "instances") else "VIEW"
        con.execute(f"""
            CREATE {materialization} {view_name} AS
            SELECT *
            FROM (
                SELECT *,
                       ROW_NUMBER() OVER (PARTITION BY {key_col} ORDER BY LoadOrderIndex DESC) AS _rn
                FROM raw_{raw_table} t
                WHERE SourcePlugin IN ({plugins_sql}) AND {extra_where} {eligible}
            )
            WHERE _rn = 1;
        """)

    create_winning_view("eff_records", "records")
    create_winning_view("eff_worldspaces", "worldspaces")
    create_winning_view("eff_cells", "cells")
    create_winning_view("eff_terrain_cells", "terrain_cells", key_col="WorldspaceKey || ':' || CAST(GridX AS VARCHAR) || ',' || CAST(GridY AS VARCHAR)")
    create_winning_view("eff_navmeshes", "navmeshes")
    create_winning_view("eff_locations", "locations")
    create_winning_view("eff_regions", "regions")
    create_winning_view("eff_base_objects", "base_objects")
    create_winning_view("eff_instances", "instances")
    create_winning_view("eff_lights", "lights")
    create_winning_view("eff_weathers", "weathers")
    create_winning_view("eff_npcs", "npc_definitions")
    create_winning_view("eff_packages", "npc_packages")
    create_winning_view("eff_relationships", "npc_relationships")
    create_winning_view("eff_factions", "factions")
    create_winning_view("eff_quests", "quests")
    create_winning_view("eff_recipes", "recipes")

    # Embedded child collections belong to the winning parent, including when
    # an override empties a collection. Never union obsolete child rows.
    for child, parent, key in [
        ("npc_factions", "eff_npcs", "NpcFormKey"),
        ("npc_package_links", "eff_npcs", "NpcFormKey"),
        ("quest_stages", "eff_quests", "QuestFormKey"),
        ("quest_objectives", "eff_quests", "QuestFormKey"),
        ("quest_dependencies", "eff_quests", "SourceQuestKey"),
    ]:
        if con.execute("SELECT count(*) FROM information_schema.tables WHERE table_name=?", [f"raw_{child}"]).fetchone()[0]:
            # Story Manager bindings are owned by SMQN, not QUST; their owner
            # provenance was not exported. Exclude them from this effective view.
            extra = "AND c.DependencyKind <> 'StoryManagerNode'" if child == "quest_dependencies" else ""
            con.execute(f"""CREATE VIEW eff_{child} AS SELECT c.* FROM raw_{child} c
                JOIN {parent} p ON c.{key}=p.FormKey AND c.SourcePlugin=p.SourcePlugin {extra}""")

    # Versioned, deterministic corrections over the immutable v0.1 cache.
    # Equivalent predicates live in SemanticClassifier for future extractions.
    if con.execute("SELECT count(*) FROM information_schema.tables WHERE table_name='eff_base_objects'").fetchone()[0]:
        con.execute("ALTER VIEW eff_base_objects RENAME TO cached_base_objects")
        con.execute("""CREATE VIEW eff_base_objects AS SELECT * REPLACE (
            CASE WHEN SemanticFamily='Marcadores técnicos' THEN false ELSE IsManipulable END AS IsManipulable,
            CASE WHEN RecordType='MISC' AND lower(coalesce(EditorId,''))='gold001' THEN 'Economia'
                 WHEN RecordType='MISC' AND lower(coalesce(EditorId,'')) LIKE 'bonehuman%' THEN 'Restos biológicos'
                 WHEN RecordType='MISC' AND lower(coalesce(EditorId,'')) LIKE 'ruinedbook%' THEN 'Livros e objetos culturais'
                 WHEN RecordType='FLOR' AND lower(coalesce(EditorId,'') || coalesce(ModelPath,'')) LIKE '%coinpurse%' THEN 'Economia'
                 ELSE SemanticFamily END AS SemanticFamily,
            CASE WHEN RecordType='MISC' AND lower(coalesce(EditorId,''))='gold001' THEN 'Moeda'
                 WHEN RecordType='MISC' AND lower(coalesce(EditorId,'')) LIKE 'bonehuman%' THEN 'Osso humano'
                 WHEN RecordType='MISC' AND lower(coalesce(EditorId,'')) LIKE 'ruinedbook%' THEN 'Livro arruinado'
                 ELSE SemanticSubfamily END AS SemanticSubfamily
        ) FROM cached_base_objects""")
    if con.execute("SELECT count(*) FROM information_schema.tables WHERE table_name='eff_quests'").fetchone()[0]:
        con.execute("ALTER VIEW eff_quests RENAME TO cached_quests")
        con.execute("""CREATE VIEW eff_quests AS SELECT * REPLACE (
            IsPlayableQuest AND HasDisplayName AND ObjectiveCount>0 AND StageCount>0 AS IsPlayableQuest
        ) FROM cached_quests""")

    # Terrain samples scoped to winning plugin per cell
    if con.execute("SELECT COUNT(*) FROM information_schema.tables WHERE table_name = 'raw_terrain_samples';").fetchone()[0]:
        con.execute(f"""
            CREATE VIEW eff_terrain_samples AS
            SELECT s.*
            FROM raw_terrain_samples s
            JOIN eff_terrain_cells tc
              ON s.WorldspaceKey = tc.WorldspaceKey
             AND s.GridX = tc.GridX
             AND s.GridY = tc.GridY
             AND s.SourcePlugin = tc.SourcePlugin
            WHERE s.SourcePlugin IN ({plugins_sql});
        """)

    # Scoped archives / meshes / textures (winning archive in order if duplicate path across BSAs)
    if con.execute("SELECT COUNT(*) FROM information_schema.tables WHERE table_name = 'raw_archives';").fetchone()[0]:
        con.execute(f"CREATE VIEW eff_archives AS SELECT * FROM raw_archives WHERE {archives_filter};")
    if con.execute("SELECT COUNT(*) FROM information_schema.tables WHERE table_name = 'raw_archive_files';").fetchone()[0]:
        con.execute(f"CREATE VIEW eff_archive_files AS SELECT * FROM raw_archive_files WHERE {archives_filter};")
    if con.execute("SELECT COUNT(*) FROM information_schema.tables WHERE table_name = 'raw_meshes';").fetchone()[0]:
        arch_where = f"SourceArchive IN ({arch_sql})"
        con.execute(f"""
            CREATE VIEW eff_meshes AS
            SELECT * FROM (
                SELECT *, ROW_NUMBER() OVER (PARTITION BY MeshPath ORDER BY SourceArchive DESC) AS _rn,
                    COUNT(DISTINCT Sha256Hash) OVER (PARTITION BY MeshPath) > 1 AS ArchiveConflict
                FROM raw_meshes WHERE {arch_where}
            ) WHERE _rn = 1;
        """)
    if con.execute("SELECT COUNT(*) FROM information_schema.tables WHERE table_name = 'raw_textures';").fetchone()[0]:
        arch_where = f"SourceArchive IN ({arch_sql})"
        con.execute(f"""
            CREATE VIEW eff_textures AS
            SELECT * FROM (
                SELECT *, ROW_NUMBER() OVER (PARTITION BY TexturePath ORDER BY SourceArchive DESC) AS _rn,
                    COUNT(DISTINCT Sha256Hash) OVER (PARTITION BY TexturePath) > 1 AS ArchiveConflict
                FROM raw_textures WHERE {arch_where}
            ) WHERE _rn = 1;
        """)

    # Asset views above are representatives of distinct paths, NOT proven runtime
    # winners: archive priority / loose files were not captured. Expose conflicts.
    if con.execute("SELECT count(*) FROM information_schema.tables WHERE table_name='raw_asset_dependencies'").fetchone()[0]:
        con.execute("""CREATE VIEW eff_asset_dependencies AS
            SELECT d.* FROM raw_asset_dependencies d JOIN eff_base_objects b
              ON d.SourceId=b.FormKey AND d.SourcePluginOrArchive=b.SourcePlugin
              WHERE d.SourceKind='record_to_mesh'
            UNION ALL
            SELECT d.* FROM raw_asset_dependencies d JOIN eff_meshes m
              ON d.SourceId=m.MeshPath AND d.SourcePluginOrArchive=m.SourceArchive
              WHERE d.SourceKind='mesh_to_texture' AND NOT m.ArchiveConflict""")
    return con


def query_records(con: duckdb.DuckDBPyConnection, sql: str) -> list[dict[str, Any]]:
    return con.execute(sql).fetch_arrow_table().to_pylist()


def query_to_parquet(con: duckdb.DuckDBPyConnection, sql: str, out_path: Path) -> list[dict[str, Any]]:
    tbl = con.execute(sql).fetch_arrow_table()
    export = tbl
    if out_path.parent.name in SCOPE_PLUGINS:
        export = tbl.append_column("Scope", pa.array([out_path.parent.name] * tbl.num_rows, type=pa.string()))
    pq.write_table(export, out_path, compression="zstd")
    return tbl.to_pylist()


def write_parquet_rows(rows: list[dict[str, Any]], out_path: Path) -> None:
    if not rows:
        if out_path.exists():
            out_path.unlink()
        return
    tbl = pa.Table.from_pylist(rows)
    if out_path.parent.name in SCOPE_PLUGINS:
        tbl = tbl.append_column("Scope", pa.array([out_path.parent.name] * tbl.num_rows))
    pq.write_table(tbl, out_path, compression="zstd")


def distribution_stats(values: list[float] | np.ndarray) -> dict[str, float | int]:
    arr = np.asarray([v for v in values if v is not None and not math.isnan(float(v))], dtype=np.float64)
    if arr.size == 0:
        return {"count": 0, "mean": 0.0, "std": 0.0, "min": 0.0, "p10": 0.0, "p25": 0.0, "median": 0.0, "p75": 0.0, "p90": 0.0, "p95": 0.0, "max": 0.0}
    return {
        "count": int(arr.size),
        "mean": round(float(np.mean(arr)), 4),
        "std": round(float(np.std(arr)), 4),
        "min": round(float(np.min(arr)), 4),
        "p10": round(float(np.percentile(arr, 10)), 4),
        "p25": round(float(np.percentile(arr, 25)), 4),
        "median": round(float(np.percentile(arr, 50)), 4),
        "p75": round(float(np.percentile(arr, 75)), 4),
        "p90": round(float(np.percentile(arr, 90)), 4),
        "p95": round(float(np.percentile(arr, 95)), 4),
        "max": round(float(np.max(arr)), 4),
    }


def gini_coefficient(values: list[float] | np.ndarray) -> float:
    arr = np.asarray([v for v in values if v is not None and v >= 0], dtype=np.float64)
    if arr.size == 0 or np.sum(arr) == 0:
        return 0.0
    arr = np.sort(arr)
    n = arr.size
    idx = np.arange(1, n + 1)
    return round(float((np.sum((2 * idx - n - 1) * arr)) / (n * np.sum(arr))), 4)


class ObservationRecorder:
    def __init__(self, run_id: str, scope: str) -> None:
        self.run_id = run_id
        self.scope = scope
        self.items: list[dict[str, Any]] = []

    def add(
        self,
        metric_id: str,
        metric_name: str,
        domain: str,
        definition: str,
        unit: str,
        source: str,
        method: str,
        observation_count: int,
        epistemic_category: str,
        numeric_value: float | None = None,
        text_value: str | None = None,
        formula: str | None = None,
        exclusions: str = "Excludes deleted records; overrides resolved by load order.",
        limitations: str = "Static ESM/BSA metadata. Not observed gameplay; semantic families and biological/interior categories are deterministic naming/keyword inferences. See METRIC_DEFINITIONS.md for group-specific limitations.",
        distribution: dict[str, Any] | None = None,
    ) -> None:
        self.items.append({
            "RunId": self.run_id,
            "MetricId": metric_id,
            "MetricName": metric_name,
            "Domain": domain,
            "Scope": self.scope,
            "Definition": definition,
            "Unit": unit,
            "Source": source,
            "Method": method,
            "Formula": formula,
            "ObservationCount": int(observation_count),
            "Exclusions": exclusions,
            "Limitations": limitations,
            "EpistemicCategory": epistemic_category,
            "NumericValue": round(float(numeric_value), 6) if numeric_value is not None and not math.isnan(float(numeric_value)) else None,
            "TextValue": text_value,
            "DistributionJson": json.dumps(distribution, ensure_ascii=False) if distribution is not None else None,
            "RecordedAt": datetime.now(timezone.utc).isoformat(),
        })
