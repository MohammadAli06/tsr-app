using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NUnit.Framework;
using Tsr.Identity.Api;
using Tsr.Shared.Api;

namespace Tsr.Db.Tests;

/// <summary>
/// Issue 169, part 4: POST /admin/extra-students/{token}/link/{member_token}, the move. Synthetic people 9164xx (see <see cref="LinkKit"/>): the extra student 916401, the member 916402, the operator 916400.
/// "Unchanged" means every row of every table the link touches that holds either person (by token or by user id), compared as text before and after.
/// </summary>
public sealed class LinkMoveTests
{
    private const string Forbidden = "You do not have permission to do that";
    private const string NotExtra = "This student is not an extra student";
    private const string Failed = "Nothing was changed";
    private const int Operator = 916410;
    private const int Member2 = 916403;
    private const int Quiz1 = 916451;
    private const int Quiz2 = 916452;

    private MembershipTestKit kit = null!;

    [SetUp]
    public async Task SeedAsync()
    {
        await LinkKit.SeedAsync();
        kit = new MembershipTestKit();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        kit.Dispose();
        await TestDatabase.ExecuteAsync(
            """
            drop trigger if exists fail_alias on identity.token_aliases;
            drop trigger if exists fail_outbox on platform.outbox;
            drop function if exists platform.fail_link();
            truncate identity.token_aliases;
            """);
    }

    private sealed record Pair(int Session1, int Session2, int Event1, int Event2);

    private Task<MembershipTestKit.Reply> LinkAsync(object extra, object member, string? json, int caller = LinkKit.Admin, MembershipTestKit? with = null) =>
        (with ?? kit).SendAsync(caller, HttpMethod.Post, LinkKit.Path(extra, member), json);

    private Task<MembershipTestKit.Reply> PreviewAsync(object extra, object member) =>
        kit.SendAsync(LinkKit.Admin, HttpMethod.Get, LinkKit.Path(extra, member));

    private static string Resolutions(params (string Kind, int Item, string Keep)[] items) =>
        "{\"resolutions\":[" + string.Join(",", items.Select(i => $"{{\"kind\":\"{i.Kind}\",\"itemId\":{i.Item},\"keep\":\"{i.Keep}\"}}")) + "]}";

    private static Task<int> IdOfAsync(string insert) => TestDatabase.ScalarAsync<int>(insert, TestDatabase.OwnerConnection);

    private static Task<int> AddSessionAsync(int classId, string day) => IdOfAsync(
        $"insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, created_by) values ({classId}, {LinkKit.Teacher}, date '{day}', 1, {LinkKit.Admin}) returning id");

    private static Task<int> AddEventAsync(string name) => IdOfAsync(
        $"insert into classes.class_events (name, start_date, end_date, registration_start_date, created_by) values ('{name}', now(), now(), now(), 1) returning id");

    private static async Task AddQuizAsync(int id)
    {
        await TestDatabase.ExecuteAsync(
            "insert into assessment.spot_quizzes (id, code, name, topic, class_id, published_at, created_by) "
            + $"values ({id}, 'LKQ{id}', 'Quiz {id}', 'topic', {LinkKit.ClassA}, now(), 1); "
            + $"insert into assessment.spot_quiz_questions (id, spot_quiz_id, is_arabic, question, option1, option2, answer) values ({id}, {id}, false, 'q', 'a', 'b', 1)");
    }

    /// <summary>One conflict of each kind and a row of every moved table that does not conflict, as the plan's TC-LINK-R7-01 describes.</summary>
    private static async Task<Pair> SeedFullPairAsync()
    {
        var (x, m) = (LinkKit.Extra, LinkKit.Member);
        await LinkKit.EnrolAsync(LinkKit.ClassA, x);
        await LinkKit.EnrolAsync(LinkKit.ClassA, m, joinedOn: "2026-02-02");
        await LinkKit.EnrolAsync(LinkKit.ClassB, x);
        await LinkKit.EnrolAsync(LinkKit.ClassC, x, "I", removed: true);
        var s1 = await AddSessionAsync(LinkKit.ClassA, "2026-03-03");
        var s2 = await AddSessionAsync(LinkKit.ClassA, "2026-03-04");
        var s3 = await AddSessionAsync(LinkKit.ClassA, "2026-03-05");
        var e1 = await AddEventAsync("Event One");
        var e2 = await AddEventAsync("Event Two");
        await AddQuizAsync(Quiz1);
        await AddQuizAsync(Quiz2);
        await TestDatabase.ExecuteAsync(
            "insert into classes.class_attendance (session_id, token, extra_student, name, present, recitation) values "
            + $"({s1}, {x}, 0, null, 1, 2), ({s1}, {m}, 0, null, 0, 0), ({s2}, {x}, 0, null, 1, 0), ({s3}, {x}, 1, 'Name List', 1, 0); "
            + "insert into membership.class_registrations (token, for_classid, status, created_at) values "
            + $"({x}, {LinkKit.ClassA}, 'Pending', timestamptz '2026-04-04 04:04:04+00'), ({m}, {LinkKit.ClassA}, 'Accepted', timestamptz '2026-05-05 05:05:05+00'), ({x}, {LinkKit.ClassB}, 'Pending', now()); "
            + "insert into classes.class_events_registration (class_event_id, class_id, token, status, completed, deleted_at) values "
            + $"({e1}, {LinkKit.ClassA}, {x}, 'A', 1, null), ({e1}, {LinkKit.ClassA}, {m}, 'A', 0, null), ({e1}, {LinkKit.ClassA}, {m}, 'A', 0, now()), ({e2}, {LinkKit.ClassA}, {x}, 'A', 0, now()); "
            + $"insert into assessment.spot_quiz_submissions (spot_quiz_id, token, created_at) values ({Quiz1}, {x}, now()), ({Quiz2}, {x}, now()); "
            + "insert into assessment.spot_quiz_responses (spot_quiz_id, spot_quiz_question_id, token, response, correct_response, is_correct) values "
            + $"({Quiz1}, {Quiz1}, {m}, 'a', 'a', 1), ({Quiz2}, {Quiz2}, {x}, 'a', 'a', 1); "
            + $"insert into classes.student_transfers (token_no, from_class_id, to_class_id, type, transferred_by) values ({x}, {LinkKit.ClassA}, {LinkKit.ClassB}, 'transfer', {LinkKit.Admin}); "
            + "insert into notifications.notifications (notification_id, title, body, target_audience_criteria, created_by) values (1, 't', 'b', '{}', 0), (2, 't2', 'b2', '{}', 0); "
            + $"insert into notifications.user_notifications (notification_id, user_token, is_read) values (1, {x}, 0), (2, {x}, 1), (1, {m}, 0)");
        var extraId = await TestDatabase.ScalarAsync<int>($"select id from identity.users where token = {x}", TestDatabase.OwnerConnection);
        await TestDatabase.ExecuteAsync($"insert into access.user_roles (user_id, roleid) values ({extraId}, 7)");
        return new Pair(s1, s2, e1, e2);
    }

    private static string FullResolutions(Pair p) => Resolutions(
        ("membership", LinkKit.ClassA, "member"), ("attendance", p.Session1, "member"), ("registration", LinkKit.ClassA, "extra"), ("event", p.Event1, "extra"), ("quiz", Quiz1, "member"));

    // Every row, as text, of every table the link reads or writes that holds either person: the comparison of "unchanged".
    private static async Task<string> RowsAsync()
    {
        var ids = $"(select id from identity.users where token in ({LinkKit.Extra}, {LinkKit.Member}))";
        var tokens = $"({LinkKit.Extra}, {LinkKit.Member})";
        (string Table, string Where)[] parts =
        [
            ("identity.users", $"token in {tokens}"), ("identity.token_aliases", $"old_token in {tokens} or member_token in {tokens}"),
            ("membership.member_profiles", $"user_id in {ids}"), ("access.user_roles", $"user_id in {ids}"),
            ("membership.class_registrations", $"token in {tokens}"), ("classes.class_students", $"token_no in {tokens}"),
            ("classes.class_attendance", $"token in {tokens}"), ("classes.class_events_registration", $"token in {tokens}"),
            ("classes.student_transfers", $"token_no in {tokens}"), ("assessment.spot_quiz_submissions", $"token in {tokens}"),
            ("assessment.spot_quiz_responses", $"token in {tokens}"), ("notifications.user_notifications", $"user_token in {tokens}"),
            ("classes.class_audit_log", "true"), ("platform.outbox", "event_type like 'classes.%'"),
        ];
        var text = new List<string>();
        foreach (var (table, where) in parts)
        {
            text.Add(table + ": " + await TestDatabase.ScalarAsync<string>(
                $"select coalesce(string_agg(t::text, ' | ' order by t::text), '') from {table} t where {where}", TestDatabase.OwnerConnection));
        }

        return string.Join("\n", text);
    }

    private static Task<long> CountAsync(string table, string where) => MembershipTestKit.CountAsync(table, where);

    private static string ClassIds(MembershipTestKit.Reply reply) => reply.Json!["classIds"]!.ToJsonString();

    // TC-LINK-R1-04
    [TestCase(false)]
    [TestCase(true)]
    public async Task The_link_refuses_callers_without_the_permission_before_reading_the_body(bool anonymous)
    {
        await LinkKit.CallerAsync(Operator, 0);
        var before = await RowsAsync();

        var reply = anonymous
            ? await kit.SendUnsignedAsync(HttpMethod.Post, LinkKit.Path(LinkKit.Extra, LinkKit.Member), "not json")
            : await LinkAsync(LinkKit.Extra, LinkKit.Member, "not json", Operator);

        Assert.That(reply.Status, Is.EqualTo(anonymous ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden), reply.Body);
        if (!anonymous)
        {
            Assert.That(reply.Body, Is.EqualTo($$"""{"detail":"{{Forbidden}}"}"""));
        }

        Assert.That(await CountAsync("platform.admin_access_log", "true"), Is.Zero);
        Assert.That(kit.Service<MemberRateLimit>().TrackedMembers, Is.Zero);
        Assert.That(await RowsAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task A_body_that_is_too_large_or_not_json_is_refused_as_every_route_does()
    {
        var notJson = await LinkAsync(LinkKit.Extra, LinkKit.Member, "not json");
        var large = await LinkAsync(LinkKit.Extra, LinkKit.Member, "{\"resolutions\":\"" + new string('x', RequestBodies.MaxBytes) + "\"}");

        Assert.That(notJson.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), notJson.Body);
        Assert.That(notJson.Body, Is.EqualTo("""{"detail":"Invalid JSON body"}"""));
        Assert.That(large.Status, Is.EqualTo(HttpStatusCode.RequestEntityTooLarge), large.Body);
        Assert.That(large.Body, Is.EqualTo("""{"detail":"Request body too large"}"""));
    }

    // TC-LINK-R1-05, TC-LINK-R1-01: an empty reach (a coordinator with no live assigned class) is refused as forbidden.
    [Test]
    public async Task A_coordinator_with_no_class_is_logged_counted_and_refused_as_forbidden_before_the_model_checks()
    {
        await LinkKit.CallerAsync(Operator, 5);
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Extra);
        var before = await RowsAsync();

        var reply = await LinkAsync(LinkKit.Extra, LinkKit.Member, Resolutions([.. Enumerable.Repeat(("quiz", 1, "member"), 501)]), Operator);

        LinkKit.AssertCoded(reply, HttpStatusCode.Forbidden, Forbidden, "forbidden");
        Assert.That(await CountAsync("platform.admin_access_log", $"token = {Operator}"), Is.EqualTo(1));
        Assert.That(kit.Service<MemberRateLimit>().TrackedMembers, Is.EqualTo(1));
        Assert.That(await RowsAsync(), Is.EqualTo(before));
    }

    // TC-LINK-R7-01, TC-LINK-R25-01: the same rows result whoever links (a super admin, a gents admin, a coordinator of class A).
    [TestCase(1)]
    [TestCase(3)]
    [TestCase(5)]
    public async Task A_link_keeps_the_chosen_side_and_moves_everything_else(int role)
    {
        var p = await SeedFullPairAsync();
        var (x, m) = (LinkKit.Extra, LinkKit.Member);
        await LinkKit.SetGenderAsync(x, "1");
        await LinkKit.CallerAsync(Operator, role);
        if (role == 5)
        {
            await LinkKit.SetCityAsync(LinkKit.ClassA, "LkCity");
            await LinkKit.AddCoordinatorRuleAsync(1, Operator, 1, "LkCity");
        }

        var reply = await LinkAsync(x, m, FullResolutions(p), Operator);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Body, Is.EqualTo($$"""{"linked":true,"memberToken":{{m}},"classIds":[{{LinkKit.ClassA}},{{LinkKit.ClassB}},{{LinkKit.ClassC}}]}"""));
        Assert.That(await CountAsync("classes.class_students", $"token_no = {m} and class_id = {LinkKit.ClassA} and joined_on = date '2026-02-02'"), Is.EqualTo(1), "membership: the member's row is kept");
        Assert.That(await CountAsync("classes.class_students", $"token_no = {m}"), Is.EqualTo(3), "A kept, B and the removed C moved");
        Assert.That(await CountAsync("classes.class_students", $"token_no = {x}"), Is.Zero);
        Assert.That(await CountAsync("classes.class_attendance", $"token = {m} and session_id = {p.Session1} and present = 0"), Is.EqualTo(1), "attendance: the member's row is kept");
        Assert.That(await CountAsync("classes.class_attendance", $"token = {m} and session_id = {p.Session2} and extra_student = 0 and present = 1"), Is.EqualTo(1), "attendance: a row without a clash moved");
        Assert.That(await CountAsync("classes.class_attendance", $"token = {x} and extra_student = 0"), Is.Zero);
        Assert.That(await CountAsync("membership.class_registrations", $"token = {m} and for_classid = {LinkKit.ClassA} and status = 'Pending'"), Is.EqualTo(1), "registration: the extra's row is kept");
        Assert.That(await CountAsync("membership.class_registrations", $"token = {m}"), Is.EqualTo(2));
        Assert.That(await CountAsync("membership.class_registrations", $"token = {x}"), Is.Zero);
        Assert.That(await CountAsync("classes.class_events_registration", $"token = {m} and class_event_id = {p.Event1} and deleted_at is null and completed = 1"), Is.EqualTo(1), "event: the extra's live row is kept");
        Assert.That(await CountAsync("classes.class_events_registration", $"token = {m} and class_event_id = {p.Event1} and deleted_at is not null"), Is.EqualTo(1), "event: the member's deleted row stays");
        Assert.That(await CountAsync("classes.class_events_registration", $"token = {m} and class_event_id = {p.Event1} and deleted_at is null and completed = 0"), Is.Zero, "event: the member's live row is gone");
        Assert.That(await CountAsync("classes.class_events_registration", $"token = {m} and class_event_id = {p.Event2} and deleted_at is not null"), Is.EqualTo(1), "event: a deleted row moves");
        Assert.That(await CountAsync("classes.class_events_registration", $"token = {x}"), Is.Zero);
        Assert.That(await CountAsync("assessment.spot_quiz_submissions", $"token = {m} and spot_quiz_id = {Quiz1}"), Is.Zero, "quiz: the extra's rows are gone");
        Assert.That(await CountAsync("assessment.spot_quiz_responses", $"token = {m} and spot_quiz_id = {Quiz1}"), Is.EqualTo(1), "quiz: the member's row is kept");
        Assert.That(await CountAsync("assessment.spot_quiz_submissions", $"token = {m} and spot_quiz_id = {Quiz2}"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.spot_quiz_responses", $"token = {m} and spot_quiz_id = {Quiz2}"), Is.EqualTo(1));
        Assert.That(await CountAsync("classes.student_transfers", $"token_no = {m}"), Is.EqualTo(1));
        Assert.That(await CountAsync("classes.student_transfers", $"token_no = {x}"), Is.Zero);
    }

    // TC-LINK-R7-01, the other side of each of the five kinds: the extra student's membership, attendance and quiz are kept; the member's registration and event are.
    [Test]
    public async Task A_link_keeps_the_other_side_of_each_conflict_when_so_chosen()
    {
        var p = await SeedFullPairAsync();
        var (x, m) = (LinkKit.Extra, LinkKit.Member);
        var flipped = Resolutions(
            ("membership", LinkKit.ClassA, "extra"), ("attendance", p.Session1, "extra"), ("registration", LinkKit.ClassA, "member"), ("event", p.Event1, "member"), ("quiz", Quiz1, "extra"));

        var reply = await LinkAsync(x, m, flipped);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(await CountAsync("classes.class_students", $"token_no = {m} and class_id = {LinkKit.ClassA} and joined_on = date '2026-01-01'"), Is.EqualTo(1), "membership: the extra's row is kept");
        Assert.That(await CountAsync("classes.class_students", $"token_no = {m}"), Is.EqualTo(3));
        Assert.That(await CountAsync("classes.class_attendance", $"token = {m} and session_id = {p.Session1} and extra_student = 0 and present = 1 and recitation = 2"), Is.EqualTo(1), "attendance: the extra's row is kept");
        Assert.That(await CountAsync("classes.class_attendance", $"token = {m} and session_id = {p.Session1} and extra_student = 0"), Is.EqualTo(1), "attendance: the member's row is gone");
        Assert.That(await CountAsync("membership.class_registrations", $"token = {m} and for_classid = {LinkKit.ClassA} and status = 'Accepted'"), Is.EqualTo(1), "registration: the member's row is kept");
        Assert.That(await CountAsync("membership.class_registrations", $"token = {m}"), Is.EqualTo(2), "registration: the extra's clashing row is gone, the other moved");
        Assert.That(await CountAsync("classes.class_events_registration", $"token = {m} and class_event_id = {p.Event1} and deleted_at is null and completed = 0"), Is.EqualTo(1), "event: the member's live row is kept");
        Assert.That(await CountAsync("classes.class_events_registration", $"token = {m} and class_event_id = {p.Event1} and deleted_at is null and completed = 1"), Is.Zero, "event: the extra's live row is gone");
        Assert.That(await CountAsync("assessment.spot_quiz_submissions", $"token = {m} and spot_quiz_id = {Quiz1}"), Is.EqualTo(1), "quiz: the extra's submission is kept");
        Assert.That(await CountAsync("assessment.spot_quiz_responses", $"token = {m} and spot_quiz_id = {Quiz1}"), Is.Zero, "quiz: the member's response is gone");
    }

    // TC-LINK-R8-01: a name-list row (extra_student = 1) holds a position in its token column, so a clash on its session never deletes or moves it, whichever side loses.
    [TestCase("member")]
    [TestCase("extra")]
    public async Task A_name_list_row_in_a_session_in_conflict_survives_the_link(string keep)
    {
        var p = await SeedFullPairAsync();
        var (x, m) = (LinkKit.Extra, LinkKit.Member);
        await TestDatabase.ExecuteAsync(
            "insert into classes.class_attendance (session_id, token, extra_student, name, present, recitation) values "
            + $"({p.Session1}, {x}, 1, 'Name List X', 1, 0), ({p.Session1}, {m}, 1, 'Name List M', 1, 0)");
        var nameList = await TestDatabase.ScalarAsync<string>(
            "select string_agg(t::text, ' | ' order by t::text) from classes.class_attendance t where extra_student = 1", TestDatabase.OwnerConnection);
        var resolutions = Resolutions(
            ("membership", LinkKit.ClassA, keep), ("attendance", p.Session1, keep), ("registration", LinkKit.ClassA, keep), ("event", p.Event1, keep), ("quiz", Quiz1, keep));

        var reply = await LinkAsync(x, m, resolutions);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(
            await TestDatabase.ScalarAsync<string>("select string_agg(t::text, ' | ' order by t::text) from classes.class_attendance t where extra_student = 1", TestDatabase.OwnerConnection),
            Is.EqualTo(nameList));
    }

    // The columns that hold a member number or a user id, read from the catalog by this repository's naming. The ones that name who ACTED (created_by, linked_by, ...) are not matched by the naming; identity.token_aliases keeps the retired number on purpose.
    // Columns that name who ACTED, not who the record is about: the link never rewrites them (a conductor, a notifier's teacher, the admin access log's caller).
    private static readonly string[] ActorColumns = ["classes.class_sessions.teacher", "notifications.notifier_sent_messages.teacher_token", "platform.admin_access_log.token", "platform.admin_access_log.user_id"];

    private static async Task<List<string>> MemberColumnsAsync()
    {
        var found = new List<string>();
        await using var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            select c.table_schema || '.' || c.table_name || '.' || c.column_name
            from information_schema.columns c join information_schema.tables t on t.table_schema = c.table_schema and t.table_name = c.table_name
            where t.table_type = 'BASE TABLE' and c.table_schema in ('identity', 'access', 'platform', 'membership', 'classes', 'assessment', 'notifications')
              and c.data_type in ('integer', 'bigint', 'smallint')
              and (c.column_name in ('token', 'token_no', 'user_id', 'userid', 'user_token', 'teacher') or c.column_name like '%\_token' or c.column_name like '%token%')
              and (c.table_schema || '.' || c.table_name) <> 'identity.token_aliases'
            order by 1
            """,
            connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            found.Add(reader.GetString(0));
        }

        return found;
    }

    // TC-LINK-R7-02 and TC-LINK-R8-01
    [Test]
    public async Task No_row_of_the_old_number_or_id_is_left_and_the_inbox_goes_and_name_list_rows_stay()
    {
        var p = await SeedFullPairAsync();
        var (x, m) = (LinkKit.Extra, LinkKit.Member);
        var extraId = await TestDatabase.ScalarAsync<int>($"select id from identity.users where token = {x}", TestDatabase.OwnerConnection);
        var nameList = await TestDatabase.ScalarAsync<string>($"select t::text from classes.class_attendance t where extra_student = 1", TestDatabase.OwnerConnection);

        var reply = await LinkAsync(x, m, FullResolutions(p));

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var columns = await MemberColumnsAsync();
        Assert.That(columns, Does.Contain("classes.class_students.token_no").And.Contain("membership.member_profiles.user_id").And.Contain("access.user_roles.user_id"), "the catalog search finds the known columns");
        foreach (var name in columns.Where(c => !ActorColumns.Contains(c)))
        {
            var column = name[(name.LastIndexOf('.') + 1)..];
            var table = name[..name.LastIndexOf('.')];
            var value = column is "user_id" or "userid" ? extraId : x;
            var filter = name == "classes.class_attendance.token" ? " and extra_student = 0" : string.Empty;
            Assert.That(await CountAsync(table, $"{column} = {value}{filter}"), Is.Zero, $"{name} still holds the retired number or id");
        }

        Assert.That(await CountAsync("identity.users", $"id = {extraId}"), Is.Zero, "identity.users.id");
        Assert.That(await CountAsync("notifications.user_notifications", $"user_token = {m}"), Is.EqualTo(1), "the member's own inbox stays");
        Assert.That(await TestDatabase.ScalarAsync<string>($"select t::text from classes.class_attendance t where extra_student = 1", TestDatabase.OwnerConnection), Is.EqualTo(nameList));
        Assert.That(await CountAsync("identity.token_aliases", $"old_token = {x}"), Is.EqualTo(1));
        Assert.That(await CountAsync("identity.users", $"token = {m}"), Is.EqualTo(1));
    }

    // TC-LINK-R9-02
    [TestCase("missing")]
    [TestCase("extra")]
    [TestCase("duplicate")]
    public async Task Choices_that_do_not_name_the_conflicts_answer_records_changed_with_the_preview(string wrong)
    {
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Extra);
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Member);
        await LinkKit.EnrolAsync(LinkKit.ClassB, LinkKit.Extra);
        await LinkKit.EnrolAsync(LinkKit.ClassB, LinkKit.Member);
        var a = ("membership", LinkKit.ClassA, "member");
        var b = ("membership", LinkKit.ClassB, "member");
        var body = wrong switch
        {
            "missing" => Resolutions(a),
            "extra" => Resolutions(a, b, ("quiz", 99, "member")),
            _ => Resolutions(a, b, b),
        };
        var preview = await PreviewAsync(LinkKit.Extra, LinkKit.Member);
        var before = await RowsAsync();

        var reply = await LinkAsync(LinkKit.Extra, LinkKit.Member, body);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Conflict), reply.Body);
        Assert.That(reply.Json!["detail"]!.GetValue<string>(), Is.EqualTo("The records changed. Check the new list and choose again."));
        Assert.That(reply.Json["code"]!.GetValue<string>(), Is.EqualTo("records_changed"));
        Assert.That(reply.Json["preview"]!.ToJsonString(), Is.EqualTo(preview.Json!.ToJsonString()));
        Assert.That(await RowsAsync(), Is.EqualTo(before));
    }

    // TC-LINK-R10-03
    [TestCase(501, "membership")]
    [TestCase(1, "foo")]
    public async Task Over_500_choices_or_an_unknown_kind_are_422_after_the_log_and_a_bad_shape_before_it(int count, string kind)
    {
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Extra);
        var before = await RowsAsync();

        var reply = await LinkAsync(LinkKit.Extra, LinkKit.Member, Resolutions([.. Enumerable.Repeat((kind, 1, "member"), count)]));

        LinkKit.AssertCoded(reply, HttpStatusCode.UnprocessableEntity, "resolutions must be a list of kind, itemId and keep", "invalid_resolutions");
        Assert.That(await CountAsync("platform.admin_access_log", "true"), Is.EqualTo(1));
        Assert.That(kit.Service<MemberRateLimit>().TrackedMembers, Is.EqualTo(1));
        Assert.That(await RowsAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task A_bad_shape_is_422_before_the_log_and_is_not_counted()
    {
        var before = await RowsAsync();

        var reply = await LinkAsync(LinkKit.Extra, LinkKit.Member, """{"resolutions":"x"}""");

        LinkKit.AssertCoded(reply, HttpStatusCode.UnprocessableEntity, "resolutions must be a list of kind, itemId and keep", "invalid_resolutions");
        Assert.That(await CountAsync("platform.admin_access_log", "true"), Is.Zero);
        Assert.That(kit.Service<MemberRateLimit>().TrackedMembers, Is.Zero);
        Assert.That(await RowsAsync(), Is.EqualTo(before));
    }

    // TC-LINK-R10-04
    [Test]
    public async Task More_than_500_conflicts_refuse_the_link()
    {
        await TestDatabase.ExecuteAsync(
            "insert into classes.class_students (class_id, token_no, joined_on, status) "
            + $"select g, t, date '2026-01-01', 'A' from generate_series(917000, 917500) g, (values ({LinkKit.Extra}), ({LinkKit.Member})) v(t)");
        var before = await RowsAsync();

        var reply = await LinkAsync(LinkKit.Extra, LinkKit.Member, Resolutions([.. Enumerable.Range(917000, 500).Select(i => ("membership", i, "member"))]));

        LinkKit.AssertCoded(reply, HttpStatusCode.UnprocessableEntity, "There are too many conflicting records to choose between", "too_many_conflicts");
        Assert.That(await RowsAsync(), Is.EqualTo(before));
    }

    // TC-LINK-R11-01
    [TestCase("lastlogin")]
    [TestCase("email")]
    [TestCase("firebase")]
    public async Task An_extra_student_who_became_real_is_409_not_extra_student(string change)
    {
        var preview = await PreviewAsync(LinkKit.Extra, LinkKit.Member);
        Assert.That(preview.Status, Is.EqualTo(HttpStatusCode.OK), preview.Body);
        var set = change switch
        {
            "lastlogin" => "lastlogin = now()",
            "email" => "email = 'real@example.invalid'",
            _ => "firebase_uid = 'uid-became-real'",
        };
        await TestDatabase.ExecuteAsync($"update identity.users set {set} where token = {LinkKit.Extra}");
        var before = await RowsAsync();

        var reply = await LinkAsync(LinkKit.Extra, LinkKit.Member, Resolutions());

        LinkKit.AssertCoded(reply, HttpStatusCode.Conflict, NotExtra, "not_extra_student");
        Assert.That(await RowsAsync(), Is.EqualTo(before));
    }

    public static IEnumerable<TestCaseData> Refusals() =>
    [
        new TestCaseData("916401", "916498", "", HttpStatusCode.NotFound, "No registered member has this token", "member_not_found").SetName("member_not_found"),
        new TestCaseData("916401", "916401", "", HttpStatusCode.UnprocessableEntity, "The member must be a different person from the extra student", "same_student").SetName("same_student"),
        new TestCaseData("916401", "0", "", HttpStatusCode.UnprocessableEntity, "That token belongs to a guest, who never finished registering", "member_is_guest").SetName("member_is_guest"),
        new TestCaseData("916401", "916404", "", HttpStatusCode.UnprocessableEntity, "That token belongs to another extra student, not a member", "member_is_extra_student").SetName("member_is_extra_student"),
        new TestCaseData("916401", "916402", "insert into membership.students (token_no) values (916401)", HttpStatusCode.UnprocessableEntity, "This extra student has records that cannot be moved. Ask an admin.", "unmovable_records").SetName("unmovable_records"),
        new TestCaseData("916401", "916402", "insert into classes.class_students (class_id, token_no, joined_on, status) values (916402, 916401, date '2026-01-01', 'A'); update classes.classes set gender = 2 where id = 916402", HttpStatusCode.UnprocessableEntity, "The member and the extra student's classes are for different genders", "other_gender").SetName("other_gender"),
        new TestCaseData("916499", "916402", "", HttpStatusCode.Conflict, NotExtra, "not_extra_student").SetName("not_extra_student"),
        new TestCaseData("916405", "916402", "", HttpStatusCode.Conflict, NotExtra, "not_extra_student").SetName("not_extra_student_unknown"),
    ];

    // TC-LINK-R2-04
    [TestCaseSource(nameof(Refusals))]
    public async Task The_link_answers_each_check_refusal_as_PHP(string extra, string member, string setup, HttpStatusCode status, string detail, string code)
    {
        await LinkKit.AddExtraAsync(916404, "Other Extra");
        if (setup.Length > 0)
        {
            await TestDatabase.ExecuteAsync(setup);
        }

        var before = await RowsAsync();

        var reply = await LinkAsync(extra, member, Resolutions());

        LinkKit.AssertCoded(reply, status, detail, code);
        Assert.That(await RowsAsync(), Is.EqualTo(before));
    }

    private static Task FailOn(string table, string when) => TestDatabase.ExecuteAsync(
        $"""
        create function platform.fail_link() returns trigger language plpgsql as $$ begin raise exception 'failure injected (test)'; end $$;
        create trigger {(table == "platform.outbox" ? "fail_outbox" : "fail_alias")} before insert on {table} for each row {when} execute function platform.fail_link();
        """);

    // TC-LINK-R13-01
    [TestCase("identity.token_aliases", "")]
    [TestCase("platform.outbox", "when (new.event_type = 'classes.student_linked')")]
    public async Task A_failure_at_the_last_command_leaves_both_people_as_they_were(string table, string when)
    {
        var p = await SeedFullPairAsync();
        await FailOn(table, when);
        var before = await RowsAsync();

        var reply = await LinkAsync(LinkKit.Extra, LinkKit.Member, FullResolutions(p));

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.InternalServerError), reply.Body);
        Assert.That(reply.Body, Is.EqualTo($$"""{"detail":"{{Failed}}"}"""));
        Assert.That(await RowsAsync(), Is.EqualTo(before), "both people and all their records are as they were");
        Assert.That(await CountAsync("identity.token_aliases", "true"), Is.Zero);
        Assert.That(await CountAsync("classes.class_audit_log", "true"), Is.Zero);
        Assert.That(await CountAsync("platform.outbox", "event_type = 'classes.student_linked'"), Is.Zero);
    }

    // TC-LINK-R13-03
    [Test]
    public async Task The_link_runs_on_a_pool_of_one()
    {
        using var single = new MembershipTestKit(services => services.AddSingleton(OnePooledConnection));
        var p = await SeedFullPairAsync();

        var reply = await LinkAsync(LinkKit.Extra, LinkKit.Member, FullResolutions(p), with: single);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
    }

    private static NpgsqlDataSource OnePooledConnection(IServiceProvider services)
    {
        var connection = new NpgsqlConnectionStringBuilder(services.GetRequiredService<DbSettings>().ConnectionString)
        {
            Pooling = true,
            MaxPoolSize = 1,
            Timeout = 5,
            CommandTimeout = 5,
        };
        return new NpgsqlSlimDataSourceBuilder(connection.ConnectionString).EnableArrays().EnableTransportSecurity().Build();
    }

    // TC-LINK-R14-01
    [Test]
    public async Task The_old_number_points_to_the_member_and_is_found_nowhere_else()
    {
        var reply = await LinkAsync(LinkKit.Extra, LinkKit.Member, Resolutions());
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);

        Assert.That(
            await TestDatabase.ScalarAsync<string>(
                $"select old_token || ',' || member_token || ',' || linked_by || ',' || (linked_at > now() - interval '1 minute') from identity.token_aliases where old_token = {LinkKit.Extra}",
                TestDatabase.OwnerConnection),
            Is.EqualTo($"{LinkKit.Extra},{LinkKit.Member},{LinkKit.Admin},true"));
        var found = await kit.SendAsync(LinkKit.Admin, HttpMethod.Get, $"/admin/members/{LinkKit.Extra}");
        Assert.That(found.Status, Is.EqualTo(HttpStatusCode.NotFound), found.Body);
        LinkKit.AssertCoded(await PreviewAsync(LinkKit.Extra, LinkKit.Member), HttpStatusCode.NotFound, NotExtra, "not_extra_student");

        await LinkKit.AddExtraAsync(916406, "Third Extra");
        await MembershipTestKit.AddMemberAsync(LinkKit.Extra, "Real Holder", "1");
        LinkKit.AssertCoded(await PreviewAsync(916406, LinkKit.Extra), HttpStatusCode.NotFound, "No registered member has this token", "member_not_found");
    }

    // TC-LINK-R14-02
    [Test]
    public async Task A_linked_highest_number_is_never_issued_again()
    {
        var highest = await TestDatabase.ScalarAsync<int>(
            "select greatest((select coalesce(max(token), 0) from identity.users), (select coalesce(max(old_token), 0) from identity.token_aliases))", TestDatabase.OwnerConnection);
        var top = highest + 1;
        await LinkKit.AddExtraAsync(top, "Highest Extra");

        var reply = await LinkAsync(top, LinkKit.Member, Resolutions());
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);

        await using var source = NpgsqlDataSource.Create(TestDatabase.AppConnection);
        int issued;
        await using (var tx = await source.BeginAsync(CancellationToken.None))
        {
            issued = await IdentityCommands.CreateMemberAsync(tx, TimeProvider.System, CancellationToken.None);
        }

        Assert.That(issued, Is.GreaterThan(top));
        Assert.That(await CountAsync("identity.users", $"token = {top}"), Is.Zero);
    }

    // TC-LINK-R15-01
    [Test]
    public async Task One_audit_row_per_class_ever_attended_and_one_event()
    {
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Extra);
        await LinkKit.EnrolAsync(LinkKit.ClassB, LinkKit.Extra, "I", removed: true);
        await TestDatabase.ExecuteAsync($"insert into classes.class_students (class_id, token_no, joined_on, status) values (null, {LinkKit.Extra}, date '2026-01-01', 'A')");

        var reply = await LinkAsync(LinkKit.Extra, LinkKit.Member, Resolutions());

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(ClassIds(reply), Is.EqualTo($"[{LinkKit.ClassA},{LinkKit.ClassB}]"));
        var audit = await TestDatabase.ScalarAsync<string>(
            "select string_agg(class_id || '/' || action || '/' || performed_by || '/' || details, ';' order by class_id) from classes.class_audit_log", TestDatabase.OwnerConnection);
        var tail = $"updated/{LinkKit.Admin}/" + "{\"change\":\"student_linked\",\"fromToken\":" + LinkKit.Extra + ",\"toToken\":" + LinkKit.Member + "}";
        Assert.That(audit, Is.EqualTo($"{LinkKit.ClassA}/{tail};{LinkKit.ClassB}/{tail}"));
        Assert.That(await CountAsync("platform.outbox", "event_type = 'classes.student_linked'"), Is.EqualTo(1));
        var payload = JsonNode.Parse(await TestDatabase.ScalarAsync<string>("select payload::text from platform.outbox where event_type = 'classes.student_linked'", TestDatabase.OwnerConnection))!;
        Assert.That(payload["fromToken"]!.GetValue<int>(), Is.EqualTo(LinkKit.Extra));
        Assert.That(payload["toToken"]!.GetValue<int>(), Is.EqualTo(LinkKit.Member));
        Assert.That(payload["classIds"]!.ToJsonString(), Is.EqualTo($"[{LinkKit.ClassA},{LinkKit.ClassB}]"));
        Assert.That(payload["linkedBy"]!.GetValue<int>(), Is.EqualTo(LinkKit.Admin));
    }

    // TC-LINK-R18-02
    [Test]
    public async Task Previews_and_links_share_thirty_an_hour()
    {
        for (var i = 0; i < 29; i++)
        {
            var preview = await PreviewAsync(LinkKit.Extra, LinkKit.Member);
            Assert.That(preview.Status, Is.EqualTo(HttpStatusCode.OK), preview.Body);
        }

        var linked = await LinkAsync(LinkKit.Extra, LinkKit.Member, Resolutions());
        Assert.That(linked.Status, Is.EqualTo(HttpStatusCode.OK), linked.Body);
        var after = await RowsAsync();

        var limited = await LinkAsync(LinkKit.Extra, LinkKit.Member, Resolutions());

        Assert.That(limited.Status, Is.EqualTo(HttpStatusCode.TooManyRequests), limited.Body);
        Assert.That(limited.Body, Is.EqualTo("""{"detail":"Too many lookups. Please wait a while and try again."}"""));
        Assert.That(await RowsAsync(), Is.EqualTo(after));
    }
}
