using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.TestHost;
using Npgsql;
using Tsr.Identity.Api;
using Tsr.Shared.Api;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// What the claim-link tests share (issue 177): the link's synthetic people (<see cref="LinkKit"/>: admin 916400, extra student 916401, member 916402, classes 916401 to 916403), more members 916403 and 916501 to 916599 (tokens
/// used nowhere else), a movable clock, a log capture and the API with or without the public web base. Claims are inserted as the owner with fixed codes <c>cdb00000000000000000000000000001</c> and up.
/// </summary>
internal sealed class ClaimKit : IDisposable
{
    public const string Base = "https://account.example.invalid/";
    public const int Admin = LinkKit.Admin;
    public const int Extra = LinkKit.Extra;
    public const int Member = LinkKit.Member;
    public const int Other = 916403;

    public static readonly DateTimeOffset Start = new(2026, 12, 3, 10, 15, 30, 789, TimeSpan.Zero);

    private readonly MembershipTestKit kit;

    private ClaimKit(MembershipTestKit kit, MovableClock clock, CapturedLogs logs)
    {
        this.kit = kit;
        Clock = clock;
        Logs = logs;
    }

    public MovableClock Clock { get; }

    public CapturedLogs Logs { get; }

    public MembershipTestKit Api => kit;

    /// <summary>The link's seed (admin, extra student, member, three classes) and a third gents member 916403, then the API with or without the base setting. The seed truncates, so a test that starts two kits seeds once.</summary>
    public static async Task<ClaimKit> StartAsync(bool withBase = true, bool seed = true)
    {
        if (seed)
        {
            await LinkKit.SeedAsync();
            await LinkKit.AddMemberAsync(Other, "Other Member", "1");
        }

        return Create(withBase);
    }

    public static ClaimKit Create(bool withBase, Action<IServiceCollection>? services = null)
    {
        var clock = new MovableClock(Start);
        var logs = new CapturedLogs();
        var api = new MembershipTestKit(builder =>
        {
            if (withBase)
            {
                builder.UseSetting("TSR_PUBLIC_WEB_BASE", Base);
            }

            builder.ConfigureTestServices(s =>
            {
                s.AddSingleton<TimeProvider>(clock);
                s.AddSingleton<ILoggerProvider>(logs);
                services?.Invoke(s);
            });
        });
        return new ClaimKit(api, clock, logs);
    }

    public void Dispose() => kit.Dispose();

    public static string SharePath(object extra) => $"/admin/extra-students/{extra}/claim-link";

    public static string Code(int n) => "cdb" + n.ToString("D29", CultureInfo.InvariantCulture);

    public Task<MembershipTestKit.Reply> ShareAsync(int caller, object extra) => kit.SendAsync(caller, HttpMethod.Post, SharePath(extra));

    public Task<MembershipTestKit.Reply> StateAsync(int caller, object extra) => kit.SendAsync(caller, HttpMethod.Get, SharePath(extra));

    public Task<MembershipTestKit.Reply> OpenAsync(int caller, string code) => kit.SendAsync(caller, HttpMethod.Get, "/claims/" + code);

    public Task<MembershipTestKit.Reply> AcceptAsync(int caller, string code) => kit.SendAsync(caller, HttpMethod.Post, $"/claims/{code}/accept");

    /// <summary>A claim row as the owner. <paramref name="expires"/> defaults to three days after the clock's start. Returns the claim's id.</summary>
    public static Task<int> AddClaimAsync(string code, string status = "valid", int extra = Extra, int sharer = Admin, int? claimedBy = null, DateTimeOffset? expires = null) =>
        TestDatabase.ScalarAsync<int>(
            "insert into classes.student_claims (code, extra_token, created_by, status, expires_at, claimed_by_token, created_at, updated_at) values "
            + $"('{code}', {extra}, (select id from identity.users where token = {sharer}), '{status}', timestamptz '{Iso(expires ?? Start.AddDays(3))}', "
            + $"{(claimedBy is int by ? by.ToString(CultureInfo.InvariantCulture) : "null")}, timestamptz '2026-01-01 00:00:00+00', timestamptz '2026-01-01 00:00:00+00') returning id",
            TestDatabase.OwnerConnection);

    public static string Iso(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff'+00'", CultureInfo.InvariantCulture);

    /// <summary>The claim as text: status, claimed_by_token, whether updated_at moved from its seed value.</summary>
    public static Task<string> ClaimAsync(string code) => TestDatabase.ScalarAsync<string>(
        $"select status::text || ':' || coalesce(claimed_by_token::text, '-') || ':' || (updated_at > timestamptz '2026-01-01 00:00:00+00')::text from classes.student_claims where code = '{code}'",
        TestDatabase.OwnerConnection);

    public static Task<long> ClaimCountAsync(string where = "true") => MembershipTestKit.CountAsync("classes.student_claims", where);

    /// <summary>Every claim row as text, to compare "nothing changed".</summary>
    public static Task<string> ClaimsTextAsync() => TestDatabase.ScalarAsync<string>(
        "select coalesce(string_agg(t::text, ' | ' order by t.id), '') from classes.student_claims t", TestDatabase.OwnerConnection);

    /// <summary>A failure injected by the owner: the statement of the given kind on the table raises (the trigger pattern of <c>LinkMoveTests</c>). <see cref="RestoreAsync"/> removes it.</summary>
    public static Task FailAsync(string table, string when = "", string events = "insert") => TestDatabase.ExecuteAsync(
        $"""
        create or replace function platform.fail_claim() returns trigger language plpgsql as $$ begin raise exception 'failure injected (test)'; end $$;
        create trigger fail_claim before {events} on {table} for each row {when} execute function platform.fail_claim();
        """);

    /// <summary>Takes away every failure <see cref="FailAsync"/> and the rename of the claims table made, so the next test starts clean.</summary>
    public static Task RestoreAsync() => TestDatabase.ExecuteAsync(
        """
        do $$ begin
          if to_regclass('classes.student_claims_renamed') is not null then alter table classes.student_claims_renamed rename to student_claims; end if;
        end $$;
        drop trigger if exists fail_claim on classes.student_claims;
        drop trigger if exists fail_claim on platform.admin_access_log;
        drop trigger if exists fail_claim on platform.outbox;
        drop function if exists platform.fail_claim();
        """);

    public static Task RenameClaimsAsync() => TestDatabase.ExecuteAsync("alter table classes.student_claims rename to student_claims_renamed");

    public const int Coordinator = 916510;
    public const int GentsAdmin = 916511;
    public const int LadiesClass = 916404;

    /// <summary>A data source of one pooled connection (as <c>LinkMoveTests</c>): a route that holds two connections at once cannot finish on it.</summary>
    public static NpgsqlDataSource OnePooledConnection(IServiceProvider services)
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

    /// <summary>The ways a claim stops being acceptable that the open and the accept answer as refused (CLAIM-R18, R21).</summary>
    public static readonly string[] Breaks =
    [
        "role-removed", "sharer-token-negative", "sharer-deleted", "extra-signed-in", "extra-real-email", "extra-identity", "extra-blocker", "left-class", "member-ladies",
        "extra-ladies", "extra-no-gender", "member-two-accounts", "member-old-number", "member-no-gender", "extra-ever-ladies",
    ];

    /// <summary>Who shares the claim of a break: the coordinator or the gents admin where the break is about their reach, else the super admin.</summary>
    public static int SharerOf(string kind) => kind switch
    {
        "left-class" or "member-ladies" => Coordinator,
        "extra-ladies" or "extra-no-gender" => GentsAdmin,
        _ => Admin,
    };

    /// <summary>Where a coordinator or a gents admin shares, the extra student is a gents student in class A (the seed gives none a gender), and the operator has a reach that covers it.</summary>
    public static async Task PrepareSharerAsync(string kind)
    {
        var sharer = SharerOf(kind);
        if (sharer == Admin)
        {
            return;
        }

        await CallerAsync(sharer, sharer == Coordinator ? 5 : 3);
        if (sharer == Coordinator)
        {
            await LinkKit.SetCityAsync(LinkKit.ClassA, "Pune");
            await LinkKit.AddCoordinatorRuleAsync(916001, Coordinator, 1, "Pune");
        }

        await LinkKit.SetGenderAsync(Extra, "1");
        await LinkKit.EnrolAsync(LinkKit.ClassA, Extra);
    }

    /// <summary>Changes the world after the claim was shared, so the claim can no longer be accepted.</summary>
    public static Task BreakAsync(string kind) => TestDatabase.ExecuteAsync(kind switch
    {
        "role-removed" => $"delete from access.user_roles where user_id = (select id from identity.users where token = {Admin})",
        "sharer-token-negative" => $"update identity.users set token = -916520 where token = {Admin}",
        "sharer-deleted" => $"delete from identity.users where token = {Admin}",
        "extra-signed-in" => $"update identity.users set lastlogin = now() where token = {Extra}",
        "extra-real-email" => $"update identity.users set email = 'real.extra@example.invalid' where token = {Extra}",
        "extra-identity" => $"update identity.users set firebase_uid = 'uid-became-real' where token = {Extra}",
        "extra-blocker" => $"insert into membership.students (token_no) values ({Extra})",
        "left-class" => $"update classes.class_students set removed_at = now(), status = 'I' where token_no = {Extra}",
        "member-ladies" => $"update membership.member_profiles set gender = '2' where user_id = (select id from identity.users where token = {Member})",
        "extra-ladies" => $"update membership.member_profiles set gender = '2' where user_id = (select id from identity.users where token = {Extra})",
        "extra-no-gender" => $"update membership.member_profiles set gender = null where user_id = (select id from identity.users where token = {Extra})",
        "member-two-accounts" => $"insert into identity.users (token, email, firebase_uid) values ({Member}, 'second.holder@example.invalid', 'uid-second-holder')",
        "member-old-number" => $"insert into identity.token_aliases (old_token, member_token, linked_by) values ({Member}, {Other}, {Admin})",
        "member-no-gender" => $"update membership.member_profiles set gender = null where user_id = (select id from identity.users where token = {Member})",
        "extra-ever-ladies" => $"insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by) values ({LadiesClass}, 'LK-D', 1, 'lk{LadiesClass}', 'Ladies', 3, {LinkKit.Teacher}, 2, 'Offline', 'A', {Admin}); "
            + $"insert into classes.class_students (class_id, token_no, joined_on, status, removed_at) values ({LadiesClass}, {Extra}, date '2026-01-01', 'I', timestamptz '2026-06-01 00:00:00+00')",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    });

    public static Task<long> AdminRowsAsync() => MembershipTestKit.CountAsync("platform.admin_access_log");

    /// <summary>A role for a member the test adds (1 super admin, 3 gents admin, 4 ladies admin, 5 coordinator).</summary>
    public static Task<int> CallerAsync(int token, int role) => LinkKit.CallerAsync(token, role);

    /// <summary>Every row of every table the link reads or writes, as text, of the two people: the comparison of "nothing moved".</summary>
    public static Task<string> SnapshotAsync() => LinkKit.SnapshotAsync();

    public static void AssertCoded(MembershipTestKit.Reply reply, HttpStatusCode status, string detail, string code) => LinkKit.AssertCoded(reply, status, detail, code);

    public static void AssertPlain(MembershipTestKit.Reply reply, HttpStatusCode status, string detail)
    {
        Assert.That(reply.Status, Is.EqualTo(status), reply.Body);
        Assert.That(reply.Body, Is.EqualTo($$"""{"detail":"{{detail}}"}"""));
    }

    internal sealed class MovableClock(DateTimeOffset now) : TimeProvider
    {
        private long ticks = now.UtcTicks;

        public DateTimeOffset Now
        {
            get => new(Interlocked.Read(ref ticks), TimeSpan.Zero);
            set => Interlocked.Exchange(ref ticks, value.UtcTicks);
        }

        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>Every line the API logged, as the text a reader sees (the message with its values).</summary>
    internal sealed class CapturedLogs : ILoggerProvider
    {
        private readonly List<string> lines = [];

        public IReadOnlyList<string> Lines
        {
            get
            {
                lock (lines)
                {
                    return [.. lines];
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => new Capture(this);

        public void Dispose()
        {
        }

        private void Add(string line)
        {
            lock (lines)
            {
                lines.Add(line);
            }
        }

        private sealed class Capture(CapturedLogs owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                owner.Add(formatter(state, exception));
        }
    }
}
