"""Mathematical World Engineering, Spatial Perception (DEM LOS & Trajectories), and Ecology (Sections 9, 10, 17)."""
from __future__ import annotations

import json
import math
from collections import Counter
from pathlib import Path
from typing import Any

import duckdb
import networkx as nx
import numpy as np
from scipy.spatial import Delaunay, cKDTree
from scipy.stats import gaussian_kde

from common import ObservationRecorder, distribution_stats, query_records, query_to_parquet

TAMRIEL_KEY = "Skyrim.esm:00003C"
SOLSTHEIM_KEY = "Dragonborn.esm:000800"
SEA_LEVEL_M = -14000.0 * (1.8288 / 128.0)  # -200.025 m
CELL_M = 4096.0 * (1.8288 / 128.0)        # 58.5216 m


def points_in_polygons(xy: np.ndarray, polygons: list[list[list[float]]]) -> np.ndarray:
    inside = np.zeros(len(xy), dtype=bool)
    x = xy[:, 0]
    y = xy[:, 1]
    for poly in polygons:
        if len(poly) < 3:
            continue
        pts = np.asarray(poly, dtype=np.float64)
        px = pts[:, 0]
        py = pts[:, 1]
        n = len(pts)
        in_this = np.zeros(len(xy), dtype=bool)
        j = n - 1
        for i in range(n):
            yi, yj = py[i], py[j]
            xi, xj = px[i], px[j]
            denom = np.where(np.abs(yj - yi) < 1e-12, 1e-12, (yj - yi))
            cond = ((yi > y) != (yj > y)) & (x < (xj - xi) * (y - yi) / denom + xi)
            in_this ^= cond
            j = i
        inside |= in_this
    return inside


def run_spatial_analysis(con: duckdb.DuckDBPyConnection, out_dir: Path, scope: str, rec: ObservationRecorder) -> dict[str, Any]:
    result: dict[str, Any] = {"scope": scope}

    ws_rows = query_to_parquet(con, """
        WITH tc AS (
            SELECT
                WorldspaceKey,
                COUNT(*) AS land_cells,
                MIN(GridX) AS min_gx, MAX(GridX) AS max_gx,
                MIN(GridY) AS min_gy, MAX(GridY) AS max_gy,
                MIN(MinHeightM) AS min_z_m,
                MAX(MaxHeightM) AS max_z_m,
                AVG(MeanHeightM) AS mean_z_m,
                AVG(MeanSlopeDeg) AS mean_slope_deg,
                AVG(SubmergedFraction) AS mean_submerged_frac
            FROM eff_terrain_cells
            GROUP BY WorldspaceKey
        ),
        nm AS (
            SELECT
                WorldspaceKey,
                SUM(ProjectedAreaM2) / 1e6 AS navmesh_proj_km2,
                SUM(TotalAreaM2) / 1e6 AS navmesh_3d_km2,
                SUM(PreferredAreaM2) / 1e6 AS preferred_road_km2,
                SUM(TriangleCount) AS navmesh_triangles
            FROM eff_navmeshes
            WHERE NOT IsInterior AND WorldspaceKey IS NOT NULL
            GROUP BY WorldspaceKey
        )
        SELECT
            w.FormKey AS worldspace_key,
            w.EditorId AS editor_id,
            w.OriginPlugin AS origin_plugin,
            w.ParentWorldspaceKey AS parent_key,
            COALESCE(tc.land_cells, 0) AS land_cells,
            tc.min_gx, tc.max_gx, tc.min_gy, tc.max_gy,
            CASE WHEN tc.land_cells > 0 THEN (tc.max_gx - tc.min_gx + 1) ELSE 0 END AS span_x_cells,
            CASE WHEN tc.land_cells > 0 THEN (tc.max_gy - tc.min_gy + 1) ELSE 0 END AS span_y_cells,
            ROUND(COALESCE(tc.land_cells, 0) * 3424.77766656 / 1e6, 3) AS terrain_present_km2,
            ROUND(
                CASE WHEN tc.land_cells > 0
                     THEN (tc.max_gx - tc.min_gx + 1) * (tc.max_gy - tc.min_gy + 1) * 3424.77766656 / 1e6
                     ELSE 0 END, 3
            ) AS bbox_km2,
            ROUND(tc.min_z_m - (-200.025), 2) AS min_elev_asl_m,
            ROUND(tc.max_z_m - (-200.025), 2) AS max_elev_asl_m,
            ROUND(tc.mean_slope_deg, 2) AS mean_slope_deg,
            ROUND(COALESCE(nm.navmesh_proj_km2, 0), 3) AS navmesh_proj_km2,
            ROUND(COALESCE(nm.navmesh_3d_km2, 0), 3) AS navmesh_3d_km2,
            COALESCE(nm.navmesh_triangles, 0) AS navmesh_triangles
        FROM eff_worldspaces w
        LEFT JOIN tc ON w.FormKey = tc.WorldspaceKey
        LEFT JOIN nm ON w.FormKey = nm.WorldspaceKey
        WHERE COALESCE(tc.land_cells, 0) > 0 OR COALESCE(nm.navmesh_triangles, 0) > 0
        ORDER BY land_cells DESC, navmesh_triangles DESC;
    """, out_dir / "worldspaces_summary.parquet")
    result["worldspaces"] = ws_rows

    border_rows = con.execute(f"""
        SELECT EditorId, TotalAreaKm2, TotalPerimeterKm, PolygonsJson
        FROM eff_regions
        WHERE WorldspaceKey = '{TAMRIEL_KEY}' AND IsBorderRegion = true AND PolygonsJson IS NOT NULL;
    """).fetchall()

    dem_np = con.execute(f"""
        SELECT XM, YM, ZM, SlopeDeg, IsSubmerged
        FROM eff_terrain_samples
        WHERE WorldspaceKey = '{TAMRIEL_KEY}';
    """).fetchnumpy()

    tamriel_areas: dict[str, Any] = {}
    n_dem = len(dem_np["XM"])
    if n_dem > 0:
        tam_row = next((r for r in ws_rows if r["worldspace_key"] == TAMRIEL_KEY), None)
        bbox_km2 = float(tam_row["bbox_km2"]) if tam_row else 0.0
        present_km2 = float(tam_row["terrain_present_km2"]) if tam_row else 0.0
        nav_proj_km2 = float(tam_row["navmesh_proj_km2"]) if tam_row else 0.0
        nav_3d_km2 = float(tam_row["navmesh_3d_km2"]) if tam_row else 0.0

        polys: list[list[list[float]]] = []
        border_shoelace_km2 = 0.0
        for _, area_km2, _, pjson in border_rows:
            border_shoelace_km2 += float(area_km2)
            polys.extend(json.loads(pjson))

        xy = np.column_stack((dem_np["XM"], dem_np["YM"])).astype(np.float64)
        in_border = points_in_polygons(xy, polys) if polys else np.ones(n_dem, dtype=bool)
        sample_area_km2 = present_km2 / n_dem

        z_arr = np.asarray(dem_np["ZM"], dtype=np.float64)
        slope_arr = np.asarray(dem_np["SlopeDeg"], dtype=np.float64)
        sub_arr = np.asarray(dem_np["IsSubmerged"], dtype=bool)

        in_border_km2 = float(np.sum(in_border) * sample_area_km2)
        dry_in_border = in_border & (~sub_arr)
        dry_in_border_km2 = float(np.sum(dry_in_border) * sample_area_km2)
        walkable_45_km2 = float(np.sum(dry_in_border & (slope_arr <= 45.0)) * sample_area_km2)
        gentle_30_km2 = float(np.sum(dry_in_border & (slope_arr <= 30.0)) * sample_area_km2)

        width_km = round(tam_row["span_x_cells"] * CELL_M / 1000.0, 3)
        height_km = round(tam_row["span_y_cells"] * CELL_M / 1000.0, 3)
        exact_cell_max_asl = float(tam_row["max_elev_asl_m"]) if tam_row else float(np.max(z_arr - SEA_LEVEL_M))

        summit_ref_z = con.execute(f"""
            SELECT MAX(ZM) FROM eff_instances
            WHERE WorldspaceKey = '{TAMRIEL_KEY}' AND NOT IsDeleted AND GridX BETWEEN 11 AND 15 AND GridY BETWEEN -15 AND -11;
        """).fetchone()[0]
        summit_ref_asl_m = round(float(summit_ref_z - SEA_LEVEL_M), 2) if summit_ref_z is not None else exact_cell_max_asl

        tamriel_areas = {
            "grid_cells_x": tam_row["span_x_cells"],
            "grid_cells_y": tam_row["span_y_cells"],
            "total_grid_cells": int(tam_row["land_cells"]) if tam_row else 0,
            "width_ew_km": width_km,
            "height_ns_km": height_km,
            "bbox_area_km2": round(bbox_km2, 3),
            "terrain_present_area_km2": round(present_km2, 3),
            "border_region_shoelace_km2": round(border_shoelace_km2, 3),
            "border_region_sampled_km2": round(in_border_km2, 3),
            "dry_land_inside_borders_km2": round(dry_in_border_km2, 3),
            "walkable_slope_le_45deg_km2": round(walkable_45_km2, 3),
            "gentle_slope_le_30deg_km2": round(gentle_30_km2, 3),
            "confirmed_navmesh_projected_km2": round(nav_proj_km2, 3),
            "confirmed_navmesh_3d_surface_km2": round(nav_3d_km2, 3),
            "max_land_vertex_asl_m": round(exact_cell_max_asl, 2),
            "max_placed_summit_origin_asl_m": summit_ref_asl_m,
            "vertical_horizontal_ratio": round(exact_cell_max_asl / (width_km * 1000.0), 4),
        }
        result["tamriel_dimensions_and_areas"] = tamriel_areas

        elev_asl = z_arr[in_border] - SEA_LEVEL_M
        slopes_in = slope_arr[dry_in_border]
        result["tamriel_elevation_asl_stats"] = distribution_stats(elev_asl)
        result["tamriel_slope_deg_stats"] = distribution_stats(slopes_in)

        hist_counts, hist_edges = np.histogram(elev_asl, bins=np.arange(-50, 801, 50))
        result["elevation_histogram"] = [
            {"bin_min_m": int(hist_edges[i]), "bin_max_m": int(hist_edges[i + 1]), "sample_count": int(hist_counts[i]), "area_km2": round(float(hist_counts[i] * sample_area_km2), 3)}
            for i in range(len(hist_counts))
        ]

        result["tamriel_cell_map"] = query_records(con, f"""
            SELECT
                tc.GridX AS gx,
                tc.GridY AS gy,
                ROUND(tc.MeanHeightM - ({SEA_LEVEL_M}), 1) AS elev_m,
                ROUND(tc.MeanSlopeDeg, 1) AS slope_deg,
                ROUND(tc.SubmergedFraction, 2) AS water_frac,
                COALESCE(nm.PreferredTriangleCount, 0) AS road_tris,
                ROUND(COALESCE(nm.ProjectedAreaM2, 0), 0) AS nav_m2
            FROM eff_terrain_cells tc
            LEFT JOIN (
                SELECT GridX, GridY, SUM(PreferredTriangleCount) AS PreferredTriangleCount, SUM(ProjectedAreaM2) AS ProjectedAreaM2
                FROM eff_navmeshes
                WHERE WorldspaceKey = '{TAMRIEL_KEY}' AND NOT IsInterior
                GROUP BY GridX, GridY
            ) nm ON tc.GridX = nm.GridX AND tc.GridY = nm.GridY
            WHERE tc.WorldspaceKey = '{TAMRIEL_KEY}'
            ORDER BY tc.GridY, tc.GridX;
        """)

        rec.add(
            "world.tamriel.border_dry_walkable_km2",
            "Estimated Dry Terrain Area Inside Tamriel BorderRegion (Slope <= 45 deg)",
            "world",
            "Dry land area inside Tamriel BorderRegion polygon with terrain slope <= 45 degrees.",
            "km^2",
            "Skyrim.esm REGN BorderRegion + LAND VHGT",
            "Ray-cast point-in-polygon over 14.63m DEM grid + finite-difference slope filter",
            int(np.sum(in_border)),
            "Estimated",
            numeric_value=tamriel_areas["walkable_slope_le_45deg_km2"],
            limitations="Sample-weighted terrain proxy; no obstacle, connectivity, collision or gameplay reachability test; no quantified error bound.",
        )
        rec.add(
            "world.tamriel.navmesh_confirmed_km2",
            "Sum of Exterior NavMesh Triangle Projections in Tamriel",
            "world",
            "Horizontal projected area summed over all exterior NAVM triangles in Tamriel.",
            "km^2",
            "eff_navmeshes",
            "Exact 2D cross-product area over NAVM triangle vertices",
            int(tam_row["navmesh_triangles"]) if tam_row else 0,
            "Derived",
            numeric_value=tamriel_areas["confirmed_navmesh_projected_km2"],
            limitations="Sum, not planar union: overlaps and stacked surfaces may count multiple times. Excludes child worldspaces. Not a playable land-area measurement.",
        )

    sol_cells = query_records(con, f"""
        SELECT
            COUNT(*) AS total_land_cells,
            SUM(CASE WHEN SubmergedFraction < 0.99 THEN 1 ELSE 0 END) AS non_ocean_cells,
            MIN(CASE WHEN SubmergedFraction < 0.90 THEN GridX END) AS dry_min_gx,
            MAX(CASE WHEN SubmergedFraction < 0.90 THEN GridX END) AS dry_max_gx,
            MIN(CASE WHEN SubmergedFraction < 0.90 THEN GridY END) AS dry_min_gy,
            MAX(CASE WHEN SubmergedFraction < 0.90 THEN GridY END) AS dry_max_gy,
            ROUND(SUM(1.0 - SubmergedFraction) * 3424.77766656 / 1e6, 3) AS dry_land_km2
        FROM eff_terrain_cells
        WHERE WorldspaceKey = '{SOLSTHEIM_KEY}';
    """)
    if sol_cells and sol_cells[0]["total_land_cells"] > 0:
        s0 = sol_cells[0]
        if s0["dry_min_gx"] is not None:
            ew_km = (int(s0["dry_max_gx"]) - int(s0["dry_min_gx"]) + 1) * CELL_M / 1000.0
            ns_km = (int(s0["dry_max_gy"]) - int(s0["dry_min_gy"]) + 1) * CELL_M / 1000.0
            s0["dry_span_ew_km"] = round(ew_km, 3)
            s0["dry_span_ns_km"] = round(ns_km, 3)
            s0["dry_bbox_km2"] = round(ew_km * ns_km, 3)
        result["solstheim_dimensions"] = s0
        # The full worldspace contains distant background terrain. Report its
        # dry area separately from the REGN boundary; neither proves playability.
        borders = con.execute(f"SELECT PolygonsJson, TotalAreaKm2 FROM eff_regions WHERE WorldspaceKey='{SOLSTHEIM_KEY}' AND IsBorderRegion").fetchall()
        samples = con.execute(f"SELECT XM,YM,IsSubmerged FROM eff_terrain_samples WHERE WorldspaceKey='{SOLSTHEIM_KEY}'").fetchnumpy()
        polygons = [poly for js, _ in borders for poly in json.loads(js or '[]')]
        s0["border_region_shoelace_km2"] = round(sum(float(a) for _, a in borders), 6) if polygons else None
        s0["dry_land_inside_borders_km2"] = None
        s0["playable_land_area_km2"] = None
        if polygons and len(samples["XM"]):
            inside = points_in_polygons(np.column_stack((samples["XM"], samples["YM"])), polygons)
            sample_weight = s0["total_land_cells"] * CELL_M**2 / len(inside) / 1e6
            s0["dry_land_inside_borders_km2"] = round(float(np.sum(inside & ~np.asarray(samples["IsSubmerged"], dtype=bool))) * sample_weight, 6)
        rec.add("world.solstheim.border_dry_km2", "Estimated dry terrain inside Solstheim BorderRegion", "world",
                "Dry samples inside the extracted REGN polygon, weighted by LAND area/sample count; excludes distant worldspace land.",
                "km^2", "eff_regions + eff_terrain_samples", "Point-in-polygon and local water-level mask", len(samples["XM"]),
                "Estimated" if s0["dry_land_inside_borders_km2"] is not None else "Unavailable",
                numeric_value=s0["dry_land_inside_borders_km2"],
                limitations="REGN is a static boundary, not proof of accessible island extent; sampling bias/edge error not quantified; local water heights honored.")

    # 2. Fast-travel Map Markers & POI Spatial Statistics
    result["map_markers_by_plugin"] = query_records(con, """
        SELECT
            OriginPlugin AS plugin,
            COUNT(*) AS total_map_markers,
            SUM(CASE WHEN MapMarkerCanTravel THEN 1 ELSE 0 END) AS fast_travel_markers
        FROM eff_instances
        WHERE IsMapMarker = true AND NOT IsDeleted AND NOT IsInitiallyDisabled
        GROUP BY OriginPlugin
        ORDER BY total_map_markers DESC;
    """)

    tam_markers = query_records(con, f"""
        SELECT
            FormKey AS form_key,
            OriginPlugin AS origin_plugin,
            MapMarkerType AS marker_type,
            MapMarkerCanTravel AS can_travel,
            GridX AS gx,
            GridY AS gy,
            XM AS x,
            YM AS y,
            ROUND(ZM - ({SEA_LEVEL_M}), 1) AS elev_asl_m
        FROM eff_instances
        WHERE WorldspaceKey = '{TAMRIEL_KEY}'
          AND IsMapMarker = true
          AND NOT IsDeleted
          AND NOT IsInitiallyDisabled;
    """)
    type_counter = Counter(r["marker_type"] or "Unknown" for r in tam_markers)
    result["tamriel_marker_types"] = [{"marker_type": k, "count": v} for k, v in type_counter.most_common()]
    result["tamriel_markers_list"] = tam_markers

    if len(tam_markers) >= 10:
        pts_xy = np.array([[r["x"], r["y"]] for r in tam_markers], dtype=np.float64)
        kdt = cKDTree(pts_xy)
        dists, _ = kdt.query(pts_xy, k=2)
        nn_dists = dists[:, 1]
        nn_stats = distribution_stats(nn_dists)

        ref_area_km2 = tamriel_areas.get("border_region_sampled_km2", 28.0) or 28.0
        lam_per_m2 = len(pts_xy) / (ref_area_km2 * 1e6)
        poisson_expected_m = 1.0 / (2.0 * math.sqrt(lam_per_m2))
        clark_evans_r = float(np.mean(nn_dists) / poisson_expected_m)

        area_m2 = ref_area_km2 * 1e6
        n_pts = len(pts_xy)
        radii = [100, 200, 300, 500, 750, 1000, 1500]
        ripley = []
        for r_val in radii:
            pairs = kdt.count_neighbors(kdt, r_val) - n_pts
            k_r = (area_m2 / (n_pts * (n_pts - 1))) * pairs
            l_minus_r = math.sqrt(k_r / math.pi) - r_val
            ripley.append({"radius_m": r_val, "L_minus_r_m": round(l_minus_r, 2)})

        gx_lin = np.linspace(pts_xy[:, 0].min(), pts_xy[:, 0].max(), 36)
        gy_lin = np.linspace(pts_xy[:, 1].min(), pts_xy[:, 1].max(), 28)
        xx, yy = np.meshgrid(gx_lin, gy_lin)
        kde = gaussian_kde(pts_xy.T)
        zz = kde(np.vstack([xx.ravel(), yy.ravel()])).reshape(xx.shape)

        result["poi_spatial_statistics"] = {
            "tamriel_marker_count": int(n_pts),
            "reference_playable_area_km2": round(ref_area_km2, 3),
            "density_per_km2": round(n_pts / ref_area_km2, 2),
            "nearest_neighbor_m": nn_stats,
            "poisson_expected_nn_m": round(poisson_expected_m, 2),
            "clark_evans_R": round(clark_evans_r, 4),
            "pattern_interpretation": "Clustered along corridors/valleys" if clark_evans_r < 0.95 else ("Dispersed/Regular" if clark_evans_r > 1.05 else "Near-Poisson"),
            "limitations": "Descriptive index only; no edge correction, significance test or inhomogeneous null model. All active Tamriel markers use sampled border area as reference; not evidence of intentional design or causal effects.",
            "mean_run_seconds_observed_nn": round(float(np.mean(nn_dists)) / 5.29, 2),
            "median_run_seconds_observed_nn": round(float(np.median(nn_dists)) / 5.29, 2),
            "ripley_L_minus_r": ripley,
            "kde_grid": {
                "x_m": [round(float(v), 1) for v in gx_lin],
                "y_m": [round(float(v), 1) for v in gy_lin],
                "density": [[round(float(val * 1e6), 4) for val in row] for row in zz],
            },
        }

        rec.add(
            "world.tamriel.poi_clark_evans_r",
            "Clark-Evans Spatial Aggregation Index R of Tamriel Map Markers",
            "world",
            "Ratio of observed mean 2D nearest-neighbor distance to homogeneous 2D Poisson expectation inside BorderRegion.",
            "ratio",
            "eff_instances (MapMarkers)",
            "cKDTree k=2 nearest neighbor / Poisson expectation",
            n_pts,
            "Derived",
            numeric_value=clark_evans_r,
            formula="R = mean(r_NN) / (1 / (2 * sqrt(N / A)))",
            limitations="No edge correction/significance test; reference border area and full Tamriel marker set have different supports. No causal or designer-intent inference.",
        )

    # 3. Canonical Capitals & Villages: Euclidean vs Road Network Tortuosity + Delaunay
    capital_specs = [
        ("Whiterun", 5, -2),
        ("Solitude", -16, 25),
        ("Windhelm", 33, 8),
        ("Riften", 42, -24),
        ("Markarth", -42, 1),
        ("Falkreath", -7, -22),
        ("Dawnstar", 7, 27),
        ("Morthal", -10, 15),
        ("Winterhold", 26, 25),
        ("Riverwood", 4, -11),
        ("Dragon Bridge", -22, 18),
        ("Ivarstead", 19, -17),
        ("Rorikstead", -21, -2),
    ]

    cell_lookup: dict[tuple[int, int], tuple[float, float, float, int, float]] = {}
    if "tamriel_cell_map" in result:
        for c in result["tamriel_cell_map"]:
            gx, gy = int(c["gx"]), int(c["gy"])
            cx = (gx + 0.5) * CELL_M
            cy = (gy + 0.5) * CELL_M
            cz = float(c["elev_m"])
            r_tris = int(c["road_tris"])
            w_frac = float(c["water_frac"])
            s_deg = float(c["slope_deg"])
            cell_lookup[(gx, gy)] = (cx, cy, cz, r_tris, s_deg if w_frac < 0.85 else 89.0)

    G = nx.Graph()
    for (gx, gy), (cx, cy, cz, r_tris, s_deg) in cell_lookup.items():
        for dx, dy in [(1, 0), (0, 1), (1, 1), (1, -1)]:
            nb = (gx + dx, gy + dy)
            if nb not in cell_lookup:
                continue
            nx_m, ny_m, nz_m, nr_tris, ns_deg = cell_lookup[nb]
            dist_3d = math.sqrt((nx_m - cx) ** 2 + (ny_m - cy) ** 2 + (nz_m - cz) ** 2)
            both_road = (r_tris > 0) and (nr_tris > 0)
            either_road = (r_tris > 0) or (nr_tris > 0)
            mean_slope = 0.5 * (s_deg + ns_deg)
            if both_road:
                factor = 1.0
            elif either_road:
                factor = 1.35
            elif mean_slope > 42.0:
                factor = 18.0
            else:
                factor = 2.8 + (mean_slope / 20.0)
            G.add_edge((gx, gy), nb, weight=dist_3d * factor, length_m=dist_3d)

    cap_coords = []
    for name, gx, gy in capital_specs:
        cx, cy, cz, _, _ = cell_lookup.get((gx, gy), ((gx + 0.5) * CELL_M, (gy + 0.5) * CELL_M, 0.0, 0, 0.0))
        cap_coords.append({"name": name, "gx": gx, "gy": gy, "x_m": round(cx, 1), "y_m": round(cy, 1), "elev_asl_m": round(cz, 1)})
    result["settlement_coordinates"] = cap_coords

    route_pairs = [
        ("Whiterun", "Riverwood"),
        ("Whiterun", "Falkreath"),
        ("Whiterun", "Morthal"),
        ("Whiterun", "Rorikstead"),
        ("Whiterun", "Dawnstar"),
        ("Whiterun", "Windhelm"),
        ("Whiterun", "Solitude"),
        ("Whiterun", "Winterhold"),
        ("Whiterun", "Riften"),
        ("Whiterun", "Markarth"),
        ("Solitude", "Morthal"),
        ("Solitude", "Dragon Bridge"),
        ("Markarth", "Riften"),
        ("Riften", "Ivarstead"),
    ]
    cap_by_name = {c["name"]: c for c in cap_coords}
    route_metrics = []
    reconstructed_paths: dict[str, list[tuple[float, float, float]]] = {}

    for a_name, b_name in route_pairs:
        ca, cb = cap_by_name[a_name], cap_by_name[b_name]
        na, nb = (ca["gx"], ca["gy"]), (cb["gx"], cb["gy"])
        euclid_m = math.hypot(cb["x_m"] - ca["x_m"], cb["y_m"] - ca["y_m"])
        if na in G and nb in G and nx.has_path(G, na, nb):
            path_nodes = nx.shortest_path(G, na, nb, weight="weight")
            path_len_m = 0.0
            climb_m = 0.0
            road_cells_on_path = sum(1 for n in path_nodes if cell_lookup[n][3] > 0)
            pts_3d = []
            for idx_p, n in enumerate(path_nodes):
                cx, cy, cz, _, _ = cell_lookup[n]
                pts_3d.append((cx, cy, cz))
                if idx_p > 0:
                    px, py, pz = pts_3d[idx_p - 1]
                    path_len_m += math.sqrt((cx - px) ** 2 + (cy - py) ** 2 + (cz - pz) ** 2)
                    if cz > pz:
                        climb_m += (cz - pz)
            tortuosity = path_len_m / max(1.0, euclid_m)
            reconstructed_paths[f"{a_name} -> {b_name}"] = pts_3d
            route_metrics.append({
                "from": a_name,
                "to": b_name,
                "euclidean_km": round(euclid_m / 1000.0, 3),
                "road_path_km": round(path_len_m / 1000.0, 3),
                "tortuosity_ratio": round(tortuosity, 3),
                "cumulative_climb_m": round(climb_m, 1),
                "preferred_road_cell_share_pct": round(100.0 * road_cells_on_path / max(1, len(path_nodes)), 1),
                "run_time_min": round((path_len_m / 5.29) / 60.0, 2),
                "walk_time_min": round((path_len_m / 1.14) / 60.0, 2),
                "path_xy_m": [[round(p[0], 1), round(p[1], 1)] for p in pts_3d],
            })

    result["route_tortuosity_matrix"] = route_metrics
    if route_metrics:
        mean_tort = float(np.mean([r["tortuosity_ratio"] for r in route_metrics]))
        rec.add(
            "world.routes.mean_tortuosity",
            "Mean Road Network Tortuosity Ratio Across Inter-Settlement Routes",
            "world",
            "Ratio of a heuristic 8-neighbor LAND cell route to 2D distance between manually chosen settlement cells.",
            "ratio",
            "eff_navmeshes (Preferred flag) + eff_terrain_cells",
            "Dijkstra shortest path over 8-connected Preferred-Path weighted terrain graph",
            len(route_metrics),
            "Estimated",
            numeric_value=mean_tort,
            formula="tau = L_path_3D / D_euclid_2D",
            limitations="Cell centers and heuristic penalties; not a path on NAVM triangle adjacency or observed traversal. LOS uses cell mean elevations at 58.52 m, not the 14.63 m terrain samples; omits meshes, vegetation, weather and camera.",
        )

    other_8 = ["Solitude", "Windhelm", "Riften", "Markarth", "Falkreath", "Dawnstar", "Morthal", "Winterhold"]
    wr = cap_by_name["Whiterun"]
    wr_dists_km = [math.hypot(cap_by_name[nm]["x_m"] - wr["x_m"], cap_by_name[nm]["y_m"] - wr["y_m"]) / 1000.0 for nm in other_8]
    result["whiterun_capital_ring_km"] = {
        "capitals": [{"capital": nm, "euclidean_km": round(d, 3)} for nm, d in zip(other_8, wr_dists_km)],
        "mean_km": round(float(np.mean(wr_dists_km)), 3),
        "median_km": round(float(np.median(wr_dists_km)), 3),
        "min_km": round(float(np.min(wr_dists_km)), 3),
        "max_km": round(float(np.max(wr_dists_km)), 3),
    }

    cap9_names = ["Whiterun", *other_8]
    cap9_xy = np.array([[cap_by_name[nm]["x_m"], cap_by_name[nm]["y_m"]] for nm in cap9_names], dtype=np.float64)
    tri_del = Delaunay(cap9_xy)
    delaunay_edges = set()
    for simplex in tri_del.simplices:
        for i in range(3):
            u, v = sorted((int(simplex[i]), int(simplex[(i + 1) % 3])))
            delaunay_edges.add((u, v))
    result["capital_delaunay_edges"] = [
        {"a": cap9_names[u], "b": cap9_names[v], "dist_km": round(float(np.linalg.norm(cap9_xy[u] - cap9_xy[v]) / 1000.0), 3)}
        for u, v in sorted(delaunay_edges)
    ]

    # 4. Spatial Perception Engineering: DEM Horizon Raycast & Trajectory Stimulus Rhythm
    if cell_lookup:
        gxs = [k[0] for k in cell_lookup]
        gys = [k[1] for k in cell_lookup]
        min_gx, max_gx = min(gxs), max(gxs)
        min_gy, max_gy = min(gys), max(gys)
        w_g = max_gx - min_gx + 1
        h_g = max_gy - min_gy + 1
        elev_grid = np.full((h_g, w_g), -200.0, dtype=np.float64)
        for (gx, gy), (_, _, cz, _, _) in cell_lookup.items():
            elev_grid[gy - min_gy, gx - min_gx] = cz

        def sample_elev(xm: float, ym: float) -> float:
            ix = int(math.floor(xm / CELL_M)) - min_gx
            iy = int(math.floor(ym / CELL_M)) - min_gy
            if 0 <= ix < w_g and 0 <= iy < h_g:
                return float(elev_grid[iy, ix])
            return -200.0

        def has_terrain_los(x0: float, y0: float, z0: float, x1: float, y1: float, z1: float, steps: int = 24) -> bool:
            for s in range(1, steps):
                t = s / steps
                xs = x0 + (x1 - x0) * t
                ys = y0 + (y1 - y0) * t
                zs_ray = z0 + (z1 - z0) * t
                if sample_elev(xs, ys) > zs_ray + 2.0:
                    return False
            return True

        landmarks = [
            ("Throat of the World Summit", 13.5 * CELL_M, -12.5 * CELL_M, 762.8),
            ("Dragonsreach (Whiterun)", 6.5 * CELL_M, -1.5 * CELL_M, 95.0),
            ("Bleak Falls Barrow", 1.5 * CELL_M, -13.5 * CELL_M, 195.0),
            ("Solitude Great Arch", -15.5 * CELL_M, 25.5 * CELL_M, 115.0),
            ("Shrine of Azura", 29.5 * CELL_M, 20.5 * CELL_M, 340.0),
        ]

        marker_xy = np.array([[r["x"], r["y"], r["elev_asl_m"]] for r in tam_markers], dtype=np.float64) if tam_markers else np.zeros((0, 3))
        marker_tree = cKDTree(marker_xy[:, :2]) if len(marker_xy) else None

        trajectory_reports = []
        for route_name in ["Whiterun -> Riverwood", "Solitude -> Morthal", "Whiterun -> Markarth", "Whiterun -> Windhelm", "Riften -> Ivarstead"]:
            pts = reconstructed_paths.get(route_name)
            if not pts or len(pts) < 3:
                continue

            unobscured_sight_m = []
            discovery_intervals_m = []
            last_seen_pois: set[int] = set()
            dist_since_last_poi = 0.0
            cum_dist = 0.0
            landmark_vis_counts = {lm[0]: 0 for lm in landmarks}

            azimuths = np.linspace(0, 2 * math.pi, 12, endpoint=False)
            for idx_p, (px, py, pz) in enumerate(pts):
                eye_z = pz + 1.75
                if idx_p > 0:
                    step_d = math.hypot(px - pts[idx_p - 1][0], py - pts[idx_p - 1][1])
                    cum_dist += step_d
                    dist_since_last_poi += step_d

                for ang in azimuths:
                    dx, dy = math.cos(ang), math.sin(ang)
                    blocked_at = 2400.0
                    for dist_r in range(100, 2401, 100):
                        hz = sample_elev(px + dx * dist_r, py + dy * dist_r)
                        if (hz - eye_z) / dist_r > 0.14:
                            blocked_at = float(dist_r)
                            break
                    unobscured_sight_m.append(blocked_at)

                for lm_name, lx, ly, lz in landmarks:
                    if has_terrain_los(px, py, eye_z, lx, ly, lz + 18.0):
                        landmark_vis_counts[lm_name] += 1

                if marker_tree is not None:
                    near_idxs = marker_tree.query_ball_point([px, py], r=180.0)
                    new_hits = [i for i in near_idxs if i not in last_seen_pois and has_terrain_los(px, py, eye_z, marker_xy[i, 0], marker_xy[i, 1], marker_xy[i, 2] + 4.0, steps=8)]
                    if new_hits:
                        if last_seen_pois and dist_since_last_poi > 10.0:
                            discovery_intervals_m.append(dist_since_last_poi)
                        last_seen_pois.update(new_hits)
                        dist_since_last_poi = 0.0

            int_arr = np.asarray(discovery_intervals_m, dtype=np.float64)
            run_sec = int_arr / 5.29 if int_arr.size else np.array([0.0])
            trajectory_reports.append({
                "route": route_name,
                "length_km": round(cum_dist / 1000.0, 2),
                "pois_encountered_along_corridor": len(last_seen_pois),
                "median_terrain_sightline_m": round(float(np.median(unobscured_sight_m)), 1),
                "mean_poi_interval_m": round(float(np.mean(int_arr)), 1) if int_arr.size else 0.0,
                "median_poi_interval_run_sec": round(float(np.median(run_sec)), 1) if int_arr.size else 0.0,
                "p90_quietude_ma_run_sec": round(float(np.percentile(run_sec, 90)), 1) if int_arr.size else 0.0,
                "throat_of_world_los_share_pct": round(100.0 * landmark_vis_counts["Throat of the World Summit"] / len(pts), 1),
                "landmark_visibility_pct": {k: round(100.0 * v / len(pts), 1) for k, v in landmark_vis_counts.items()},
            })
        result["perceptual_trajectories"] = trajectory_reports

    # 5. Vegetation, Trees & Natural Resources Observatory
    result["tree_models_and_instances"] = query_records(con, f"""
        SELECT
            bo.FormKey AS form_key,
            bo.RecordType AS signature,
            bo.EditorId AS editor_id,
            bo.SemanticSubfamily AS species_group,
            bo.ModelPath AS model_path,
            COUNT(i.FormKey) AS tamriel_instances,
            ROUND(AVG(i.ZM - ({SEA_LEVEL_M})), 1) AS mean_elev_asl_m,
            ROUND(QUANTILE_CONT(i.ZM - ({SEA_LEVEL_M}), 0.10), 1) AS p10_elev_m,
            ROUND(QUANTILE_CONT(i.ZM - ({SEA_LEVEL_M}), 0.90), 1) AS p90_elev_m,
            ROUND(AVG(i.Scale), 3) AS mean_scale,
            ROUND(MIN(i.Scale), 3) AS min_scale,
            ROUND(MAX(i.Scale), 3) AS max_scale,
            ROUND(STDDEV(i.Scale), 3) AS std_scale
        FROM eff_base_objects bo
        LEFT JOIN eff_instances i
          ON bo.FormKey = i.BaseFormKey
         AND i.WorldspaceKey = '{TAMRIEL_KEY}'
         AND NOT i.IsDeleted
         AND NOT i.IsInitiallyDisabled
        WHERE bo.RecordType = 'TREE'
           OR (bo.RecordType = 'STAT' AND bo.ModelPath LIKE 'meshes\\landscape\\trees\\%')
        GROUP BY 1,2,3,4,5
        ORDER BY tamriel_instances DESC;
    """)

    result["tree_record_vs_stat_summary"] = query_records(con, f"""
        SELECT
            bo.RecordType AS signature,
            CASE WHEN bo.ModelPath LIKE 'meshes\\landscape\\trees\\%' THEN 'canopy_tree_model' ELSE 'shrub_or_flora_tree' END AS model_group,
            COUNT(DISTINCT bo.FormKey) AS base_records,
            COUNT(DISTINCT bo.ModelPath) AS unique_models,
            COUNT(i.FormKey) AS tamriel_instances
        FROM eff_base_objects bo
        LEFT JOIN eff_instances i
          ON bo.FormKey = i.BaseFormKey
         AND i.WorldspaceKey = '{TAMRIEL_KEY}'
         AND NOT i.IsDeleted
         AND NOT i.IsInitiallyDisabled
        WHERE bo.RecordType = 'TREE'
           OR (bo.RecordType = 'STAT' AND bo.ModelPath LIKE 'meshes\\landscape\\trees\\%')
        GROUP BY 1, 2
        ORDER BY tamriel_instances DESC;
    """)

    result["mineral_and_natural_resources"] = query_records(con, f"""
        SELECT
            CASE
                WHEN LOWER(COALESCE(bo.EditorId,'')) LIKE '%beehive%' THEN 'Colmeia (Beehive)'
                ELSE bo.SemanticSubfamily
            END AS resource_type,
            COUNT(*) AS total_instances,
            SUM(CASE WHEN NOT i.IsInterior AND i.WorldspaceKey = '{TAMRIEL_KEY}' THEN 1 ELSE 0 END) AS tamriel_exterior,
            SUM(CASE WHEN NOT i.IsInterior AND i.WorldspaceKey <> '{TAMRIEL_KEY}' THEN 1 ELSE 0 END) AS other_worldspace_exterior,
            SUM(CASE WHEN i.IsInterior THEN 1 ELSE 0 END) AS interior_mine_instances
        FROM eff_instances i
        JOIN eff_base_objects bo ON i.BaseFormKey = bo.FormKey
        WHERE NOT i.IsDeleted AND NOT i.IsInitiallyDisabled
          AND (bo.SemanticSubfamily LIKE 'Veio de %' OR bo.SemanticSubfamily LIKE 'Pedreira%' OR bo.SemanticSubfamily LIKE 'Jazida de Argila%' OR LOWER(COALESCE(bo.EditorId,'')) LIKE '%beehive%')
        GROUP BY 1
        ORDER BY total_instances DESC;
    """)

    result["crafting_stations_world_counts"] = query_records(con, """
        SELECT
            bo.SemanticSubfamily AS station_type,
            COUNT(DISTINCT bo.FormKey) AS base_records,
            COUNT(i.FormKey) AS total_placed,
            SUM(CASE WHEN NOT i.IsInterior THEN 1 ELSE 0 END) AS exterior_placed,
            SUM(CASE WHEN i.IsInterior THEN 1 ELSE 0 END) AS interior_placed
        FROM eff_base_objects bo
        JOIN eff_instances i ON bo.FormKey = i.BaseFormKey
        WHERE NOT i.IsDeleted AND NOT i.IsInitiallyDisabled
          AND bo.SemanticFamily = 'Estações de produção'
        GROUP BY 1
        ORDER BY total_placed DESC;
    """)

    return result
