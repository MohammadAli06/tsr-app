using NUnit.Framework;

namespace Tsr.Classes.Api.Domain;

[TestFixture]
internal sealed class StudentClaimsTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-03T10:15:30Z", System.Globalization.CultureInfo.InvariantCulture);

    private static ClaimRow Row(string status, DateTimeOffset? expires = null, int? claimedBy = null) =>
        new(1, "c1a10000000000000000000000000011", 902681, 5, status, expires ?? Now.AddDays(1), claimedBy);

    // TC-CLAIM-R5-03
    [Test]
    public void The_expiry_is_seven_days_on_whole_seconds_and_written_in_utc_without_a_zone()
    {
        var expiry = StudentClaims.ExpiryOf(DateTimeOffset.Parse("2026-12-03T10:15:30.789Z", System.Globalization.CultureInfo.InvariantCulture));

        Assert.That(expiry, Is.EqualTo(DateTimeOffset.Parse("2026-12-10T10:15:30Z", System.Globalization.CultureInfo.InvariantCulture)));
        Assert.That(StudentClaims.Stamp(expiry), Is.EqualTo("2026-12-10T10:15:30"));
        Assert.That(StudentClaims.Stamp(DateTimeOffset.Parse("2026-12-10T15:45:30+05:30", System.Globalization.CultureInfo.InvariantCulture)), Is.EqualTo("2026-12-10T10:15:30"));
    }

    // TC-CLAIM-R16-01
    [TestCase("c1a10000000000000000000000000011", true)]
    [TestCase("0123456789abcdef0123456789abcdef", true)]
    [TestCase("c1a1000000000000000000000000011", false)]
    [TestCase("c1a100000000000000000000000000011", false)]
    [TestCase("C1A10000000000000000000000000011", false)]
    [TestCase("g1a10000000000000000000000000011", false)]
    [TestCase("c1a1000000000000000000000000001١", false)]
    [TestCase(" 1a10000000000000000000000000011", false)]
    [TestCase("c1a10000000000000000000000000011\n", false)]
    [TestCase("", false)]
    public void A_code_is_32_lower_case_hex_characters_and_nothing_else(string code, bool valid) =>
        Assert.That(StudentClaims.IsCode(code), Is.EqualTo(valid));

    // TC-CLAIM-R20-01
    [Test]
    public void A_valid_claim_expires_at_its_time_exactly_and_a_waiting_one_never_does()
    {
        Assert.That(StudentClaims.StateOf("valid", Now, Now), Is.EqualTo("expired"));
        Assert.That(StudentClaims.StateOf("valid", Now, Now.AddMilliseconds(-1)), Is.EqualTo("valid"));
        Assert.That(StudentClaims.StateOf("waiting", Now.AddDays(-1), Now), Is.EqualTo("waiting"));
        Assert.That(StudentClaims.StateOf("used", Now.AddDays(-1), Now), Is.EqualTo("used"));
        Assert.That(StudentClaims.StateOf("cancelled", Now.AddDays(-1), Now), Is.EqualTo("cancelled"));
    }

    [TestCase("valid", 902672, "valid")]
    [TestCase("waiting", 902672, "waiting")]
    [TestCase("waiting", 902673, "used")]
    [TestCase("used", 902672, "used")]
    [TestCase("cancelled", 902672, "cancelled")]
    public void A_waiting_claim_is_spent_for_anyone_but_the_member_who_parked_it(string status, int member, string expected) =>
        Assert.That(StudentClaims.StateSeenBy(Row(status, claimedBy: status == "waiting" ? 902672 : null), member, Now), Is.EqualTo(expected));

    [Test]
    public void An_expired_claim_is_expired_for_everyone()
    {
        Assert.That(StudentClaims.StateSeenBy(Row("valid", Now.AddSeconds(-1)), 902672, Now), Is.EqualTo("expired"));
    }

    [Test]
    public void The_admin_sees_none_for_no_claim_a_used_claim_and_a_cancelled_one()
    {
        Assert.That(StudentClaims.AdminState(null, Now), Is.EqualTo("none"));
        Assert.That(StudentClaims.AdminState(Row("used"), Now), Is.EqualTo("none"));
        Assert.That(StudentClaims.AdminState(Row("cancelled"), Now), Is.EqualTo("none"));
        Assert.That(StudentClaims.AdminState(Row("valid"), Now), Is.EqualTo("valid"));
        Assert.That(StudentClaims.AdminState(Row("valid", Now), Now), Is.EqualTo("expired"));
        Assert.That(StudentClaims.AdminState(Row("waiting", Now.AddDays(-9), 902672), Now), Is.EqualTo("waiting"));
    }

    [TestCase("not_found", 404, "This link was not found")]
    [TestCase("expired", 410, "This link has expired. Ask for a new one.")]
    [TestCase("used", 410, "This link has already been used")]
    [TestCase("cancelled", 410, "This link was cancelled. Ask for a new one.")]
    [TestCase("refused", 409, "This link can no longer be accepted. Ask for a new one.")]
    [TestCase("not_registered", 422, "Finish registering before you accept this link")]
    public void A_state_that_is_not_a_success_has_its_status_and_text(string state, int status, string detail) =>
        Assert.That(StudentClaims.AcceptRefusal(state), Is.EqualTo(new ClaimRefusal(status, detail)));

    [Test]
    public void A_state_with_no_refusal_text_is_a_bug()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => StudentClaims.AcceptRefusal("linked"));
    }

    [TestCase(LinkStatus.Ok, ClaimStep.Linked)]
    [TestCase(LinkStatus.TooManyConflicts, ClaimStep.Wait)]
    [TestCase(LinkStatus.RecordsChanged, ClaimStep.Wait)]
    [TestCase(LinkStatus.ClaimUnavailable, ClaimStep.Unavailable)]
    [TestCase(LinkStatus.MemberGenderUnknown, ClaimStep.Refused)]
    [TestCase(LinkStatus.NotExtraStudent, ClaimStep.Refused)]
    [TestCase(LinkStatus.SameStudent, ClaimStep.Refused)]
    [TestCase(LinkStatus.MemberIsGuest, ClaimStep.Refused)]
    [TestCase(LinkStatus.MemberNotFound, ClaimStep.Refused)]
    [TestCase(LinkStatus.MemberIsExtraStudent, ClaimStep.Refused)]
    [TestCase(LinkStatus.UnmovableRecords, ClaimStep.Refused)]
    [TestCase(LinkStatus.OtherGender, ClaimStep.Refused)]
    public void The_outcome_of_the_move_decides_the_accept(LinkStatus status, ClaimStep step) =>
        Assert.That(StudentClaims.OutcomeOf(status), Is.EqualTo(step));
}
