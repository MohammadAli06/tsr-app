-- Value check (check 2, step 4): the SOURCE (MariaDB, queried directly, not the staging copy) against the TARGET, per table pair of tables.txt.
-- Counts, sums and dates only: no row value is ever printed. The queries are generated from information_schema on both sides:
--   the source column list is staging.source_columns (load.sh fills it), the target's is pg_attribute.
-- Run by load.sh in this order: this file (objects), the pairs inserted, staging.vc_plan(), one source query per pair
-- (staging.vc_source_query, run on MariaDB, the answer stored in staging.vc_src_doc), then staging.vc_compare().
-- Per target column, by the TARGET type:   rows: count(*) of the table (the source side applies the filter of the pair, if any)
--   nonnull   every column: count of non-NULL values. The source side applies what the load does: a zero date and invalid JSON become NULL.
--   sum       whole-number target (int2, int4, int8) from a whole-number source column
--   true      boolean target: count of true (the source: non-zero)
--   min, max  timestamptz (the target read in the source zone: datetime columns in --source-tz, timestamp columns in UTC), timestamp, date, time
-- Not compared, and reported as skipped with the reason: merge tables (the seed rows are kept), target-only and generated columns, and source columns that
-- no pair loads (the unread users columns, account_deletion_requests.active_token). Rows filtered by design are left out on the source side (the
-- filter below); the two decided cuts change no count; the users split is three pairs with their own column maps (below).
drop table if exists staging.vc_pair, staging.vc_rule, staging.vc_check, staging.vc_skip, staging.vc_src_doc, staging.vc_result cascade;

create table staging.vc_pair (src text not null, dst text not null, mode text not null, primary key (src, dst));

-- What the load does by design, declared once (the domain files carry the same map and filter; keep them equal):
--   src_filter: MariaDB condition of the rows the load keeps; col_map: target column -> source column where the names differ.
create table staging.vc_rule (dst text primary key, src_filter text, col_map jsonb not null default '{}');
insert into staging.vc_rule values
    ('access.user_roles', 'roleid <> 0', '{"user_id":"id"}'),
    ('membership.member_profiles', null, '{"user_id":"id"}');

create table staging.vc_check (
    id int generated always as identity primary key,
    src text not null, dst text not null, col text not null, metric text not null,
    kind text not null,        -- num | ts | time: how the two answers are compared
    src_expr text not null, dst_expr text not null);
create table staging.vc_skip (dst text not null, col text not null, reason text not null);
create table staging.vc_src_doc (src text not null, dst text not null, doc jsonb not null);
create table staging.vc_result (check_id int not null, dst text not null, col text not null, metric text not null, equal boolean not null, unreadable boolean not null default false);

-- The checks of one pair and the skipped columns. Mirrors the engine's choice of conversion (staging.load_table).
create or replace function staging.vc_plan() returns void language plpgsql as $fn$
declare
    c_zero constant text := '^[0-9]{4}-(00|[0-9]{2}-00)';
    v_pair  record;
    v_col   record;
    v_rule  record;
    v_tz    text := current_setting('staging.source_tz');
    v_map   jsonb;
    v_src   text;
    v_stype text;
    v_s     text;   -- the source column, quoted for MariaDB
    v_d     text;   -- the target column, quoted for PostgreSQL
    v_zero  text;   -- the source column with a zero date as NULL
    v_zone  text;
begin
    for v_pair in select * from staging.vc_pair order by src, dst loop
        select * into v_rule from staging.vc_rule where dst = v_pair.dst;
        v_map := coalesce(v_rule.col_map, '{}');
        if v_pair.mode = 'merge' then
            insert into staging.vc_skip
            select v_pair.dst, a.attname, 'merge table: the seed rows are kept'
              from pg_attribute a where a.attrelid = to_regclass(v_pair.dst) and a.attnum > 0 and not a.attisdropped;
            continue;
        end if;
        insert into staging.vc_check (src, dst, col, metric, kind, src_expr, dst_expr)
        values (v_pair.src, v_pair.dst, '(rows)', 'rows', 'num', 'count(*)', 'count(*)');

        for v_col in
            select a.attname, a.attgenerated <> '' as generated, t.typname,
                   exists (select 1 from pg_constraint k
                            where k.conrelid = a.attrelid and k.contype = 'c'
                              and pg_get_constraintdef(k.oid) like '%IS JSON%'
                              and a.attnum = any (k.conkey)) as json_check
              from pg_attribute a join pg_type t on t.oid = a.atttypid
             where a.attrelid = to_regclass(v_pair.dst) and a.attnum > 0 and not a.attisdropped order by a.attnum
        loop
            if v_col.generated then
                insert into staging.vc_skip values (v_pair.dst, v_col.attname, 'generated in the target');
                continue;
            end if;
            v_src := coalesce(v_map ->> v_col.attname, v_col.attname);
            select data_type into v_stype from staging.source_columns where table_name = v_pair.src and column_name = v_src;
            if v_stype is null then
                insert into staging.vc_skip values (v_pair.dst, v_col.attname, 'target only: no source column');
                continue;
            end if;
            v_s := '`' || v_src || '`';
            v_d := quote_ident(v_col.attname);
            v_zero := format('case when CAST(%s AS CHAR) REGEXP %L then null else %s end', v_s, c_zero, v_s);

            -- nonnull: every column
            insert into staging.vc_check (src, dst, col, metric, kind, src_expr, dst_expr)
            values (v_pair.src, v_pair.dst, v_col.attname, 'nonnull', 'num',
                    case when v_col.typname = 'jsonb' or v_col.json_check then format('count(case when JSON_VALID(%s) then %s end)', v_s, v_s)
                         when v_col.typname in ('timestamptz', 'timestamp', 'date') then format('count(%s)', v_zero)
                         else format('count(%s)', v_s) end,
                    format('count(%s)', v_d));

            if v_col.typname in ('int2', 'int4', 'int8') and v_stype in ('tinyint', 'smallint', 'mediumint', 'int', 'bigint', 'bit') then
                insert into staging.vc_check (src, dst, col, metric, kind, src_expr, dst_expr)
                values (v_pair.src, v_pair.dst, v_col.attname, 'sum', 'num', format('CAST(sum(%s + 0) AS CHAR)', v_s), format('sum(%s)', v_d));
            elsif v_col.typname = 'bool' and v_stype in ('tinyint', 'smallint', 'mediumint', 'int', 'bigint', 'bit') then
                insert into staging.vc_check (src, dst, col, metric, kind, src_expr, dst_expr)
                values (v_pair.src, v_pair.dst, v_col.attname, 'true', 'num',
                        format('count(case when (%s + 0) <> 0 then 1 end)', v_s), format('count(*) filter (where %s)', v_d));
            elsif v_col.typname in ('timestamptz', 'timestamp', 'date', 'time') then
                v_zone := case when v_stype = 'timestamp' then 'UTC' else v_tz end;
                insert into staging.vc_check (src, dst, col, metric, kind, src_expr, dst_expr)
                select v_pair.src, v_pair.dst, v_col.attname, f, case when v_col.typname = 'time' then 'time' else 'ts' end,
                       case when v_col.typname = 'time' then format('CAST(%s(%s) AS CHAR)', f, v_s) else format('CAST(%s(%s) AS CHAR)', f, v_zero) end,
                       case when v_col.typname = 'timestamptz' then format('(%s(%s) at time zone %L)::text', f, v_d, v_zone)
                            else format('%s(%s)::text', f, v_d) end
                  from unnest(array['min', 'max']) f;
            end if;
        end loop;
    end loop;

    -- Source columns that no pair loads or skips: reported once, under the source table.
    insert into staging.vc_skip
    select '(source) ' || sc.table_name, sc.column_name, 'source column no pair loads'
      from staging.source_columns sc
     where sc.table_name in (select src from staging.vc_pair)
       and not exists (
           select 1 from staging.vc_pair p
             join pg_attribute a on a.attrelid = to_regclass(p.dst) and a.attnum > 0 and not a.attisdropped
            where p.src = sc.table_name
              and coalesce((select col_map ->> a.attname from staging.vc_rule r where r.dst = p.dst), a.attname) = sc.column_name);
end
$fn$;

-- One MariaDB query for a pair: one row, one JSON object, a key per check id. Text of one line.
create or replace function staging.vc_source_query(p_src text, p_dst text) returns text language sql as $$
    select format('select JSON_OBJECT(%s) from `%s`%s',
                  string_agg(format('''%s'', %s', c.id, c.src_expr), ', ' order by c.id), p_src,
                  coalesce(' where ' || (select src_filter from staging.vc_rule r where r.dst = p_dst), ''))
      from staging.vc_check c where c.src = p_src and c.dst = p_dst;
$$;

-- Compares one source answer with one target answer, typed. A value that cannot be converted (a date PostgreSQL cannot read) is
-- 'unreadable', never an error: PostgreSQL would print the offending value, and no value may reach any output. The handler
-- keeps the message to itself (a caught error is not logged either).
create or replace function staging.vc_equal(p_kind text, p_src text, p_dst text) returns text language plpgsql as $$
begin
    return case when (case p_kind
                          when 'num' then p_src::numeric is not distinct from p_dst::numeric
                          when 'ts'  then p_src::timestamp is not distinct from p_dst::timestamp
                          else p_src::interval is not distinct from p_dst::interval end)
                then 'same' else 'differ' end;
exception when others then
    return 'unreadable';
end
$$;

-- Runs the target side of every pair and compares it with the stored source answer, typed (numbers as numbers, dates as dates).
create or replace function staging.vc_compare() returns void language plpgsql as $fn$
declare
    v_pair record;
    v_doc  jsonb;
    v_tgt  jsonb;
begin
    for v_pair in select distinct src, dst from staging.vc_check order by 1, 2 loop
        select doc into v_doc from staging.vc_src_doc where src = v_pair.src and dst = v_pair.dst;
        if v_doc is null then raise exception 'no source answer for % -> %', v_pair.src, v_pair.dst; end if;
        execute (select format('select to_jsonb(t) from (select %s from %s) t', string_agg(format('%s as %I', c.dst_expr, c.id::text), ', ' order by c.id), v_pair.dst)
                   from staging.vc_check c where c.src = v_pair.src and c.dst = v_pair.dst) into v_tgt;
        insert into staging.vc_result (check_id, dst, col, metric, equal, unreadable)
        select c.id, c.dst, c.col, c.metric, r = 'same', r = 'unreadable'
          from staging.vc_check c cross join lateral staging.vc_equal(c.kind, v_doc ->> c.id::text, v_tgt ->> c.id::text) r
         where c.src = v_pair.src and c.dst = v_pair.dst;
    end loop;
end
$fn$;
