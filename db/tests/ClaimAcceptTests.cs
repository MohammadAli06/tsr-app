using System.Net;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>Issue 177, accepting a claim link (POST /claims/{code}/accept): the move as the sharer, the refusals, the wait for a super admin (CLAIM-R15, R21 to R26). Synthetic people 9164xx and 9165xx.</summary>
public sealed class ClaimAcceptTests
{
    private const string RefusedDetail = "This link can no longer be accepted. Ask for a new one.";

    private ClaimKit claims = null!;

    [SetUp]
    public async Task StartAsync() => claims = await ClaimKit.StartAsync();

    [TearDown]
    public void Stop() => claims.Dispose();

    // TC-CLAIM-R15-01
    [Test]
    public async Task Any_member_in_reach_may_accept_whoever_the_link_was_shared_for()
    {
        await LinkKit.EnrolAsync(LinkKit.ClassA, ClaimKit.Extra);
        await ClaimKit.AddClaimAsync(ClaimKit.Code(1));

        var reply = await claims.AcceptAsync(ClaimKit.Other, ClaimKit.Code(1));

        Assert.That(reply.Body, Is.EqualTo("""{"state":"linked"}"""), reply.Body);
        Assert.That(await MembershipTestKit.CountAsync("identity.token_aliases", $"old_token = {ClaimKit.Extra} and member_token = {ClaimKit.Other}"), Is.EqualTo(1));
        Assert.That(await ClaimKit.ClaimAsync(ClaimKit.Code(1)), Is.EqualTo($"used:{ClaimKit.Other}:true"));
        Assert.That(await MembershipTestKit.CountAsync("information_schema.columns", "table_name = 'student_claims' and column_name like '%member%'"), Is.Zero, "no column names an intended member");
    }

    // TC-CLAIM-R21-01
    [TestCaseSource(typeof(ClaimKit), nameof(ClaimKit.Breaks))]
    public async Task A_claim_that_can_no_longer_be_accepted_is_refused_and_stays_valid(string kind)
    {
        await ClaimKit.PrepareSharerAsync(kind);
        await ClaimKit.AddClaimAsync(ClaimKit.Code(1), sharer: ClaimKit.SharerOf(kind));
        await ClaimKit.BreakAsync(kind);
        var before = await ClaimKit.SnapshotAsync();
        var claim = await ClaimKit.ClaimAsync(ClaimKit.Code(1));

        var reply = await claims.AcceptAsync(ClaimKit.Member, ClaimKit.Code(1));

        ClaimKit.AssertCoded(reply, HttpStatusCode.Conflict, RefusedDetail, "refused");
        Assert.That(await ClaimKit.ClaimAsync(ClaimKit.Code(1)), Is.EqualTo(claim));
        Assert.That(await ClaimKit.SnapshotAsync(), Is.EqualTo(before));
    }

    // TC-CLAIM-R21-03
    [Test]
    public async Task A_member_with_no_gender_is_refused_before_the_conflicts_are_counted()
    {
        await LinkKit.SetGenderAsync(ClaimKit.Member, null);
        await TestDatabase.ExecuteAsync(
            "insert into classes.class_students (class_id, token_no, joined_on, status) "
            + $"select g, t, date '2026-01-01', 'A' from generate_series(917000, 917500) g, (values ({ClaimKit.Extra}), ({ClaimKit.Member})) v(t)");
        await ClaimKit.AddClaimAsync(ClaimKit.Code(1));

        var reply = await claims.AcceptAsync(ClaimKit.Member, ClaimKit.Code(1));

        ClaimKit.AssertCoded(reply, HttpStatusCode.Conflict, RefusedDetail, "refused");
        Assert.That(await ClaimKit.ClaimAsync(ClaimKit.Code(1)), Is.EqualTo("valid:-:false"));
    }

    private static async Task SeedMovingRowsAsync()
    {
        var (x, m) = (ClaimKit.Extra, ClaimKit.Member);
        await LinkKit.EnrolAsync(LinkKit.ClassA, x);
        await TestDatabase.ExecuteAsync(
            $"insert into classes.class_sessions (id, class_id, teacher, conducted_on, conducted, created_by) values (917101, {LinkKit.ClassA}, {LinkKit.Teacher}, date '2026-03-03', 1, {LinkKit.Admin}); "
            + $"insert into classes.class_attendance (session_id, token, extra_student, name, present, recitation) values (917101, {x}, 0, null, 1, 2); "
            + $"insert into membership.class_registrations (token, for_classid, status, created_at) values ({x}, {LinkKit.ClassA}, 'Pending', timestamptz '2026-04-04 04:04:04+00'); "
            + "insert into classes.class_events (id, name, start_date, end_date, registration_start_date, created_by) values (917201, 'Event', now(), now(), now(), 1); "
            + $"insert into classes.class_events_registration (class_event_id, class_id, token, status, completed, deleted_at) values (917201, {LinkKit.ClassA}, {x}, 'A', 1, null); "
            + $"insert into assessment.spot_quizzes (id, code, name, topic, class_id, published_at, created_by) values (917301, 'LKQ917301', 'Quiz', 'topic', {LinkKit.ClassA}, now(), 1); "
            + "insert into assessment.spot_quiz_questions (id, spot_quiz_id, is_arabic, question, option1, option2, answer) values (917301, 917301, false, 'q', 'a', 'b', 1); "
            + $"insert into assessment.spot_quiz_submissions (spot_quiz_id, token, created_at) values (917301, {x}, timestamptz '2026-04-05 00:00:00+00'); "
            + $"insert into assessment.spot_quiz_responses (spot_quiz_id, spot_quiz_question_id, token, response, correct_response, is_correct) values (917301, 917301, {x}, 'a', 'a', 1); "
            + $"insert into classes.student_transfers (token_no, from_class_id, to_class_id, type, transferred_by) values ({x}, {LinkKit.ClassA}, {LinkKit.ClassB}, 'transfer', {LinkKit.Admin}); "
            + "insert into notifications.notifications (notification_id, title, body, target_audience_criteria, created_by) values (917401, 't', 'b', '{}', 0); "
            + $"insert into notifications.user_notifications (notification_id, user_token, is_read) values (917401, {x}, 0), (917401, {m}, 0)");
    }

    // What the move leaves, without the ids and times a run stamps.
    private static Task<string> StableRowsAsync() => TestDatabase.ScalarAsync<string>(
        """
        select concat_ws(E'\n',
          (select coalesce(string_agg(concat_ws(',', class_id, token_no, status, joined_on, removed_at is not null), ';' order by class_id, token_no), '') from classes.class_students),
          (select coalesce(string_agg(concat_ws(',', session_id, token, extra_student, present, recitation), ';' order by session_id, token), '') from classes.class_attendance),
          (select coalesce(string_agg(concat_ws(',', token, for_classid, status), ';' order by token), '') from membership.class_registrations),
          (select coalesce(string_agg(concat_ws(',', class_event_id, class_id, token, status, completed), ';' order by token), '') from classes.class_events_registration),
          (select coalesce(string_agg(concat_ws(',', token_no, from_class_id, to_class_id, type), ';' order by token_no), '') from classes.student_transfers),
          (select coalesce(string_agg(concat_ws(',', spot_quiz_id, token), ';' order by token), '') from assessment.spot_quiz_submissions),
          (select coalesce(string_agg(concat_ws(',', spot_quiz_id, spot_quiz_question_id, token, response), ';' order by token), '') from assessment.spot_quiz_responses),
          (select coalesce(string_agg(concat_ws(',', notification_id, user_token), ';' order by user_token), '') from notifications.user_notifications),
          (select coalesce(string_agg(token::text, ';' order by token), '') from identity.users),
          (select coalesce(string_agg(concat_ws(',', old_token, member_token, linked_by), ';' order by old_token), '') from identity.token_aliases),
          (select coalesce(string_agg(concat_ws(',', class_id, action, details::text, performed_by), ';' order by class_id), '') from classes.class_audit_log),
          (select coalesce(string_agg(payload::text, ';'), '') from platform.outbox where event_type = 'classes.student_linked'))
        """,
        TestDatabase.OwnerConnection);

    // TC-CLAIM-R22-01
    [Test]
    public async Task An_accept_leaves_the_rows_an_admins_link_of_the_same_seed_leaves()
    {
        await SeedMovingRowsAsync();
        var linked = await claims.Api.SendAsync(ClaimKit.Admin, HttpMethod.Post, LinkKit.Path(ClaimKit.Extra, ClaimKit.Member), """{"resolutions":[]}""");
        Assert.That(linked.Status, Is.EqualTo(HttpStatusCode.OK), linked.Body);
        var byAdmin = await StableRowsAsync();

        await LinkKit.SeedAsync();
        await LinkKit.AddMemberAsync(ClaimKit.Other, "Other Member", "1");
        await SeedMovingRowsAsync();
        await ClaimKit.AddClaimAsync(ClaimKit.Code(1));
        var accepted = await claims.AcceptAsync(ClaimKit.Member, ClaimKit.Code(1));

        Assert.That(accepted.Body, Is.EqualTo("""{"state":"linked"}"""), accepted.Body);
        Assert.That(await StableRowsAsync(), Is.EqualTo(byAdmin));
        Assert.That(await MembershipTestKit.CountAsync("identity.users", $"token = {ClaimKit.Extra}"), Is.Zero);
        Assert.That(await ClaimKit.ClaimAsync(ClaimKit.Code(1)), Is.EqualTo($"used:{ClaimKit.Member}:true"));
    }

    // TC-CLAIM-R23-01
    [Test]
    public async Task The_move_is_made_as_the_sharer()
    {
        await ClaimKit.PrepareSharerAsync("left-class");
        await ClaimKit.AddClaimAsync(ClaimKit.Code(1), sharer: ClaimKit.Coordinator);

        var reply = await claims.AcceptAsync(ClaimKit.Member, ClaimKit.Code(1));

        Assert.That(reply.Body, Is.EqualTo("""{"state":"linked"}"""), reply.Body);
        Assert.That(await MembershipTestKit.CountAsync("classes.class_audit_log", $"performed_by = {ClaimKit.Coordinator}"), Is.GreaterThan(0));
        Assert.That(await MembershipTestKit.CountAsync("classes.class_audit_log", $"performed_by <> {ClaimKit.Coordinator}"), Is.Zero);
        Assert.That(await MembershipTestKit.CountAsync("identity.token_aliases", $"linked_by = {ClaimKit.Coordinator}"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox", $"event_type = 'classes.student_linked' and (payload->>'linkedBy')::int = {ClaimKit.Coordinator}"), Is.EqualTo(1));
        Assert.That(await ClaimKit.ClaimAsync(ClaimKit.Code(1)), Is.EqualTo($"used:{ClaimKit.Member}:true"));
    }

    // The positive control of TC-CLAIM-R21-01's "extra-ladies" and "extra-no-gender": the same claim, unbroken, is accepted.
    [Test]
    public async Task A_claim_shared_by_a_gents_admin_is_accepted_while_nothing_is_broken()
    {
        await ClaimKit.PrepareSharerAsync("extra-ladies");
        await ClaimKit.AddClaimAsync(ClaimKit.Code(1), sharer: ClaimKit.GentsAdmin);

        var reply = await claims.AcceptAsync(ClaimKit.Member, ClaimKit.Code(1));

        Assert.That(reply.Body, Is.EqualTo("""{"state":"linked"}"""), reply.Body);
        Assert.That(await MembershipTestKit.CountAsync("identity.token_aliases", $"linked_by = {ClaimKit.GentsAdmin}"), Is.EqualTo(1));
    }

    private static string WithoutOutbox(string rows) => string.Join('\n', rows.Split('\n').Where(l => !l.StartsWith("platform.outbox", StringComparison.Ordinal)));

    // TC-CLAIM-R24-01
    [Test]
    public async Task A_clash_of_records_parks_the_claim_for_a_super_admin_and_moves_nothing()
    {
        await LinkKit.EnrolAsync(LinkKit.ClassA, ClaimKit.Extra);
        await LinkKit.EnrolAsync(LinkKit.ClassA, ClaimKit.Member, joinedOn: "2026-02-02");
        await ClaimKit.AddClaimAsync(ClaimKit.Code(1));
        var before = await ClaimKit.SnapshotAsync();
        var rows = await LinkKit.RowsAsync();

        var reply = await claims.AcceptAsync(ClaimKit.Member, ClaimKit.Code(1));

        Assert.That(reply.Body, Is.EqualTo("""{"state":"waiting"}"""), reply.Body);
        Assert.That(await ClaimKit.SnapshotAsync(), Is.EqualTo(before.Replace("platform.outbox=0", "platform.outbox=1", StringComparison.Ordinal)), "only the event is new");
        Assert.That(WithoutOutbox(await LinkKit.RowsAsync()), Is.EqualTo(WithoutOutbox(rows)));
        Assert.That(await ClaimKit.ClaimAsync(ClaimKit.Code(1)), Is.EqualTo($"waiting:{ClaimKit.Member}:true"));
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox", "event_type = 'classes.student_claim_waiting'"), Is.EqualTo(1));
        var payload = await TestDatabase.ScalarAsync<string>("select payload::text from platform.outbox where event_type = 'classes.student_claim_waiting'", TestDatabase.OwnerConnection);
        Assert.That(payload, Does.Not.Contain(ClaimKit.Code(1)));
    }

    // TC-CLAIM-R24-02
    [Test]
    public async Task More_than_500_conflicts_park_the_claim_too()
    {
        await TestDatabase.ExecuteAsync(
            "insert into classes.class_students (class_id, token_no, joined_on, status) "
            + $"select g, t, date '2026-01-01', 'A' from generate_series(917000, 917500) g, (values ({ClaimKit.Extra}), ({ClaimKit.Member})) v(t)");
        await ClaimKit.AddClaimAsync(ClaimKit.Code(1));

        var reply = await claims.AcceptAsync(ClaimKit.Member, ClaimKit.Code(1));

        Assert.That(reply.Body, Is.EqualTo("""{"state":"waiting"}"""), reply.Body);
    }

    // TC-CLAIM-R25-02 (O7: a waiting claim never expires)
    [Test]
    public async Task A_waiting_claim_past_its_time_is_still_waiting_for_its_member()
    {
        await ClaimKit.AddClaimAsync(ClaimKit.Code(1), "waiting", claimedBy: ClaimKit.Member, expires: ClaimKit.Start.AddDays(-1));
        var before = await ClaimKit.ClaimsTextAsync();

        var accept = await claims.AcceptAsync(ClaimKit.Member, ClaimKit.Code(1));
        var open = await claims.OpenAsync(ClaimKit.Member, ClaimKit.Code(1));
        var state = await claims.StateAsync(ClaimKit.Admin, ClaimKit.Extra);

        Assert.That(accept.Body, Is.EqualTo("""{"state":"waiting"}"""));
        Assert.That(open.Body, Is.EqualTo("""{"state":"waiting","extra":null}"""));
        Assert.That(state.Json!["state"]!.GetValue<string>(), Is.EqualTo("waiting"));
        Assert.That(await ClaimKit.ClaimsTextAsync(), Is.EqualTo(before));
    }

    public static IEnumerable<TestCaseData> Spent() =>
    [
        new TestCaseData("expired", "valid", 410, "This link has expired. Ask for a new one.").SetName("expired"),
        new TestCaseData("cancelled", "cancelled", 410, "This link was cancelled. Ask for a new one.").SetName("cancelled"),
        new TestCaseData("used", "used", 410, "This link has already been used").SetName("used"),
    ];

    // TC-CLAIM-R26-02
    [TestCaseSource(nameof(Spent))]
    public async Task A_claim_that_is_not_valid_answers_410_with_its_state_and_moves_nothing(string state, string status, int http, string detail)
    {
        await LinkKit.EnrolAsync(LinkKit.ClassA, ClaimKit.Extra);
        var expires = state == "expired" ? ClaimKit.Start.AddDays(-1) : ClaimKit.Start.AddDays(3);
        await ClaimKit.AddClaimAsync(ClaimKit.Code(1), status, claimedBy: status == "used" ? ClaimKit.Other : null, expires: expires);
        var before = await ClaimKit.SnapshotAsync();
        var claim = await ClaimKit.ClaimAsync(ClaimKit.Code(1));

        var reply = await claims.AcceptAsync(ClaimKit.Member, ClaimKit.Code(1));

        ClaimKit.AssertCoded(reply, (HttpStatusCode)http, detail, state);
        Assert.That(await ClaimKit.SnapshotAsync(), Is.EqualTo(before));
        Assert.That(await ClaimKit.ClaimAsync(ClaimKit.Code(1)), Is.EqualTo(claim));
    }

    // TC-CLAIM-X-05
    [Test]
    public async Task Every_claim_route_runs_on_a_pool_of_one_connection()
    {
        using var single = ClaimKit.Create(true, services => services.AddSingleton(ClaimKit.OnePooledConnection));
        await LinkKit.EnrolAsync(LinkKit.ClassA, ClaimKit.Extra);

        var share = await single.ShareAsync(ClaimKit.Admin, ClaimKit.Extra);
        var state = await single.StateAsync(ClaimKit.Admin, ClaimKit.Extra);
        var code = share.Json?["code"]?.GetValue<string>() ?? "none";
        var open = await single.OpenAsync(ClaimKit.Member, code);
        var accept = await single.AcceptAsync(ClaimKit.Member, code);

        Assert.That(share.Status, Is.EqualTo(HttpStatusCode.OK), share.Body);
        Assert.That(state.Status, Is.EqualTo(HttpStatusCode.OK), state.Body);
        Assert.That(open.Json!["state"]!.GetValue<string>(), Is.EqualTo("valid"), open.Body);
        Assert.That(accept.Body, Is.EqualTo("""{"state":"linked"}"""));
    }
}
