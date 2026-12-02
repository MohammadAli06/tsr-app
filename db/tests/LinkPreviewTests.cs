using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NUnit.Framework;
using Tsr.Shared.Api;

namespace Tsr.Db.Tests;

/// <summary>
/// Issue 169, part 3: GET /admin/extra-students/{token}/link/{member_token}, the preview of the extra-student link. It changes nothing, and each test that
/// reaches the check compares a row count of every table a link touches before and after. Synthetic people 9164xx (see <see cref="LinkKit"/>).
/// </summary>
public sealed class LinkPreviewTests
{
    private const string NotExtra = "This student is not an extra student";
    private const string Forbidden = "You do not have permission to do that";
    private const int Other = 916403;
    private const int Operator = 916410;

    private static readonly (string Name, string Sql)[] Blockers =
    [
        ("account_deletion_requests.token", "insert into identity.account_deletion_requests (token, status, requested_at) values (@T, 'completed', now())"),
        ("user_guardians.child_token", "insert into membership.user_guardians (parent_token, child_token, relationship, status, source, created_by) values (916490, @T, 'father', 'invited', 'link', 1)"),
        ("user_guardians.parent_token", "insert into membership.user_guardians (parent_token, child_token, relationship, status, source, created_by) values (@T, 916490, 'mother', 'invited', 'link', 1)"),
        ("student_interests.token", "insert into membership.student_interests (token, interest_id) values (@T, (select id from membership.interest_options order by id limit 1))"),
        ("class_registrations_languages.token", "insert into membership.class_registrations_languages (token, language) values (@T, 'English')"),
        ("students.token_no", "insert into membership.students (token_no) values (@T)"),
        ("class_access_rules.token", "insert into access.class_access_rules (token, gender, note, revoked_at) values (@T, 1, 'link test', now())"),
        ("user_permissions.user_id", "insert into access.user_permissions (user_id, permission, granted_at, revoked_at) values (@U, (select name from access.permissions order by name limit 1), now(), now())"),
        ("user_devices.token", "insert into notifications.user_devices (token, device_id, last_accessed_at, registered_at) values (@T, 'link-test-device', now(), now())"),
        ("member_event_settings.user_id", "insert into notifications.member_event_settings (user_id, class_id, event_key, muted, deleted_for_me, client_updated_at, server_updated_at, device_key) values (@U, 1, 'link-test', 0, 0, now(), now(), 'link-test-device')"),
        ("feedback.user_id", "insert into platform.feedback (user_id, client_id, message) values (@U, 'link-test-client', 'link test')"),
        ("quiz_registrations.userid", "insert into assessment.quiz_registrations (userid) values (@U)"),
        ("quiz_responses.userid", "insert into assessment.quiz_responses (userid) values (@U)"),
        ("teachers.token", "insert into classes.teachers (token, salman, abuzar, miqdad, ammar, bilal, comments, status, created_by) values (@T, 0, 0, 1, 0, 0, 'link test', 'I', 1)"),
        ("classes.teacher", "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by) values (916450, 'LK-T', 1, 'lk916450', 'Taught', 3, @T, 1, 'Offline', 'I', 1)"),
    ];

    private static readonly string[] PreviewKeys = ["member", "extra", "conflicts"];

    private static readonly string[] Kinds = ["membership", "attendance", "registration", "event", "quiz"];

    private static readonly string[] Labels = ["\"LK-A\"", "\"2026-03-03\"", "\"LK-A\"", "\"Event One\"", "\"Quiz One\""];

    private static readonly string?[] ClassCodes = ["\"LK-A\"", "\"LK-A\"", "\"LK-A\"", null, "\"LK-A\""];

    private static readonly string[] ExtraSides =
    [
        """{"status":"A","joinedOn":"2026-01-01","removedAt":null}""",
        """{"present":1,"recitation":2}""",
        """{"status":"Pending","createdAt":"2026-04-04 04:04:04"}""",
        """{"status":"A","completed":1}""",
        """{"answered":0,"correct":0,"submittedAt":"2026-12-01 10:00:00"}""",
    ];

    private static readonly string[] MemberSides =
    [
        """{"status":"A","joinedOn":"2026-02-02","removedAt":null}""",
        """{"present":0,"recitation":0}""",
        """{"status":"Accepted","createdAt":"2026-05-05 05:05:05"}""",
        """{"status":"A","completed":0}""",
        """{"answered":1,"correct":1,"submittedAt":null}""",
    ];

    private MembershipTestKit kit = null!;

    [SetUp]
    public async Task SeedAsync()
    {
        await LinkKit.SeedAsync();
        kit = new MembershipTestKit();
    }

    [TearDown]
    public void Stop() => kit.Dispose();

    private Task<MembershipTestKit.Reply> PreviewAsync(object extra, object member, int caller = LinkKit.Admin) =>
        kit.SendAsync(caller, HttpMethod.Get, LinkKit.Path(extra, member));

    private async Task AssertRefusedAsync(object extra, object member, HttpStatusCode status, string detail, string code)
    {
        var before = await LinkKit.SnapshotAsync();
        var reply = await PreviewAsync(extra, member);
        LinkKit.AssertCoded(reply, status, detail, code);
        Assert.That(await LinkKit.SnapshotAsync(), Is.EqualTo(before), "nothing changed");
    }

    private static Task<long> LoggedAsync() => MembershipTestKit.CountAsync("platform.admin_access_log");

    [Test]
    public async Task An_anonymous_preview_is_401_and_writes_nothing()
    {
        var reply = await kit.SendUnsignedAsync(HttpMethod.Get, LinkKit.Path(LinkKit.Extra, LinkKit.Member));

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Unauthorized), reply.Body);
        Assert.That(await LoggedAsync(), Is.EqualTo(0));
    }

    [Test]
    public async Task A_caller_without_the_permission_gets_the_plain_403_before_the_log()
    {
        await LinkKit.CallerAsync(Operator, 0);
        var before = await LinkKit.SnapshotAsync();

        var reply = await PreviewAsync(LinkKit.Extra, LinkKit.Member, Operator);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Forbidden), reply.Body);
        Assert.That(reply.Body, Is.EqualTo($$"""{"detail":"{{Forbidden}}"}"""));
        Assert.That(await LoggedAsync(), Is.EqualTo(0));
        Assert.That(kit.Service<MemberRateLimit>().TrackedMembers, Is.EqualTo(0));
        Assert.That(await LinkKit.SnapshotAsync(), Is.EqualTo(before));
    }

    // TC-LINK-R1-01: a coordinator with no live assigned class has an empty reach: they pass the gate, are logged and counted, then get PHP's answer for an operator whose reach covers nothing.
    [Test]
    public async Task A_coordinator_with_no_class_is_logged_counted_and_refused_as_forbidden()
    {
        await LinkKit.CallerAsync(Operator, 5);
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Extra);
        var before = await LinkKit.SnapshotAsync();

        var reply = await PreviewAsync(LinkKit.Extra, LinkKit.Member, Operator);

        LinkKit.AssertCoded(reply, HttpStatusCode.Forbidden, Forbidden, "forbidden");
        Assert.That(await MembershipTestKit.CountAsync("platform.admin_access_log", $"token = {Operator}"), Is.EqualTo(1));
        Assert.That(kit.Service<MemberRateLimit>().TrackedMembers, Is.EqualTo(1));
        Assert.That(await LinkKit.SnapshotAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task The_preview_answers_the_card_the_classes_and_no_conflicts_and_changes_nothing()
    {
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Extra);
        await LinkKit.EnrolAsync(LinkKit.ClassB, LinkKit.Extra, "I", removed: true);
        await LinkKit.EnrolAsync(LinkKit.ClassC, LinkKit.Member);
        var before = await LinkKit.SnapshotAsync();

        var reply = await PreviewAsync(LinkKit.Extra, LinkKit.Member);
        var card = await kit.SendAsync(LinkKit.Admin, HttpMethod.Get, $"/admin/members/{LinkKit.Member}");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(card.Status, Is.EqualTo(HttpStatusCode.OK), card.Body);
        Assert.That(reply.Json!["member"]!.ToJsonString(), Is.EqualTo(card.Json!.ToJsonString()));
        Assert.That(
            reply.Json["extra"]!.ToJsonString(),
            Is.EqualTo($$"""{"token":{{LinkKit.Extra}},"name":"Extra Student","classes":[{"id":{{LinkKit.ClassA}},"code":"LK-A","name":"Class LK-A","current":true},{"id":{{LinkKit.ClassB}},"code":"LK-B","name":"Class LK-B","current":false}]}"""));
        Assert.That(reply.Json["conflicts"]!.ToJsonString(), Is.EqualTo("[]"));
        Assert.That(KeysOf(reply.Body), Is.EqualTo(PreviewKeys));
        Assert.That(await LinkKit.SnapshotAsync(), Is.EqualTo(before));
    }

    private static string[] KeysOf(string body) => [.. System.Text.Json.Nodes.JsonNode.Parse(body)!.AsObject().Select(p => p.Key)];

    private static async Task<int> AddSessionAsync(int classId, string day) => await TestDatabase.ScalarAsync<int>(
        $"insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, created_by) values ({classId}, {LinkKit.Teacher}, date '{day}', 1, {LinkKit.Admin}) returning id",
        TestDatabase.OwnerConnection);

    private static async Task<int> AddQuizAsync(int id, string name, int classId)
    {
        await TestDatabase.ExecuteAsync(
            "insert into assessment.spot_quizzes (id, code, name, topic, class_id, published_at, created_by) "
            + $"values ({id}, 'LKQ{id}', '{name}', 'topic', {classId}, now(), 1); "
            + $"insert into assessment.spot_quiz_questions (id, spot_quiz_id, is_arabic, question, option1, option2, answer) values ({id}, {id}, false, 'q', 'a', 'b', 1)");
        return id;
    }

    [Test]
    public async Task Each_kind_conflicts_once_in_kind_order_with_its_label_and_sides()
    {
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Extra, joinedOn: "2026-01-01");
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Member, joinedOn: "2026-02-02");
        var session = await AddSessionAsync(LinkKit.ClassA, "2026-03-03");
        var event1 = await TestDatabase.ScalarAsync<int>(
            "insert into classes.class_events (name, start_date, end_date, registration_start_date, created_by) values ('Event One', now(), now(), now(), 1) returning id",
            TestDatabase.OwnerConnection);
        var quiz = await AddQuizAsync(916451, "Quiz One", LinkKit.ClassA);
        await TestDatabase.ExecuteAsync(
            "insert into classes.class_attendance (session_id, token, extra_student, present, recitation) values "
            + $"({session}, {LinkKit.Extra}, 0, 1, 2), ({session}, {LinkKit.Member}, 0, 0, 0); "
            + "insert into membership.class_registrations (token, for_classid, status, created_at) values "
            + $"({LinkKit.Extra}, {LinkKit.ClassA}, 'Pending', timestamptz '2026-04-04 04:04:04+00'), ({LinkKit.Member}, {LinkKit.ClassA}, 'Accepted', timestamptz '2026-05-05 05:05:05+00'); "
            + "insert into classes.class_events_registration (class_event_id, class_id, token, status, completed) values "
            + $"({event1}, {LinkKit.ClassA}, {LinkKit.Extra}, 'A', 1), ({event1}, {LinkKit.ClassA}, {LinkKit.Member}, 'A', 0); "
            + $"insert into assessment.spot_quiz_submissions (spot_quiz_id, token, created_at) values ({quiz}, {LinkKit.Extra}, timestamptz '2026-12-01 10:00:00+00'); "
            + "insert into assessment.spot_quiz_responses (spot_quiz_id, spot_quiz_question_id, token, response, correct_response, is_correct) "
            + $"values ({quiz}, {quiz}, {LinkKit.Member}, 'a', 'a', 1)");
        var before = await LinkKit.SnapshotAsync();

        var reply = await PreviewAsync(LinkKit.Extra, LinkKit.Member);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var conflicts = reply.Json!["conflicts"]!.AsArray();
        Assert.That(conflicts.Select(c => c!["kind"]!.GetValue<string>()), Is.EqualTo(Kinds));
        Assert.That(conflicts.Select(c => c!["itemId"]!.GetValue<int>()), Is.EqualTo(new[] { LinkKit.ClassA, session, LinkKit.ClassA, event1, quiz }));
        Assert.That(conflicts.Select(c => c!["label"]!.ToJsonString()), Is.EqualTo(Labels));
        Assert.That(conflicts.Select(c => c!["classCode"]?.ToJsonString()), Is.EqualTo(ClassCodes));
        Assert.That(conflicts.Select(c => c!["extra"]!.ToJsonString()), Is.EqualTo(ExtraSides));
        Assert.That(conflicts.Select(c => c!["member"]!.ToJsonString()), Is.EqualTo(MemberSides));
        Assert.That(await LinkKit.SnapshotAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task Rows_that_are_not_conflicts_are_not_listed()
    {
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Member);
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Member, joinedOn: "2026-02-02");
        var session = await AddSessionAsync(LinkKit.ClassA, "2026-03-03");
        var event1 = await TestDatabase.ScalarAsync<int>(
            "insert into classes.class_events (name, start_date, end_date, registration_start_date, created_by) values ('Event One', now(), now(), now(), 1) returning id",
            TestDatabase.OwnerConnection);
        await TestDatabase.ExecuteAsync(
            "insert into classes.class_attendance (session_id, token, extra_student, present, recitation) values "
            + $"({session}, {LinkKit.Member}, 0, 1, 0), ({session}, {LinkKit.Extra}, 1, 1, 0); "
            + "insert into classes.class_events_registration (class_event_id, class_id, token, status, deleted_at) values "
            + $"({event1}, {LinkKit.ClassA}, {LinkKit.Member}, 'A', null), ({event1}, {LinkKit.ClassA}, {LinkKit.Extra}, 'A', now())");

        var reply = await PreviewAsync(LinkKit.Extra, LinkKit.Member);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Json!["conflicts"]!.ToJsonString(), Is.EqualTo("[]"));
    }

    [Test]
    public async Task A_side_shows_its_latest_row_and_a_quiz_side_is_always_filled()
    {
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Extra, "I");
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Extra, "A");
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Member);
        var quiz = await AddQuizAsync(916451, "Quiz One", LinkKit.ClassA);
        await TestDatabase.ExecuteAsync(
            $"insert into assessment.spot_quiz_submissions (spot_quiz_id, token, created_at) values ({quiz}, {LinkKit.Extra}, timestamptz '2026-12-01 10:00:00+00'); "
            + "insert into assessment.spot_quiz_responses (spot_quiz_id, spot_quiz_question_id, token, response, correct_response, is_correct) "
            + $"values ({quiz}, {quiz}, {LinkKit.Member}, 'b', 'a', 0)");

        var reply = await PreviewAsync(LinkKit.Extra, LinkKit.Member);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var conflicts = reply.Json!["conflicts"]!.AsArray();
        Assert.That(conflicts[0]!["extra"]!["status"]!.GetValue<string>(), Is.EqualTo("A"));
        Assert.That(conflicts[1]!["extra"]!.ToJsonString(), Is.EqualTo("""{"answered":0,"correct":0,"submittedAt":"2026-12-01 10:00:00"}"""));
        Assert.That(conflicts[1]!["member"]!.ToJsonString(), Is.EqualTo("""{"answered":1,"correct":0,"submittedAt":null}"""));
    }

    [Test]
    public async Task A_sign_in_identity_of_white_space_is_no_identity()
    {
        await LinkKit.AddExtraAsync(916412, "Spaces", firebaseUid: "  \t");
        await LinkKit.AddExtraAsync(916413, "Real uid", firebaseUid: " x ");

        var spaces = await TestDatabase.ScalarAsync<bool>("select has_firebase_link from identity.v_users where token = 916412", TestDatabase.AppConnection);
        var preview = await PreviewAsync(916412, LinkKit.Member);
        var held = await PreviewAsync(916413, LinkKit.Member);

        Assert.That(spaces, Is.False);
        Assert.That(preview.Status, Is.EqualTo(HttpStatusCode.OK), preview.Body);
        LinkKit.AssertCoded(held, HttpStatusCode.NotFound, NotExtra, "not_extra_student");
    }

    [TestCase("unknown")]
    [TestCase("shared")]
    [TestCase("real email")]
    [TestCase("firebase")]
    [TestCase("signed in")]
    public async Task A_person_who_is_not_an_extra_student_is_404_not_extra_student(string kind)
    {
        var token = 916420;
        switch (kind)
        {
            case "shared":
                await LinkKit.AddExtraAsync(token, "Shared one");
                await LinkKit.AddExtraAsync(token, "Shared two");
                break;
            case "real email":
                await LinkKit.AddExtraAsync(token, "Emailed", email: "real916420@example.invalid");
                break;
            case "firebase":
                await LinkKit.AddExtraAsync(token, "Linked", firebaseUid: "uid-916420");
                break;
            case "signed in":
                await LinkKit.AddExtraAsync(token, "Signed", signedIn: true);
                break;
        }

        await AssertRefusedAsync(token, LinkKit.Member, HttpStatusCode.NotFound, NotExtra, "not_extra_student");
    }

    [TestCase("own", "same_student", 422, "The member must be a different person from the extra student")]
    [TestCase("0", "member_is_guest", 422, "That token belongs to a guest, who never finished registering")]
    [TestCase("abc", "member_is_guest", 422, "That token belongs to a guest, who never finished registering")]
    [TestCase("unknown", "member_not_found", 404, "No registered member has this token")]
    [TestCase("shared", "member_not_found", 404, "No registered member has this token")]
    [TestCase("alias", "member_not_found", 404, "No registered member has this token")]
    [TestCase("extra", "member_is_extra_student", 422, "That token belongs to another extra student, not a member")]
    public async Task Each_member_refusal_has_PHPs_status_code_and_text(string member, string code, int status, string detail)
    {
        switch (member)
        {
            case "shared":
                await LinkKit.AddMemberAsync(916430, "Shared one", "1");
                await LinkKit.AddExtraAsync(916430, "Shared two", email: "shared916430@example.invalid", firebaseUid: "uid-916430-two");
                break;
            case "alias":
                // A real member's users row also holds the old number, so only the alias check refuses it.
                await LinkKit.AddMemberAsync(916411, "Alias holder", "1");
                await TestDatabase.ExecuteAsync($"insert into identity.token_aliases (old_token, member_token, linked_by) values (916411, {LinkKit.Member}, {LinkKit.Admin})");
                break;
            case "extra":
                await LinkKit.AddExtraAsync(Other, "Another extra");
                break;
        }

        var path = member switch
        {
            "own" => LinkKit.Extra.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "unknown" => "916499999",
            "shared" => "916430",
            "alias" => "916411",
            "extra" => Other.ToString(System.Globalization.CultureInfo.InvariantCulture),
            _ => member,
        };

        await AssertRefusedAsync(LinkKit.Extra, path, (HttpStatusCode)status, detail, code);
    }

    public static IEnumerable<TestCaseData> BlockerCases() => Blockers.Select((b, i) => new TestCaseData(i).SetArgDisplayNames(b.Name));

    private static async Task AddBlockerAsync(int index, int token)
    {
        var userId = await TestDatabase.ScalarAsync<int>($"select id from identity.users where token = {token}", TestDatabase.OwnerConnection);
        await TestDatabase.ExecuteAsync(Blockers[index].Sql.Replace("@T", token.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("@U", userId.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal));
    }

    [TestCaseSource(nameof(BlockerCases))]
    public async Task Every_blocker_refuses_with_unmovable_records(int index)
    {
        await AddBlockerAsync(index, LinkKit.Extra);

        await AssertRefusedAsync(LinkKit.Extra, LinkKit.Member, HttpStatusCode.UnprocessableEntity, "This extra student has records that cannot be moved. Ask an admin.", "unmovable_records");
    }

    [Test]
    public void The_blocker_cases_are_the_thirteen_view_sources_and_the_two_teacher_keys() => Assert.That(Blockers, Has.Length.EqualTo(15));

    [TestCase("1", 2, true)]
    [TestCase("Male", 2, true)]
    [TestCase("2", 1, true)]
    [TestCase(null, 2, false)]
    [TestCase("1", 0, false)]
    public async Task A_class_of_the_other_gender_ever_attended_refuses(string? memberGender, int classGender, bool refused)
    {
        await LinkKit.AddClassAsync(916460, "LK-OG", classGender);
        await TestDatabase.ExecuteAsync($"update membership.member_profiles set gender = {MembershipTestKit.Quote(memberGender)} where user_id = (select id from identity.users where token = {LinkKit.Member})");
        await LinkKit.EnrolAsync(916460, LinkKit.Extra, "I", removed: true);

        var reply = await PreviewAsync(LinkKit.Extra, LinkKit.Member);

        if (refused)
        {
            LinkKit.AssertCoded(reply, HttpStatusCode.UnprocessableEntity, "The member and the extra student's classes are for different genders", "other_gender");
        }
        else
        {
            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        }
    }

    [Test]
    public async Task More_than_500_conflicts_refuse_and_500_do_not()
    {
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Extra);
        await TestDatabase.ExecuteAsync(
            "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, created_by) "
            + $"select {LinkKit.ClassA}, {LinkKit.Teacher}, date '2025-01-01' + g, 1, {LinkKit.Admin} from generate_series(1, 500) g; "
            + "insert into classes.class_attendance (session_id, token, extra_student, present, recitation) "
            + $"select id, t.token, 0, 1, 0 from classes.class_sessions cross join (values ({LinkKit.Extra}), ({LinkKit.Member})) t(token)");

        var five = await PreviewAsync(LinkKit.Extra, LinkKit.Member);
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Member);
        var over = await PreviewAsync(LinkKit.Extra, LinkKit.Member);

        Assert.That(five.Status, Is.EqualTo(HttpStatusCode.OK), five.Body);
        Assert.That(five.Json!["conflicts"]!.AsArray(), Has.Count.EqualTo(500));
        LinkKit.AssertCoded(over, HttpStatusCode.UnprocessableEntity, "There are too many conflicting records to choose between", "too_many_conflicts");
    }

    // Two failures at once: the first check in PHP's order is the answer.
    [TestCase("not extra and same number", "not_extra_student")]
    [TestCase("guest path and a blocker", "member_is_guest")]
    [TestCase("old number and a blocker", "member_not_found")]
    [TestCase("member is extra and a blocker", "member_is_extra_student")]
    [TestCase("blocker and other gender", "unmovable_records")]
    [TestCase("other gender and 501 conflicts", "other_gender")]
    public async Task The_first_failing_check_is_the_answer(string situation, string expected)
    {
        var member = LinkKit.Member.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var extra = LinkKit.Extra.ToString(System.Globalization.CultureInfo.InvariantCulture);
        switch (situation)
        {
            case "not extra and same number":
                await LinkKit.AddExtraAsync(916414, "Signed", signedIn: true);
                extra = member = "916414";
                break;
            case "guest path and a blocker":
                await AddBlockerAsync(5, LinkKit.Extra);
                member = "0";
                break;
            case "old number and a blocker":
                await TestDatabase.ExecuteAsync($"insert into identity.token_aliases (old_token, member_token, linked_by) values ({LinkKit.Member}, 916498, {LinkKit.Admin})");
                await AddBlockerAsync(5, LinkKit.Extra);
                break;
            case "member is extra and a blocker":
                await LinkKit.AddExtraAsync(Other, "Another extra");
                await AddBlockerAsync(5, LinkKit.Extra);
                member = Other.ToString(System.Globalization.CultureInfo.InvariantCulture);
                break;
            case "blocker and other gender":
                await AddBlockerAsync(5, LinkKit.Extra);
                await AddOtherGenderClassAsync();
                break;
            default:
                await AddOtherGenderClassAsync();
                await TestDatabase.ExecuteAsync(
                    "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, created_by) "
                    + $"select {LinkKit.ClassA}, {LinkKit.Teacher}, date '2025-01-01' + g, 1, {LinkKit.Admin} from generate_series(1, 501) g; "
                    + "insert into classes.class_attendance (session_id, token, extra_student, present, recitation) "
                    + $"select id, t.token, 0, 1, 0 from classes.class_sessions cross join (values ({LinkKit.Extra}), ({LinkKit.Member})) t(token)");
                break;
        }

        var reply = await PreviewAsync(extra, member);

        Assert.That(reply.Json!["code"]!.GetValue<string>(), Is.EqualTo(expected), reply.Body);
    }

    private static async Task AddOtherGenderClassAsync()
    {
        await LinkKit.AddClassAsync(916460, "LK-OG", 2);
        await LinkKit.EnrolAsync(916460, LinkKit.Extra, "I", removed: true);
    }

    [Test]
    public async Task Thirty_previews_an_hour_then_429_and_a_refused_preview_counts()
    {
        for (var i = 0; i < 29; i++)
        {
            Assert.That((await PreviewAsync(LinkKit.Extra, LinkKit.Member)).Status, Is.EqualTo(HttpStatusCode.OK));
        }

        var refused = await PreviewAsync(LinkKit.Extra, "916499999");
        var thirtyFirst = await PreviewAsync(LinkKit.Extra, LinkKit.Member);

        Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.NotFound), "the refused preview was the 30th and answered as usual");
        Assert.That(thirtyFirst.Status, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(thirtyFirst.Body, Is.EqualTo("""{"detail":"Too many lookups. Please wait a while and try again."}"""));
    }

    // TC-LINK-R3-01: the coordinator's reach and the preview need one connection at a time.
    [TestCase(1)]
    [TestCase(5)]
    public async Task The_preview_runs_on_a_pool_of_one(int role)
    {
        using var pooled = new MembershipTestKit(services => services.AddSingleton<NpgsqlDataSource>(OnePooledConnection));
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Extra);
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Member);
        await LinkKit.SetGenderAsync(LinkKit.Extra, "1");
        await LinkKit.CallerAsync(Operator, role);
        if (role == 5)
        {
            await LinkKit.SetCityAsync(LinkKit.ClassA, "LkCity");
            await LinkKit.AddCoordinatorRuleAsync(1, Operator, 1, "LkCity");
        }

        var reply = await pooled.SendAsync(Operator, HttpMethod.Get, LinkKit.Path(LinkKit.Extra, LinkKit.Member));

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Json!["conflicts"]!.AsArray(), Has.Count.EqualTo(1));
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
}
