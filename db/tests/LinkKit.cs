using System.Globalization;
using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// What the extra-student link tests share (issue 169): synthetic people, classes and the "nothing changed" check. Synthetic members only: tokens and ids 9164xx.
/// An extra student is a person with a stand-in email, no sign-in identity and no sign-in.
/// </summary>
internal static class LinkKit
{
    public const int Admin = 916400;
    public const int Extra = 916401;
    public const int Member = 916402;
    public const int Teacher = 916499;
    public const int ClassA = 916401;
    public const int ClassB = 916402;
    public const int ClassC = 916403;

    // The tables a link reads or writes: every one is emptied before a test, so a count of the whole table is a count of the test's rows.
    private static readonly string[] Tables =
    [
        "identity.users", "identity.token_aliases", "membership.member_profiles", "membership.class_registrations", "access.user_roles",
        "classes.class_students", "classes.class_attendance", "classes.class_events_registration", "classes.student_transfers", "classes.student_claims",
        "assessment.spot_quiz_submissions", "assessment.spot_quiz_responses", "notifications.user_notifications", "platform.outbox",
    ];

    public static string Path(object extra, object member) => $"/admin/extra-students/{extra}/link/{member}";

    public static Task ResetAsync() => TestDatabase.ExecuteAsync(
        """
        truncate identity.users, identity.account_deletion_requests, identity.token_aliases, access.user_roles, membership.member_profiles,
          membership.class_registrations, membership.class_registrations_languages, membership.student_interests, membership.user_guardians,
          membership.students, access.class_access_rule_conditions, access.class_access_rules, access.user_permissions,
          notifications.user_devices, notifications.member_event_settings, platform.feedback, platform.admin_access_log, platform.outbox,
          assessment.quiz_registrations, assessment.quiz_responses, assessment.spot_quiz_responses, assessment.spot_quiz_submissions,
          assessment.spot_quiz_questions, assessment.spot_quizzes,
          classes.class_attendance, classes.class_sessions, classes.class_students, classes.class_events_registration, classes.class_events,
          classes.student_transfers, classes.student_claims, classes.class_audit_log, classes.teachers, classes.classes,
          notifications.user_notifications, notifications.notifications, assessment.quiz_state restart identity cascade
        """);

    /// <summary>The admin, a teacher, the lookups, three classes (A and B for gents, C for gents) and the two people of most tests: an extra student and a member.</summary>
    public static async Task SeedAsync()
    {
        await ResetAsync();
        var admin = await MembershipTestKit.AddMemberAsync(Admin, "Link Admin", "1");
        await MembershipTestKit.AddMemberAsync(Teacher, "Link Teacher", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({admin}, 1); "
            + "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (1, 'SM', 'SALMAN', 1), (3, 'MK', 'MIQDAD', 3) on conflict do nothing");
        await AddClassAsync(ClassA, "LK-A", 1);
        await AddClassAsync(ClassB, "LK-B", 1);
        await AddClassAsync(ClassC, "LK-C", 1);
        await AddExtraAsync(Extra, "Extra Student");
        await AddMemberAsync(Member, "Real Member", "1");
    }

    public static Task AddClassAsync(int id, string code, int gender, string status = "A", int teacher = Teacher) => TestDatabase.ExecuteAsync(
        "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by) values "
        + $"({id}, '{code}', 1, 'lk{id}', 'Class {code}', 3, {teacher}, {gender}, 'Offline', '{status}', {Admin})");

    /// <summary>A person who never signed in: stand-in email (or the one given), no Firebase identity (or the one given). Returns the user id.</summary>
    public static async Task<int> AddExtraAsync(int token, string name, string? email = null, string? firebaseUid = null, bool signedIn = false, string? gender = null)
    {
        var id = await TestDatabase.ScalarAsync<int>(
            "insert into identity.users (token, email, firebase_uid, lastlogin) values "
            + $"({token}, {MembershipTestKit.Quote(email ?? token.ToString(CultureInfo.InvariantCulture) + "@thestrongrope.com")}, {MembershipTestKit.Quote(firebaseUid)}, {(signedIn ? "now()" : "null")}) returning id",
            TestDatabase.OwnerConnection);
        await TestDatabase.ExecuteAsync($"insert into membership.member_profiles (user_id, name, gender) values ({id}, {MembershipTestKit.Quote(name)}, {MembershipTestKit.Quote(gender)})");
        return id;
    }

    /// <summary>A member with a card: a Firebase identity, a city, a mobile.</summary>
    public static async Task<int> AddMemberAsync(int token, string name, string? gender)
    {
        var id = await MembershipTestKit.AddMemberAsync(token, name, gender);
        await TestDatabase.ExecuteAsync($"update membership.member_profiles set city = 'Pune', country = 'India', mobile = '9164{token % 100:00}' where user_id = {id}");
        return id;
    }

    public static Task EnrolAsync(int classId, int token, string status = "A", string joinedOn = "2026-01-01", bool removed = false) => TestDatabase.ExecuteAsync(
        "insert into classes.class_students (class_id, token_no, joined_on, status, removed_at) values "
        + $"({classId}, {token}, date '{joinedOn}', '{status}', {(removed ? "timestamptz '2026-06-01 00:00:00+00'" : "null")})");

    /// <summary>Row counts of every table a link touches, to compare before and after a refused or failed request.</summary>
    public static async Task<string> SnapshotAsync()
    {
        var counts = new List<string>();
        foreach (var table in Tables)
        {
            counts.Add(table + "=" + (await MembershipTestKit.CountAsync(table)).ToString(CultureInfo.InvariantCulture));
        }

        return string.Join(", ", counts);
    }

    // Every row, as text, of every table the link reads or writes that holds either person (the extra student 916401 and the member 916402), and the class audit rows and the classes' events: the comparison of "unchanged".
    public static async Task<string> RowsAsync()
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

    public static async Task<int> CallerAsync(int token, int role)
    {
        var id = await MembershipTestKit.AddMemberAsync(token, "Link Caller " + token, "1");
        if (role > 0)
        {
            await TestDatabase.ExecuteAsync($"insert into access.user_roles (user_id, roleid) values ({id}, {role})");
        }

        return id;
    }

    /// <summary>Sets the profile gender of the person holding the token (null clears it).</summary>
    public static Task SetGenderAsync(int token, string? gender) => TestDatabase.ExecuteAsync(
        $"update membership.member_profiles set gender = {MembershipTestKit.Quote(gender)} where user_id = (select id from identity.users where token = {token})");

    /// <summary>A class coordinator's rule (issue 170): it reaches the active classes of the city (set on a class with <see cref="SetCityAsync"/>).</summary>
    public static Task AddCoordinatorRuleAsync(int ruleId, int token, int gender, string city) => TestDatabase.ExecuteAsync(
        $"insert into access.class_access_rules (id, token, gender, note) values ({ruleId}, {token}, {gender}, 'link coordinator'); "
        + $"insert into access.class_access_rule_conditions (rule_id, field, negate, value) values ({ruleId}, 'city', false, {MembershipTestKit.Quote(city)})");

    public static Task SetCityAsync(int classId, string city) => TestDatabase.ExecuteAsync(
        $"update classes.classes set city = {MembershipTestKit.Quote(city)} where id = {classId}");

    public static void AssertCoded(MembershipTestKit.Reply reply, HttpStatusCode status, string detail, string code)
    {
        Assert.That(reply.Status, Is.EqualTo(status), reply.Body);
        Assert.That(reply.Body, Is.EqualTo($$"""{"detail":"{{detail}}","code":"{{code}}"}"""));
    }
}
