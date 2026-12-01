"""Asset Observatory, Object Atlas, Everyday Clutter Co-occurrence, and NIF/DDS/Compression Audit (Sections 8, 13, 15)."""
from __future__ import annotations

from collections import defaultdict
from pathlib import Path
from typing import Any

import duckdb
import numpy as np
from scipy.spatial import cKDTree

from common import (
    ObservationRecorder,
    distribution_stats,
    gini_coefficient,
    query_records,
    query_to_parquet,
    write_parquet_rows,
)


def run_asset_analysis(con: duckdb.DuckDBPyConnection, out_dir: Path, scope: str, rec: ObservationRecorder) -> dict[str, Any]:
    result: dict[str, Any] = {"scope": scope}

    # 1. Per-plugin & signature census (Artefato 9 item 1)
    plugin_summary = query_records(con, """
        SELECT
            r.SourcePlugin AS plugin,
            COUNT(*) AS total_major_records,
            SUM(CASE WHEN r.IsOriginDefinition THEN 1 ELSE 0 END) AS origin_records,
            SUM(CASE WHEN r.IsOverride THEN 1 ELSE 0 END) AS override_records,
            SUM(CASE WHEN r.IsDeleted THEN 1 ELSE 0 END) AS deleted_records,
            SUM(CASE WHEN r.IsInitiallyDisabled THEN 1 ELSE 0 END) AS disabled_records,
            SUM(CASE WHEN r.IsPersistent THEN 1 ELSE 0 END) AS persistent_records
        FROM raw_records r
        WHERE r.SourcePlugin IN (SELECT DISTINCT SourcePlugin FROM eff_records)
        GROUP BY r.SourcePlugin
        ORDER BY MIN(r.LoadOrderIndex);
    """)
    result["plugin_record_census"] = plugin_summary

    query_to_parquet(con, """
        SELECT
            SourcePlugin AS plugin,
            RecordType AS signature,
            COUNT(*) AS total_records,
            SUM(CASE WHEN IsOriginDefinition THEN 1 ELSE 0 END) AS origin_records,
            SUM(CASE WHEN IsOverride THEN 1 ELSE 0 END) AS override_records,
            SUM(CASE WHEN IsDeleted THEN 1 ELSE 0 END) AS deleted_records
        FROM raw_records
        WHERE SourcePlugin IN (SELECT DISTINCT SourcePlugin FROM eff_records)
        GROUP BY SourcePlugin, RecordType
        ORDER BY MIN(LoadOrderIndex), total_records DESC;
    """, out_dir / "signature_census_by_plugin.parquet")

    eff_sig_census = query_records(con, """
        SELECT
            RecordType AS signature,
            COUNT(*) AS effective_records,
            SUM(CASE WHEN IsDeleted THEN 1 ELSE 0 END) AS deleted_in_winning,
            SUM(CASE WHEN NOT IsDeleted THEN 1 ELSE 0 END) AS active_effective_records
        FROM eff_records
        GROUP BY RecordType
        ORDER BY active_effective_records DESC;
    """)
    result["effective_signature_census"] = eff_sig_census

    skyrim_esm_total = next((p["total_major_records"] for p in plugin_summary if p["plugin"].lower() == "skyrim.esm"), 0)
    rec.add(
        "records.skyrim_esm.major_count",
        "Total MajorRecords in Skyrim.esm",
        "assets",
        "Total MajorRecords enumerated recursively across all GRUP hierarchies in Skyrim.esm (excluding GRUP container headers).",
        "records",
        "Skyrim.esm",
        "Mutagen EnumerateMajorRecords()",
        skyrim_esm_total,
        "Observed",
        numeric_value=skyrim_esm_total,
        exclusions="GRUP container headers are not MajorRecords (TES4 HEDR.NumRecords = MajorRecords + GRUPs).",
    )

    # 2. Complete Object Atlas across 19 Semantic Families (Section 8)
    raw_families = query_records(con, """
        WITH inst_counts AS (
            SELECT
                BaseFormKey,
                COUNT(*) AS inst_total,
                SUM(CASE WHEN IsInterior THEN 1 ELSE 0 END) AS inst_interior,
                SUM(CASE WHEN NOT IsInterior THEN 1 ELSE 0 END) AS inst_exterior,
                SUM(CASE WHEN IsPersistent THEN 1 ELSE 0 END) AS inst_persistent
            FROM eff_instances
            WHERE NOT IsDeleted AND InstanceKind = 'REFR'
            GROUP BY BaseFormKey
        )
        SELECT
            bo.SemanticFamily AS family,
            COUNT(*) AS base_records,
            COUNT(DISTINCT CASE WHEN bo.ModelPath IS NOT NULL AND bo.ModelPath <> '' THEN bo.ModelPath END) AS unique_models,
            COALESCE(SUM(ic.inst_total), 0) AS total_instances,
            COALESCE(SUM(ic.inst_interior), 0) AS interior_instances,
            COALESCE(SUM(ic.inst_exterior), 0) AS exterior_instances,
            SUM(CASE WHEN bo.IsManipulable THEN COALESCE(ic.inst_total, 0) ELSE 0 END) AS manipulable_instances,
            ROUND(AVG(bo.Weight), 3) AS mean_weight,
            ROUND(MEDIAN(bo.Weight), 3) AS median_weight,
            ROUND(AVG(bo.GoldValue), 2) AS mean_gold_value,
            ROUND(MEDIAN(bo.GoldValue), 2) AS median_gold_value,
            ROUND(AVG(bo.BoundWidthM), 3) AS mean_width_m,
            ROUND(AVG(bo.BoundDepthM), 3) AS mean_depth_m,
            ROUND(AVG(bo.BoundHeightM), 3) AS mean_height_m,
            ROUND(AVG(bo.ClassificationConfidence), 3) AS mean_confidence
        FROM eff_base_objects bo
        LEFT JOIN inst_counts ic ON bo.FormKey = ic.BaseFormKey
        WHERE bo.SemanticFamily NOT IN ('Metadados de sistema')
        GROUP BY bo.SemanticFamily
        ORDER BY total_instances DESC;
    """)

    family_records = []
    for row in raw_families:
        um = max(1, int(row["unique_models"]))
        ti = int(row["total_instances"])
        row["instances_per_model"] = round(ti / um, 2) if row["unique_models"] > 0 else 0.0
        row["records_per_model"] = round(int(row["base_records"]) / um, 2) if row["unique_models"] > 0 else 0.0
        family_records.append(row)
    result["semantic_families"] = family_records
    write_parquet_rows(family_records, out_dir / "asset_families.parquet")

    result["top_placed_objects"] = query_records(con, """
        SELECT
            bo.FormKey AS form_key,
            bo.RecordType AS signature,
            bo.EditorId AS editor_id,
            bo.SemanticFamily AS family,
            bo.SemanticSubfamily AS subfamily,
            bo.ModelPath AS model_path,
            COUNT(*) AS instance_count,
            SUM(CASE WHEN i.IsInterior THEN 1 ELSE 0 END) AS interior_count,
            SUM(CASE WHEN NOT i.IsInterior THEN 1 ELSE 0 END) AS exterior_count
        FROM eff_instances i
        JOIN eff_base_objects bo ON i.BaseFormKey = bo.FormKey
        WHERE NOT i.IsDeleted AND i.InstanceKind = 'REFR'
          AND bo.SemanticFamily <> 'Marcadores técnicos'
        GROUP BY 1,2,3,4,5,6
        ORDER BY instance_count DESC
        LIMIT 40;
    """)

    result["top_misc_clutter"] = query_records(con, """
        SELECT
            bo.FormKey AS form_key,
            bo.EditorId AS editor_id,
            bo.SemanticSubfamily AS subfamily,
            bo.Weight AS weight,
            bo.GoldValue AS gold_value,
            COUNT(*) AS instance_count
        FROM eff_instances i
        JOIN eff_base_objects bo ON i.BaseFormKey = bo.FormKey
        WHERE NOT i.IsDeleted AND bo.RecordType = 'MISC'
        GROUP BY 1,2,3,4,5
        ORDER BY instance_count DESC
        LIMIT 25;
    """)

    result["gameplay_catalog_counts"] = query_records(con, """
        SELECT
            RecordType AS signature,
            SubTypeTag AS subtype,
            COUNT(*) AS total_records,
            SUM(CASE WHEN IsPlayable THEN 1 ELSE 0 END) AS playable_records,
            SUM(CASE WHEN HasDisplayName THEN 1 ELSE 0 END) AS named_records,
            COUNT(DISTINCT ModelPath) AS unique_models
        FROM eff_base_objects
        WHERE RecordType IN ('WEAP','AMMO','ARMO','ARMA','ALCH','INGR','BOOK','SPEL','ENCH','SHOU','FURN','CONT','MISC','STAT','TREE','FLOR','GRAS','LIGH')
        GROUP BY RecordType, SubTypeTag
        ORDER BY RecordType, total_records DESC;
    """)

    result["ingredients_by_origin_plugin"] = query_records(con, """
        SELECT OriginPlugin AS plugin, COUNT(DISTINCT FormKey) AS ingredient_count
        FROM raw_base_objects
        WHERE RecordType = 'INGR' AND OriginPlugin = SourcePlugin AND SourcePlugin IN (SELECT DISTINCT SourcePlugin FROM eff_records)
        GROUP BY OriginPlugin
        ORDER BY ingredient_count DESC;
    """)

    # 3. Everyday Clutter Proximity & Co-occurrence inside Interiors (Section 13)
    interior_pts = con.execute("""
        SELECT
            i.CellKey,
            i.XM,
            i.YM,
            i.ZM,
            bo.SemanticFamily,
            bo.SemanticSubfamily,
            LOWER(COALESCE(bo.EditorId, '')) AS edid,
            COALESCE(bo.GoldValue, 0)
        FROM eff_instances i
        JOIN eff_base_objects bo ON i.BaseFormKey = bo.FormKey
        WHERE i.IsInterior = true
          AND NOT i.IsDeleted
          AND NOT i.IsInitiallyDisabled
          AND i.InstanceKind = 'REFR'
          AND bo.SemanticFamily IN (
              'Objetos domésticos', 'Alimentos', 'Bebidas', 'Ferramentas',
              'Estações de produção', 'Livros e objetos culturais', 'Objetos narrativos',
              'Mobiliário', 'Infraestrutura', 'Iluminação'
          );
    """).fetchall()

    cells_grouped: dict[str, list[tuple[float, float, float, str, str, str, float]]] = defaultdict(list)
    for ck, x, y, z, fam, subf, edid, gv in interior_pts:
        cells_grouped[ck].append((float(x), float(y), float(z), str(fam), str(subf), str(edid), float(gv)))

    pair_specs = [
        ("plate_to_food", lambda r: r[4] == "Prato/Tigela", lambda r: r[3] in ("Alimentos", "Bebidas")),
        ("bottle_cup_to_table", lambda r: r[4] in ("Garrafa", "Caneca/Copo"), lambda r: r[4] == "Mesa/Balcão"),
        ("tool_to_station", lambda r: r[3] == "Ferramentas", lambda r: r[3] == "Estações de produção"),
        ("book_to_shelf_or_table", lambda r: r[3] in ("Livros e objetos culturais", "Objetos narrativos"), lambda r: r[4] in ("Estante", "Mesa/Balcão")),
        ("bed_to_storage", lambda r: r[4] == "Cama/Leito", lambda r: r[4] in ("Armário/Cômoda", "Contêiner/Mobiliário")),
        ("firewood_to_fire_or_forge", lambda r: "firewood" in r[5] or "woodpile" in r[5], lambda r: r[3] == "Iluminação" or "forge" in r[5] or "cozinha" in r[4].lower()),
    ]
    pair_distances: dict[str, list[float]] = {name: [] for name, _, _ in pair_specs}

    for _, items in cells_grouped.items():
        if len(items) < 4:
            continue
        coords = np.array([[it[0], it[1], it[2]] for it in items], dtype=np.float64)
        for name, src_pred, dst_pred in pair_specs:
            src_idx = [i for i, it in enumerate(items) if src_pred(it)]
            dst_idx = [i for i, it in enumerate(items) if dst_pred(it)]
            if not src_idx or not dst_idx:
                continue
            tree = cKDTree(coords[dst_idx])
            dists, _ = tree.query(coords[src_idx], k=1)
            pair_distances[name].extend(float(d) for d in np.atleast_1d(dists) if d < 50.0)

    cooccurrence_summary = {}
    for name, dists in pair_distances.items():
        st = distribution_stats(dists)
        arr = np.asarray(dists, dtype=np.float64)
        st["within_1m_pct"] = round(float(np.mean(arr <= 1.0) * 100.0), 2) if arr.size else 0.0
        st["within_2m_pct"] = round(float(np.mean(arr <= 2.0) * 100.0), 2) if arr.size else 0.0
        cooccurrence_summary[name] = st
    result["clutter_cooccurrence"] = cooccurrence_summary

    rec.add(
        "clutter.plate_to_food.median_dist_m",
        "Median 3D Distance from Plates/Bowls to Nearest Food/Drink in Interiors",
        "assets",
        "Median 3D Euclidean distance in meters from placed tableware (plates/bowls) to the nearest placed food or drink item in the same interior cell.",
        "m",
        "eff_instances + eff_base_objects",
        "3D cKDTree nearest-neighbor query per interior CELL",
        cooccurrence_summary["plate_to_food"]["count"],
        "Derived",
        numeric_value=cooccurrence_summary["plate_to_food"]["median"],
        distribution=cooccurrence_summary["plate_to_food"],
    )

    # 4. BSA Storage, NIF Geometric Observatory & DDS Texture Audit (Section 15, Artefato 9 items 3 & 4)
    has_meshes = con.execute("SELECT COUNT(*) FROM information_schema.tables WHERE table_name = 'eff_meshes';").fetchone()[0] > 0
    if has_meshes:
        result["archive_storage_by_domain"] = query_records(con, """
            SELECT
                AssetDomain AS asset_domain,
                COUNT(*) AS file_count,
                SUM(UncompressedBytes) AS uncompressed_bytes,
                ROUND(SUM(UncompressedBytes) / (1024.0 * 1024.0 * 1024.0), 3) AS uncompressed_gib,
                ROUND(SUM(UncompressedBytes) / 1000000000.0, 3) AS uncompressed_gb_decimal
            FROM eff_archive_files
            GROUP BY AssetDomain
            ORDER BY uncompressed_bytes DESC;
        """)

        result["archive_list_summary"] = query_records(con, """
            SELECT
                ArchiveName AS archive_name,
                ContentLayer AS content_layer,
                FileCount AS file_count,
                ArchiveSizeBytes AS compressed_bytes,
                ROUND(ArchiveSizeBytes / (1024.0 * 1024.0 * 1024.0), 3) AS compressed_gib,
                ROUND(ArchiveSizeBytes / 1000000000.0, 3) AS compressed_gb_decimal,
                TotalUncompressedBytes AS uncompressed_bytes,
                ROUND(TotalUncompressedBytes / (1024.0 * 1024.0 * 1024.0), 3) AS uncompressed_gib
            FROM eff_archives
            ORDER BY ArchiveSizeBytes DESC;
        """)

        result["meshes_bsa_exact_audit"] = query_records(con, """
            SELECT
                ArchiveName AS archive_name,
                Extension AS ext,
                COUNT(*) AS file_count,
                SUM(UncompressedBytes) AS total_bytes
            FROM raw_archive_files
            WHERE ArchiveName IN ('Skyrim - Meshes0.bsa', 'Skyrim - Meshes1.bsa', 'Skyrim - Animations.bsa')
            GROUP BY ArchiveName, Extension
            ORDER BY ArchiveName, file_count DESC;
        """)

        result["mesh_roles_summary"] = query_records(con, """
            SELECT
                MeshRole AS role,
                COUNT(*) AS mesh_count,
                SUM(FileBytes) AS total_bytes,
                ROUND(AVG(TotalVertices), 1) AS mean_vertices,
                MEDIAN(TotalVertices) AS median_vertices,
                ROUND(AVG(TotalTriangles), 1) AS mean_triangles,
                MEDIAN(TotalTriangles) AS median_triangles,
                QUANTILE_CONT(TotalTriangles, 0.90) AS p90_triangles,
                MAX(TotalTriangles) AS max_triangles,
                ROUND(AVG(NumShapes), 2) AS mean_shapes,
                SUM(CASE WHEN HasCollision THEN 1 ELSE 0 END) AS with_collision,
                SUM(CASE WHEN HasSkinning THEN 1 ELSE 0 END) AS with_skinning
            FROM eff_meshes
            GROUP BY MeshRole
            ORDER BY mesh_count DESC;
        """)

        result["mesh_subfolders_and_orphans"] = query_records(con, """
            WITH ref_meshes AS (
                SELECT DISTINCT LOWER(TargetPath) AS mesh_path
                FROM eff_asset_dependencies
                WHERE SourceKind = 'record_to_mesh'
            )
            SELECT
                m.TopCategory AS category,
                COUNT(*) AS total_nifs,
                SUM(CASE WHEN rm.mesh_path IS NOT NULL THEN 1 ELSE 0 END) AS referenced_by_esm,
                SUM(CASE WHEN rm.mesh_path IS NULL THEN 1 ELSE 0 END) AS unreferenced_in_esm,
                ROUND(AVG(m.TotalTriangles), 1) AS mean_triangles,
                MEDIAN(m.TotalTriangles) AS median_triangles,
                QUANTILE_CONT(m.TotalTriangles, 0.90) AS p90_triangles,
                SUM(m.TotalTriangles) AS sum_triangles,
                ROUND(SUM(m.FileBytes) / (1024.0 * 1024.0), 2) AS total_mib
            FROM eff_meshes m
            LEFT JOIN ref_meshes rm ON m.MeshPath = rm.mesh_path
            WHERE m.MeshRole <> 'facegen'
            GROUP BY m.TopCategory
            ORDER BY total_nifs DESC;
        """)

        result["mesh_deduplication"] = query_records(con, """
            SELECT
                COUNT(*) AS total_files,
                COUNT(DISTINCT Sha256Hash) AS unique_hashes,
                COUNT(*) - COUNT(DISTINCT Sha256Hash) AS duplicate_files,
                SUM(FileBytes) AS total_bytes,
                SUM(FileBytes) - (SELECT SUM(min_b) FROM (SELECT MIN(FileBytes) AS min_b FROM eff_meshes GROUP BY Sha256Hash)) AS duplicate_wasted_bytes
            FROM eff_meshes;
        """)[0]

        result["texture_formats"] = query_records(con, """
            SELECT
                CompressionFormat AS format,
                DxgiFormat AS dxgi_format,
                COUNT(*) AS texture_count,
                ROUND(COUNT(*) * 100.0 / SUM(COUNT(*)) OVER (), 2) AS pct_count,
                SUM(FileBytes) AS total_bytes,
                ROUND(SUM(FileBytes) / (1024.0 * 1024.0 * 1024.0), 3) AS total_gib
            FROM eff_textures
            GROUP BY CompressionFormat, DxgiFormat
            ORDER BY total_bytes DESC;
        """)

        result["texture_resolutions"] = query_records(con, """
            SELECT
                ResolutionTier AS resolution_tier,
                COUNT(*) AS texture_count,
                ROUND(COUNT(*) * 100.0 / SUM(COUNT(*)) OVER (), 2) AS pct_count,
                ROUND(SUM(FileBytes) / (1024.0 * 1024.0 * 1024.0), 3) AS total_gib
            FROM eff_textures
            GROUP BY ResolutionTier
            ORDER BY total_gib DESC;
        """)

        result["texture_channels"] = query_records(con, """
            SELECT
                FunctionalChannel AS channel,
                COUNT(*) AS texture_count,
                ROUND(SUM(FileBytes) / (1024.0 * 1024.0 * 1024.0), 3) AS total_gib
            FROM eff_textures
            GROUP BY FunctionalChannel
            ORDER BY total_gib DESC;
        """)

        result["texture_deduplication"] = query_records(con, """
            SELECT
                COUNT(*) AS total_files,
                COUNT(DISTINCT Sha256Hash) AS unique_hashes,
                COUNT(*) - COUNT(DISTINCT Sha256Hash) AS duplicate_files,
                SUM(FileBytes) AS total_bytes,
                SUM(FileBytes) - (SELECT SUM(min_b) FROM (SELECT MIN(FileBytes) AS min_b FROM eff_textures GROUP BY Sha256Hash)) AS duplicate_wasted_bytes
            FROM eff_textures;
        """)[0]

        tex_reuse = query_records(con, """
            SELECT TargetPath AS texture_path, COUNT(DISTINCT SourceId) AS mesh_users
            FROM eff_asset_dependencies
            WHERE SourceKind = 'mesh_to_texture'
            GROUP BY TargetPath
            ORDER BY mesh_users DESC;
        """)
        result["top_reused_textures"] = tex_reuse[:25]
        users_arr = np.asarray([r["mesh_users"] for r in tex_reuse], dtype=np.float64)
        result["texture_reuse_stats"] = distribution_stats(users_arr)
        result["texture_reuse_gini"] = gini_coefficient(users_arr)

        non_fg_tris = con.execute("SELECT TotalTriangles FROM eff_meshes WHERE MeshRole = 'main' AND TotalTriangles > 0 AND NOT ArchiveConflict;").fetchnumpy()["TotalTriangles"]
        tri_stats = distribution_stats(non_fg_tris)
        result["main_mesh_triangle_distribution"] = tri_stats

        rec.add(
            "meshes.main.triangles_distribution",
            "Triangle Count Distribution per Main Non-FaceGen NIF Mesh",
            "assets",
            "Number of triangles across all NiShape/BSTriShape blocks per main (non-FaceGen, non-LOD) .nif file.",
            "triangles",
            "Skyrim - Meshes0.bsa + Skyrim - Meshes1.bsa",
            "NiflySharp GetShapes() -> GetNumTriangles()",
            tri_stats["count"],
            "Observed",
            numeric_value=tri_stats["median"],
            distribution=tri_stats,
            limitations="Excludes paths with conflicting archive bytes; missing/invalid NIF parsing and runtime archive priority are not resolved.",
        )

    return result
