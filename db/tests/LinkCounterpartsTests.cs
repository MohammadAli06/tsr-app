using Npgsql;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// Issue 169, part 2: the five PHP tables the extra-student link checks or moves, and the views it reads (a blocker view in each of six
/// owners, the quiz takings and the quiz name). Synthetic members only: tokens and ids 9162xx and quizzes 9163xx.
/// </summary>
public sealed class LinkCounterpartsTests
{
    // The member's token and users.id differ on purpose, so a view that reports a source under the wrong key is caught.
    private const int Member = 916201;

    private const int MemberUserId = 916211;

    private const int OtherMember = 916290;

    private static readonly string[] IdentityYes = ["YES"];

    private static readonly string[] IdColumn = ["id"];

    private static readonly string[] TakingTimes = ["916301|2026-12-01 10:00:00", "916302|", "916303|2026-12-01 11:00:00"];

    private static readonly string[] TakingRows = ["916301|2|1", "916302|1|1", "916303|0|0"];

    private static readonly string[] QuizName = ["Link quiz"];

    private static readonly string[] NameColumn = ["name"];

    private static readonly string[] BlockerViews =
    [
        "identity.v_link_blockers", "membership.v_link_blockers", "access.v_link_blockers",
        "notifications.v_link_blockers", "platform.v_link_blockers", "assessment.v_link_blockers",
    ];

    // PHP's columns in order: name|type|nullable|default. A varchar or char is citext, a datetime is timestamptz, current_timestamp() is now().
    private static readonly string[] ClassEventColumns =
    [
        "id|integer|NO|", "name|citext|NO|", "start_date|timestamp with time zone|NO|", "end_date|timestamp with time zone|NO|",
        "registration_start_date|timestamp with time zone|NO|", "registration_end_date|timestamp with time zone|YES|",
        "disallowed_levels|citext|YES|", "total|integer|YES|", "created_at|timestamp with time zone|NO|now()", "created_by|integer|YES|",
        "modified_at|timestamp with time zone|YES|", "modified_by|integer|YES|", "deleted_at|timestamp with time zone|YES|", "deleted_by|integer|YES|",
    ];

    private static readonly string[] ClassEventRegistrationColumns =
    [
        "id|integer|NO|", "class_event_id|integer|NO|", "class_id|integer|NO|", "token|integer|YES|", "name|citext|YES|",
        "status|citext|NO|'A'::citext", "completed|integer|YES|", "completion_details|citext|YES|",
        "created_at|timestamp with time zone|NO|now()", "created_by|integer|YES|", "modified_at|timestamp with time zone|YES|",
        "modified_by|integer|YES|", "deleted_at|timestamp with time zone|YES|", "deleted_by|integer|YES|",
    ];

    private static readonly string[] StudentColumns =
    [
        "id|integer|NO|", "token_no|integer|NO|", "joined_on|date|YES|", "reviewed_by|integer|YES|", "created_at|timestamp with time zone|NO|now()",
    ];

    private static readonly string[] QuizRegistrationColumns =
    [
        "id|integer|NO|", "campaignid|integer|YES|", "userid|integer|YES|", "registration_date|timestamp with time zone|YES|",
        "response_date|timestamp with time zone|YES|", "score|integer|YES|0",
    ];

    private static readonly string[] QuizResponseColumns =
    [
        "id|integer|NO|", "quizid|integer|YES|", "userid|integer|YES|", "questionid|integer|YES|", "answer|integer|YES|", "score|integer|YES|",
    ];

    public static IEnumerable<TestCaseData> Tables()
    {
        yield return new TestCaseData("classes", "class_events", ClassEventColumns);
        yield return new TestCaseData("classes", "class_events_registration", ClassEventRegistrationColumns);
        yield return new TestCaseData("membership", "students", StudentColumns);
        yield return new TestCaseData("assessment", "quiz_registrations", QuizRegistrationColumns);
        yield return new TestCaseData("assessment", "quiz_responses", QuizResponseColumns);
    }

    /// <summary>One record that makes PHP refuse with unmovable_records: its view, the source it reports, and the insert. Every state counts (decision D3).</summary>
    public sealed record Blocker(string View, string Source, string Insert)
    {
        /// <summary>PHP's UNMOVABLE_BY_TOKEN keys the row by member token; UNMOVABLE_BY_ID by users.id.</summary>
        public bool ByToken => !Source.Contains("user_id") && !Source.Contains("userid");
    }

    private static readonly Blocker[] Blockers =
    [
        // A closed (completed) deletion request still blocks.
        new("identity.v_link_blockers", "account_deletion_requests.token",
            $"insert into identity.account_deletion_requests (token, status, requested_at) values ({Member}, 'completed', now())"),
        // An invited (not accepted) guardian link still blocks, on either side.
        new("membership.v_link_blockers", "user_guardians.child_token",
            $"insert into membership.user_guardians (parent_token, child_token, relationship, status, source, created_by) values ({OtherMember}, {Member}, 'father', 'invited', 'link', 1)"),
        new("membership.v_link_blockers", "user_guardians.parent_token",
            $"insert into membership.user_guardians (parent_token, child_token, relationship, status, source, created_by) values ({Member}, {OtherMember}, 'mother', 'invited', 'link', 1)"),
        new("membership.v_link_blockers", "student_interests.token",
            $"insert into membership.student_interests (token, interest_id) values ({Member}, (select id from membership.interest_options order by id limit 1))"),
        new("membership.v_link_blockers", "class_registrations_languages.token",
            $"insert into membership.class_registrations_languages (token, language) values ({Member}, 'English')"),
        new("membership.v_link_blockers", "students.token_no",
            $"insert into membership.students (token_no) values ({Member})"),
        new("access.v_link_blockers", "class_access_rules.token",
            $"insert into access.class_access_rules (token, gender, note, revoked_at) values ({Member}, 1, 'link test', now())"),
        // A revoked named grant still blocks.
        new("access.v_link_blockers", "user_permissions.user_id",
            $"insert into access.user_permissions (user_id, permission, granted_at, revoked_at) values ({MemberUserId}, (select name from access.permissions order by name limit 1), now(), now())"),
        new("notifications.v_link_blockers", "user_devices.token",
            $"insert into notifications.user_devices (token, device_id, last_accessed_at, registered_at) values ({Member}, 'link-test-device', now(), now())"),
        new("notifications.v_link_blockers", "member_event_settings.user_id",
            $"insert into notifications.member_event_settings (user_id, class_id, event_key, muted, deleted_for_me, client_updated_at, server_updated_at, device_key) values ({MemberUserId}, 1, 'link-test', 0, 0, now(), now(), 'link-test-device')"),
        new("platform.v_link_blockers", "feedback.user_id",
            $"insert into platform.feedback (user_id, client_id, message) values ({MemberUserId}, 'link-test-client', 'link test')"),
        new("assessment.v_link_blockers", "quiz_registrations.userid",
            $"insert into assessment.quiz_registrations (userid) values ({MemberUserId})"),
        new("assessment.v_link_blockers", "quiz_responses.userid",
            $"insert into assessment.quiz_responses (userid) values ({MemberUserId})"),
    ];

    public static IEnumerable<TestCaseData> BlockerCases() =>
        Blockers.Select(b => new TestCaseData(b).SetArgDisplayNames(b.Source));

    [SetUp]
    [TearDown]
    public Task CleanAsync() => TestDatabase.ExecuteAsync(
        $"""
        delete from identity.account_deletion_requests where token in ({Member}, 916202);
        delete from classes.class_events_registration where created_by = {Member};
        delete from classes.class_events where created_by = {Member};
        delete from membership.user_guardians where {Member} in (parent_token, child_token);
        delete from membership.student_interests where token = {Member};
        delete from membership.class_registrations_languages where token = {Member};
        delete from membership.students where token_no = {Member};
        delete from access.class_access_rules where token = {Member};
        delete from access.user_permissions where user_id = {MemberUserId};
        delete from notifications.user_devices where token = {Member};
        delete from notifications.member_event_settings where user_id = {MemberUserId};
        delete from platform.feedback where user_id = {MemberUserId};
        delete from assessment.quiz_registrations where userid = {MemberUserId};
        delete from assessment.quiz_responses where userid = {MemberUserId};
        delete from assessment.spot_quiz_responses where spot_quiz_id between 916301 and 916303;
        delete from assessment.spot_quiz_submissions where spot_quiz_id between 916301 and 916303;
        delete from assessment.spot_quiz_questions where spot_quiz_id between 916301 and 916303;
        delete from assessment.spot_quizzes where id between 916301 and 916303;
        """);

    [TestCaseSource(nameof(Tables))]
    public async Task The_five_counterparts_have_PHPs_columns_in_order(string schema, string table, string[] expected)
    {
        var actual = await ColumnAsync(
            "select column_name || '|' || case when data_type = 'USER-DEFINED' then udt_name else data_type end || '|' || is_nullable || '|' || coalesce(column_default, '') "
            + $"from information_schema.columns where table_schema = '{schema}' and table_name = '{table}' order by ordinal_position");

        Assert.That(actual, Is.EqualTo(expected));
    }

    [TestCaseSource(nameof(Tables))]
    public async Task Each_counterpart_has_an_identity_primary_key_called_id_and_no_other_index(string schema, string table, string[] expected)
    {
        Assert.That(expected, Is.Not.Empty);
        var identity = await ColumnAsync(
            $"select is_identity from information_schema.columns where table_schema = '{schema}' and table_name = '{table}' and column_name = 'id'");
        var indexes = await ColumnAsync(
            $"select indexdef from pg_indexes where schemaname = '{schema}' and tablename = '{table}' order by indexname");

        Assert.That(identity, Is.EqualTo(IdentityYes));
        Assert.That(indexes, Has.Count.EqualTo(1));

        var primaryKey = await ColumnAsync(
            "select kcu.column_name::text from information_schema.table_constraints tc "
            + "join information_schema.key_column_usage kcu on kcu.constraint_schema = tc.constraint_schema and kcu.constraint_name = tc.constraint_name "
            + $"where tc.table_schema = '{schema}' and tc.table_name = '{table}' and tc.constraint_type = 'PRIMARY KEY' order by kcu.ordinal_position");
        Assert.That(primaryKey, Is.EqualTo(IdColumn));
    }

    public static IEnumerable<TestCaseData> Limits()
    {
        yield return new TestCaseData("class_events", "name", 255);
        yield return new TestCaseData("class_events", "disallowed_levels", 100);
        yield return new TestCaseData("class_events_registration", "name", 255);
        yield return new TestCaseData("class_events_registration", "completion_details", 3000);
        yield return new TestCaseData("class_events_registration", "status", 1);
    }

    [TestCaseSource(nameof(Limits))]
    public async Task A_limited_column_takes_PHPs_limit_and_refuses_one_more(string table, string column, int limit)
    {
        await TestDatabase.ExecuteAsync(LimitInsert(table, column, limit));

        var refused = await Assert.ThrowsAsync<PostgresException>(() => TestDatabase.ExecuteAsync(LimitInsert(table, column, limit + 1)));
        Assert.That(refused!.SqlState, Is.EqualTo(PostgresErrorCodes.CheckViolation));
        Assert.That(
            await TestDatabase.ScalarAsync<long>($"select count(*) from classes.{table} where created_by = {Member}", TestDatabase.OwnerConnection),
            Is.EqualTo(1));
    }

    // One row of the table with every required column filled and the one limited column set to a value of the given length.
    private static string LimitInsert(string table, string column, int length)
    {
        var value = $"repeat('x', {length})";
        if (table == "class_events")
        {
            var name = column == "name" ? value : "'limit test'";
            var levels = column == "disallowed_levels" ? value : "null";
            return $"insert into classes.class_events (name, start_date, end_date, registration_start_date, disallowed_levels, created_by) values ({name}, now(), now(), now(), {levels}, {Member})";
        }

        var registrationName = column == "name" ? value : "null";
        var details = column == "completion_details" ? value : "null";
        var status = column == "status" ? value : "'A'";
        return $"insert into classes.class_events_registration (class_event_id, class_id, name, status, completion_details, created_by) values (1, 1, {registrationName}, {status}, {details}, {Member})";
    }

    [TestCaseSource(nameof(BlockerCases))]
    public async Task Each_blocker_is_listed_under_its_own_key_only(Blocker blocker)
    {
        await TestDatabase.ExecuteAsync(blocker.Insert);
        var own = blocker.ByToken ? $"token = {Member}" : $"user_id = {MemberUserId}";
        var other = blocker.ByToken ? $"user_id = {Member} or token = {MemberUserId}" : $"token = {MemberUserId} or user_id = {Member}";

        var found = await ColumnAsync($"select source::text from {blocker.View} where {own}", TestDatabase.AppConnection);
        var misfiled = await ColumnAsync($"select source::text from {blocker.View} where {other}", TestDatabase.AppConnection);
        var keys = await ColumnAsync(
            $"select coalesce(token::text, 'null') || '|' || coalesce(user_id::text, 'null') from {blocker.View} where source = '{blocker.Source}' and (token = {Member} or user_id = {MemberUserId})",
            TestDatabase.AppConnection);

        Assert.That(found, Is.EqualTo(new List<string> { blocker.Source }));
        Assert.That(misfiled, Is.Empty);
        Assert.That(keys, Is.EqualTo(new List<string> { blocker.ByToken ? $"{Member}|null" : $"null|{MemberUserId}" }));
    }

    [Test]
    public async Task A_member_with_every_blocker_has_exactly_the_rows_and_one_with_none_has_no_row_in_any_of_the_six_views()
    {
        foreach (var blocker in Blockers)
        {
            await TestDatabase.ExecuteAsync(blocker.Insert);
        }

        foreach (var view in BlockerViews)
        {
            var expected = Blockers.Count(b => b.View == view);
            var held = await TestDatabase.ScalarAsync<long>(
                $"select count(*) from {view} where token = {Member} or user_id = {MemberUserId}", TestDatabase.AppConnection);
            var none = await TestDatabase.ScalarAsync<long>(
                "select count(*) from " + view + " where token in (916202, 916212) or user_id in (916202, 916212)", TestDatabase.AppConnection);

            Assert.That(expected, Is.GreaterThan(0), view);
            Assert.That(held, Is.EqualTo(expected), view);
            Assert.That(none, Is.EqualTo(0), view);
        }
    }

    [Test]
    public async Task Quiz_takings_list_each_quiz_once_with_answered_correct_and_the_last_submission()
    {
        await InsertQuizzesAsync();

        var rows = await ColumnAsync(
            "select quiz_id::text || '|' || answered::text || '|' || correct::text "
            + "from assessment.v_quiz_takings where token = 916203 order by quiz_id",
            TestDatabase.AppConnection);
        var times = await ColumnAsync(
            "select quiz_id::text || '|' || coalesce(to_char(submitted_at at time zone 'UTC', 'YYYY-MM-DD HH24:MI:SS'), '') "
            + "from assessment.v_quiz_takings where token = 916203 order by quiz_id",
            TestDatabase.AppConnection);

        Assert.That(rows, Is.EqualTo(TakingRows));
        Assert.That(times, Is.EqualTo(TakingTimes));
    }

    [Test]
    public async Task The_quizzes_view_carries_the_quiz_name_last()
    {
        await InsertQuizzesAsync();

        var name = await ColumnAsync("select name::text from assessment.v_quizzes where quiz_id = 916301", TestDatabase.AppConnection);
        var last = await ColumnAsync(
            "select column_name::text from information_schema.columns where table_schema = 'assessment' and table_name = 'v_quizzes' order by ordinal_position desc limit 1");

        Assert.That(name, Is.EqualTo(QuizName));
        Assert.That(last, Is.EqualTo(NameColumn));
    }

    private static Task InsertQuizzesAsync() => TestDatabase.ExecuteAsync(
        """
        insert into assessment.spot_quizzes (id, code, language_id, level_id, name, class_id, restrict_to_class, published_at, published_by, created_by, created_at)
        values (916301, 'LINKQ916301', 1, 3, 'Link quiz', 916301, 1, now(), 900301, 900301, now()),
               (916302, 'LINKQ916302', 1, 3, 'Link quiz two', 916301, 1, now(), 900301, 900301, now()),
               (916303, 'LINKQ916303', 1, 3, 'Link quiz three', 916301, 1, now(), 900301, 900301, now());
        insert into assessment.spot_quiz_questions (id, spot_quiz_id, is_arabic, question, option1, option2, answer)
        values (9163011, 916301, false, 'q1', 'a', 'b', 1), (9163012, 916301, false, 'q2', 'a', 'b', 1), (9163021, 916302, false, 'q1', 'a', 'b', 1);
        insert into assessment.spot_quiz_submissions (id, spot_quiz_id, token, created_at)
        values (916301, 916301, 916203, timestamptz '2026-12-01 10:00:00+00'), (916303, 916303, 916203, timestamptz '2026-12-01 11:00:00+00'),
               -- Quiz 916301 was taken three times: the last is 10:00, the first is 08:00, the highest id is 09:00.
               (916302, 916301, 916203, timestamptz '2026-12-01 08:00:00+00'), (916304, 916301, 916203, timestamptz '2026-12-01 09:00:00+00');
        insert into assessment.spot_quiz_responses (id, spot_quiz_id, spot_quiz_question_id, token, response, correct_response, is_correct, created_at)
        values (9163011, 916301, 9163011, 916203, 'a', 'a', 1, now()), (9163012, 916301, 9163012, 916203, 'b', 'a', 0, now()),
               (9163021, 916302, 9163021, 916203, 'a', 'a', 1, now());
        """);

    private static Task<List<string>> ColumnAsync(string sql) => ColumnAsync(sql, TestDatabase.OwnerConnection);

    private static async Task<List<string>> ColumnAsync(string sql, string connectionString)
    {
        var values = new List<string>();
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }
}
