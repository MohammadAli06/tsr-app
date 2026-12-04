-- The value check section of the report: names and counts only, never a value. Printed by load.sh after the check ran.
\pset format unaligned
\pset tuples_only on
\pset footer off
select '== Value check: source (queried directly) against target. Per table: columns compared, columns skipped (each with its reason), columns that differ';
with chk as (select dst, count(distinct col) filter (where col <> '(rows)') as compared from staging.vc_check group by dst),
     sk_r as (select dst, reason, count(*) as n, string_agg(col, ', ' order by col) as names
                from staging.vc_skip where dst not like '(source)%' group by dst, reason),
     sk as (select dst, sum(n) as skipped,
                   string_agg(reason || ': ' || case when n > 12 then n || ' columns' else names end, '; ' order by reason) as why from sk_r group by dst),
     df as (select dst, string_agg(distinct case when col = '(rows)' then 'row count' else col end, ', ') as names,
                   count(distinct col) as cols from staging.vc_result where not equal group by dst)
select format('%-52s compared %3s  skipped %3s%s  differ %3s%s', p.dst, coalesce(c.compared, 0), coalesce(s.skipped, 0),
              case when s.why is null then '' else ' (' || s.why || ')' end,
              coalesce(d.cols, 0), case when d.names is null then '' else ' (' || d.names || ')' end)
  from staging.vc_pair p left join chk c on c.dst = p.dst left join sk s on s.dst = p.dst left join df d on d.dst = p.dst
 order by p.src, p.dst;
select format('not loaded by any pair: %s', string_agg(substr(dst, 10) || '.' || col, ', ' order by dst, col)) from staging.vc_skip where dst like '(source)%' having count(*) > 0;
select format('DIFF %s %s %s%s', dst, col, metric, case when unreadable then ' (unreadable: a value the check could not convert; counted as a difference)' else '' end)
  from staging.vc_result where not equal order by dst, col, metric;
with per_col as (select dst, col, count(*) filter (where metric <> 'nonnull') as extra from staging.vc_check where col <> '(rows)' group by dst, col)
select format('coverage: %s column comparisons (%s non-null count only, %s also sum, true count or min/max), %s columns skipped (%s checks made, %s differ)',
              count(*), count(*) filter (where extra = 0), count(*) filter (where extra > 0),
              (select count(*) from staging.vc_skip), (select count(*) from staging.vc_result), (select count(*) from staging.vc_result where not equal))
  from per_col;
