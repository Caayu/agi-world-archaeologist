"""Quest Observatory, Economy & Mass-Conservation Audit, and Audio/Animation Repertoire (Sections 20, 22, 23 & Artefato 9.7)."""
from __future__ import annotations

import json
from collections import Counter
from pathlib import Path
from typing import Any

import duckdb
import networkx as nx
import numpy as np

from common import ObservationRecorder, distribution_stats, query_records


def run_quests_economy_audio_analysis(con: duckdb.DuckDBPyConnection, out_dir: Path, scope: str, rec: ObservationRecorder) -> dict[str, Any]:
    result: dict[str, Any] = {"scope": scope}

    # 1. Quest Observatory (Section 20 & Artefato 9 item 7)
    quest_overview = query_records(con, """
        SELECT
            OriginPlugin AS origin_plugin,
            COUNT(*) AS total_qust_records,
            SUM(CASE WHEN IsPlayableQuest THEN 1 ELSE 0 END) AS playable_quests,
            SUM(CASE WHEN HasDisplayName AND ObjectiveCount > 0 THEN 1 ELSE 0 END) AS named_with_objectives,
            SUM(CASE WHEN IsRadiantOrRepeatable THEN 1 ELSE 0 END) AS radiant_or_repeatable,
            SUM(CASE WHEN IsWorldEncounter THEN 1 ELSE 0 END) AS world_encounters,
            SUM(CASE WHEN NOT IsPlayableQuest AND NOT IsWorldEncounter THEN 1 ELSE 0 END) AS internal_system_dialogue_quests
        FROM eff_quests
        GROUP BY OriginPlugin
        ORDER BY total_qust_records DESC;
    """)
    result["quests_by_plugin"] = quest_overview

    result["quests_by_category"] = query_records(con, """
        SELECT
            QuestCategory AS category,
            COUNT(*) AS quest_count,
            ROUND(AVG(StageCount), 2) AS mean_stages,
            MEDIAN(StageCount) AS median_stages,
            ROUND(AVG(ObjectiveCount), 2) AS mean_objectives,
            ROUND(AVG(AliasCount), 2) AS mean_aliases,
            ROUND(AVG(SceneCount), 2) AS mean_scenes,
            ROUND(AVG(DialogueInfoCount), 1) AS mean_dialogue_infos,
            SUM(CASE WHEN HasScript THEN 1 ELSE 0 END) AS scripted_quests
        FROM eff_quests
        GROUP BY QuestCategory
        ORDER BY quest_count DESC;
    """)

    result["doran_parberry_motives"] = query_records(con, """
        SELECT
            DoranParberryMotive AS motive,
            COUNT(*) AS quest_count,
            ROUND(100.0 * COUNT(*) / GREATEST(1, SUM(COUNT(*)) OVER ()), 2) AS pct
        FROM eff_quests
        WHERE IsPlayableQuest = true
        GROUP BY DoranParberryMotive
        ORDER BY quest_count DESC;
    """)

    # Build Quest Dependency Graph via NetworkX (`PrerequisiteQuest` edges)
    q_edges = con.execute("""
        SELECT DISTINCT SourceQuestKey, TargetKey
        FROM eff_quest_dependencies
        WHERE DependencyKind = 'PrerequisiteQuest';
    """).fetchall()
    q_edid_map = {
        r[0]: (r[1] or r[0])
        for r in con.execute("SELECT FormKey, EditorId FROM eff_quests;").fetchall()
    }

    qg = nx.DiGraph()
    for src_q, prereq_q in q_edges:
        if src_q in q_edid_map and prereq_q in q_edid_map and src_q != prereq_q:
            qg.add_edge(prereq_q, src_q)

    # Break any mutual check cycles gently to measure longest DAG progression chain
    longest_chain_len = 0
    longest_chain_names: list[str] = []
    if qg.number_of_nodes() > 0:
        dag = qg.copy()
        while not nx.is_directed_acyclic_graph(dag):
            try:
                cyc = nx.find_cycle(dag)
                dag.remove_edge(*cyc[-1])
            except Exception:
                break
        if dag.number_of_nodes() > 0:
            lp = nx.dag_longest_path(dag)
            longest_chain_len = len(lp)
            longest_chain_names = [q_edid_map.get(k, k) for k in lp]

    top_prereq_hubs = sorted(qg.out_degree(), key=lambda kv: -kv[1])[:15]
    result["quest_dependency_graph"] = {
        "nodes_with_dependencies": qg.number_of_nodes(),
        "prerequisite_edges": qg.number_of_edges(),
        "longest_progression_chain_length": longest_chain_len,
        "longest_progression_chain_edids": longest_chain_names,
        "top_hub_quests": [{"quest": q_edid_map.get(k, k), "dependent_quests": deg} for k, deg in top_prereq_hubs],
    }

    # Location reuse across quests
    loc_reuse = query_records(con, """
        SELECT
            d.TargetKey AS location_key,
            l.EditorId AS location_edid,
            COUNT(DISTINCT d.SourceQuestKey) AS quest_count
        FROM eff_quest_dependencies d
        LEFT JOIN eff_locations l ON d.TargetKey = l.FormKey
        WHERE d.DependencyKind = 'SpecificLocationAlias'
        GROUP BY 1, 2
        ORDER BY quest_count DESC
        LIMIT 20;
    """)
    result["quest_location_reuse"] = loc_reuse

    playable_cnt = sum(int(r["playable_quests"]) for r in quest_overview)
    rec.add(
        "quests.playable.count",
        "Candidate Player-Facing Quests (Name, Objectives and Stages)",
        "quests",
        "Effective non-system QUST with name, objectives and stages; structural candidates only.",
        "quests",
        "eff_quests",
        "HasDisplayName AND ObjectiveCount > 0 AND StageCount > 0; previous system/world-encounter exclusions retained",
        playable_cnt,
        "Inferred",
        numeric_value=playable_cnt,
        limitations="Not a verified gameplay quest count: scripts, reachability, aliases and completion are not executed; false positives/negatives remain.",
    )

    # 2. Economy, Barter Constants, Vendors, and Recipe Mass-Conservation Audit (Section 22)
    gmst_econ = query_records(con, """
        SELECT EditorId AS setting, ExtraNumericValue AS value
        FROM eff_base_objects
        WHERE RecordType = 'GMST'
          AND LOWER(COALESCE(EditorId, '')) IN (
              'fbartermax', 'fbartermin', 'ihourstorespawncell', 'ihourstorespawncellcleared',
              'fcrimegoldattack', 'fcrimegoldmurder', 'fcrimegoldescape', 'fcrimegoldstealhorse', 'fcrimegoldtrespass'
          )
        ORDER BY EditorId;
    """)
    result["engine_economic_gmsts"] = gmst_econ

    result["item_value_weight_by_type"] = query_records(con, """
        SELECT
            RecordType AS signature,
            SemanticFamily AS family,
            COUNT(*) AS item_count,
            ROUND(AVG(Weight), 2) AS mean_weight,
            ROUND(MEDIAN(Weight), 2) AS median_weight,
            ROUND(MAX(Weight), 2) AS max_weight,
            ROUND(AVG(GoldValue), 1) AS mean_value,
            ROUND(MEDIAN(GoldValue), 1) AS median_value,
            ROUND(MAX(GoldValue), 1) AS max_value,
            ROUND(MEDIAN(CASE WHEN Weight > 0 THEN GoldValue / Weight END), 2) AS median_value_per_weight
        FROM eff_base_objects
        WHERE RecordType IN ('WEAP', 'AMMO', 'ARMO', 'ALCH', 'INGR', 'BOOK', 'MISC')
          AND IsPlayable = true
        GROUP BY 1, 2
        ORDER BY item_count DESC;
    """)

    result["vendor_factions_summary"] = query_records(con, """
        SELECT
            COUNT(*) FILTER (WHERE IsVendor) AS vendor_factions,
            COUNT(*) FILTER (WHERE IsVendor AND VendorChestRefKey IS NOT NULL) AS with_merchant_chest,
            COUNT(*) FILTER (WHERE IsVendor AND VendorBuysStolen) AS fences_buying_stolen,
            ROUND(AVG(VendorEndHour - VendorStartHour) FILTER (WHERE IsVendor AND VendorEndHour > VendorStartHour), 2) AS mean_open_hours
        FROM eff_factions;
    """)[0]

    # Mass & Value Conservation Audit across ALL COBJ recipes!
    obj_wv = {
        r[0]: (float(r[1]) if r[1] is not None else None, int(r[2] or 0), r[3] or "", r[4] or "")
        for r in con.execute("SELECT FormKey, Weight, GoldValue, EditorId, RecordType FROM eff_base_objects;").fetchall()
    }
    kw_ed = {
        r[0]: (r[1] or r[0])
        for r in con.execute("SELECT FormKey, EditorId FROM eff_records WHERE RecordType IN ('KYWD','Keyword') AND NOT IsDeleted;").fetchall()
    }
    cobj_rows = con.execute("""
        SELECT FormKey, EditorId, BenchKeywordKey, CreatedObjectKey, CreatedCount, IngredientsJson
        FROM eff_recipes;
    """).fetchall()

    recipe_audits = []
    mass_created_gt_inputs = 0
    mass_shrunk_lt_half = 0
    excluded_tempering = 0
    excluded_incomplete_or_zero_weight = 0
    for fk, edid, bench_k, out_k, out_cnt, ing_json in cobj_rows:
        # Tempering consumes an already-owned item implicitly. Comparing only
        # the added ingot against the full item manufactured a false mass gain.
        bench_ed = kw_ed.get(bench_k or "", "").lower()
        if (edid or "").lower().startswith("temper") or bench_ed in ("craftingsmithingsharpeningwheel", "craftingsmithingarmortable"):
            excluded_tempering += 1
            continue
        if not out_k or out_k not in obj_wv or obj_wv[out_k][0] is None:
            excluded_incomplete_or_zero_weight += 1
            continue
        out_w_unit, out_v_unit, out_ed, out_rt = obj_wv[out_k]
        out_w = out_w_unit * max(1, int(out_cnt or 1))
        out_v = out_v_unit * max(1, int(out_cnt or 1))
        ings = json.loads(ing_json or "[]")
        if not ings or any(it.get("item") not in obj_wv or obj_wv[it["item"]][0] is None for it in ings):
            excluded_incomplete_or_zero_weight += 1
            continue
        in_w = 0.0
        in_v = 0
        for it in ings:
            ik = it.get("item")
            ic = int(it.get("count", 1))
            if ik in obj_wv:
                in_w += obj_wv[ik][0] * ic
                in_v += obj_wv[ik][1] * ic
        if in_w <= 0:
            excluded_incomplete_or_zero_weight += 1
            continue
        mass_ratio = out_w / in_w
        if mass_ratio > 1.05:
            mass_created_gt_inputs += 1
        elif mass_ratio < 0.50:
            mass_shrunk_lt_half += 1
        recipe_audits.append({
            "recipe_edid": edid,
            "bench": kw_ed.get(bench_k or "", bench_k or "Unknown"),
            "output_edid": out_ed,
            "output_type": out_rt,
            "input_mass": round(in_w, 2),
            "output_mass": round(out_w, 2),
            "mass_ratio_out_over_in": round(mass_ratio, 3),
            "input_value": in_v,
            "output_value": out_v,
            "value_added": out_v - in_v,
        })

    ratios_valid = [r["mass_ratio_out_over_in"] for r in recipe_audits]
    result["economy_recipes_audit"] = {
        "evaluated_recipes": len(recipe_audits),
        "excluded_tempering": excluded_tempering,
        "excluded_incomplete_or_zero_weight": excluded_incomplete_or_zero_weight,
        "definition": "Inventory-weight output/input ratio for complete, positive-input crafting recipes; excludes tempering's implicit pre-existing item. Legacy mass keys retained for compatibility; not physical mass.",
        "violates_mass_creation_gt_105pct": mass_created_gt_inputs,
        "violates_mass_loss_lt_50pct": mass_shrunk_lt_half,
        "mass_conserving_within_95_105pct": sum(1 for r in recipe_audits if 0.95 <= r["mass_ratio_out_over_in"] <= 1.05),
        "mass_ratio_stats": distribution_stats(ratios_valid),
        "extreme_mass_inflation_examples": sorted(recipe_audits, key=lambda x: -x["mass_ratio_out_over_in"])[:15],
        "extreme_mass_shrinkage_examples": sorted([r for r in recipe_audits if r["output_mass"] > 0], key=lambda x: x["mass_ratio_out_over_in"])[:15],
    }

    # 3. Audio & Animations Observatory (Section 23)
    has_af = con.execute("SELECT COUNT(*) FROM information_schema.tables WHERE table_name = 'eff_archive_files';").fetchone()[0] > 0
    if has_af:
        result["audio_summary"] = query_records(con, """
            SELECT
                AssetDomain AS audio_format,
                SubFolder AS category,
                COUNT(*) AS file_count,
                ROUND(SUM(UncompressedBytes) / (1024.0 * 1024.0), 2) AS uncompressed_mib
            FROM eff_archive_files
            WHERE AssetDomain IN ('voice_fuz', 'audio_xwm', 'audio_wav')
            GROUP BY 1, 2
            ORDER BY uncompressed_mib DESC
            LIMIT 25;
        """)

        # Count distinct voice actor folders in sound\voice\skyrim.esm\<voicetype>\ !
        result["voice_types_archive_census"] = query_records(con, """
            SELECT
                SPLIT_PART(RelativePath, '\\', 3) AS plugin_folder,
                COUNT(DISTINCT SPLIT_PART(RelativePath, '\\', 4)) AS distinct_voice_type_folders,
                COUNT(*) AS fuz_line_files,
                ROUND(SUM(UncompressedBytes) / (1024.0 * 1024.0), 2) AS total_mib
            FROM eff_archive_files
            WHERE AssetDomain = 'voice_fuz'
            GROUP BY 1
            ORDER BY fuz_line_files DESC;
        """)

        # Classify .hkx animations by functional repertoire (humanoid vs creature, combat, locomotion, social/furniture/work, paired killmoves)
        hkx_paths = [
            r[0]
            for r in con.execute("""
                SELECT RelativePath FROM eff_archive_files WHERE AssetDomain = 'animation_hkx';
            """).fetchall()
        ]
        anim_cats = Counter()
        actor_rigs = Counter()
        for p in hkx_paths:
            parts = p.split("\\")
            if len(parts) >= 3 and parts[1] == "actors":
                actor_rigs[parts[2]] += 1
            fn = parts[-1]
            if "paired_" in fn or "killmove" in fn:
                anim_cats["Combate Sincronizado (Paired/Killmove)"] += 1
            elif any(k in fn for k in ("attack", "bash", "block", "bow", "1hm", "2hm", "2hw", "h2h", "magic", "cast", "recoil", "stagger", "ward", "shout", "equip", "draw", "sheath")):
                anim_cats["Combate & Magia"] += 1
            elif any(k in fn for k in ("walk", "run", "sprint", "turn", "jump", "fall", "swim", "sneak", "mt_walk", "mt_run", "strafe")):
                anim_cats["Locomoção & Furtividade"] += 1
            elif any(k in p for k in ("furniture", "smith", "forge", "mine", "chop", "mill", "alchemy", "enchant", "cook", "sweep", "farm", "tanning", "workbench", "grindstone")):
                anim_cats["Trabalho & Estações (Furniture/Work)"] += 1
            elif any(k in fn for k in ("chair", "bed", "sleep", "eat", "drink", "read", "applaud", "cheer", "dance", "lute", "flute", "drum", "hug", "pray", "sit", "lean", "wave", "salute", "dialogue")):
                anim_cats["Social, Descanso & Cotidiano"] += 1
            elif "behavior" in p or "skeleton" in fn or "project" in fn:
                anim_cats["Grafos Havok Behavior / Rig"] += 1
            else:
                anim_cats["Idles & Criaturas Gerais"] += 1

        tri_count = con.execute("SELECT COUNT(*) FROM eff_archive_files WHERE AssetDomain = 'morph_tri';").fetchone()[0]
        result["animation_observatory"] = {
            "total_hkx_files": len(hkx_paths),
            "facial_morph_tri_files": int(tri_count),
            "by_functional_category": [{"category": k, "count": v, "pct": round(100.0 * v / max(1, len(hkx_paths)), 2)} for k, v in anim_cats.most_common()],
            "top_actor_rigs": [{"rig_folder": k, "hkx_count": v} for k, v in actor_rigs.most_common(20)],
        }

        result["cell_acoustics_and_music"] = query_records(con, """
            SELECT
                COUNT(*) FILTER (WHERE AcousticSpaceKey IS NOT NULL) AS cells_with_acoustic_space,
                COUNT(DISTINCT AcousticSpaceKey) AS distinct_acoustic_spaces,
                COUNT(*) FILTER (WHERE MusicTypeKey IS NOT NULL) AS cells_with_music_type,
                COUNT(DISTINCT MusicTypeKey) AS distinct_music_types
            FROM eff_cells
            WHERE IsInterior = true;
        """)[0]

    return result
