using NUnit.Framework;
using Tsr.Access.Api;

namespace Tsr.Classes.Api.Domain;

[TestFixture]
internal sealed class StudentMatrixRulesTests
{
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [TestCase(null, 12)]
    [TestCase("3", 3)]
    [TestCase("6", 6)]
    [TestCase("12", 12)]
    public void Months_accepts_only_3_6_12_and_defaults_to_12(string? raw, int expected) =>
        Assert.That(StudentMatrixRules.TryMonths(raw), Is.EqualTo(expected));

    [TestCase("")]
    [TestCase("03")]
    [TestCase("12.0")]
    [TestCase(" 6")]
    [TestCase("6\n")]
    [TestCase("٣")]
    [TestCase("7")]
    public void Months_refuses_every_other_text(string raw) =>
        Assert.That(StudentMatrixRules.TryMonths(raw), Is.Null);

    [TestCase("2026-12-02", 12, "2025-12-02")]
    [TestCase("2026-08-31", 6, "2026-02-28")]
    [TestCase("2028-05-31", 3, "2028-02-29")]
    [TestCase("2026-03-31", 3, "2025-12-31")]
    [TestCase("2026-05-30", 3, "2026-02-28")]
    [TestCase("2026-01-15", 6, "2025-07-15")]
    public void The_period_starts_on_the_same_day_N_months_back_or_that_months_last_day(string today, int months, string expected) =>
        Assert.That(StudentMatrixRules.PeriodStart(Day(today), months), Is.EqualTo(Day(expected)));

    private static readonly int[] Ids = [5, 6];

    private static DateOnly Day(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    [Test]
    public void Today_is_the_IST_date_the_day_turns_at_1830_UTC()
    {
        var before = new FixedClock(new DateTimeOffset(2026, 12, 2, 18, 29, 59, TimeSpan.Zero));
        var after = new FixedClock(new DateTimeOffset(2026, 12, 2, 18, 30, 0, TimeSpan.Zero));
        Assert.That(StudentMatrixRules.Today(before), Is.EqualTo(new DateOnly(2026, 12, 2)));
        Assert.That(StudentMatrixRules.Today(after), Is.EqualTo(new DateOnly(2026, 12, 3)));
    }

    [TestCase(2, 3, 67)]
    [TestCase(1, 8, 13)]
    [TestCase(1, 3, 33)]
    [TestCase(1, 2, 50)]
    [TestCase(1, 200, 1)]
    [TestCase(0, 5, 0)]
    [TestCase(5, 5, 100)]
    public void Percent_is_a_whole_number_rounded_half_up(int part, int whole, int expected) =>
        Assert.That(StudentMatrixRules.Percent(part, whole), Is.EqualTo(expected));

    [Test]
    public void Percent_is_blank_with_nothing_to_divide_by() =>
        Assert.That(StudentMatrixRules.Percent(3, 0), Is.Null);

    [Test]
    public void Teaches_lists_each_level_once_in_level_order_and_sums_the_filed_sessions()
    {
        var teaching = StudentMatrixRules.Teaches(
            [new(7, "MIQDAD", 3, 1, 1), new(7, "ABUZAR", 2, 2, 1), new(7, "ABUZAR", 2, 1, 1)],
            [new(7, "SALMAN", 1)]);
        Assert.That(teaching[7].Teaches, Is.EqualTo("SALMAN, ABUZAR, MIQDAD"));
        Assert.That(teaching[7].Filed, Is.EqualTo(4));
        Assert.That(teaching[7].Held, Is.EqualTo(3));
    }

    [Test]
    public void Two_levels_sharing_a_place_give_one_name_and_the_last_written_wins_filed_before_leads()
    {
        var onlyFiled = StudentMatrixRules.Teaches([new(7, "AAA", 2, 1, 1), new(7, "BBB", 2, 1, 1)], []);
        Assert.That(onlyFiled[7].Teaches, Is.EqualTo("BBB"));
        var withLead = StudentMatrixRules.Teaches([new(7, "BBB", 2, 1, 1)], [new(7, "AAA", 2)]);
        Assert.That(withLead[7].Teaches, Is.EqualTo("AAA"));
    }

    [Test]
    public void A_token_only_in_leads_has_no_filed_sessions_and_a_token_in_neither_is_absent()
    {
        var teaching = StudentMatrixRules.Teaches([], [new(8, "MIQDAD", 3)]);
        Assert.That(teaching[8], Is.EqualTo(new StudentMatrixRules.Teaching("MIQDAD", 0, 0)));
        Assert.That(teaching.ContainsKey(9), Is.False);
    }

    [Test]
    public void Rows_sort_by_level_then_natural_class_then_byte_order_of_the_name()
    {
        static int C(int s1, string c1, string n1, int s2, string c2, string n2) =>
            Math.Sign(StudentMatrixRules.Compare(new(s1, c1, n1), new(s2, c2, n2)));

        Assert.That(C(1, "Z", "a", 2, "A", "a"), Is.EqualTo(-1));
        Assert.That(C(2, "AG-2", "x", 2, "AG-10", "x"), Is.EqualTo(-1));
        Assert.That(C(2, "G", "Zed", 2, "G", "abe"), Is.EqualTo(-1));
        Assert.That(C(2, "G", "Émile", 2, "G", "Zed"), Is.EqualTo(1));
        Assert.That(C(2, "G", "same", 2, "G", "same"), Is.EqualTo(0));
    }

    [Test]
    public void The_reach_filter_is_null_when_the_reach_holds_no_class_and_otherwise_carries_what_it_holds()
    {
        Reach Of(bool all, int? gender, int[] ids) => new(all, gender, ids, null, null, new SearchReach(false, null, [], null));
        Assert.That(StudentMatrixRules.ReachFilterOf(Of(false, null, [])), Is.Null);
        var f = StudentMatrixRules.ReachFilterOf(Of(false, 2, [5, 6]))!;
        Assert.That((f.All, f.HasGender, f.Gender), Is.EqualTo((false, true, 2)));
        Assert.That(f.Ids, Is.EqualTo(Ids));
        Assert.That(StudentMatrixRules.ReachFilterOf(Of(true, null, []))!.All, Is.True);
    }
}
