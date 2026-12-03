using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// Issue 177, what a caller sees, what is stored and what is logged when the database refuses something under a claim route (CLAIM-R8, R10, R12, R29, R30). Each case makes the failure itself and asserts it happened
/// (a 500 or the log line). A trigger or a rename is removed after each test (<see cref="ClaimKit.RestoreAsync"/>).
/// </summary>
public sealed class ClaimFailureTests
{
    private const string Nothing = "Nothing was changed";

    private ClaimKit? claims;

    [TearDown]
    public async Task StopAsync()
    {
        claims?.Dispose();
        await ClaimKit.RestoreAsync();
    }

    // TC-CLAIM-R8-01
    [Test]
    public async Task A_share_with_no_public_base_is_500_and_changes_nothing()
    {
        claims = await ClaimKit.StartAsync(withBase: false);
        await ClaimKit.AddClaimAsync(ClaimKit.Code(1));
        var before = await ClaimKit.ClaimsTextAsync();

        var reply = await claims.ShareAsync(ClaimKit.Admin, ClaimKit.Extra);

        ClaimKit.AssertPlain(reply, HttpStatusCode.InternalServerError, Nothing);
        Assert.That(await ClaimKit.ClaimsTextAsync(), Is.EqualTo(before), "the claim is still valid and no row is new");
        Assert.That(claims.Logs.Lines, Does.Contain("student_claim.unexpected_result"));
    }

    // TC-CLAIM-R8-02
    [Test]
    public async Task A_failure_inside_the_share_rolls_the_cancel_back_and_logs_the_error_type_only()
    {
        var kit = claims = await ClaimKit.StartAsync();
        await ClaimKit.AddClaimAsync(ClaimKit.Code(1));
        await ClaimKit.FailAsync("classes.student_claims");
        var before = await ClaimKit.ClaimsTextAsync();

        var reply = await kit.ShareAsync(ClaimKit.Admin, ClaimKit.Extra);

        ClaimKit.AssertPlain(reply, HttpStatusCode.InternalServerError, Nothing);
        Assert.That(await ClaimKit.ClaimsTextAsync(), Is.EqualTo(before), "the old claim is still valid");
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox", "event_type like 'classes.student_claim%'"), Is.Zero);
        var failed = kit.Logs.Lines.Where(l => l.StartsWith("student_claim.share_failed error=", StringComparison.Ordinal)).ToList();
        Assert.That(failed, Has.Count.EqualTo(1));
        Assert.That(failed[0], Does.Not.Contain("injected"));
    }

    // TC-CLAIM-R10-01 (O6: the state read says "Nothing was changed")
    [Test]
    public async Task A_failure_in_the_state_read_is_500_nothing_was_changed()
    {
        claims = await ClaimKit.StartAsync();
        await ClaimKit.RenameClaimsAsync();

        var reply = await claims.StateAsync(ClaimKit.Admin, ClaimKit.Extra);

        ClaimKit.AssertPlain(reply, HttpStatusCode.InternalServerError, Nothing);
        Assert.That(claims.Logs.Lines, Has.Some.StartsWith("student_claim.state_failed error="));
    }

    // TC-CLAIM-R12-02
    [Test]
    public async Task A_failing_admin_row_does_not_stop_the_share_or_the_state_read()
    {
        claims = await ClaimKit.StartAsync();
        await ClaimKit.FailAsync("platform.admin_access_log");

        var share = await claims.ShareAsync(ClaimKit.Admin, ClaimKit.Extra);
        var state = await claims.StateAsync(ClaimKit.Admin, ClaimKit.Extra);

        Assert.That(share.Status, Is.EqualTo(HttpStatusCode.OK), share.Body);
        Assert.That(state.Status, Is.EqualTo(HttpStatusCode.OK), state.Body);
        Assert.That(await ClaimKit.ClaimCountAsync(), Is.EqualTo(1));
    }
    // TC-CLAIM-R29-01
    [Test]
    public async Task A_failure_at_the_last_write_of_an_accept_leaves_both_people_and_the_claim_as_they_were()
    {
        var kit = claims = await ClaimKit.StartAsync();
        await LinkKit.EnrolAsync(LinkKit.ClassA, ClaimKit.Extra);
        await ClaimKit.AddClaimAsync(ClaimKit.Code(1));
        await ClaimKit.FailAsync("platform.outbox", "when (new.event_type = 'classes.student_linked')");
        var rows = await LinkKit.RowsAsync();
        var claim = await ClaimKit.ClaimsTextAsync();

        var reply = await kit.AcceptAsync(ClaimKit.Member, ClaimKit.Code(1));

        ClaimKit.AssertPlain(reply, HttpStatusCode.InternalServerError, Nothing);
        Assert.That(await LinkKit.RowsAsync(), Is.EqualTo(rows));
        Assert.That(await ClaimKit.ClaimsTextAsync(), Is.EqualTo(claim));
        Assert.That(kit.Logs.Lines, Has.Some.StartsWith("student_claim.accept_failed error="));
    }

    // TC-CLAIM-R29-02
    [Test]
    public async Task A_failure_in_the_open_is_500_please_try_again()
    {
        var kit = claims = await ClaimKit.StartAsync();
        await ClaimKit.RenameClaimsAsync();

        var reply = await kit.OpenAsync(ClaimKit.Member, ClaimKit.Code(1));

        ClaimKit.AssertPlain(reply, HttpStatusCode.InternalServerError, "Please try again");
        Assert.That(kit.Logs.Lines, Has.Some.StartsWith("student_claim.inspect_failed error="));
    }

    // TC-CLAIM-R29-03
    [Test]
    public async Task A_failure_when_the_claim_is_parked_is_500_and_the_claim_stays_valid()
    {
        var kit = claims = await ClaimKit.StartAsync();
        await LinkKit.EnrolAsync(LinkKit.ClassA, ClaimKit.Extra);
        await LinkKit.EnrolAsync(LinkKit.ClassA, ClaimKit.Member, joinedOn: "2026-02-02");
        await ClaimKit.AddClaimAsync(ClaimKit.Code(1));
        await ClaimKit.FailAsync("classes.student_claims", "when (new.status = 'waiting')", "update");
        var rows = await LinkKit.RowsAsync();

        var reply = await kit.AcceptAsync(ClaimKit.Member, ClaimKit.Code(1));

        ClaimKit.AssertPlain(reply, HttpStatusCode.InternalServerError, Nothing);
        Assert.That(await ClaimKit.ClaimAsync(ClaimKit.Code(1)), Is.EqualTo("valid:-:false"));
        Assert.That(await LinkKit.RowsAsync(), Is.EqualTo(rows));
    }

    // TC-CLAIM-R30-01: one test on its own steps; no code, name, email or number reaches a log line, on failures and on successes
    [Test]
    public async Task No_log_line_holds_a_code_a_name_an_email_or_a_number()
    {
        var lines = new List<string>();
        using (var without = await ClaimKit.StartAsync(withBase: false))
        {
            ClaimKit.AssertPlain(await without.ShareAsync(ClaimKit.Admin, ClaimKit.Extra), HttpStatusCode.InternalServerError, Nothing);
            lines.AddRange(without.Logs.Lines);
        }

        var kit = claims = ClaimKit.Create(true);
        await ClaimKit.FailAsync("classes.student_claims");
        Assert.That((await kit.ShareAsync(ClaimKit.Admin, ClaimKit.Extra)).Status, Is.EqualTo(HttpStatusCode.InternalServerError));
        await ClaimKit.RestoreAsync();
        await ClaimKit.RenameClaimsAsync();
        Assert.That((await kit.StateAsync(ClaimKit.Admin, ClaimKit.Extra)).Status, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That((await kit.OpenAsync(ClaimKit.Member, ClaimKit.Code(1))).Status, Is.EqualTo(HttpStatusCode.InternalServerError));
        await ClaimKit.RestoreAsync();
        await ClaimKit.AddClaimAsync(ClaimKit.Code(1));
        await ClaimKit.FailAsync("platform.outbox", "when (new.event_type = 'classes.student_linked')");
        Assert.That((await kit.AcceptAsync(ClaimKit.Member, ClaimKit.Code(1))).Status, Is.EqualTo(HttpStatusCode.InternalServerError));
        await ClaimKit.RestoreAsync();
        await LinkKit.EnrolAsync(LinkKit.ClassA, ClaimKit.Extra);
        await LinkKit.EnrolAsync(LinkKit.ClassA, ClaimKit.Member, joinedOn: "2026-02-02");
        await ClaimKit.FailAsync("classes.student_claims", "when (new.status = 'waiting')", "update");
        Assert.That((await kit.AcceptAsync(ClaimKit.Member, ClaimKit.Code(1))).Status, Is.EqualTo(HttpStatusCode.InternalServerError));
        await ClaimKit.RestoreAsync();
        await TestDatabase.ExecuteAsync($"delete from classes.class_students where token_no = {ClaimKit.Member}");
        var share = await kit.ShareAsync(ClaimKit.Admin, ClaimKit.Extra);
        var code = share.Json!["code"]!.GetValue<string>();
        Assert.That((await kit.StateAsync(ClaimKit.Admin, ClaimKit.Extra)).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await kit.OpenAsync(ClaimKit.Member, code)).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await kit.AcceptAsync(ClaimKit.Member, code)).Body, Is.EqualTo("""{"state":"linked"}"""));
        lines.AddRange(kit.Logs.Lines);

        string[] secrets = [code, ClaimKit.Code(1), "Extra Student", "Real Member", "Other Member", "Link Admin", "example.invalid", "thestrongrope.com", "916400", "916401", "916402", "916403"];
        foreach (var secret in secrets)
        {
            Assert.That(lines.Where(l => l.Contains(secret, StringComparison.OrdinalIgnoreCase)), Is.Empty, "a log line holds " + (secret == code ? "the code" : secret));
        }
    }
}
