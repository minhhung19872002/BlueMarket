-- HSMT Chương V 3.1 — one personal database account per technician of the operator, never a shared superuser.
-- The account can watch and operate the server (pg_monitor, pg_signal_backend) but reads no business table; whatever it
-- runs is logged (pgaudit when the server has it, otherwise log_statement = 'all') and TLĐ reads that log in
-- "Nhật ký hệ thống" → "Nhật ký CSDL" (Loki, source="db").
--
-- Run as the database owner / an administrator, once per technician:
--   psql "$ADMIN_DATABASE_URL" -v ops_user=nguyenvana -v ops_password='…' -v app_user=shophub -f deploy/db/create-ops-user.sql
-- (app_user: the application's account, whose own statements are NOT audited — it would flood the log)
-- Remove someone:  REVOKE ALL ON DATABASE … FROM nguyenvana; DROP ROLE nguyenvana;
--
-- TODO-CONFIRM (QUESTIONS.md Q9): the pgaudit build shipped with the Fujitsu Enterprise PostgreSQL version TLĐ runs
-- (FEP's audit feature is based on pgaudit; parameter names to confirm on that version).

\set ON_ERROR_STOP on

-- Hand the psql variables to the DO block (it cannot read them); the count keeps the password off the screen
SELECT count(*) AS settings_loaded
FROM (SELECT set_config('chotet.ops_user', :'ops_user', false),
             set_config('chotet.ops_password', :'ops_password', false),
             set_config('chotet.app_user', :'app_user', false)) s;

DO $$
DECLARE
    ops      text := current_setting('chotet.ops_user');
    pwd      text := current_setting('chotet.ops_password');
    app      text := current_setting('chotet.app_user');
    pgaudit  boolean := EXISTS (SELECT 1 FROM pg_extension WHERE extname = 'pgaudit')
                        OR current_setting('shared_preload_libraries', true) LIKE '%pgaudit%';
BEGIN
    IF ops !~ '^[a-z][a-z0-9_]{2,30}$' THEN
        RAISE EXCEPTION 'ops_user "%" không hợp lệ: chữ thường, số, gạch dưới, 3–31 ký tự', ops;
    END IF;
    IF length(pwd) < 16 THEN
        RAISE EXCEPTION 'ops_password phải có ít nhất 16 ký tự';
    END IF;

    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = ops) THEN
        EXECUTE format('ALTER ROLE %I WITH LOGIN PASSWORD %L NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS', ops, pwd);
    ELSE
        EXECUTE format('CREATE ROLE %I WITH LOGIN PASSWORD %L NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS', ops, pwd);
    END IF;
    EXECUTE format('COMMENT ON ROLE %I IS %L', ops, 'Tài khoản cá nhân kỹ thuật vận hành (HSMT 3.1) — tạo ' || now()::date);

    -- Operate, not read: server statistics, cancel / terminate a runaway query, connect
    EXECUTE format('GRANT pg_monitor, pg_signal_backend TO %I', ops);
    EXECUTE format('GRANT CONNECT ON DATABASE %I TO %I', current_database(), ops);
    -- Nothing is granted on the business schemas (iam, sales, gift, crm…): the account cannot read TLĐ's data.
    -- Break-glass at database level is a temporary GRANT by TLĐ's DBA, logged like everything else.

    -- Every statement of a person is on record; the application's are not (volume)
    IF pgaudit THEN
        EXECUTE 'CREATE EXTENSION IF NOT EXISTS pgaudit';
        EXECUTE format('ALTER ROLE %I SET pgaudit.log = %L', ops, 'read, write, ddl, role');
        EXECUTE format('ALTER ROLE %I SET pgaudit.log_parameter = on', ops);
        EXECUTE format('ALTER ROLE %I SET pgaudit.log = %L', app, 'none');
        RAISE NOTICE 'pgaudit: % ghi read, write, ddl, role; % không ghi', ops, app;
    ELSE
        -- Fallback without pgaudit: the server logs DDL for everyone (log_statement = ddl in docker-compose.yml),
        -- and every statement of this person
        EXECUTE format('ALTER ROLE %I SET log_statement = %L', ops, 'all');
        RAISE NOTICE 'Không có pgaudit: % ghi log_statement = all (dự phòng)', ops;
    END IF;
END
$$;

-- What the account ended up with
SELECT r.rolname, r.rolsuper, r.rolcanlogin, array_agg(m.rolname ORDER BY m.rolname) AS member_of,
       (SELECT array_agg(s.setconfig) FROM pg_db_role_setting s WHERE s.setrole = r.oid) AS settings
FROM pg_roles r
LEFT JOIN pg_auth_members am ON am.member = r.oid
LEFT JOIN pg_roles m ON m.oid = am.roleid
WHERE r.rolname = current_setting('chotet.ops_user')
GROUP BY r.oid, r.rolname, r.rolsuper, r.rolcanlogin;
