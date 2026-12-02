using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// The feedback review routes (GET /admin/feedback, POST /admin/feedback/{id}/handle and /unhandle) against a real database, through the API as the limited role: the audit row, the hourly limits,
/// the 500 answers and the log lines, which Hurl cannot see. Members are synthetic (tokens 928001 and up).
/// </summary>
public sealed class FeedbackReviewTests
{
    private const int Admin = 928001;
    private const int Named = 928002;
    private const int Plain = 928003;
    private const int Sender = 928004;
    private const string Throttled = "Too many requests. Please wait a while and try again.";
    private const string Failed = "Something went wrong. Try again.";

    private readonly CaptureProvider logs = new();
    private MembershipTestKit kit = null!;
    private int adminId;
    private int namedId;

    private sealed record Line(string Category, LogLevel Level, string Message, string? ExceptionType);

    private sealed class CaptureProvider : ILoggerProvider
    {
        public ConcurrentQueue<Line> Lines { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CaptureLogger(categoryName, Lines);

        public void Dispose()
        {
        }
    }

    private sealed class CaptureLogger(string category, ConcurrentQueue<Line> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            lines.Enqueue(new Line(category, logLevel, formatter(state, exception), exception?.GetType().Name));
    }

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit(services => services.AddSingleton<ILoggerProvider>(logs));

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        logs.Lines.Clear();
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate platform.feedback, platform.admin_access_log restart identity");
        adminId = await MembershipTestKit.AddMemberAsync(Admin, "Review Admin", "1");
        namedId = await MembershipTestKit.AddMemberAsync(Named, "Review Named", "1");
        await MembershipTestKit.AddMemberAsync(Plain, "Review Plain", "1");
        await MembershipTestKit.AddMemberAsync(Sender, "Zorvath Sender", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({adminId}, 1); "
            + $"insert into access.user_permissions (user_id, permission, reason) values ({namedId}, 'feedback:review:all', 'feedback review test')");
    }

    private static Task AddFeedbackAsync(int id, int? senderToken, string created, string? handled = null, string text = "zorvath feedback", int? handledByToken = null)
    {
        var user = senderToken is null ? "null" : $"(select id from identity.users where token = {senderToken})";
        var handledAt = handled is null ? "null" : $"timestamptz '{handled}+00'";
        var handledBy = handled is null ? "null" : $"(select id from identity.users where token = {handledByToken ?? Admin})";
        return TestDatabase.ExecuteAsync(
            "insert into platform.feedback (id, user_id, client_id, message, created_at, handled_at, handled_by) "
            + $"values ({id}, {user}, 'client-{id}', '{text.Replace("'", "''", StringComparison.Ordinal)}', timestamptz '{created}+00', {handledAt}, {handledBy})");
    }

    private static Task<long> AuditRowsAsync(int token, string where = "true") =>
        MembershipTestKit.CountAsync("platform.admin_access_log", $"token = {token} and {where}");

    private bool Logged(LogLevel level, string startsWith) =>
        logs.Lines.Any(l => l.Level == level && l.Message.StartsWith(startsWith, StringComparison.Ordinal));

    [Test]
    public async Task A_caller_without_feedback_review_changes_nothing_and_leaves_no_audit_row()
    {
        await AddFeedbackAsync(1, Sender, "2026-01-05 10:00:00");
        await TestDatabase.ExecuteAsync($"insert into access.user_roles (user_id, roleid) select id, 3 from identity.users where token = {Plain}");

        var handle = await kit.SendAsync(Plain, HttpMethod.Post, "/admin/feedback/1/handle");
        var list = await kit.SendAsync(Plain, HttpMethod.Get, "/admin/feedback");

        Assert.That(handle.Status, Is.EqualTo(HttpStatusCode.Forbidden), handle.Body);
        Assert.That(handle.Detail, Is.EqualTo("You do not have permission to do that"));
        Assert.That(list.Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await TestDatabase.ScalarAsync<long>("select count(*) from platform.feedback where handled_at is not null", TestDatabase.OwnerConnection), Is.EqualTo(0));
        Assert.That(await AuditRowsAsync(Plain), Is.EqualTo(0));
    }

    [Test]
    public async Task The_list_carries_each_field_with_html_decoded_text_and_the_sender()
    {
        await AddFeedbackAsync(11, Sender, "2026-01-06 10:00:00", text: "zorvath &amp; more");
        await AddFeedbackAsync(12, Sender, "2026-01-02 10:00:00", handled: "2026-01-12 10:00:00");

        var reply = await kit.SendAsync(Admin, HttpMethod.Get, "/admin/feedback");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var items = reply.Json!["items"]!.AsArray();
        Assert.That(items, Has.Count.EqualTo(2));
        Assert.That(items[0]!.AsObject().Select(p => p.Key), Is.EqualTo(["id", "text", "createdAt", "isHandled", "handledAt", "handledBy", "sender"]));
        Assert.That(items[0]!["id"]!.GetValue<int>(), Is.EqualTo(11));
        Assert.That(items[0]!["text"]!.GetValue<string>(), Is.EqualTo("zorvath & more"));
        Assert.That(items[0]!["createdAt"]!.GetValue<string>(), Is.EqualTo("2026-01-06T10:00:00"));
        Assert.That(items[0]!["isHandled"]!.GetValue<bool>(), Is.False);
        Assert.That(items[0]!["handledAt"], Is.Null);
        Assert.That(items[0]!["handledBy"], Is.Null);
        Assert.That(items[0]!["sender"]!["name"]!.GetValue<string>(), Is.EqualTo("Zorvath Sender"));
        Assert.That(items[0]!["sender"]!["token"]!.GetValue<int>(), Is.EqualTo(Sender));
        Assert.That(items[1]!["handledAt"]!.GetValue<string>(), Is.EqualTo("2026-01-12T10:00:00"));
        Assert.That(items[1]!["handledBy"]!.GetValue<int>(), Is.EqualTo(adminId));
        Assert.That(reply.Json["counts"]!["unhandled"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(reply.Json["counts"]!["handled"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(reply.Json["page"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(reply.Json["pageSize"]!.GetValue<int>(), Is.EqualTo(50));
    }

    [Test]
    public async Task Unhandled_items_come_first_newest_first_then_handled_items_newest_handled_first()
    {
        await AddFeedbackAsync(21, Sender, "2026-01-05 10:00:00");
        await AddFeedbackAsync(22, Sender, "2026-01-06 10:00:00");
        await AddFeedbackAsync(23, Sender, "2026-01-01 10:00:00", handled: "2026-01-10 10:00:00");
        await AddFeedbackAsync(24, Sender, "2026-01-02 10:00:00", handled: "2026-01-12 10:00:00");
        await AddFeedbackAsync(25, Sender, "2026-01-09 10:00:00", handled: "2026-01-11 10:00:00");

        var reply = await kit.SendAsync(Admin, HttpMethod.Get, "/admin/feedback");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Json!["items"]!.AsArray().Select(i => i!["id"]!.GetValue<int>()), Is.EqualTo([22, 21, 24, 25, 23]));
    }

    [Test]
    public async Task Equal_times_are_ordered_by_id_newest_first()
    {
        await AddFeedbackAsync(31, Sender, "2026-01-05 10:00:00");
        await AddFeedbackAsync(33, Sender, "2026-01-05 10:00:00");
        await AddFeedbackAsync(32, Sender, "2026-01-05 10:00:00");

        var reply = await kit.SendAsync(Admin, HttpMethod.Get, "/admin/feedback");

        Assert.That(reply.Json!["items"]!.AsArray().Select(i => i!["id"]!.GetValue<int>()), Is.EqualTo([33, 32, 31]));
    }

    [Test]
    public async Task A_missing_sender_a_blank_name_and_a_completed_deletion_all_read_as_a_former_member()
    {
        await TestDatabase.ExecuteAsync(
            $"insert into identity.users (token, email, firebase_uid) values (928005, 'm928005@example.invalid', 'uid-928005'), (928006, 'm928006@example.invalid', 'uid-928006'); "
            + "insert into membership.member_profiles (user_id, name, gender) select id, case token when 928005 then 'Deleted But Named' else '   ' end, '1' from identity.users where token in (928005, 928006); "
            + "insert into identity.account_deletion_requests (token, status, source, contact_name, contact_email, requested_at, completed_at) values (928005, 'completed', 'app', 'Deleted But Named', 'dl.928005@example.invalid', now(), now())");
        await AddFeedbackAsync(41, null, "2026-01-04 10:00:00");
        await AddFeedbackAsync(42, 928005, "2026-01-03 10:00:00");
        await AddFeedbackAsync(43, 928006, "2026-01-02 10:00:00");

        var reply = await kit.SendAsync(Admin, HttpMethod.Get, "/admin/feedback");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Json!["items"]!.AsArray(), Has.Count.EqualTo(3), reply.Body);
        foreach (var item in reply.Json!["items"]!.AsArray())
        {
            Assert.That(item!["sender"]!["name"]!.GetValue<string>(), Is.EqualTo("Former member"), item["id"]!.ToString());
            Assert.That(item["sender"]!["token"], Is.Null);
        }
    }

    [Test]
    public async Task Paging_and_counts_cover_the_whole_queue()
    {
        await AddFeedbackAsync(51, Sender, "2026-01-05 10:00:00");
        await AddFeedbackAsync(52, Sender, "2026-01-06 10:00:00");
        await AddFeedbackAsync(53, Sender, "2026-01-07 10:00:00", handled: "2026-01-10 10:00:00");

        var second = await kit.SendAsync(Admin, HttpMethod.Get, "/admin/feedback?page=2&pageSize=2");
        var beyond = await kit.SendAsync(Admin, HttpMethod.Get, "/admin/feedback?page=99999999999999999999");
        var clamped = await kit.SendAsync(Admin, HttpMethod.Get, "/admin/feedback?page=-1&pageSize=abc");

        Assert.That(second.Json!["items"]!.AsArray().Select(i => i!["id"]!.GetValue<int>()), Is.EqualTo([53]));
        Assert.That(second.Json["counts"]!["unhandled"]!.GetValue<int>(), Is.EqualTo(2));
        Assert.That(second.Json["counts"]!["handled"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(second.Json["page"]!.GetValue<int>(), Is.EqualTo(2));
        Assert.That(second.Json["pageSize"]!.GetValue<int>(), Is.EqualTo(2));
        Assert.That(beyond.Status, Is.EqualTo(HttpStatusCode.OK), beyond.Body);
        Assert.That(beyond.Json!["items"]!.AsArray(), Is.Empty);
        Assert.That(clamped.Json!["pageSize"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(clamped.Json["page"]!.GetValue<int>(), Is.EqualTo(1));
    }

    [Test]
    public async Task The_list_allows_120_calls_an_hour_per_reviewer()
    {
        // Its own API, so its own limiter: the user ids restart at 1 in every test, and the limiter is kept per user id.
        using var own = new MembershipTestKit();

        for (var call = 1; call <= 120; call++)
        {
            Assert.That((await own.SendAsync(Admin, HttpMethod.Get, "/admin/feedback")).Status, Is.EqualTo(HttpStatusCode.OK), "call " + call);
        }

        var refused = await own.SendAsync(Admin, HttpMethod.Get, "/admin/feedback");
        var mark = await own.SendAsync(Admin, HttpMethod.Post, "/admin/feedback/99999999/handle");

        Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(refused.Detail, Is.EqualTo(Throttled));
        Assert.That(mark.Status, Is.EqualTo(HttpStatusCode.NotFound), "the mark bucket is separate");
    }

    [Test]
    public async Task A_list_that_cannot_be_read_answers_500()
    {
        await TestDatabase.ExecuteAsync("alter table platform.feedback rename to feedback_renamed");
        try
        {
            var reply = await kit.SendAsync(Admin, HttpMethod.Get, "/admin/feedback");

            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.InternalServerError), reply.Body);
            Assert.That(reply.Detail, Is.EqualTo(Failed));
            Assert.That(logs.Lines.Any(l => l.Level == LogLevel.Error && l.Message.StartsWith("feedback.list_failed", StringComparison.Ordinal) && l.ExceptionType is not null), Is.True);
        }
        finally
        {
            await TestDatabase.ExecuteAsync("alter table platform.feedback_renamed rename to feedback");
        }
    }

    [Test]
    public async Task A_super_admins_list_writes_an_audit_row_and_a_named_reviewer_leaves_none()
    {
        var byAdmin = await kit.SendAsync(Admin, HttpMethod.Get, "/admin/feedback");
        var byNamed = await kit.SendAsync(Named, HttpMethod.Get, "/admin/feedback");

        Assert.That(byAdmin.Status, Is.EqualTo(HttpStatusCode.OK), byAdmin.Body);
        Assert.That(byNamed.Status, Is.EqualTo(HttpStatusCode.OK), byNamed.Body);
        Assert.That(await AuditRowsAsync(Admin, "page = '/admin/feedback' and method = 'GET'"), Is.EqualTo(1));
        Assert.That(await AuditRowsAsync(Named), Is.EqualTo(0), "role 0 is not privileged");
    }

    [Test]
    public async Task The_list_needs_a_sign_in()
    {
        var reply = await kit.SendUnsignedAsync(HttpMethod.Get, "/admin/feedback");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    private static async Task<string?> HandledStateAsync(int id) =>
        (await TestDatabase.RowAsync($"select coalesce(handled_at::text, 'null') || '/' || coalesce(handled_by::text, 'null') as state from platform.feedback where id = {id}"))!["state"];

    [Test]
    public async Task Handling_stores_the_time_and_the_reviewers_user_id()
    {
        await AddFeedbackAsync(61, Sender, "2026-01-05 10:00:00");
        var before = DateTimeOffset.UtcNow.AddSeconds(-1);

        var reply = await kit.SendAsync(Admin, HttpMethod.Post, "/admin/feedback/61/handle");

        var after = DateTimeOffset.UtcNow.AddSeconds(1);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var row = await TestDatabase.RowAsync("select handled_by::text as by, extract(epoch from handled_at)::text as at from platform.feedback where id = 61");
        Assert.That(row!["by"], Is.EqualTo(adminId.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        var handledAt = DateTimeOffset.FromUnixTimeMilliseconds((long)(double.Parse(row["at"]!, System.Globalization.CultureInfo.InvariantCulture) * 1000));
        Assert.That(handledAt, Is.InRange(before, after));
        var item = reply.Json!["item"]!;
        Assert.That(item["isHandled"]!.GetValue<bool>(), Is.True);
        Assert.That(item["handledBy"]!.GetValue<int>(), Is.EqualTo(adminId));
        Assert.That(item["handledAt"]!.GetValue<string>(), Does.Match(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d$"));
        Assert.That(item.AsObject().ContainsKey("handledByName"), Is.False);
    }

    [Test]
    public async Task Unhandling_clears_the_time_and_the_reviewer()
    {
        await AddFeedbackAsync(62, Sender, "2026-01-05 10:00:00", handled: "2026-01-12 10:00:00");

        var reply = await kit.SendAsync(Named, HttpMethod.Post, "/admin/feedback/62/unhandle");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Json!["item"]!["isHandled"]!.GetValue<bool>(), Is.False);
        Assert.That(reply.Json["item"]!["handledAt"], Is.Null);
        Assert.That(reply.Json["item"]!["handledBy"], Is.Null);
        Assert.That(await HandledStateAsync(62), Is.EqualTo("null/null"));
    }

    [Test]
    public async Task A_repeated_mark_changes_nothing_and_logs_nothing()
    {
        await AddFeedbackAsync(63, Sender, "2026-01-05 10:00:00");
        await kit.SendAsync(Admin, HttpMethod.Post, "/admin/feedback/63/handle");
        var first = await HandledStateAsync(63);
        logs.Lines.Clear();

        var again = await kit.SendAsync(Named, HttpMethod.Post, "/admin/feedback/63/handle");
        var unhandledAlready = await kit.SendAsync(Admin, HttpMethod.Post, "/admin/feedback/63/unhandle");
        var unhandledTwice = await kit.SendAsync(Admin, HttpMethod.Post, "/admin/feedback/63/unhandle");

        Assert.That(again.Status, Is.EqualTo(HttpStatusCode.OK), again.Body);
        Assert.That(again.Json!["item"]!["handledBy"]!.GetValue<int>(), Is.EqualTo(adminId), "still the first reviewer");
        Assert.That(first, Does.EndWith("/" + adminId));
        Assert.That(unhandledAlready.Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(unhandledTwice.Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(unhandledTwice.Json!["item"]!["isHandled"]!.GetValue<bool>(), Is.False);
        Assert.That(logs.Lines.Count(l => l.Message.StartsWith("feedback.handled", StringComparison.Ordinal)), Is.EqualTo(0), "the repeat of handle logs nothing");
        Assert.That(logs.Lines.Count(l => l.Message.StartsWith("feedback.unhandled", StringComparison.Ordinal)), Is.EqualTo(1), "only the first unhandle logs");
    }

    [Test]
    public async Task A_first_handle_logs_one_line_with_the_item_and_the_reviewer()
    {
        await AddFeedbackAsync(64, Sender, "2026-01-05 10:00:00", text: "zorvath secret words");

        await kit.SendAsync(Admin, HttpMethod.Post, "/admin/feedback/64/handle");

        var handled = logs.Lines.Where(l => l.Message.StartsWith("feedback.handled", StringComparison.Ordinal)).ToList();
        Assert.That(handled, Has.Count.EqualTo(1));
        Assert.That(handled[0].Level, Is.EqualTo(LogLevel.Information));
        Assert.That(handled[0].Message, Is.EqualTo($"feedback.handled 64 {adminId}"));
    }

    [Test]
    public async Task Marks_log_the_item_the_reviewer_and_the_previous_handler()
    {
        await AddFeedbackAsync(65, Sender, "2026-01-05 10:00:00", handled: "2026-01-12 10:00:00", text: "zorvath secret words", handledByToken: Admin);

        await kit.SendAsync(Named, HttpMethod.Post, "/admin/feedback/65/unhandle");

        var lines = logs.Lines.Where(l => l.Message.StartsWith("feedback.unhandled", StringComparison.Ordinal)).ToList();
        Assert.That(lines, Has.Count.EqualTo(1));
        Assert.That(lines[0].Level, Is.EqualTo(LogLevel.Information));
        Assert.That(lines[0].Message, Is.EqualTo($"feedback.unhandled 65 {namedId} {adminId} 2026-01-12T10:00:00Z"));
        Assert.That(logs.Lines.Any(l => l.Message.Contains("secret", StringComparison.Ordinal)), Is.False, "no log line holds the message text");
    }

    [Test]
    public async Task A_super_admins_marks_each_write_an_audit_row_and_a_named_reviewer_leaves_none()
    {
        await AddFeedbackAsync(66, Sender, "2026-01-05 10:00:00");

        await kit.SendAsync(Admin, HttpMethod.Post, "/admin/feedback/66/handle");
        await kit.SendAsync(Named, HttpMethod.Post, "/admin/feedback/66/unhandle");

        Assert.That(await AuditRowsAsync(Admin, "page = '/admin/feedback/66/handle' and method = 'POST'"), Is.EqualTo(1));
        Assert.That(await AuditRowsAsync(Named), Is.EqualTo(0), "role 0 is not privileged");
    }

    [Test]
    public async Task A_malformed_id_records_nothing_and_a_missing_one_records_only_the_audit_row()
    {
        await AddFeedbackAsync(67, Sender, "2026-01-05 10:00:00");

        var malformed = await kit.SendAsync(Admin, HttpMethod.Post, "/admin/feedback/abc/handle");
        var zero = await kit.SendAsync(Admin, HttpMethod.Post, "/admin/feedback/0/unhandle");
        var missing = await kit.SendAsync(Admin, HttpMethod.Post, "/admin/feedback/99999999/handle");

        Assert.That(malformed.Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(malformed.Detail, Is.EqualTo("Feedback item not found"));
        Assert.That(zero.Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(missing.Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(missing.Detail, Is.EqualTo("Feedback item not found"));
        Assert.That(await AuditRowsAsync(Admin), Is.EqualTo(1));
        Assert.That(await AuditRowsAsync(Admin, "page = '/admin/feedback/99999999/handle'"), Is.EqualTo(1));
        Assert.That(await HandledStateAsync(67), Is.EqualTo("null/null"));
    }

    [Test]
    public async Task A_missing_id_uses_up_one_of_the_120_marks_and_a_malformed_one_uses_none()
    {
        using var own = new MembershipTestKit();

        for (var call = 1; call <= 120; call++)
        {
            Assert.That((await own.SendAsync(Admin, HttpMethod.Post, "/admin/feedback/abc/handle")).Status, Is.EqualTo(HttpStatusCode.NotFound), "malformed " + call);
        }

        for (var call = 1; call <= 120; call++)
        {
            Assert.That((await own.SendAsync(Admin, HttpMethod.Post, "/admin/feedback/99999999/handle")).Status, Is.EqualTo(HttpStatusCode.NotFound), "missing " + call);
        }

        var refused = await own.SendAsync(Admin, HttpMethod.Post, "/admin/feedback/99999999/handle");
        var malformed = await own.SendAsync(Admin, HttpMethod.Post, "/admin/feedback/abc/handle");

        Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(refused.Detail, Is.EqualTo(Throttled));
        Assert.That(malformed.Status, Is.EqualTo(HttpStatusCode.NotFound), "a malformed id is refused before the limit");
        Assert.That(await AuditRowsAsync(Admin, "page = '/admin/feedback/abc/handle'"), Is.EqualTo(0));
        Assert.That(await AuditRowsAsync(Admin, "page = '/admin/feedback/99999999/handle'"), Is.EqualTo(121), "the audit row comes before the limit");
    }

    [Test]
    public async Task Marks_allow_120_calls_an_hour_across_handle_and_unhandle()
    {
        using var own = new MembershipTestKit();
        await AddFeedbackAsync(68, Sender, "2026-01-05 10:00:00");

        for (var call = 1; call <= 120; call++)
        {
            var path = call % 2 == 1 ? "/admin/feedback/68/handle" : "/admin/feedback/68/unhandle";
            Assert.That((await own.SendAsync(Admin, HttpMethod.Post, path)).Status, Is.EqualTo(HttpStatusCode.OK), "call " + call);
        }

        var refused = await own.SendAsync(Admin, HttpMethod.Post, "/admin/feedback/68/handle");

        Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(refused.Detail, Is.EqualTo(Throttled));
        Assert.That(await HandledStateAsync(68), Is.EqualTo("null/null"), "as the 120th call (an unhandle) left it");
    }

    [Test]
    public async Task A_mark_that_cannot_be_saved_answers_500_and_changes_nothing()
    {
        await AddFeedbackAsync(69, Sender, "2026-01-05 10:00:00");
        await TestDatabase.ExecuteAsync(
            """
            create function platform.fail_feedback_update() returns trigger language plpgsql as
            $$ begin raise exception 'feedback update unavailable (test)'; end $$;
            create trigger fail_feedback_update before update on platform.feedback
            for each row execute function platform.fail_feedback_update();
            """);
        try
        {
            var reply = await kit.SendAsync(Admin, HttpMethod.Post, "/admin/feedback/69/handle");

            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.InternalServerError), reply.Body);
            Assert.That(reply.Detail, Is.EqualTo(Failed));
            Assert.That(await HandledStateAsync(69), Is.EqualTo("null/null"));
            Assert.That(logs.Lines.Any(l => l.Level == LogLevel.Error && l.Message.StartsWith("feedback.update_failed", StringComparison.Ordinal) && l.ExceptionType is not null), Is.True);
            Assert.That(logs.Lines.Any(l => l.Message.StartsWith("feedback.handled", StringComparison.Ordinal)), Is.False);
        }
        finally
        {
            await TestDatabase.ExecuteAsync("drop trigger fail_feedback_update on platform.feedback; drop function platform.fail_feedback_update();");
        }
    }

    [Test]
    public async Task A_mark_needs_a_sign_in()
    {
        var reply = await kit.SendUnsignedAsync(HttpMethod.Post, "/admin/feedback/1/handle");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Two_reviewers_marking_at_once_log_one_change()
    {
        await AddFeedbackAsync(70, Sender, "2026-01-05 10:00:00");

        var replies = await Task.WhenAll(
            kit.SendAsync(Admin, HttpMethod.Post, "/admin/feedback/70/handle"),
            kit.SendAsync(Named, HttpMethod.Post, "/admin/feedback/70/handle"));

        Assert.That(replies.Select(r => r.Status), Is.All.EqualTo(HttpStatusCode.OK));
        Assert.That(logs.Lines.Count(l => l.Message.StartsWith("feedback.handled", StringComparison.Ordinal)), Is.EqualTo(1));
    }
}
