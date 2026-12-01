"""Population Observatory, Demographic Census, Housing Audit, and Radiant AI Packages (Sections 18, 19 & Artefato 9.5)."""
from __future__ import annotations

from collections import defaultdict
from pathlib import Path
from typing import Any

import duckdb
import numpy as np

from common import ObservationRecorder, distribution_stats, query_records, query_to_parquet


def run_population_analysis(con: duckdb.DuckDBPyConnection, out_dir: Path, scope: str, rec: ObservationRecorder) -> dict[str, Any]:
    result: dict[str, Any] = {"scope": scope}

    # 1. Ontological separation: Base NPC_ / LVLN definitions vs Placed ACHR instances
    result["actor_ontology_summary"] = query_records(con, """
        SELECT
            RecordKind AS record_kind,
            NpcCategory AS biological_category,
            COUNT(*) AS base_definitions,
            SUM(CASE WHEN HasDisplayName THEN 1 ELSE 0 END) AS named_definitions,
            SUM(CASE WHEN HasDisplayName AND IsUnique AND NOT IsRespawn AND NOT IsSummonable THEN 1 ELSE 0 END) AS unique_named_permanent_defs,
            SUM(CASE WHEN IsEssential THEN 1 ELSE 0 END) AS essential_defs,
            SUM(CASE WHEN IsProtected THEN 1 ELSE 0 END) AS protected_defs,
            SUM(CASE WHEN IsRespawn THEN 1 ELSE 0 END) AS respawning_defs,
            SUM(CASE WHEN UsesTemplateActors THEN 1 ELSE 0 END) AS templated_defs
        FROM eff_npcs
        GROUP BY RecordKind, NpcCategory
        ORDER BY base_definitions DESC;
    """)

    result["placed_achr_summary"] = query_records(con, """
        SELECT
            n.RecordKind AS base_kind,
            n.NpcCategory AS biological_category,
            COUNT(*) AS placed_instances,
            SUM(CASE WHEN i.IsPersistent THEN 1 ELSE 0 END) AS persistent_instances,
            SUM(CASE WHEN i.IsInitiallyDisabled THEN 1 ELSE 0 END) AS initially_disabled_instances,
            COUNT(DISTINCT CASE WHEN n.HasDisplayName AND n.IsUnique AND NOT n.IsRespawn AND NOT i.IsInitiallyDisabled THEN n.FormKey END) AS distinct_placed_named_unique
        FROM eff_instances i
        JOIN eff_npcs n ON i.BaseFormKey = n.FormKey
        WHERE i.InstanceKind = 'ACHR' AND NOT i.IsDeleted
        GROUP BY 1, 2
        ORDER BY placed_instances DESC;
    """)

    # 2. Placed Named Unique Humanoid Census: Mainland Skyrim vs Solstheim vs Capital Concentration
    placed_named = query_records(con, """
        WITH placed_locs AS (
            SELECT
                n.FormKey AS npc_key,
                n.EditorId AS npc_edid,
                n.OriginPlugin AS origin_plugin,
                n.RaceEditorId AS race_edid,
                n.ClassEditorId AS class_edid,
                n.SocioEconomicSector AS sector,
                n.InferredProfession AS profession,
                n.IsFemale AS is_female,
                n.IsChild AS is_child,
                n.IsEssential AS is_essential,
                n.IsProtected AS is_protected,
                n.PackageCount AS package_count,
                n.CrimeFactionKey AS crime_faction_key,
                LIST(DISTINCT struct_pack(loc := c.LocationKey, ws := c.WorldspaceKey)) AS placements,
                BOOL_OR(c.OriginPlugin = 'Dragonborn.esm' OR c.WorldspaceKey = 'Dragonborn.esm:000800' OR LOWER(COALESCE(c.EditorId,'')) LIKE 'dlc2%') AS in_solstheim
            FROM eff_instances i
            JOIN eff_npcs n ON i.BaseFormKey = n.FormKey
            JOIN eff_cells c ON i.CellKey = c.FormKey
            WHERE i.InstanceKind = 'ACHR'
              AND NOT i.IsDeleted
              AND NOT i.IsInitiallyDisabled
              AND n.RecordKind = 'NPC_'
              AND n.NpcCategory = 'Humanoid'
              AND n.HasDisplayName = true
              AND n.IsUnique = true
              AND NOT n.IsRespawn
              AND NOT n.IsSummonable
              AND NOT n.IsGhost
              AND LOWER(COALESCE(c.EditorId, '')) NOT LIKE 'wid%'
              AND LOWER(COALESCE(c.EditorId, '')) NOT LIKE 'test%'
            GROUP BY 1,2,3,4,5,6,7,8,9,10,11,12,13
        )
        SELECT * FROM placed_locs;
    """)

    # Build recursive Location ancestry to check exact membership in the 9 Hold Capitals!
    loc_rows = con.execute("SELECT FormKey, EditorId, ParentLocationKey FROM eff_locations;").fetchall()
    parent_map = {fk: par for fk, _, par in loc_rows}
    ed_by_fk = {fk: (ed or "") for fk, ed, _ in loc_rows}

    cap_loc_eds = {
        "whiterunlocation": "Whiterun",
        "solitudelocation": "Solitude",
        "windhelmlocation": "Windhelm",
        "riftenlocation": "Riften",
        "markarthlocation": "Markarth",
        "falkreathlocation": "Falkreath",
        "dawnstarlocation": "Dawnstar",
        "morthallocation": "Morthal",
        "winterholdlocation": "Winterhold",
    }
    cap_ws_eds = {}
    for fk, ed in con.execute("SELECT FormKey, EditorId FROM eff_worldspaces;").fetchall():
        ed_l = (ed or "").lower()
        for cname in ("whiterun", "solitude", "windhelm", "riften", "markarth"):
            if ed_l == f"{cname}world":
                cap_ws_eds[fk] = cname.capitalize()

    def resolve_capital(loc_fk: str | None, ws_fk: str | None) -> str | None:
        if ws_fk and ws_fk in cap_ws_eds:
            return cap_ws_eds[ws_fk]
        cur = loc_fk
        visited = set()
        while cur and cur not in visited:
            visited.add(cur)
            ed_l = ed_by_fk.get(cur, "").lower()
            if ed_l in cap_loc_eds:
                return cap_loc_eds[ed_l]
            cur = parent_map.get(cur)
        return None

    # Check Sleep packages & Cell ownership for Housing/Bed Audit (Artefato 9 item 5!)
    npcs_with_sleep_pkg = {
        r[0]
        for r in con.execute("""
            SELECT DISTINCT l.NpcFormKey
            FROM eff_npc_package_links l
            JOIN eff_packages p ON l.PackageFormKey = p.FormKey
            WHERE p.PackageCategory = 'Sono' OR LOWER(COALESCE(p.EditorId,'')) LIKE '%sleep%';
        """).fetchall()
    }
    owned_cell_owners = {
        r[0] for r in con.execute("SELECT DISTINCT OwnerKey FROM eff_cells WHERE IsInterior = true AND OwnerKey IS NOT NULL;").fetchall()
    }
    npc_fac_map: dict[str, set[str]] = defaultdict(set)
    for nfk, ffk in con.execute("SELECT DISTINCT NpcFormKey, FactionFormKey FROM eff_npc_factions;").fetchall():
        npc_fac_map[nfk].add(ffk)

    total_named = len(placed_named)
    mainland_named = [p for p in placed_named if not p["in_solstheim"]]
    solstheim_named = [p for p in placed_named if p["in_solstheim"]]

    capital_counts: dict[str, int] = defaultdict(int)
    race_counts_mainland: dict[str, int] = defaultdict(int)
    sector_counts: dict[str, int] = defaultdict(int)
    prof_counts: dict[str, int] = defaultdict(int)
    housed_or_bed_count = 0

    for p in placed_named:
        sector_counts[p["sector"]] += 1
        prof_counts[p["profession"]] += 1
        nfk = p["npc_key"]
        has_home = (nfk in owned_cell_owners) or bool(npc_fac_map.get(nfk, set()) & owned_cell_owners) or (nfk in npcs_with_sleep_pkg)
        if has_home:
            housed_or_bed_count += 1

    for p in mainland_named:
        race_counts_mainland[p["race_edid"] or "Unknown"] += 1
        caps = {resolve_capital(place["loc"], place["ws"]) for place in p["placements"]} - {None}
        p["capitals"] = sorted(caps)
        for cap in caps:
            capital_counts[cap] += 1

    in_9_capitals = sum(bool(p.get("capitals")) for p in mainland_named)
    cap_share_pct = round(100.0 * in_9_capitals / max(1, len(mainland_named)), 2)

    result["named_population_census"] = {
        "total_placed_unique_named_humanoids": total_named,
        "mainland_count": len(mainland_named),
        "solstheim_count": len(solstheim_named),
        "in_9_hold_capitals_count": in_9_capitals,
        "in_9_hold_capitals_pct_of_mainland": cap_share_pct,
        "capital_membership_definition": "Distinct qualifying NPC definitions per capital over ALL active placements; multiple capitals may overlap; union used for concentration.",
        "multi_capital_npcs": sum(len(p.get("capitals", [])) > 1 for p in mainland_named),
        "capital_breakdown": {k: capital_counts[k] for k in sorted(capital_counts, key=lambda x: -capital_counts[x])},
        "with_identifiable_home_or_sleep_routine": housed_or_bed_count,
        "with_home_or_sleep_pct": round(100.0 * housed_or_bed_count / max(1, total_named), 2),
        "without_home_or_sleep_pct": round(100.0 * (total_named - housed_or_bed_count) / max(1, total_named), 2),
        "mainland_races": [
            {"race": k, "count": v, "pct": round(100.0 * v / max(1, len(mainland_named)), 2)}
            for k, v in sorted(race_counts_mainland.items(), key=lambda kv: -kv[1])
        ],
        "socioeconomic_sectors": [
            {"sector": k, "count": v, "pct": round(100.0 * v / max(1, total_named), 2)}
            for k, v in sorted(sector_counts.items(), key=lambda kv: -kv[1])
        ],
        "professions": [
            {"profession": k, "count": v, "pct": round(100.0 * v / max(1, total_named), 2)}
            for k, v in sorted(prof_counts.items(), key=lambda kv: -kv[1])
        ],
    }

    rec.add(
        "population.named_humanoids.total_placed",
        "Placed Unique Named Non-Respawning Humanoid NPCs",
        "population",
        "Distinct unique named non-respawning non-summonable non-ghost humanoid NPC_ definitions placed via active ACHR references.",
        "NPCs",
        "eff_instances (ACHR) + eff_npcs",
        "Distinct NPC_ FormKeys filtered by HasDisplayName, IsUnique, !IsRespawn, !IsGhost, !IsInitiallyDisabled",
        total_named,
        "Observed",
        numeric_value=total_named,
    )
    rec.add(
        "population.mainland.capital_concentration_pct",
        "Share of Mainland Named Unique NPCs Placed Inside the 9 Hold Capitals",
        "population",
        "Percentage of mainland Skyrim placed unique named humanoids located inside the 9 Hold capital locations/worldspaces.",
        "%",
        "eff_instances + eff_cells + eff_locations",
        "Recursive LCTN parent resolution to 9 Hold capital locations + 5 city child worldspaces",
        len(mainland_named),
        "Derived",
        numeric_value=cap_share_pct,
    )

    # Relationships (RELA)
    result["relationships_summary"] = query_records(con, """
        SELECT
            RankLevel AS rank_level,
            COUNT(*) AS relationship_count,
            SUM(CASE WHEN IsSecret THEN 1 ELSE 0 END) AS secret_count
        FROM eff_relationships
        GROUP BY RankLevel
        ORDER BY relationship_count DESC;
    """)

    # 3. Radiant AI Packages & 24-Hour Daily Rhythm (Section 19)
    pkg_tot = query_records(con, """
        SELECT
            COUNT(*) AS total_packages,
            SUM(CASE WHEN IsScheduled THEN 1 ELSE 0 END) AS scheduled_packages,
            ROUND(100.0 * SUM(CASE WHEN IsScheduled THEN 1 ELSE 0 END) / GREATEST(1, COUNT(*)), 2) AS scheduled_pct,
            SUM(CASE WHEN ConditionCount > 0 THEN 1 ELSE 0 END) AS conditional_packages,
            ROUND(100.0 * SUM(CASE WHEN ConditionCount > 0 THEN 1 ELSE 0 END) / GREATEST(1, COUNT(*)), 2) AS conditional_pct,
            SUM(CASE WHEN OwnerQuestKey IS NOT NULL THEN 1 ELSE 0 END) AS quest_owned_packages
        FROM eff_packages;
    """)[0]
    result["ai_packages_overview"] = pkg_tot

    result["ai_packages_by_category"] = query_records(con, """
        WITH pkg_use AS (
            SELECT PackageFormKey, COUNT(DISTINCT NpcFormKey) AS npc_users
            FROM eff_npc_package_links
            GROUP BY PackageFormKey
        )
        SELECT
            p.PackageCategory AS category,
            COUNT(*) AS unique_packages,
            SUM(CASE WHEN p.IsScheduled THEN 1 ELSE 0 END) AS scheduled_count,
            COALESCE(SUM(u.npc_users), 0) AS total_npc_bindings,
            ROUND(AVG(COALESCE(u.npc_users, 0)), 2) AS mean_npcs_per_package
        FROM eff_packages p
        LEFT JOIN pkg_use u ON p.FormKey = u.PackageFormKey
        GROUP BY p.PackageCategory
        ORDER BY unique_packages DESC;
    """)

    # Reconstruct 24-hour activity curve across scheduled packages bound to NPCs!
    sched_rows = con.execute("""
        SELECT
            p.PackageCategory,
            p.ScheduleHour,
            p.ScheduleDurationMinutes,
            COUNT(l.NpcFormKey) AS bindings
        FROM eff_packages p
        LEFT JOIN eff_npc_package_links l ON p.FormKey = l.PackageFormKey
        WHERE p.IsScheduled = true AND p.ScheduleHour BETWEEN 0 AND 23
        GROUP BY 1, 2, 3;
    """).fetchall()

    hourly: list[dict[str, Any]] = [{"hour": h, "Sono": 0, "Trabalho": 0, "Alimentação": 0, "Comércio": 0, "Sandbox": 0, "Patrulha": 0, "Social_Lazer": 0} for h in range(24)]
    for cat, sh, dur_min, binds in sched_rows:
        w = int(binds)
        dur_h = max(1, min(24, int(round((dur_min or 60) / 60.0))))
        bucket = (
            "Sono" if cat == "Sono" else
            "Trabalho" if cat == "Trabalho" else
            "Alimentação" if cat == "Alimentação" else
            "Comércio" if cat == "Comércio" else
            "Sandbox" if cat == "Sandbox" else
            "Patrulha" if cat == "Patrulha" else
            "Social_Lazer"
        )
        for dh in range(dur_h):
            hourly[(int(sh) + dh) % 24][bucket] += w
    result["hourly_schedule_curve"] = hourly

    pkgs_per_npc = [p["package_count"] for p in placed_named]
    result["packages_per_named_npc_stats"] = distribution_stats(pkgs_per_npc)

    rec.add(
        "ai.packages.scheduled_pct",
        "Percentage of AI Packages (PACK) Scheduled by Time/Day",
        "population",
        "Percentage of effective PACK records specifying an explicit hour, date, weekday, or month schedule.",
        "%",
        "eff_packages",
        "ScheduleHour >= 0 OR ScheduleDayOfWeek != Any OR ScheduleMonth >= 0 OR ScheduleDate > 0",
        int(pkg_tot["total_packages"]),
        "Observed",
        numeric_value=pkg_tot["scheduled_pct"],
    )

    return result
