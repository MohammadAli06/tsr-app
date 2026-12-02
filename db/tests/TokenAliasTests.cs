using Npgsql;
using NUnit.Framework;
using Tsr.Identity.Api;
using Tsr.Shared.Api;

namespace Tsr.Db.Tests;

/// <summary>
/// Issue 169, part 1: the retired numbers (<c>identity.token_aliases</c>, PHP's table) and what reads them. The allocator never issues a number an alias holds; the aliases view maps an old number
/// to its member; <c>v_users.has_signed_in</c> says whether a member ever signed in.
/// </summary>
public sealed class TokenAliasTests
{
    private const int Retired = 916101;
    private const int Member = 916102;
    private const int SignedIn = 916103;
    private const int NeverSignedIn = 916104;

    [TearDown]
    public Task CleanAsync() => TestDatabase.ExecuteAsync(
        $"""
        delete from identity.token_aliases where old_token = {Retired};
        delete from identity.users where token in ({SignedIn}, {NeverSignedIn});
        """);

    // TC-LINK-R14-01
    [Test]
    public async Task A_retired_number_above_every_member_is_never_issued_again()
    {
        await using var source = NpgsqlDataSource.Create(TestDatabase.AppConnection);
        int highest;
        int issued;
        await using (var tx = await source.BeginAsync(CancellationToken.None))
        {
            highest = (await tx.ScalarAsync<int>($"select max(token) as \"Value\" from identity.users", CancellationToken.None)) ?? 1000;
            var retired = highest + 5;
            await tx.ExecuteAsync($"insert into identity.token_aliases (old_token, member_token, linked_by) values ({retired}, {Member}, {Member})", CancellationToken.None);

            issued = await IdentityCommands.CreateMemberAsync(tx, TimeProvider.System, CancellationToken.None);
        }

        Assert.That(issued, Is.EqualTo(highest + 6));
        Assert.That(await TestDatabase.ScalarAsync<long>($"select count(*) from identity.token_aliases where old_token = {highest + 5}", TestDatabase.OwnerConnection), Is.Zero, "the transaction was not committed");
    }

    // TC-LINK-R14-02
    [Test]
    public async Task The_aliases_view_maps_an_old_number_to_its_member()
    {
        await TestDatabase.ExecuteAsync($"insert into identity.token_aliases (old_token, member_token, linked_by) values ({Retired}, {Member}, {Member})");

        var member = await TestDatabase.ScalarAsync<int>($"select member_token from identity.v_token_aliases where old_token = {Retired}", TestDatabase.AppConnection);

        Assert.That(member, Is.EqualTo(Member));
    }

    // TC-LINK-R11-01
    [Test]
    public async Task Has_signed_in_is_true_only_for_a_member_with_a_last_sign_in()
    {
        await TestDatabase.ExecuteAsync(
            $"""
            insert into identity.users (token, email, lastlogin) values ({SignedIn}, 'signed-in@example.invalid', now());
            insert into identity.users (token, email) values ({NeverSignedIn}, 'never@example.invalid');
            """);

        var yes = await TestDatabase.ScalarAsync<bool>($"select has_signed_in from identity.v_users where token = {SignedIn}", TestDatabase.AppConnection);
        var no = await TestDatabase.ScalarAsync<bool>($"select has_signed_in from identity.v_users where token = {NeverSignedIn}", TestDatabase.AppConnection);

        Assert.That(yes, Is.True);
        Assert.That(no, Is.False);
    }
}
