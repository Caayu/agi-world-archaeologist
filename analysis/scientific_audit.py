"""Focused v0.1.1 checks; read existing metadata, never extract game assets."""
from __future__ import annotations

import json
from pathlib import Path
from common import ObservationRecorder, query_records


def run_audit(con, parquet_dir: Path, scope: str, rec: ObservationRecorder) -> dict:
    out = {}
    def metric(key, title, sql, unit, category, definition, limitations):
        value = con.execute(sql).fetchone()[0]
        out[key] = value
        rec.add(f"audit.{key}", title, "audit", definition, unit, sql,
                "SQL over scope-filtered winning records or archive inventory", 1, category,
                numeric_value=value, exclusions="See explicit SQL filters; disabled records remain unless excluded there.",
                limitations=limitations)
        return value

    static = "Static record state; initially enabled does not prove gameplay availability."
    archive_limit = "SE base archives contain DLC assets even in vanilla scope. Not a per-plugin asset attribution."
    metric("tamriel_markers", "Tamriel initially enabled map markers",
           "SELECT count(*) FROM eff_instances WHERE IsMapMarker AND NOT IsDeleted AND NOT IsInitiallyDisabled AND WorldspaceKey='Skyrim.esm:00003C'",
           "references", "Observed", "Winning map-marker REFRs in Tamriel, excluding deleted/initially disabled.", static)
    metric("tamriel_disabled_markers", "Tamriel initially disabled map markers",
           "SELECT count(*) FROM eff_instances WHERE IsMapMarker AND NOT IsDeleted AND IsInitiallyDisabled AND WorldspaceKey='Skyrim.esm:00003C'",
           "references", "Observed", "Separate disabled-state count in Tamriel.", static)
    metric("nif_archive_entries", "NIF entries in scoped archives",
           "SELECT count(*) FROM eff_archive_files WHERE Extension='.nif'", "entries", "Observed",
           "Each archive/path pair; repeated paths across archives count separately.", archive_limit)
    metric("nif_unique_paths", "Distinct NIF paths",
           "SELECT count(DISTINCT RelativePath) FROM eff_archive_files WHERE Extension='.nif'", "paths", "Derived",
           "Distinct normalized NIF paths, independent of archive precedence.", archive_limit)
    metric("nif_unique_hashes", "Distinct NIF contents",
           "SELECT count(DISTINCT Sha256Hash) FROM eff_archive_files WHERE Extension='.nif' AND Sha256Hash IS NOT NULL AND Sha256Hash<>''",
           "SHA-256 hashes", "Derived", "Distinct available full-payload SHA-256 hashes across archive entries.", "Not geometric equivalence; unhashed entries excluded.")
    metric("nif_missing_hashes", "Unhashed NIF entries",
           "SELECT count(*) FROM eff_archive_files WHERE Extension='.nif' AND (Sha256Hash IS NULL OR Sha256Hash='')",
           "entries", "Observed", "Coverage of the full-payload hash audit.", "A zero count certifies cache hash coverage, not a rehash of current BSAs.")
    metric("nif_conflicting_paths", "NIF paths with conflicting archive contents",
           "SELECT count(*) FROM eff_meshes WHERE ArchiveConflict", "paths", "Derived",
           "Paths with more than one distinct payload hash in scoped archives.", "Runtime BSA order is unavailable. Geometry distributions exclude these paths.")
    metric("facegen_paths", "FaceGen distinct paths",
           "SELECT count(*) FROM eff_meshes WHERE MeshRole='facegen'", "paths", "Inferred",
           "Path role classified by facegen naming rules, deduplicated by normalized path.", "FaceGen path count is not NPC population; representative archive role, not runtime load winner.")
    metric("archives", "Analyzed archives", "SELECT count(*) FROM eff_archives", "archives", "Observed",
           "Archive summaries included by the explicit scope allowlist.", archive_limit)
    metric("legacy_manipulable_markers", "Legacy technical markers flagged manipulable",
           "SELECT count(*) FROM eff_instances i JOIN cached_base_objects b ON i.BaseFormKey=b.FormKey WHERE i.InstanceKind='REFR' AND NOT i.IsDeleted AND b.SemanticFamily='Marcadores técnicos' AND b.IsManipulable",
           "references", "Inferred", "Audit of cached v0.1 flags before the v0.1.1 correction; includes initially disabled.", "MSTT does not prove a visible object is physically manipulable.")
    metric("manipulable_markers", "Technical markers flagged manipulable after normalization",
           "SELECT count(*) FROM eff_instances i JOIN eff_base_objects b ON i.BaseFormKey=b.FormKey WHERE i.InstanceKind='REFR' AND NOT i.IsDeleted AND b.SemanticFamily='Marcadores técnicos' AND b.IsManipulable",
           "references", "Inferred", "Technical family excluded from the manipulable proxy.", "Other manipulability remains a record-type proxy; physics interaction not measured.")
    metric("legacy_playable_quests", "Legacy playable quest heuristic",
           "SELECT count(*) FROM cached_quests WHERE IsPlayableQuest", "QUST records", "Inferred",
           "Cached v0.1 heuristic, retained for audit.", "Name OR objective presence admitted named system records.")
    metric("candidate_quests", "Structural player-facing quest candidates",
           "SELECT count(*) FROM eff_quests WHERE IsPlayableQuest", "QUST records", "Inferred",
           "Name AND objectives AND stages, retaining classifier exclusions for system/world encounters.", "Not verified gameplay. False positives and false negatives remain; no runtime execution.")
    metric("deleted_winners", "Winning tombstones", "SELECT count(*) FROM eff_records WHERE IsDeleted", "records", "Observed",
           "Last allowed override marked deleted, preserved only in the forensic record census.", "Not original definitions and not active records.")
    metric("deleted_specialized_leaks", "Deleted records leaking into effective specialized views",
           "SELECT count(*) FROM (SELECT FormKey FROM eff_base_objects UNION ALL SELECT FormKey FROM eff_npcs UNION ALL SELECT FormKey FROM eff_navmeshes) b JOIN eff_records r USING(FormKey) WHERE r.IsDeleted",
           "rows", "Derived", "Tombstone exclusion invariant for objects, NPCs and navigation meshes.", "Other specialized views use the same resolver; synthetic tests cover missing tombstone payloads.")
    out["marker_origins"] = query_records(con, """SELECT OriginPlugin AS plugin,count(*) AS count FROM eff_instances
        WHERE IsMapMarker AND NOT IsDeleted AND NOT IsInitiallyDisabled AND WorldspaceKey='Skyrim.esm:00003C' GROUP BY 1 ORDER BY 1""")
    out["misc_reclassifications"] = query_records(con, """SELECT b.EditorId AS editor_id,b.SemanticFamily AS family,b.SemanticSubfamily AS subfamily,count(i.FormKey) AS references
        FROM eff_base_objects b LEFT JOIN eff_instances i ON i.BaseFormKey=b.FormKey AND NOT i.IsDeleted
        WHERE lower(coalesce(b.EditorId,'')) IN ('gold001','bonehumanskullfull','ruinedbook','ruinedbook02') GROUP BY 1,2,3 ORDER BY 1""")
    out["navmesh"] = query_records(con, """SELECT WorldspaceKey AS worldspace,sum(ProjectedAreaM2)/1e6 AS projected_sum_km2,
        sum(TotalAreaM2)/1e6 AS surface_sum_km2 FROM eff_navmeshes WHERE NOT IsInterior
        AND WorldspaceKey IN ('Skyrim.esm:00003C','Dragonborn.esm:000800') GROUP BY 1 ORDER BY 1""")
    manifest = parquet_dir.parent / "manifests" / f"provenance_{scope}.json"
    if manifest.exists():
        m = json.loads(manifest.read_text(encoding="utf-8"))
        discovered = sorted(Path(f["RelativePath"]).name for f in m["Installation"]["SourceFiles"] if f["FileKind"] == "archive")
        analyzed = {r[0] for r in con.execute("SELECT ArchiveName FROM eff_archives").fetchall()}
        out["discovered_archives"] = len(discovered)
        out["excluded_discovered_archives"] = [a for a in discovered if a not in analyzed]
        out["archive_scope_note"] = "17 base BSAs; MarketplaceTextures.bsa is discovered but outside base allowlist. ResourcePack/free CC are separate. No evidence of an 18th extracted base archive."
    return out
