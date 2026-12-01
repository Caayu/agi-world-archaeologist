"""Settlements, Interior Anatomy, Modular Architecture Kits, Lighting & Atmosphere, and Dungeons (Sections 11, 12, 14, 16, 21)."""
from __future__ import annotations

from collections import defaultdict
from pathlib import Path
from typing import Any

import duckdb
import networkx as nx
import numpy as np

from common import ObservationRecorder, distribution_stats, query_records, write_parquet_rows


def classify_building_purpose(edid: str, loc_kw: str) -> tuple[str, str]:
    kw = (loc_kw or "").lower()
    ed = (edid or "").lower()
    if "loctypeinn" in kw:
        return ("Hospitalidade", "DefinedByGame(LocTypeInn)")
    if "loctypetemple" in kw:
        return ("Religião", "DefinedByGame(LocTypeTemple)")
    if "loctypecastle" in kw:
        return ("Governo", "DefinedByGame(LocTypeCastle)")
    if "loctypebarracks" in kw or "loctypejail" in kw:
        return ("Segurança", "DefinedByGame(LocTypeBarracks/Jail)")
    if "loctypestore" in kw or "loctypeblacksmith" in kw:
        if "blacksmith" in kw or "smith" in ed or "warmaiden" in ed:
            return ("Produção", "DefinedByGame(LocTypeStore/Blacksmith)")
        return ("Comércio", "DefinedByGame(LocTypeStore)")
    if "loctypelumbermill" in kw or "loctypefarm" in kw or "loctypemine" in kw:
        return ("Produção", "DefinedByGame(LocTypeProduction)")
    if "loctypeguild" in kw:
        if "college" in ed or "arcanaeum" in ed or "bards" in ed:
            return ("Educação", "DefinedByGame(LocTypeGuild/College)")
        return ("Segurança", "DefinedByGame(LocTypeGuild)")
    if "loctypewarehouse" in kw:
        return ("Armazenamento", "DefinedByGame(LocTypeWarehouse)")
    if "loctypedwelling" in kw or "loctypeplayerhouse" in kw or "loctypehouse" in kw:
        return ("Habitação", "DefinedByGame(LocTypeDwelling)")

    # Deterministic fallback inference from EditorID
    if any(t in ed for t in ("inn", "tavern", "mare", "skeever", "beeandbarb", "hearth")):
        return ("Hospitalidade", "InferredFromEditorId")
    if any(t in ed for t in ("temple", "hallofthedead", "shrine", "catacombs")):
        return ("Religião", "InferredFromEditorId")
    if any(t in ed for t in ("palace", "keep", "dragonsreach", "longhouse", "highmoon", "whitehall")):
        return ("Governo", "InferredFromEditorId")
    if any(t in ed for t in ("barracks", "guard", "jail", "prison", "castledour")):
        return ("Segurança", "InferredFromEditorId")
    if any(t in ed for t in ("college", "library", "arcanaeum")):
        return ("Educação", "InferredFromEditorId")
    if any(t in ed for t in ("warehouse", "eastempire", "storage", "cellar")):
        return ("Armazenamento", "InferredFromEditorId")
    if any(t in ed for t in ("smith", "forge", "mill", "mine", "smelter", "meadery", "fishery")):
        return ("Produção", "InferredFromEditorId")
    if any(t in ed for t in ("goods", "trader", "pawn", "alchemy", "apothecar", "cauldron", "bitsandpieces", "aromatics", "curios")):
        return ("Comércio", "InferredFromEditorId")
    if any(t in ed for t in ("ratway", "cistern", "sewer", "dock", "gate", "tower")):
        return ("Infraestrutura", "InferredFromEditorId")
    return ("Habitação", "InferredDefaultInterior")


def infer_interior_category(edid: str, loc_kw: str, is_public: bool) -> str:
    ed = (edid or "").lower()
    kw = (loc_kw or "").lower()
    manual = {
        "whiterunbreezehome": "Casas comuns",
        "whiterunbanneredmare": "Tavernas",
        "whiterundragonsreach": "Castelos",
        "whiterunarcadiascauldron": "Laboratórios alquímicos",
        "whiterunbelethorsgeneralgoods": "Lojas",
        "whiterunwarmaidens": "Ferreiros",
        "whiteruntempleofkynareth": "Templos",
        "whiterunjorrvaskr": "Quartéis",
        "solitudebluepalace": "Castelos",
        "solitudeproudspiremanor": "Mansões",
        "riftenhoneyside": "Casas comuns",
        "windhelmhjerim": "Mansões",
        "markarthvlindrelhall": "Mansões",
        "winterholdthearcanaeum": "Bibliotecas",
    }
    if ed in manual:
        return manual[ed]
    if "loctypeinn" in kw or any(t in ed for t in ("inn", "tavern", "banneredmare", "beeandbarb", "winkingskeever", "candlehearth", "silverbloodinn", "deadmansdrink", "moorside", "frozenhearth", "sleepinggiant", "renchingneth")):
        return "Tavernas"
    if any(t in ed for t in ("blacksmith", "warmaidens", "smith")) and "mine" not in ed:
        return "Ferreiros"
    if any(t in ed for t in ("alchemy", "apothecar", "arcadias", "hagscure", "angelines", "whitephial", "elgrims", "graveconcoctions", "mortarandpestle")):
        return "Laboratórios alquímicos"
    if "loctypestore" in kw or any(t in ed for t in ("generalgoods", "pawnedprawn", "belethor", "bitsandpieces", "sadris", "arnleif", "graypine", "riverwoodtrader", "birnas", "radientraiment")):
        return "Lojas"
    if "loctypetemple" in kw or "temple" in ed or "hallofthedead" in ed:
        return "Templos"
    if "arcanaeum" in ed or "library" in ed:
        return "Bibliotecas"
    if "loctypecastle" in kw or any(t in ed for t in ("palace", "dragonsreach", "mistveilkeep", "understonekeep", "longhouse", "highmoonhall", "whitehall")):
        return "Castelos"
    if "loctypebarracks" in kw or any(t in ed for t in ("barracks", "guardhouse", "castledour", "jorrvaskr")):
        return "Quartéis"
    if any(t in ed for t in ("manor", "hjerim", "vlindrel", "vittoriavici", "erikur", "clan", "bryling", "severin")):
        return "Mansões"
    if any(t in ed for t in ("shack", "cabin", "hovel")):
        return "Cabanas"
    if any(t in ed for t in ("barn", "mill", "stable", "farm")) and "house" not in ed:
        return "Celeiros"
    if "loctypemine" in kw or "mine" in ed:
        return "Minas"
    if "loctypedraugrcrypt" in kw or any(t in ed for t in ("barrow", "crypt", "tomb", "catacomb", "volskygge", "forelhost", "labyrinthian", "saarthal", "korvanjund", "ustengrav", "skuldafn")):
        return "Criptas"
    if "loctypedwarven" in kw or any(t in ed for t in ("mzinchaleft", "alftand", "raldbthar", "nchuandzel", "avanchzel", "bthardamz", "irknthand", "mzulf", "kagrenzel", "rkund", "fahlbtharz", "kagrumez", "nchardak")):
        return "Ruínas Dwemer"
    if any(t in ed for t in ("fort", "watchtower")) or ("keep" in ed and "loctypedungeon" in kw):
        return "Fortalezas"
    if "loctypedungeon" in kw or any(t in ed for t in ("cave", "cavern", "grotto", "lair", "den", "pass", "redoubt", "sanctuary", "glade", "barrow")):
        return "Cavernas"
    if "loctypedwelling" in kw or "loctypeplayerhouse" in kw or "house" in ed or "hall" in ed:
        return "Casas comuns"
    return "Espaço público/Outro" if is_public else "Interior geral"


def run_architecture_analysis(con: duckdb.DuckDBPyConnection, out_dir: Path, scope: str, rec: ObservationRecorder) -> dict[str, Any]:
    result: dict[str, Any] = {"scope": scope}

    # 1. Interior Anatomy across ALL interior cells (Priority Maximum - Section 12 & Artefato 9 item 2)
    int_rows_raw = query_records(con, """
        WITH cell_nav AS (
            SELECT
                CellKey,
                SUM(ProjectedAreaM2) AS nav_area_m2,
                SUM(TotalAreaM2) AS nav_3d_m2,
                SUM(TriangleCount) AS nav_tris,
                SUM(DoorPortalCount) AS door_portals
            FROM eff_navmeshes
            WHERE IsInterior = true
            GROUP BY CellKey
        ),
        cell_objs AS (
            SELECT
                i.CellKey,
                COUNT(*) FILTER (WHERE i.InstanceKind = 'REFR' AND bo.SemanticFamily <> 'Marcadores técnicos') AS visible_objects,
                COUNT(*) FILTER (WHERE i.InstanceKind = 'REFR') AS total_refrs,
                COUNT(*) FILTER (WHERE i.InstanceKind = 'ACHR') AS placed_npcs,
                COUNT(DISTINCT CASE WHEN bo.SemanticFamily <> 'Marcadores técnicos' AND bo.ModelPath IS NOT NULL THEN bo.ModelPath END) AS unique_models,
                COUNT(*) FILTER (WHERE bo.IsManipulable) AS manipulable_objects,
                COUNT(*) FILTER (WHERE bo.SemanticFamily = 'Objetos domésticos') AS domestic_clutter,
                COUNT(*) FILTER (WHERE bo.SemanticFamily = 'Mobiliário') AS furniture_count,
                COUNT(*) FILTER (WHERE bo.SemanticFamily = 'Ferramentas') AS tools_count,
                COUNT(*) FILTER (WHERE bo.SemanticFamily = 'Estações de produção') AS stations_count,
                COUNT(*) FILTER (WHERE bo.SemanticFamily IN ('Alimentos', 'Bebidas', 'Ingredientes')) AS food_drink_count,
                COUNT(*) FILTER (WHERE bo.SemanticFamily IN ('Livros e objetos culturais', 'Objetos narrativos') AND bo.RecordType = 'BOOK') AS books_count,
                COUNT(*) FILTER (WHERE bo.RecordType = 'CONT') AS containers_count,
                COUNT(*) FILTER (WHERE bo.RecordType = 'LIGH') AS light_instances,
                COUNT(*) FILTER (WHERE bo.RecordType = 'DOOR') AS door_instances,
                COUNT(*) FILTER (WHERE bo.RecordType = 'DOOR' AND i.TeleportDestDoorKey IS NOT NULL) AS load_doors,
                COUNT(*) FILTER (WHERE bo.SemanticFamily = 'Arquitetura') AS arch_pieces,
                COUNT(*) FILTER (WHERE LOWER(COALESCE(bo.EditorId,'')) LIKE '%weaponrack%' OR LOWER(COALESCE(bo.EditorId,'')) LIKE '%plaque%') AS weapon_racks,
                COUNT(*) FILTER (WHERE LOWER(COALESCE(bo.EditorId,'')) LIKE '%mannequin%') AS mannequins,
                COUNT(*) FILTER (WHERE LOWER(COALESCE(bo.EditorId,'')) LIKE '%bookshelf%' OR LOWER(COALESCE(bo.SemanticSubfamily,'')) = 'estante') AS bookshelves,
                QUANTILE_CONT(i.XM, 0.95) - QUANTILE_CONT(i.XM, 0.05) AS span_x_m,
                QUANTILE_CONT(i.YM, 0.95) - QUANTILE_CONT(i.YM, 0.05) AS span_y_m,
                QUANTILE_CONT(i.ZM, 0.95) - QUANTILE_CONT(i.ZM, 0.05) AS span_z_m,
                MODE(bo.ModularKitFamily) FILTER (WHERE bo.ModularKitFamily IS NOT NULL) AS dominant_kit
            FROM eff_instances i
            LEFT JOIN eff_base_objects bo ON i.BaseFormKey = bo.FormKey
            WHERE i.IsInterior = true AND NOT i.IsDeleted AND NOT i.IsInitiallyDisabled
            GROUP BY i.CellKey
        ),
        cell_shadow_lights AS (
            SELECT
                i.CellKey,
                COUNT(*) FILTER (WHERE l.CastsShadows) AS shadow_lights,
                AVG((CAST(l.ColorR AS DOUBLE) - CAST(l.ColorB AS DOUBLE)) / GREATEST(1.0, l.ColorR + l.ColorG + l.ColorB)) AS mean_light_warmth
            FROM eff_instances i
            JOIN eff_lights l ON i.BaseFormKey = l.FormKey
            WHERE i.IsInterior = true AND NOT i.IsDeleted AND NOT i.IsInitiallyDisabled
            GROUP BY i.CellKey
        )
        SELECT
            c.FormKey AS cell_key,
            c.EditorId AS editor_id,
            c.OriginPlugin AS origin_plugin,
            c.IsPublic AS is_public,
            c.LocationKey AS location_key,
            loc.EditorId AS location_editor_id,
            COALESCE(loc.KeywordsCsv, '') AS location_keywords,
            c.LightingTemplateKey AS lighting_template_key,
            c.AmbientR, c.AmbientG, c.AmbientB,
            c.FogNearM, c.FogFarM,
            COALESCE(cn.nav_area_m2, 0.0) AS navmesh_area_m2,
            COALESCE(cn.door_portals, 0) AS door_portals,
            COALESCE(co.visible_objects, 0) AS visible_objects,
            COALESCE(co.total_refrs, 0) AS total_refrs,
            COALESCE(co.placed_npcs, 0) AS placed_npcs,
            COALESCE(co.unique_models, 0) AS unique_models,
            COALESCE(co.manipulable_objects, 0) AS manipulable_objects,
            COALESCE(co.domestic_clutter, 0) AS domestic_clutter,
            COALESCE(co.furniture_count, 0) AS furniture_count,
            COALESCE(co.tools_count, 0) AS tools_count,
            COALESCE(co.stations_count, 0) AS stations_count,
            COALESCE(co.food_drink_count, 0) AS food_drink_count,
            COALESCE(co.books_count, 0) AS books_count,
            COALESCE(co.containers_count, 0) AS containers_count,
            COALESCE(co.light_instances, 0) AS light_instances,
            COALESCE(csl.shadow_lights, 0) AS shadow_lights,
            ROUND(COALESCE(csl.mean_light_warmth, 0.0), 3) AS mean_light_warmth,
            COALESCE(co.door_instances, 0) AS door_instances,
            COALESCE(co.load_doors, 0) AS load_doors,
            COALESCE(co.arch_pieces, 0) AS arch_pieces,
            COALESCE(co.weapon_racks, 0) AS weapon_racks,
            COALESCE(co.mannequins, 0) AS mannequins,
            COALESCE(co.bookshelves, 0) AS bookshelves,
            ROUND(GREATEST(1.0, COALESCE(co.span_x_m, 0.0)), 2) AS span_x_m,
            ROUND(GREATEST(1.0, COALESCE(co.span_y_m, 0.0)), 2) AS span_y_m,
            ROUND(GREATEST(1.5, COALESCE(co.span_z_m, 0.0)), 2) AS span_z_m,
            co.dominant_kit
        FROM eff_cells c
        LEFT JOIN eff_locations loc ON c.LocationKey = loc.FormKey
        LEFT JOIN cell_nav cn ON c.FormKey = cn.CellKey
        LEFT JOIN cell_objs co ON c.FormKey = co.CellKey
        LEFT JOIN cell_shadow_lights csl ON c.FormKey = csl.CellKey
        WHERE c.IsInterior = true
          AND COALESCE(co.visible_objects, 0) >= 5
          AND LOWER(COALESCE(c.EditorId, '')) NOT LIKE 'warehouse%'
          AND LOWER(COALESCE(c.EditorId, '')) NOT LIKE 'test%'
          AND LOWER(COALESCE(c.EditorId, '')) NOT LIKE 'aa%';
    """)

    interiors_records = []
    for row in int_rows_raw:
        cat = infer_interior_category(row["editor_id"], row["location_keywords"], bool(row["is_public"]))
        purpose, purpose_src = classify_building_purpose(row["editor_id"], row["location_keywords"])
        nav_m2 = float(row["navmesh_area_m2"])
        est_bbox_m2 = float(row["span_x_m"]) * float(row["span_y_m"]) * 0.65
        ref_area_m2 = nav_m2 if nav_m2 >= 8.0 else max(8.0, est_bbox_m2)
        area_method = "NavMeshProjectedConfirmed" if nav_m2 >= 8.0 else "TrimmedFootprintEstimate"
        vis_obj = int(row["visible_objects"])
        uniq_mod = max(1, int(row["unique_models"]))
        rooms_est = max(1, 1 + (int(row["door_instances"]) - int(row["load_doors"])))

        row["category"] = cat
        row["building_purpose"] = purpose
        row["purpose_source"] = purpose_src
        row["effective_floor_area_m2"] = round(ref_area_m2, 2)
        row["area_method"] = area_method
        row["approx_volume_m3"] = round(ref_area_m2 * max(2.8, float(row["span_z_m"])), 1)
        row["estimated_rooms"] = rooms_est
        row["objects_per_m2"] = round(vis_obj / ref_area_m2, 3)
        row["objects_per_room_est"] = round(vis_obj / rooms_est, 1)
        row["manipulable_pct"] = round(100.0 * int(row["manipulable_objects"]) / max(1, vis_obj), 2)
        row["lights_per_100m2"] = round(100.0 * int(row["light_instances"]) / ref_area_m2, 2)
        row["intra_cell_model_reuse"] = round(vis_obj / uniq_mod, 2)
        interiors_records.append(row)

    write_parquet_rows(interiors_records, out_dir / "interiors.parquet")

    # Aggregate statistics by Interior Category (Artefato 9 item 2: mean, median, P10, P50, P90!)
    cat_summaries = []
    by_cat: dict[str, list[dict[str, Any]]] = defaultdict(list)
    for r in interiors_records:
        by_cat[r["category"]].append(r)

    for cat, rows in sorted(by_cat.items(), key=lambda kv: -len(kv[1])):
        objs = [r["visible_objects"] for r in rows]
        dens = [r["objects_per_m2"] for r in rows if r["area_method"] == "NavMeshProjectedConfirmed"] or [r["objects_per_m2"] for r in rows]
        areas = [r["effective_floor_area_m2"] for r in rows]
        manips = [r["manipulable_pct"] for r in rows]
        lights_l = [r["light_instances"] for r in rows]
        uniq_m = [r["unique_models"] for r in rows]
        cat_summaries.append({
            "category": cat,
            "interior_count": len(rows),
            "floor_area_m2": distribution_stats(areas),
            "visible_objects": distribution_stats(objs),
            "objects_per_m2": distribution_stats(dens),
            "manipulable_pct": distribution_stats(manips),
            "light_sources": distribution_stats(lights_l),
            "unique_models": distribution_stats(uniq_m),
        })
    result["interior_categories_summary"] = cat_summaries

    for target_cat, metric_slug in [("Casas comuns", "houses"), ("Tavernas", "taverns"), ("Cabanas", "shacks"), ("Mansões", "mansions"), ("Ferreiros", "blacksmiths"), ("Lojas", "stores")]:
        found = next((c for c in cat_summaries if c["category"] == target_cat), None)
        if found:
            rec.add(
                f"interiors.{metric_slug}.objects_count",
                f"Visible Placed Objects per Interior ({target_cat})",
                "interiors",
                f"Total placed non-marker physical objects (REFR) inside '{target_cat}' interiors.",
                "objects",
                "eff_instances + eff_cells",
                "Exact REFR count excluding technical engine markers",
                found["interior_count"],
                "Observed",
                numeric_value=found["visible_objects"]["median"],
                distribution=found["visible_objects"],
            )
            rec.add(
                f"interiors.{metric_slug}.objects_per_m2",
                f"Object Density per Navigable Floor m^2 ({target_cat})",
                "interiors",
                f"Visible physical objects divided by confirmed NavMesh projected floor area (m^2) in '{target_cat}'.",
                "objects/m^2",
                "eff_instances + eff_navmeshes",
                "visible_objects / ProjectedAreaM2",
                found["objects_per_m2"]["count"],
                "Derived",
                numeric_value=found["objects_per_m2"]["median"],
                distribution=found["objects_per_m2"],
            )

    # Priority Case Studies (Section 12 + Hjerim check!)
    case_edids = [
        "WhiterunBreezehome",
        "RiverwoodAlvorsHouse",
        "RiverwoodGerdursHouse",
        "RiverwoodSvensHouse",
        "RiverwoodSleepingGiantInn",
        "WhiterunBanneredMare",
        "RiftenBeeandBarb",
        "SolitudeWinkingSkeever",
        "WhiterunWarmaidens",
        "WhiterunBelethorsGeneralGoods",
        "RiverwoodRiverwoodTrader",
        "WhiterunArcadiasCauldron",
        "SolitudeBitsandPieces",
        "SolitudeProudspireManor",
        "WindhelmHjerim",
        "MarkarthVlindrelHall",
        "RiftenHoneyside",
        "WhiterunDragonsreach",
        "SolitudeBluePalace",
        "FrostflowLighthouse",
        "FrostflowAbyss",
        "WhiteRiverWatch01",
    ]
    case_set = {e.lower() for e in case_edids}
    # Also include disabled furnishing objects check for Hjerim / Breezehome (player homes store purchaseable furnishings as InitiallyDisabled!)
    player_home_total_check = query_records(con, """
        SELECT
            c.EditorId AS editor_id,
            COUNT(*) FILTER (WHERE NOT i.IsInitiallyDisabled AND bo.SemanticFamily <> 'Marcadores técnicos') AS enabled_default_objects,
            COUNT(*) FILTER (WHERE i.IsInitiallyDisabled AND bo.SemanticFamily <> 'Marcadores técnicos') AS purchasable_disabled_objects,
            COUNT(*) FILTER (WHERE bo.RecordType = 'CONT') AS total_containers_incl_upgrades,
            COUNT(*) FILTER (WHERE LOWER(COALESCE(bo.EditorId,'')) LIKE '%weaponrack%' OR LOWER(COALESCE(bo.EditorId,'')) LIKE '%plaque%') AS total_weapon_racks_incl_upgrades,
            COUNT(*) FILTER (WHERE LOWER(COALESCE(bo.EditorId,'')) LIKE '%mannequin%' OR LOWER(COALESCE(bo.EditorId,'')) LIKE '%playermannequin%') AS total_mannequins_incl_upgrades,
            COUNT(*) FILTER (WHERE LOWER(COALESCE(bo.EditorId,'')) LIKE '%bookshelf%') AS total_bookshelves_incl_upgrades
        FROM eff_cells c
        JOIN eff_instances i ON c.FormKey = i.CellKey
        LEFT JOIN eff_base_objects bo ON i.BaseFormKey = bo.FormKey
        WHERE LOWER(COALESCE(c.EditorId, '')) IN ('whiterunbreezehome', 'windhelmhjerim', 'solitudeproudspiremanor', 'markarthvlindrelhall', 'riftenhoneyside')
          AND NOT i.IsDeleted
        GROUP BY c.EditorId;
    """)
    result["player_homes_upgrade_anatomy"] = player_home_total_check

    case_studies = [r for r in interiors_records if (r["editor_id"] or "").lower() in case_set]
    result["interior_case_studies"] = sorted(case_studies, key=lambda x: x["category"])

    # Inter-interior model reuse across houses & taverns
    house_tavern_reuse = query_records(con, """
        WITH target_cells AS (
            SELECT FormKey FROM eff_cells
            WHERE IsInterior = true AND (LOWER(EditorId) LIKE '%house%' OR LOWER(EditorId) LIKE '%inn%' OR LOWER(EditorId) LIKE '%mare%' OR LOWER(EditorId) LIKE '%breezehome%')
        )
        SELECT
            COUNT(DISTINCT bo.ModelPath) AS distinct_models_across_all,
            COUNT(*) AS total_instances_across_all,
            COUNT(DISTINCT i.CellKey) AS cell_count
        FROM eff_instances i
        JOIN target_cells tc ON i.CellKey = tc.FormKey
        JOIN eff_base_objects bo ON i.BaseFormKey = bo.FormKey
        WHERE NOT i.IsDeleted AND NOT i.IsInitiallyDisabled AND bo.ModelPath IS NOT NULL AND bo.SemanticFamily <> 'Marcadores técnicos';
    """)[0]
    result["interior_cross_cell_reuse"] = house_tavern_reuse

    # 2. Settlement Atlas (Section 11)
    settlement_defs = [
        ("Whiterun", "WhiterunLocation", "WhiterunWorld"),
        ("Solitude", "SolitudeLocation", "SolitudeWorld"),
        ("Windhelm", "WindhelmLocation", "WindhelmWorld"),
        ("Riften", "RiftenLocation", "RiftenWorld"),
        ("Markarth", "MarkarthLocation", "MarkarthWorld"),
        ("Falkreath", "FalkreathLocation", None),
        ("Dawnstar", "DawnstarLocation", None),
        ("Morthal", "MorthalLocation", None),
        ("Winterhold", "WinterholdLocation", None),
        ("Riverwood", "RiverwoodLocation", None),
        ("Dragon Bridge", "DragonBridgeLocation", None),
        ("Ivarstead", "IvarsteadLocation", None),
        ("Rorikstead", "RoriksteadLocation", None),
        ("Karthwasten", "KarthwastenLocation", None),
        ("Shor's Stone", "ShorsStoneLocation", None),
        ("Kynesgrove", "KynesgroveLocation", None),
        ("Raven Rock", "DLC2RavenRockLocation", None),
        ("Skaal Village", "DLC2SkaalVillageLocation", None),
        ("Tel Mithryn", "DLC2TelMithrynLocation", None),
        ("Dushnikh Yal (Orc)", "DushnikhYalLocation", None),
        ("Largashbur (Orc)", "LargashburLocation", None),
        ("Mor Khazgur (Orc)", "MorKhazgurLocation", None),
        ("Narzulbur (Orc)", "NarzulburLocation", None),
    ]

    # Build recursive location tree in Python so child locations (e.g. WhiterunBreezehomeLocation -> WhiterunLocation) roll up cleanly!
    loc_rows = con.execute("SELECT FormKey, EditorId, ParentLocationKey, KeywordsCsv FROM eff_locations;").fetchall()
    loc_by_ed = { (r[1] or "").lower(): r[0] for r in loc_rows if r[1] }
    children_map: dict[str, list[str]] = defaultdict(list)
    for fk, _, parent, _ in loc_rows:
        if parent:
            children_map[parent].append(fk)

    def get_descendant_locs(root_fk: str) -> set[str]:
        seen = {root_fk}
        stack = [root_fk]
        while stack:
            cur = stack.pop()
            for ch in children_map.get(cur, []):
                if ch not in seen:
                    seen.add(ch)
                    stack.append(ch)
        return seen

    int_by_loc: dict[str, list[dict[str, Any]]] = defaultdict(list)
    for r in interiors_records:
        if r["location_key"]:
            int_by_loc[r["location_key"]].append(r)

    settlement_profiles = []
    buildings_rows = []
    for s_name, loc_ed, child_ws_ed in settlement_defs:
        root_key = loc_by_ed.get(loc_ed.lower())
        if not root_key:
            continue
        desc_locs = get_descendant_locs(root_key)
        loc_sql = ", ".join(f"'{k}'" for k in desc_locs)

        # Associated interiors = interiors whose LocationKey is in desc_locs
        s_interiors = []
        for lk in sorted(desc_locs):
            s_interiors.extend(int_by_loc.get(lk, []))

        purpose_counts: dict[str, int] = defaultdict(int)
        for bi in s_interiors:
            purpose_counts[bi["building_purpose"]] += 1
            buildings_rows.append({
                "settlement": s_name,
                "cell_key": bi["cell_key"],
                "editor_id": bi["editor_id"],
                "purpose": bi["building_purpose"],
                "purpose_source": bi["purpose_source"],
                "interior_category": bi["category"],
                "floor_area_m2": bi["effective_floor_area_m2"],
                "visible_objects": bi["visible_objects"],
                "light_instances": bi["light_instances"],
                "dominant_kit": bi["dominant_kit"],
            })

        # Count unique named NPCs placed in any cell belonging to desc_locs (or child worldspace)
        npc_cnt_row = con.execute(f"""
            SELECT
                COUNT(DISTINCT n.FormKey) FILTER (WHERE n.RecordKind = 'NPC_' AND n.HasDisplayName AND n.IsUnique AND n.NpcCategory = 'Humanoid' AND NOT n.IsRespawn AND NOT n.IsSummonable AND NOT n.IsGhost AND LOWER(COALESCE(c.EditorId,'')) NOT LIKE 'wid%' AND LOWER(COALESCE(c.EditorId,'')) NOT LIKE 'test%') AS named_unique_npcs,
                COUNT(DISTINCT n.FormKey) FILTER (WHERE n.NpcCategory = 'Humanoid') AS all_humanoid_npcs
            FROM eff_instances i
            JOIN eff_cells c ON i.CellKey = c.FormKey
            JOIN eff_npcs n ON i.BaseFormKey = n.FormKey
            WHERE i.InstanceKind = 'ACHR'
              AND NOT i.IsDeleted
              AND NOT i.IsInitiallyDisabled
              AND (c.LocationKey IN ({loc_sql})
                   OR c.WorldspaceKey IN (SELECT FormKey FROM eff_worldspaces WHERE LOWER(EditorId) = '{(child_ws_ed or '').lower()}'));
        """).fetchone()

        # Count crafting stations, lights, doors, domestic clutter across settlement cells (exterior + interior)
        infra_row = con.execute(f"""
            SELECT
                COUNT(*) FILTER (WHERE bo.SemanticFamily = 'Estações de produção') AS stations,
                COUNT(*) FILTER (WHERE bo.RecordType = 'DOOR' AND i.TeleportDestDoorKey IS NOT NULL) AS load_doors,
                COUNT(*) FILTER (WHERE bo.RecordType = 'LIGH') AS light_sources,
                COUNT(*) FILTER (WHERE bo.SemanticFamily = 'Objetos domésticos') AS domestic_objects,
                MODE(bo.ModularKitFamily) FILTER (WHERE bo.ModularKitFamily IS NOT NULL) AS primary_kit,
                COUNT(DISTINCT bo.ModularKitFamily) FILTER (WHERE bo.ModularKitFamily IS NOT NULL) AS distinct_kits
            FROM eff_instances i
            JOIN eff_cells c ON i.CellKey = c.FormKey
            JOIN eff_base_objects bo ON i.BaseFormKey = bo.FormKey
            WHERE NOT i.IsDeleted AND NOT i.IsInitiallyDisabled
              AND (c.LocationKey IN ({loc_sql})
                   OR c.WorldspaceKey IN (SELECT FormKey FROM eff_worldspaces WHERE LOWER(EditorId) = '{(child_ws_ed or '').lower()}'));
        """).fetchone()

        settlement_profiles.append({
            "settlement": s_name,
            "is_walled_worldspace": child_ws_ed is not None,
            "named_unique_npcs": int(npc_cnt_row[0] or 0),
            "all_humanoid_base_npcs": int(npc_cnt_row[1] or 0),
            "interior_cells_count": len(s_interiors),
            "purpose_breakdown": dict(purpose_counts),
            "crafting_stations": int(infra_row[0] or 0),
            "load_doors": int(infra_row[1] or 0),
            "light_sources": int(infra_row[2] or 0),
            "domestic_objects": int(infra_row[3] or 0),
            "primary_architectural_kit": infra_row[4] or "Mixed/Rural",
            "distinct_kits_used": int(infra_row[5] or 0),
        })

    result["settlement_atlas"] = settlement_profiles
    write_parquet_rows(buildings_rows, out_dir / "buildings.parquet")

    # 3. Modular Architecture Observatory (Section 14)
    result["modular_kits"] = query_records(con, """
        WITH inst_arch AS (
            SELECT
                bo.ModularKitFamily AS kit_family,
                bo.ModularPieceRole AS piece_role,
                bo.FormKey,
                bo.ModelPath,
                bo.BoundWidthM,
                bo.BoundDepthM,
                bo.BoundHeightM,
                i.CellKey,
                i.IsInterior,
                i.RotZRad
            FROM eff_base_objects bo
            LEFT JOIN eff_instances i ON bo.FormKey = i.BaseFormKey AND NOT i.IsDeleted
            WHERE bo.ModularKitFamily IS NOT NULL
        )
        SELECT
            kit_family,
            COUNT(DISTINCT FormKey) AS distinct_records,
            COUNT(DISTINCT ModelPath) AS distinct_models,
            COUNT(CellKey) AS total_instances,
            COUNT(DISTINCT CellKey) AS distinct_cells_used,
            COUNT(DISTINCT FormKey) FILTER (WHERE piece_role = 'Parede') AS wall_pieces,
            COUNT(DISTINCT FormKey) FILTER (WHERE piece_role = 'Piso') AS floor_pieces,
            COUNT(DISTINCT FormKey) FILTER (WHERE piece_role = 'Teto/Telhado') AS roof_ceiling_pieces,
            COUNT(DISTINCT FormKey) FILTER (WHERE piece_role = 'Corredor') AS corridor_pieces,
            COUNT(DISTINCT FormKey) FILTER (WHERE piece_role = 'Escada/Rampa') AS stair_pieces,
            COUNT(DISTINCT FormKey) FILTER (WHERE piece_role = 'Transição/Glue') AS glue_transition_pieces,
            COUNT(DISTINCT FormKey) FILTER (WHERE piece_role = 'Plataforma') AS platform_pieces,
            COUNT(DISTINCT FormKey) FILTER (WHERE piece_role = 'Casca Orgânica') AS organic_shell_pieces,
            ROUND(MEDIAN(BoundWidthM), 3) AS median_width_m,
            ROUND(MEDIAN(BoundDepthM), 3) AS median_depth_m,
            ROUND(MEDIAN(BoundHeightM), 3) AS median_height_m,
            ROUND(
                100.0 * COUNT(*) FILTER (
                    WHERE CellKey IS NOT NULL AND (
                        ABS(SIN(2.0 * RotZRad)) < 0.08
                    )
                ) / GREATEST(1, COUNT(CellKey)), 2
            ) AS orthogonal_90deg_alignment_pct
        FROM inst_arch
        GROUP BY kit_family
        HAVING COUNT(CellKey) >= 25
        ORDER BY total_instances DESC;
    """)

    # Footprint grid quantization audit (checking 256 GU = 3.6576m and 512 GU = 7.3152m modular unit standards!)
    grid_snap = query_records(con, """
        SELECT
            ROUND(BoundWidthM / (1.8288 / 128.0), 0) AS width_gu_rounded,
            COUNT(*) AS piece_count
        FROM eff_base_objects
        WHERE ModularKitFamily IS NOT NULL AND BoundWidthM IS NOT NULL AND BoundWidthM BETWEEN 0.5 AND 30.0
        GROUP BY 1
        ORDER BY piece_count DESC
        LIMIT 15;
    """)
    result["modular_grid_quantization_gu"] = grid_snap

    # 4. Lighting & Atmosphere Observatory (Section 16)
    light_summary = query_records(con, """
        SELECT
            l.LightType AS light_type,
            l.CastsShadows AS casts_shadows,
            COUNT(DISTINCT l.FormKey) AS base_light_records,
            COUNT(i.FormKey) AS placed_instances,
            SUM(CASE WHEN i.IsInterior THEN 1 ELSE 0 END) AS interior_instances,
            SUM(CASE WHEN NOT i.IsInterior THEN 1 ELSE 0 END) AS exterior_instances,
            ROUND(AVG(l.RadiusM), 2) AS mean_radius_m,
            ROUND(MEDIAN(l.RadiusM), 2) AS median_radius_m,
            ROUND(AVG(l.ColorR), 1) AS mean_r,
            ROUND(AVG(l.ColorG), 1) AS mean_g,
            ROUND(AVG(l.ColorB), 1) AS mean_b,
            ROUND(AVG((CAST(l.ColorR AS DOUBLE) - CAST(l.ColorB AS DOUBLE)) / GREATEST(1.0, l.ColorR + l.ColorG + l.ColorB)), 3) AS warmth_index
        FROM eff_lights l
        LEFT JOIN eff_instances i ON l.FormKey = i.BaseFormKey AND NOT i.IsDeleted AND NOT i.IsInitiallyDisabled
        GROUP BY 1, 2
        ORDER BY placed_instances DESC;
    """)
    result["lighting_types_summary"] = light_summary

    # Warmth & fog contrast across interior archetypes (Tavernas/Casas acogedoras vs Criptas/Cavernas/Ruínas frias!)
    result["atmosphere_contrast_by_archetype"] = [
        {
            "category": cat,
            "cell_count": len(rows),
            "median_lights_per_100m2": round(float(np.median([r["lights_per_100m2"] for r in rows])), 2),
            "median_shadow_lights": round(float(np.median([r["shadow_lights"] for r in rows])), 1),
            "p90_shadow_lights": round(float(np.percentile([r["shadow_lights"] for r in rows], 90)), 1),
            "mean_light_warmth_index": round(float(np.mean([r["mean_light_warmth"] for r in rows if r["light_instances"] > 0] or [0.0])), 3),
            "mean_ambient_rgb": [
                round(float(np.mean([r["AmbientR"] for r in rows if r["AmbientR"] is not None] or [0])), 1),
                round(float(np.mean([r["AmbientG"] for r in rows if r["AmbientG"] is not None] or [0])), 1),
                round(float(np.mean([r["AmbientB"] for r in rows if r["AmbientB"] is not None] or [0])), 1),
            ],
            "median_fog_far_m": round(float(np.median([r["FogFarM"] for r in rows if r["FogFarM"] and r["FogFarM"] > 0] or [0.0])), 1),
        }
        for cat, rows in sorted(by_cat.items(), key=lambda kv: -len(kv[1]))
    ]

    # Weather wind direction verification (checking constant wind direction claim in Section 11!)
    result["weather_wind_audit"] = query_records(con, """
        SELECT
            ROUND(WindDirectionDeg, 1) AS wind_dir_deg,
            COUNT(*) AS weather_count,
            ROUND(AVG(WindSpeed), 3) AS mean_wind_speed
        FROM eff_weathers
        WHERE RecordKind = 'WTHR'
        GROUP BY 1
        ORDER BY weather_count DESC
        LIMIT 15;
    """)

    # 5. Dungeon Observatory & Multi-Cell Door Graph Topology (Section 21)
    # Resolve door-to-door cell links: door A in cell_A -> TeleportDestDoorKey = door B -> door B's CellKey = cell_B!
    door_edges = con.execute("""
        SELECT DISTINCT
            d1.CellKey AS src_cell,
            c1.IsInterior AS src_interior,
            c1.LocationKey AS src_loc,
            d2.CellKey AS dst_cell,
            c2.IsInterior AS dst_interior,
            c2.LocationKey AS dst_loc
        FROM eff_instances d1
        JOIN eff_instances d2 ON d1.TeleportDestDoorKey = d2.FormKey
        JOIN eff_cells c1 ON d1.CellKey = c1.FormKey
        JOIN eff_cells c2 ON d2.CellKey = c2.FormKey
        WHERE NOT d1.IsDeleted AND NOT d2.IsDeleted;
    """).fetchall()

    # Group dungeon locations (`LocTypeDungeon`)
    dungeon_locs = con.execute("""
        SELECT FormKey, EditorId, KeywordsCsv
        FROM eff_locations
        WHERE KeywordsCsv LIKE '%LocTypeDungeon%';
    """).fetchall()

    cell_to_info = {r["cell_key"]: r for r in interiors_records}
    # Map LocationKey -> interior cells
    loc_cells_map: dict[str, set[str]] = defaultdict(set)
    for r in interiors_records:
        if r["location_key"]:
            loc_cells_map[r["location_key"]].add(r["cell_key"])

    dungeons_list = []
    for loc_fk, loc_ed, loc_kw in dungeon_locs:
        desc = get_descendant_locs(loc_fk)
        d_cells = set()
        for dk in desc:
            d_cells.update(loc_cells_map.get(dk, set()))
        if not d_cells:
            continue

        dg = nx.Graph()
        for ck in d_cells:
            dg.add_node(ck)
        ext_entrances = 0
        ext_cells_connected = set()
        for s_c, s_int, _, t_c, t_int, _ in door_edges:
            if s_c in d_cells and t_c in d_cells and s_c != t_c:
                dg.add_edge(s_c, t_c)
            elif s_c in d_cells and not t_int:
                ext_entrances += 1
                ext_cells_connected.add(t_c)

        n_nodes = dg.number_of_nodes()
        n_edges = dg.number_of_edges()
        n_comp = nx.number_connected_components(dg)
        cyclomatic = n_edges - n_nodes + n_comp  # number of independent internal cell cycles
        max_deg = max((d for _, d in dg.degree()), default=0)

        # Classify dungeon subtype
        kw_l = (loc_kw or "").lower()
        ed_l = (loc_ed or "").lower()
        if "draugr" in kw_l or "barrow" in ed_l or "crypt" in ed_l or "dragonpriest" in kw_l:
            d_type = "Cripta Nórdica"
        elif "dwarven" in kw_l:
            d_type = "Ruína Dwemer"
        elif "mine" in kw_l or "mine" in ed_l:
            d_type = "Mina"
        elif "fort" in ed_l or "banditcamp" in kw_l and "tower" in ed_l or "militaryfort" in kw_l:
            d_type = "Fortaleza / Torre"
        elif "falmer" in kw_l:
            d_type = "Caverna Falmer / Subterrânea"
        elif "vampire" in kw_l or "warlock" in kw_l or "hagraven" in kw_l or "forsworn" in kw_l:
            d_type = "Santuário / Reduto"
        else:
            d_type = "Caverna / Covil Natural"

        infos = [cell_to_info[ck] for ck in d_cells if ck in cell_to_info]
        total_area = sum(x["effective_floor_area_m2"] for x in infos)
        total_npcs = sum(x["placed_npcs"] for x in infos)
        total_conts = sum(x["containers_count"] for x in infos)
        total_objs = sum(x["visible_objects"] for x in infos)
        total_lights = sum(x["light_instances"] for x in infos)
        kits_used = sorted({x["dominant_kit"] for x in infos if x["dominant_kit"]})

        # Skyrim "Loopback / Quick-Exit" signature: >= 2 exterior door links OR internal cycle
        has_loopback_or_dual_exit = (ext_entrances >= 2) or (cyclomatic >= 1)

        dungeons_list.append({
            "location_key": loc_fk,
            "editor_id": loc_ed,
            "dungeon_type": d_type,
            "cell_count": n_nodes,
            "exterior_door_links": ext_entrances,
            "internal_cell_edges": n_edges,
            "cell_cycles": cyclomatic,
            "max_cell_branch_degree": max_deg,
            "has_loopback_or_dual_exit": has_loopback_or_dual_exit,
            "total_floor_area_m2": round(total_area, 1),
            "placed_actors": total_npcs,
            "containers": total_conts,
            "visible_objects": total_objs,
            "light_sources": total_lights,
            "kits_used_csv": ",".join(kits_used),
        })

    write_parquet_rows(dungeons_list, out_dir / "dungeons.parquet")

    d_by_type: dict[str, list[dict[str, Any]]] = defaultdict(list)
    for d in dungeons_list:
        d_by_type[d["dungeon_type"]].append(d)

    result["dungeon_observatory"] = {
        "total_dungeon_locations_with_interiors": len(dungeons_list),
        "multi_cell_dungeons": sum(1 for d in dungeons_list if d["cell_count"] >= 2),
        "loopback_or_multi_exit_pct": round(100.0 * sum(1 for d in dungeons_list if d["has_loopback_or_dual_exit"]) / max(1, len(dungeons_list)), 2),
        "by_type": [
            {
                "dungeon_type": dt,
                "count": len(rows),
                "median_cells": round(float(np.median([r["cell_count"] for r in rows])), 1),
                "median_floor_area_m2": round(float(np.median([r["total_floor_area_m2"] for r in rows])), 1),
                "median_actors": round(float(np.median([r["placed_actors"] for r in rows])), 1),
                "median_containers": round(float(np.median([r["containers"] for r in rows])), 1),
                "loopback_or_dual_exit_pct": round(100.0 * sum(1 for r in rows if r["has_loopback_or_dual_exit"]) / len(rows), 1),
            }
            for dt, rows in sorted(d_by_type.items(), key=lambda kv: -len(kv[1]))
        ],
        "top_largest_dungeons": sorted(dungeons_list, key=lambda x: -x["total_floor_area_m2"])[:25],
    }

    rec.add(
        "dungeons.total.count_with_interiors",
        "Total LocTypeDungeon Locations with Populated Interior Cells",
        "dungeons",
        "Count of LCTN records tagged LocTypeDungeon that own at least one populated interior CELL.",
        "dungeons",
        "eff_locations + eff_cells",
        "Recursive parent-child location aggregation over interior cells",
        len(dungeons_list),
        "Observed",
        numeric_value=len(dungeons_list),
        limitations="Exterior-only camps/dragon lairs tagged LocTypeDungeon without interior cells are counted separately in exterior POIs.",
    )

    return result
