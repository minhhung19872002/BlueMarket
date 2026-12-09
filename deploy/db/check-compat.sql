-- SPEC 2.4 — Fujitsu Enterprise PostgreSQL (FEP) compatibility check.
-- Run against the application database: psql "$DATABASE_URL" -f deploy/db/check-compat.sql
-- Lists every installed extension and flags the ones outside the allowed set.

WITH allowed(name) AS (
    VALUES ('plpgsql'), ('pgcrypto'), ('pg_trgm'), ('unaccent'), ('uuid-ossp'), ('pg_stat_statements'),
           -- HSMT 3.1 database audit (deploy/db/create-ops-user.sql); optional — log_statement is the fallback.
           -- TODO-CONFIRM (Q9): FEP's audit feature is pgaudit-based, version / parameter names to confirm
           ('pgaudit')
)
SELECT e.extname                                   AS extension,
       e.extversion                                AS version,
       CASE WHEN a.name IS NOT NULL THEN 'OK'
            -- TODO-CONFIRM (QUESTIONS.md Q9): btree_gist is a standard contrib module; it backs one EXCLUDE
            -- constraint (no overlapping promotion windows per SKU, migration 20261006120023_Marketing).
            WHEN e.extname = 'btree_gist' THEN 'CHECK: cần xác nhận FEP có btree_gist hoặc thay ràng buộc EXCLUDE'
            ELSE 'NOT ALLOWED' END                  AS status
FROM pg_extension e
LEFT JOIN allowed a ON a.name = e.extname
ORDER BY status DESC, e.extname;

-- Collations the schema relies on (ICU: vi-VN-x-icu for Vietnamese sorting)
SELECT collname, collprovider, collcollate
FROM pg_collation
WHERE collname IN ('vi-VN-x-icu', 'und-x-icu');

-- HSMT 3.1 database log: what the server records, and whether pgaudit can be used
SELECT name, setting
FROM pg_settings
WHERE name IN ('log_connections', 'log_disconnections', 'log_statement', 'log_line_prefix', 'shared_preload_libraries')
ORDER BY name;
SELECT EXISTS (SELECT 1 FROM pg_available_extensions WHERE name = 'pgaudit') AS pgaudit_available;

-- Server version and whether ICU is available
SELECT version() AS server_version,
       EXISTS (SELECT 1 FROM pg_collation WHERE collprovider = 'i') AS icu_available;
