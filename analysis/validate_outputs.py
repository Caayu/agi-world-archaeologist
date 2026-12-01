"""Cross-artifact assertions and read-only integrity checks for the recovered data."""
import argparse
import hashlib
import json
from pathlib import Path
from common import connect_parquet_views, configure_process


def validate(root: Path, check_database=True):
    configure_process()
    artifacts=root/'reports/artifacts'
    def read(path):
        return json.loads(path.read_text(encoding='utf-8'), parse_constant=lambda v: (_ for _ in ()).throw(ValueError(v)))
    bundles={sc:read(artifacts/f'analysis_{sc}.json') for sc in ('vanilla','official-dlc','free-cc')}
    obs=read(artifacts/'metric_observations.json')
    allowed={'Observed','Derived','Estimated','Inferred','Hypothesis','Unavailable'}
    assert len({(o['Scope'],o['MetricId']) for o in obs})==len(obs), 'Duplicate metric contracts'
    for o in obs:
        assert o['EpistemicCategory'] in allowed
        assert all(o.get(k) for k in ('Definition','Scope','Unit','Method','Source','Limitations'))
    checked=[]
    for sc,b in bundles.items():
        assert b['analysis_version']=='0.1.1'
        assert b['scope']==sc
        au=b['audit']
        assert au['manipulable_markers']==0 and au['deleted_specialized_leaks']==0
        assert au['tamriel_markers']==b['spatial']['poi_spatial_statistics']['tamriel_marker_count']
        assert au['nif_archive_entries']>=au['nif_unique_paths']>=au['nif_unique_hashes']
        assert au['candidate_quests']==sum(r['playable_quests'] for r in b['quests_economy']['quests_by_plugin'])
        capitals=b['population']['named_population_census']['capital_breakdown']
        for row in b['architecture']['settlement_atlas']:
            if row['settlement'] in capitals:
                assert row['named_unique_npcs']==capitals[row['settlement']], (sc,row['settlement'])
        for o in obs:
            if o['Scope']==sc and o['MetricId'].startswith('audit.'):
                assert o['NumericValue']==au[o['MetricId'][6:]], o['MetricId']
        for r in b['quests_economy']['economy_recipes_audit']['extreme_mass_inflation_examples']:
            assert not (r['recipe_edid'] or '').lower().startswith('temper')
        checked.append(f'{sc}: scope, tombstones, markers, quests, city census and observation contracts')
    claims=read(artifacts/'verification_matrix.json')
    by_id={c['claim_id']:c for c in claims}
    for k,v in json.loads(by_id['C03']['observed_value']).items():
        assert v==bundles['official-dlc']['audit'][k]
    assert json.loads(by_id['C08']['observed_value'])==bundles['official-dlc']['spatial']['solstheim_dimensions']
    assert json.loads(by_id['C17']['observed_value'])==bundles['official-dlc']['quests_economy']['quests_by_plugin']
    checked.append('Verification matrix uses current bundle values')
    html=(root/'reports/skyrim_world_archaeology_atlas.html').read_text(encoding='utf-8')
    payload=json.JSONDecoder().raw_decode(html.split('const DATA = ',1)[1])[0]
    assert payload['scopes']==bundles, 'Dashboard data differ from JSON bundles'
    assert payload['verification']==claims
    assert payload['observations']==obs
    assert 'Coocorrência espacial causal' not in html and '__ATLAS_JSON_PAYLOAD__' not in html
    assert '<script src=' not in html.lower()
    assert '\ufffd' not in html, 'Replacement character found in generated report'
    checked.append('Offline dashboard embeds the same scopes, matrix and metric contracts')
    baseline=read(root/'docs/baseline_v0.1.json')['files']
    inputs=[x for x in baseline if x['path'].startswith('data/parquet/') or x['path'].startswith('research/')]
    for item in inputs:
        with (root/item['path']).open('rb') as f:
            assert hashlib.file_digest(f,'sha256').hexdigest()==item['sha256'], item['path']
    original=next(x for x in baseline if x['path']=='reports/skyrim_world_archaeology_atlas.html')
    with (root/'reports/baseline/v0.1/skyrim_world_archaeology_atlas.html').open('rb') as f:
        assert hashlib.file_digest(f,'sha256').hexdigest()==original['sha256']
    checked.append(f'{len(inputs)} input Parquet/research files and original dashboard preserve baseline SHA-256')
    if check_database:
        import duckdb
        c=duckdb.connect(str(root/'data/archaeologist.duckdb'),read_only=True,config={'threads':2,'memory_limit':'4GB'})
        for table_dir in sorted((root/'data/parquet').iterdir()):
            if not table_dir.is_dir() or not list(table_dir.glob('*.parquet')): continue
            glob=(table_dir/'*.parquet').as_posix().replace("'","''")
            raw=c.execute(f"SELECT count(*) FROM read_parquet('{glob}',union_by_name=true)").fetchone()[0]
            stored=c.execute(f'SELECT count(*) FROM "{table_dir.name}"').fetchone()[0]
            assert raw==stored,table_dir.name
        for name in sorted({p.name for p in (artifacts/'scopes').rglob('*.parquet')}):
            glob=(artifacts/'scopes'/'*'/name).as_posix().replace("'","''")
            query=f"SELECT Scope,count(*) n FROM read_parquet('{glob}',union_by_name=true) GROUP BY 1 ORDER BY 1"
            assert c.execute(query).fetchall()==c.execute(f'SELECT Scope,count(*) n FROM "{Path(name).stem}" GROUP BY 1 ORDER BY 1').fetchall(),name
        assert c.execute('SELECT count(*) FROM metric_observations').fetchone()[0]==len(obs)
        assert c.execute('SELECT count(*) FROM verification_claims').fetchone()[0]==len(claims)
        c.close()
        checked.append('Read-only DuckDB matches raw Parquet and all scoped analytical table counts')
    return checked


if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('--skip-database',action='store_true')
    args=parser.parse_args()
    root=Path(__file__).resolve().parent.parent
    checks=validate(root,not args.skip_database)
    result={'version':'0.1.1','status':'PASS','checks':checks}
    (root/'reports/artifacts/validation_results.json').write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding='utf-8')
    for check in checks: print('[PASS]',check)
