"""Common DuckDB, scope-filtering, statistical, and epistemic helpers for World Archaeologist v0.1."""
from __future__ import annotations

import json
import math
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


def connect_parquet_views(parquet_dir: Path, scope: str) -> duckdb.DuckDBPyConnection:
    """Create an in-memory DuckDB connection bounded to 2 threads / 4GB with raw + effective Winning-Override views for `scope`."""
    con = duckdb.connect(":memory:")
    con.execute("SET threads = 2;")
    con.execute("SET memory_limit = '4GB';")

    plugins = SCOPE_PLUGINS.get(scope, SCOPE_PLUGINS["official-dlc"])
    plugins_sql = ", ".join(f"'{p}'" for p in plugins)

    if scope == "free-cc":
        archives_filter = "1=1"
    else:
        arch_sql = ", ".join(f"'{a}'" for a in BASE_ARCHIVES)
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
            glob_path = str(t_dir / "*.parquet").replace("\\", "/")
            con.execute(f"CREATE VIEW raw_{t} AS SELECT * FROM read_parquet('{glob_path}', union_by_name=true);")

    # Winning-override effective views strictly restricted to `plugins` in load order, excluding deleted records!
    def create_winning_view(view_name: str, raw_table: str, key_col: str = "FormKey", extra_where: str = "1=1") -> None:
        exists = con.execute(
            f"SELECT COUNT(*) FROM information_schema.tables WHERE table_name = 'raw_{raw_table}';"
        ).fetchone()[0]
        if not exists:
            return
        con.execute(f"""
            CREATE VIEW {view_name} AS
            SELECT *
            FROM (
                SELECT *,
                       ROW_NUMBER() OVER (PARTITION BY {key_col} ORDER BY LoadOrderIndex DESC) AS _rn
                FROM raw_{raw_table}
                WHERE SourcePlugin IN ({plugins_sql}) AND {extra_where}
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
        arch_where = "1=1" if scope == "free-cc" else f"SourceArchive IN ({', '.join(repr(a) for a in BASE_ARCHIVES)})"
        con.execute(f"""
            CREATE VIEW eff_meshes AS
            SELECT * FROM (
                SELECT *, ROW_NUMBER() OVER (PARTITION BY MeshPath ORDER BY SourceArchive DESC) AS _rn
                FROM raw_meshes WHERE {arch_where}
            ) WHERE _rn = 1;
        """)
    if con.execute("SELECT COUNT(*) FROM information_schema.tables WHERE table_name = 'raw_textures';").fetchone()[0]:
        arch_where = "1=1" if scope == "free-cc" else f"SourceArchive IN ({', '.join(repr(a) for a in BASE_ARCHIVES)})"
        con.execute(f"""
            CREATE VIEW eff_textures AS
            SELECT * FROM (
                SELECT *, ROW_NUMBER() OVER (PARTITION BY TexturePath ORDER BY SourceArchive DESC) AS _rn
                FROM raw_textures WHERE {arch_where}
            ) WHERE _rn = 1;
        """)

    return con


def query_records(con: duckdb.DuckDBPyConnection, sql: str) -> list[dict[str, Any]]:
    return con.execute(sql).fetch_arrow_table().to_pylist()


def query_to_parquet(con: duckdb.DuckDBPyConnection, sql: str, out_path: Path) -> list[dict[str, Any]]:
    tbl = con.execute(sql).fetch_arrow_table()
    if tbl.num_rows > 0:
        pq.write_table(tbl, out_path, compression="zstd")
    return tbl.to_pylist()


def write_parquet_rows(rows: list[dict[str, Any]], out_path: Path) -> None:
    if not rows:
        return
    tbl = pa.Table.from_pylist(rows)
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
        limitations: str = "Static ESM/BSA inspection.",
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
