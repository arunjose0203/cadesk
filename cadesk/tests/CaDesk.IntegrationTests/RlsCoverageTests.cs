namespace CaDesk.IntegrationTests;

/// <summary>
/// Sprint 76.5: every table that holds firm data (has a firm_id column) must have row-level security on,
/// a policy that uses app_current_firm(), and grants to cadesk_app. A new desk that forgets any of the three
/// fails here, before it can ship (migration 0068 once had to patch exactly this by hand).
/// </summary>
public class RlsCoverageTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string CoverageSql = """
        select c.relname,
               c.relrowsecurity,
               exists (select 1 from pg_policy p
                       where p.polrelid = c.oid
                         and coalesce(pg_get_expr(p.polqual, p.polrelid), '') like '%app_current_firm()%'),
               has_table_privilege('cadesk_app', c.oid, 'select')
        from pg_class c
        join pg_namespace n on n.oid = c.relnamespace
        where n.nspname = 'public'
          and c.relkind in ('r', 'p')
          and not c.relispartition
          and exists (select 1 from pg_attribute a
                      where a.attrelid = c.oid and a.attname = 'firm_id' and not a.attisdropped)
        order by c.relname
        """;

    [Fact]
    public async Task Every_firm_table_has_rls_a_firm_policy_and_app_grants()
    {
        _ = api.Server; // migrations applied

        var problems = new List<string>();
        var checkedTables = 0;
        await using var conn = new Npgsql.NpgsqlConnection(ApiFactory.OwnerCs);
        await conn.OpenAsync();
        await using var cmd = new Npgsql.NpgsqlCommand(CoverageSql, conn);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            checkedTables++;
            var table = r.GetString(0);
            if (!r.GetBoolean(1)) problems.Add($"{table}: row-level security is off");
            if (!r.GetBoolean(2)) problems.Add($"{table}: no policy using app_current_firm()");
            if (!r.GetBoolean(3)) problems.Add($"{table}: cadesk_app has no SELECT grant");
        }

        Assert.True(checkedTables > 100, $"Only {checkedTables} firm tables found; is the schema migrated?");
        Assert.True(problems.Count == 0, "Tenant isolation gaps:\n" + string.Join("\n", problems));
    }

    [Fact]
    public async Task Without_a_firm_the_app_role_reads_nothing_and_does_not_error()
    {
        _ = api.Server;
        // the policies replaced in 0076 used to throw on an empty firm setting instead of returning no rows
        await using var conn = new Npgsql.NpgsqlConnection(ApiFactory.AppCs);
        await conn.OpenAsync();
        await using (var set = new Npgsql.NpgsqlCommand("select set_config('app.firm_id', '', false)", conn))
            await set.ExecuteNonQueryAsync();
        foreach (var table in new[] { "transfer_pricing_studies", "cost_audit_engagements", "secretarial_audit_engagements", "clients" })
        {
            await using var count = new Npgsql.NpgsqlCommand($"select count(*) from {table}", conn);
            Assert.Equal(0L, (long)(await count.ExecuteScalarAsync())!);
        }
    }
}
