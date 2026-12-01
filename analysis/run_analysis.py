"""Master scientific analysis orchestrator for AGI Research — World Archaeologist v0.1."""
from __future__ import annotations

import argparse
import os
for _name in ("OMP_NUM_THREADS", "OPENBLAS_NUM_THREADS", "MKL_NUM_THREADS", "NUMEXPR_NUM_THREADS"):
    os.environ[_name] = "2"
import json
import hashlib
import sys
import time
from decimal import Decimal
from pathlib import Path
from typing import Any
import numpy as np


def _json_default(obj: Any) -> Any:
    if isinstance(obj, Decimal):
        return int(obj) if obj == int(obj) else float(obj)
    if isinstance(obj, np.integer):
        return int(obj)
    if isinstance(obj, np.floating):
        return float(obj)
    return str(obj)

THIS_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(THIS_DIR))
sys.path.insert(0, str(THIS_DIR / "assets"))
sys.path.insert(0, str(THIS_DIR / "spatial"))
sys.path.insert(0, str(THIS_DIR / "architecture"))
sys.path.insert(0, str(THIS_DIR / "population"))
sys.path.insert(0, str(THIS_DIR / "quests"))

from common import SCOPE_PLUGINS, ObservationRecorder, connect_parquet_views, query_records
from analyze_assets import run_asset_analysis
from analyze_spatial import run_spatial_analysis
from analyze_architecture import run_architecture_analysis
from analyze_population import run_population_analysis
from analyze_quests_economy import run_quests_economy_audio_analysis
from scientific_audit import run_audit


def build_multiscope_comparison(parquet_dir: Path) -> list[dict[str, Any]]:
    """Produce independent effective metrics across all 7 content scopes (Section 6)."""
    scopes_order = ["vanilla", "base-update", "dawnguard", "hearthfires", "dragonborn", "official-dlc", "free-cc"]
    rows = []
    for sc in scopes_order:
        con = connect_parquet_views(parquet_dir, sc)
        try:
            r = query_records(con, """
                SELECT
                    (SELECT COUNT(*) FROM eff_records WHERE NOT IsDeleted) AS effective_records,
                    (SELECT COUNT(*) FROM eff_records WHERE IsOverride AND NOT IsDeleted) AS winning_overrides,
                    (SELECT COUNT(*) FROM eff_records WHERE IsDeleted) AS deleted_records,
                    (SELECT COUNT(*) FROM eff_base_objects) AS base_objects,
                    (SELECT COUNT(*) FROM eff_instances WHERE NOT IsDeleted AND InstanceKind = 'REFR') AS placed_refrs,
                    (SELECT COUNT(*) FROM eff_instances WHERE NOT IsDeleted AND InstanceKind = 'ACHR') AS placed_achrs,
                    (SELECT COUNT(*) FROM eff_cells WHERE IsInterior) AS interior_cells,
                    (SELECT COUNT(*) FROM eff_cells WHERE NOT IsInterior) AS exterior_cells,
                    (SELECT COUNT(*) FROM eff_npcs WHERE RecordKind = 'NPC_' AND HasDisplayName AND IsUnique AND NpcCategory = 'Humanoid') AS unique_named_humanoid_defs,
                    (SELECT COUNT(*) FROM eff_quests WHERE IsPlayableQuest) AS playable_quests,
                    (SELECT COUNT(*) FROM eff_base_objects WHERE RecordType = 'WEAP' AND IsPlayable) AS playable_weapons,
                    (SELECT COUNT(*) FROM eff_base_objects WHERE RecordType = 'ARMO' AND IsPlayable) AS playable_armors,
                    (SELECT COUNT(*) FROM eff_base_objects WHERE RecordType = 'INGR') AS ingredients,
                    (SELECT COUNT(*) FROM eff_base_objects WHERE RecordType = 'BOOK') AS books
            """)[0]
            r["scope"] = sc
            r["plugins"] = ", ".join(SCOPE_PLUGINS[sc])
            rows.append(r)
        finally:
            con.close()
    return rows


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--parquet-dir", required=True)
    parser.add_argument("--out-dir", required=True)
    parser.add_argument("--domain", default="all", choices=["all", "assets", "world", "spatial", "interiors", "lighting", "dungeons", "architecture", "population", "quests", "economy"])
    parser.add_argument("--scope", default="official-dlc", choices=list(SCOPE_PLUGINS))
    parser.add_argument("--run-id", default="manual-run")
    args = parser.parse_args()

    parquet_dir = Path(args.parquet_dir)
    out_dir = Path(args.out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)

    domain = args.domain.lower()
    scope = args.scope.lower()
    rec = ObservationRecorder(args.run_id, scope)

    # Load existing scope bundle if running single domain incrementally
    bundle_path = out_dir / f"analysis_{scope}.json"
    bundle: dict[str, Any] = {}
    if bundle_path.exists():
        try:
            bundle = json.loads(bundle_path.read_text(encoding="utf-8"))
        except Exception:
            bundle = {}

    bundle["scope"] = scope
    bundle["run_id"] = args.run_id
    bundle["analysis_version"] = "0.1.1"
    scoped_out_dir = out_dir / "scopes" / scope
    scoped_out_dir.mkdir(parents=True, exist_ok=True)

    con = connect_parquet_views(parquet_dir, scope)
    try:
        if domain in ("all", "assets"):
            t0 = time.perf_counter()
            print(f"  [python-analysis] Running Asset, Clutter & NIF/DDS Observatory (scope={scope})...")
            bundle["assets"] = run_asset_analysis(con, scoped_out_dir, scope, rec)
            print(f"  [python-analysis] Assets completed in {time.perf_counter() - t0:.2f}s.")

        if domain in ("all", "world", "spatial"):
            t0 = time.perf_counter()
            print(f"  [python-analysis] Running World Geography, Perception LOS & Ecology (scope={scope})...")
            bundle["spatial"] = run_spatial_analysis(con, scoped_out_dir, scope, rec)
            print(f"  [python-analysis] Spatial completed in {time.perf_counter() - t0:.2f}s.")

        if domain in ("all", "interiors", "lighting", "dungeons", "architecture"):
            t0 = time.perf_counter()
            print(f"  [python-analysis] Running Settlements, Interior Anatomy, Modular Kits, Lighting & Dungeons (scope={scope})...")
            bundle["architecture"] = run_architecture_analysis(con, scoped_out_dir, scope, rec)
            print(f"  [python-analysis] Architecture & Interiors completed in {time.perf_counter() - t0:.2f}s.")

        if domain in ("all", "population"):
            t0 = time.perf_counter()
            print(f"  [python-analysis] Running Population Census, Housing & Radiant AI Routines (scope={scope})...")
            bundle["population"] = run_population_analysis(con, scoped_out_dir, scope, rec)
            print(f"  [python-analysis] Population completed in {time.perf_counter() - t0:.2f}s.")

        if domain in ("all", "quests", "economy"):
            t0 = time.perf_counter()
            print(f"  [python-analysis] Running Quests, Economy Mass-Conservation & Audio/Animations (scope={scope})...")
            bundle["quests_economy"] = run_quests_economy_audio_analysis(con, scoped_out_dir, scope, rec)
            print(f"  [python-analysis] Quests, Economy & Audio/Animations completed in {time.perf_counter() - t0:.2f}s.")
        bundle["audit"] = run_audit(con, parquet_dir, scope, rec)
    finally:
        con.close()

    if domain == "all" or "multiscope_comparison" not in bundle:
        t0 = time.perf_counter()
        print("  [python-analysis] Computing independent multi-scope comparison across all 7 content layers...")
        bundle["multiscope_comparison"] = build_multiscope_comparison(parquet_dir)
        print(f"  [python-analysis] Multi-scope comparison completed in {time.perf_counter() - t0:.2f}s.")

    def digest(path):
        with path.open("rb") as f:
            return hashlib.file_digest(f, "sha256").hexdigest()
    provenance = {"code_sha256": {p.relative_to(THIS_DIR).as_posix(): digest(p) for p in sorted(THIS_DIR.rglob("*.py"))},
                  "parquet_sha256": {p.relative_to(parquet_dir).as_posix(): digest(p) for p in sorted(parquet_dir.rglob("*.parquet"))}}
    bundle.setdefault("domain_provenance", {})[domain] = provenance
    bundle_path.write_text(json.dumps(bundle, ensure_ascii=False, indent=2, default=_json_default, allow_nan=False), encoding="utf-8")

    # Merge observations across runs/scopes
    obs_path = out_dir / "metric_observations.json"
    existing_obs: list[dict[str, Any]] = []
    if obs_path.exists():
        try:
            existing_obs = json.loads(obs_path.read_text(encoding="utf-8"))
        except Exception:
            existing_obs = []

    merged = {(o["MetricId"], o["Scope"]): o for o in existing_obs}
    for o in rec.items:
        merged[(o["MetricId"], o["Scope"])] = o
    obs_path.write_text(json.dumps(list(merged.values()), ensure_ascii=False, indent=2, default=_json_default), encoding="utf-8")
    print(f"  [python-analysis] Saved {bundle_path.name} and {len(merged)} epistemic observations.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
