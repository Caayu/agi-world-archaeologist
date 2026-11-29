-- AGI Research — World Archaeologist v0.1
-- Versioned Analytical Schema (001) — DuckDB 1.5.x

CREATE TABLE IF NOT EXISTS schema_migrations (
    version VARCHAR PRIMARY KEY,
    applied_at TIMESTAMP NOT NULL,
    description VARCHAR NOT NULL
);

CREATE TABLE IF NOT EXISTS installations (
    installation_id VARCHAR PRIMARY KEY,
    game_code VARCHAR NOT NULL,
    discovery_source VARCHAR NOT NULL,
    install_path VARCHAR NOT NULL,
    data_path VARCHAR NOT NULL,
    executable_path VARCHAR NOT NULL,
    executable_version VARCHAR NOT NULL,
    steam_build_id VARCHAR,
    has_anniversary_full_pack BOOLEAN NOT NULL,
    free_cc_plugin_count INTEGER NOT NULL,
    external_mod_count INTEGER NOT NULL,
    loose_override_count INTEGER NOT NULL,
    discovered_at TIMESTAMP NOT NULL
);

CREATE TABLE IF NOT EXISTS source_files (
    installation_id VARCHAR NOT NULL,
    relative_path VARCHAR NOT NULL,
    file_kind VARCHAR NOT NULL,          -- executable | plugin | archive | config
    content_layer VARCHAR NOT NULL,      -- vanilla | update | dawnguard | hearthfires | dragonborn | resourcepack | free_cc | anniversary_cc | external_mod
    size_bytes BIGINT NOT NULL,
    last_modified_utc TIMESTAMP NOT NULL,
    sha256_hash VARCHAR,
    PRIMARY KEY (installation_id, relative_path)
);

CREATE TABLE IF NOT EXISTS plugins (
    plugin_name VARCHAR PRIMARY KEY,
    file_kind VARCHAR NOT NULL,          -- ESM | ESL | ESP
    content_layer VARCHAR NOT NULL,
    canonical_load_order INTEGER NOT NULL,
    size_bytes BIGINT NOT NULL,
    sha256_hash VARCHAR NOT NULL,
    is_light_master BOOLEAN NOT NULL,
    master_list_json VARCHAR NOT NULL,
    header_record_count BIGINT NOT NULL,
    extracted_at TIMESTAMP
);

CREATE TABLE IF NOT EXISTS extraction_checkpoints (
    checkpoint_key VARCHAR PRIMARY KEY,  -- e.g. plugin:Skyrim.esm or bsa:Skyrim - Meshes0.bsa
    source_hash_or_stamp VARCHAR NOT NULL,
    parquet_dir VARCHAR NOT NULL,
    row_count BIGINT NOT NULL,
    elapsed_ms BIGINT NOT NULL,
    completed_at TIMESTAMP NOT NULL
);

CREATE TABLE IF NOT EXISTS analysis_runs (
    run_id VARCHAR PRIMARY KEY,
    installation_id VARCHAR NOT NULL,
    scope VARCHAR NOT NULL,
    domain VARCHAR NOT NULL,
    started_at TIMESTAMP NOT NULL,
    completed_at TIMESTAMP,
    status VARCHAR NOT NULL,
    elapsed_ms BIGINT,
    peak_memory_mb DOUBLE,
    tool_version VARCHAR NOT NULL,
    config_json VARCHAR NOT NULL
);

CREATE TABLE IF NOT EXISTS metric_observations (
    run_id VARCHAR NOT NULL,
    metric_id VARCHAR NOT NULL,
    metric_name VARCHAR NOT NULL,
    domain VARCHAR NOT NULL,
    scope VARCHAR NOT NULL,
    definition VARCHAR NOT NULL,
    unit VARCHAR NOT NULL,
    source VARCHAR NOT NULL,
    method VARCHAR NOT NULL,
    formula VARCHAR,
    observation_count BIGINT NOT NULL,
    exclusions VARCHAR NOT NULL,
    limitations VARCHAR NOT NULL,
    epistemic_category VARCHAR NOT NULL, -- Observed | Derived | Estimated | Inferred | Hypothesis | Unavailable
    numeric_value DOUBLE,
    text_value VARCHAR,
    distribution_json VARCHAR,
    recorded_at TIMESTAMP NOT NULL,
    PRIMARY KEY (run_id, metric_id, scope)
);

CREATE TABLE IF NOT EXISTS verification_claims (
    claim_id VARCHAR PRIMARY KEY,
    claim_title VARCHAR NOT NULL,
    claimed_value VARCHAR NOT NULL,
    observed_value VARCHAR NOT NULL,
    original_scope VARCHAR NOT NULL,
    evaluated_scope VARCHAR NOT NULL,
    difference_summary VARCHAR NOT NULL,
    probable_explanation VARCHAR NOT NULL,
    verdict VARCHAR NOT NULL,            -- Confirmada | Corrigida | Refinada | Refutada | Mantida como hipótese | Indisponível
    epistemic_category VARCHAR NOT NULL,
    reproducible_query VARCHAR NOT NULL,
    artifact_section VARCHAR
);

INSERT INTO schema_migrations (version, applied_at, description)
SELECT '001', CURRENT_TIMESTAMP, 'Initial analytical schema for World Archaeologist v0.1'
WHERE NOT EXISTS (SELECT 1 FROM schema_migrations WHERE version = '001');
