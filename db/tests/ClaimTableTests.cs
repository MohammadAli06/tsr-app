using Npgsql;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// The claim table (issue 177, TC-CLAIM-X-04): the migrated <c>classes.student_claims</c> has PHP's nine columns with the repo's types, one primary key, a unique code, the status and code-length checks, and the API role can read, insert and update it.
/// </summary>
public sealed class ClaimTableTests
{
    private const string Code = "cdb00000000000000000000000000001";

    [SetUp]
    public Task ResetAsync() => TestDatabase.ExecuteAsync("truncate classes.student_claims restart identity");

    [Test]
    public async Task The_table_has_the_nine_columns_with_their_types_nulls_and_defaults()
    {
        var columns = await ReadAsync(
            """
            select string_agg(column_name || ':' || udt_name || ':' || is_nullable || ':' || coalesce(column_default, '-'), ' | ' order by ordinal_position)
            from information_schema.columns where table_schema = 'classes' and table_name = 'student_claims'
            """);

        Assert.That(
            columns,
            Is.EqualTo(
                "id:int4:NO:- | code:citext:NO:- | extra_token:int4:NO:- | created_by:int4:NO:- | status:citext:NO:'valid'::citext | expires_at:timestamptz:NO:- | claimed_by_token:int4:YES:- | created_at:timestamptz:NO:now() | updated_at:timestamptz:NO:now()"));
        Assert.That(await ReadAsync("select is_identity from information_schema.columns where table_schema = 'classes' and table_name = 'student_claims' and column_name = 'id'"), Is.EqualTo("YES"));
    }

    [Test]
    public async Task The_key_is_the_id_the_code_is_unique_and_the_extra_token_is_indexed()
    {
        Assert.That(
            await ReadAsync("select string_agg(a.attname, ',') from pg_index i join pg_attribute a on a.attrelid = i.indrelid and a.attnum = any(i.indkey) where i.indrelid = 'classes.student_claims'::regclass and i.indisprimary"),
            Is.EqualTo("id"));
        Assert.That(
            await ReadAsync("select indisunique::text from pg_index where indexrelid = 'classes.uq_student_claims_code'::regclass"),
            Is.EqualTo("true"));
        Assert.That(
            await ReadAsync("select indisunique::text from pg_index where indexrelid = 'classes.idx_student_claims_extra'::regclass"),
            Is.EqualTo("false"));
    }

    [Test]
    public async Task A_status_outside_the_four_and_a_code_over_32_characters_are_refused_and_a_code_cannot_repeat()
    {
        await InsertAsync(Code, "valid");

        AssertCheckViolation(await Refused(InsertAsync("cdb00000000000000000000000000002", "expired")));
        AssertCheckViolation(await Refused(InsertAsync(new string('a', 33), "valid")));
        Assert.That((await Refused(InsertAsync(Code.ToUpperInvariant(), "valid"))).SqlState, Is.EqualTo(PostgresErrorCodes.UniqueViolation), "the code is citext: a copy in another case is the same code");
        foreach (var status in new[] { "valid", "used", "cancelled", "waiting" })
        {
            await InsertAsync("cdb0000000000000000000000000001" + status.Length, status);
        }
    }

    [Test]
    public async Task The_api_role_can_select_insert_and_update_the_table()
    {
        var id = await TestDatabase.ScalarAsync<int>(
            $"insert into classes.student_claims (code, extra_token, created_by, expires_at) values ('{Code}', 916401, 1, now()) returning id",
            TestDatabase.AppConnection);
        await TestDatabase.ScalarAsync<int>($"update classes.student_claims set status = 'used', claimed_by_token = 916402, updated_at = now() where id = {id} returning id", TestDatabase.AppConnection);

        Assert.That(
            await TestDatabase.ScalarAsync<string>($"select status::text || ':' || claimed_by_token from classes.student_claims where id = {id}", TestDatabase.AppConnection),
            Is.EqualTo("used:916402"));
    }

    private static Task InsertAsync(string code, string status) => TestDatabase.ExecuteAsync(
        $"insert into classes.student_claims (code, extra_token, created_by, status, expires_at) values ('{code}', 916401, 1, '{status}', now())");

    private static async Task<string> ReadAsync(string sql) => await TestDatabase.ScalarAsync<string>(sql, TestDatabase.OwnerConnection);

    private static async Task<PostgresException> Refused(Task write) => (await Assert.ThrowsAsync<PostgresException>(async () => await write))!;

    private static void AssertCheckViolation(PostgresException refused) => Assert.That(refused.SqlState, Is.EqualTo(PostgresErrorCodes.CheckViolation));
}
