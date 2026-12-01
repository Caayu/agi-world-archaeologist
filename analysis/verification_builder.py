"""Verification derived exclusively from current scoped analytical bundles."""
from __future__ import annotations
import json
from pathlib import Path
from common import write_parquet_rows


def build_verification_matrix(parquet_dir: Path, artifacts_dir: Path, docs_dir: Path) -> dict:
    bundles = {sc: json.loads((artifacts_dir / f'analysis_{sc}.json').read_text(encoding='utf-8')) for sc in ('vanilla','official-dlc','free-cc')}
    for sc,b in bundles.items():
        if b.get('analysis_version') != '0.1.1' or 'audit' not in b:
            raise ValueError(f'Regenerate complete v0.1.1 analysis for {sc} before reporting')
    d=bundles['official-dlc']; a=d['assets']; w=d['spatial']; p=d['population']; ar=d['architecture']; q=d['quests_economy']
    originals=json.loads((Path(__file__).resolve().parent.parent/'research/ORIGINAL_CLAIMS.json').read_text(encoding='utf-8'))
    # Each result has one source, class and explicitly bounded conclusion. The
    # original research claims are preserved, never used as measurement values.
    specs={
      'C01': ('assets.plugin_record_census', a['plugin_record_census'][:1], 'Observed', 'MajorRecords excludes GRUP containers. HEDR and historical versions are different denominators.'),
      'C02': ('assets.plugin_record_census', a['plugin_record_census'], 'Observed', 'Original definitions and overrides are separate. Historical cleaning-tool counts are not directly comparable.'),
      'C03': ('audit', {k:d['audit'][k] for k in ['nif_archive_entries','nif_unique_paths','nif_unique_hashes','nif_conflicting_paths','facegen_paths']}, 'Derived', 'Archive entries, unique paths and unique content hashes are different denominators. Animations repeats paths from mesh BSAs, sometimes with conflicting bytes. A BSA total cannot substitute for a FaceGen role count. Historical version delta not established.'),
      'C04': ('assets.texture_formats;assets.texture_deduplication', {'formats':a['texture_formats'],'deduplication':a['texture_deduplication']}, 'Derived', 'Compression format from DDS header; duplicate bytes do not imply visually redundant textures. BSA bytes, uncompressed DDS bytes and GPU allocation differ.'),
      'C05': ('spatial.tamriel_dimensions_and_areas', {k:v for k,v in w['tamriel_dimensions_and_areas'].items() if k in ['grid_cells_x','grid_cells_y','width_ew_km','height_ns_km','bbox_area_km2']}, 'Derived', 'Terrain bounding rectangle, not playable area; scale convention 128 GU = 1.8288 m.'),
      'C06': ('spatial.tamriel_dimensions_and_areas', w['tamriel_dimensions_and_areas'], 'Estimated', 'Shoelace polygon and triangle sums are derived; dry/slope areas are sample estimates. NAVM projection is a SUM, not a union, and is not clipped to BorderRegion. No measured playable-area result.'),
      'C07': ('spatial.tamriel_dimensions_and_areas', {k:v for k,v in w['tamriel_dimensions_and_areas'].items() if 'asl' in k or 'ratio' in k}, 'Derived', 'LAND maximum and placed origins are different quantities. Height scale is conventional, not a gameplay measurement.'),
      'C08': ('spatial.solstheim_dimensions', w.get('solstheim_dimensions'), 'Estimated', 'Whole-worldspace dry land includes distant background terrain. Report REGN-clipped estimate separately. Neither NAVM sums nor this boundary prove traversability; prior refutation of 1.27 km² was unjustified.'),
      'C09': ('spatial.route_tortuosity_matrix', [{k:v for k,v in r.items() if k!='path_xy_m'} for r in w['route_tortuosity_matrix']], 'Estimated', 'Manual settlement cells, 8-neighbor terrain graph and heuristic penalties. Not actual NAVM connectivity or measured walking routes.'),
      'C10': ('spatial.poi_spatial_statistics', {sc:{'markers':b['audit']['tamriel_markers'],'nn_m':b['spatial']['poi_spatial_statistics']['nearest_neighbor_m'],'R':b['spatial']['poi_spatial_statistics']['clark_evans_R']} for sc,b in bundles.items()}, 'Derived', 'Vanilla and official-DLC marker counts have different content scopes. Pair each distance/index with its own scope. No edge correction, significance test, causal claim or designer-intent inference.'),
      'C11': ('spatial.tree_record_vs_stat_summary', w['tree_record_vs_stat_summary'], 'Inferred', 'TREE/STAT definitions, models and instances differ. Botanical classification is deterministic naming inference; no geometric equivalence proof for a 21-model family count.'),
      'C12': ('spatial.mineral_and_natural_resources', w['mineral_and_natural_resources'], 'Inferred', 'Static resource references grouped by semantic rules; not resource availability over time or a live economy.'),
      'C13': ('assets.top_misc_clutter', a['top_misc_clutter'][:5], 'Observed', 'Ranking of placed nondeleted MISC references, includes initially disabled. A currency item or skull is not a domestic utensil.'),
      'C14': ('multiscope_comparison', d['multiscope_comparison'], 'Derived', 'Distinct records, model paths and external catalog entries have different definitions. No copied gameplay catalogs or literary text.'),
      'C15': ('population.named_population_census', p['named_population_census'], 'Inferred', 'Same filters in census and settlement atlas: unique named humanoid NPC_, nonrespawn, nonsummonable, nonghost, active ACHR, non-test cells. All placements considered; capital memberships may overlap. Not simultaneous living residents.'),
      'C16': ('population.ai_packages_overview', p['ai_packages_overview'], 'Observed', 'Scheduled definitions and bound-package curves do not establish actual NPC activities; conditions and package priorities are not executed.'),
      'C17': ('quests_economy.quests_by_plugin', q['quests_by_plugin'], 'Inferred', 'Candidates require name AND objectives AND stages plus classifier exclusions. Counts do not establish playable or completable quests.'),
      'C18': ('architecture.player_homes_upgrade_anatomy', ar['player_homes_upgrade_anatomy'], 'Inferred', 'InitiallyDisabled marks initial state only; cannot infer purchasable or final furnished state. Composite furniture may use many references.'),
      'C19': ('quests_economy.engine_economic_gmsts;quests_economy.economy_recipes_audit', {'settings':q['engine_economic_gmsts'],'recipes':q['economy_recipes_audit']}, 'Derived', 'Inventory Weight is abstract carry weight, not measured physical mass; ratio is inventory-weight balance. Scripted transactions and missing ingredients can invalidate physical interpretations.'),
      'C20': ('quests_economy.audio_summary;architecture.weather_wind_audit', {'audio':q['audio_summary'],'wind':ar['weather_wind_audit']}, 'Observed', 'Archive file counts are not unique voiced lines or actors. Static WTHR values are not observed wind behavior in rendering.'),
      'C21': ('architecture.dungeon_observatory', ar['dungeon_observatory'], 'Inferred', 'Location and cell graph, not unique authored dungeons. Door cycles do not prove traversable shortcuts; one-way locks and scripts are unresolved. No team-size inference.'),
      'C22': ('population;architecture;spatial', None, 'Hypothesis', 'Immersion, agency and perception require controlled playtests. Skyrim numbers are references, not AGI requirements.'),
    }
    claims=[]
    for orig in originals:
        source,value,ep,limit=specs[orig['claim_id']]
        claims.append({**orig,'observed_value':json.dumps(value,ensure_ascii=False,separators=(',',':')) if value is not None else 'Unavailable from static metadata',
          'evaluated_scope':'vanilla, official-dlc, free-cc' if orig['claim_id'] in ('C10','C14') else 'official-dlc',
          'difference_summary':limit,'probable_explanation':'No additional historical or causal explanation established.',
          'verdict':'Mantida como hipótese' if ep=='Hypothesis' else 'Refinada', 'epistemic_category':ep,
          'reproducible_query':f'reports/artifacts/analysis_official-dlc.json::{source}', 'limitations':limit})
    audit=d['audit']
    for cid,title,value,ep,limit,source in [
      ('R01','18 versus 17 archives', {k:audit[k] for k in ['archives','discovered_archives','excluded_discovered_archives']},'Observed',audit['archive_scope_note'],'audit'),
      ('R02','Marcadores técnicos manipuláveis', {k:audit[k] for k in ['legacy_manipulable_markers','manipulable_markers']},'Inferred','The original record-type flag counted MSTT effects as manipulable. Excluded the technical family; physics interaction remains unverified.','audit'),
      ('R03','Moedas e crânios domésticos',audit['misc_reclassifications'],'Inferred','Currency, human bones and ruined books have explicit rules. No claim that all semantic classification is perfect.','audit.misc_reclassifications'),
      ('R04','Overrides deletados e coleções auxiliares', {k:audit[k] for k in ['deleted_winners','deleted_specialized_leaks']},'Derived','Resolve winning tombstones before specialized rows; child arrays use their winning parent. Cached raw tables remain forensic data.','audit'),
      ('R05','Coocorrência e causalidade',a['clutter_cooccurrence'],'Derived','Distances between origins within the same CELL, nearest destination only, pairs below 50m, cells with at least four eligible objects. No causal test, surface distance or human perception measurement.','assets.clutter_cooccurrence'),
    ]:
      claims.append(dict(claim_id=cid,claim_title=title,claimed_value='Hipótese de inconsistência solicitada na recuperação',original_scope='v0.1 recuperada',artifact_section='Recuperação focalizada',observed_value=json.dumps(value,ensure_ascii=False,separators=(',',':')),evaluated_scope='official-dlc',difference_summary=limit,probable_explanation='See method and limitations.',verdict='Corrigida' if cid!='R01' else 'Refinada',epistemic_category=ep,reproducible_query=f'reports/artifacts/analysis_official-dlc.json::{source}',limitations=limit))
    write_parquet_rows(claims,artifacts_dir/'verification_claims.parquet')
    (artifacts_dir/'verification_matrix.json').write_text(json.dumps(claims,ensure_ascii=False,indent=2),encoding='utf-8')
    lines=['# Matriz de verificação — v0.1.1','','Gerada dos mesmos bundles do dashboard. Alegações originais preservadas em research/ORIGINAL_CLAIMS.json e no relatório original. Refinada significa que definição/escopo foram explicitados; não é confirmação universal da alegação. Fontes históricas externas não foram revalidadas nesta recuperação.','','| ID | Investigação | Classe | Resultado |','|---|---|---|---|']
    for c in claims: lines.append(f"| {c['claim_id']} | {c['claim_title']} | {c['epistemic_category']} | {c['verdict']} |")
    for c in claims:
      lines += ['',f"## {c['claim_id']} — {c['claim_title']}",'',f"- Alegação original: {c['claimed_value']}",f"- Escopo: {c['evaluated_scope']}",f"- Fonte reproduzível: `{c['reproducible_query']}`",f"- Limitações/conclusão: {c['limitations']}",'','```json',c['observed_value'],'```']
    docs_dir.mkdir(parents=True,exist_ok=True)
    (docs_dir/'RESEARCH_VERIFICATION.md').write_text('\n'.join(lines)+'\n',encoding='utf-8')
    return {'claims':claims}
