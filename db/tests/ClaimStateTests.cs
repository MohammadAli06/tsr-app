using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>Issue 177, the state read (GET /admin/extra-students/{token}/claim-link): the newest claim as Edit student shows it (CLAIM-R9). Its checks are in <see cref="ClaimShareTests"/>.</summary>
public sealed class ClaimStateTests
{
    private ClaimKit claims = null!;

    [SetUp]
    public async Task StartAsync() => claims = await ClaimKit.StartAsync();

    [TearDown]
    public void Stop() => claims.Dispose();

    public static IEnumerable<TestCaseData> Newest() =>
    [
        new TestCaseData("none", """{"state":"none","expiresAt":null,"claimedByToken":null}""").SetName("no claim"),
        new TestCaseData("valid", """{"state":"valid","expiresAt":"2026-12-06T10:15:30","claimedByToken":null}""").SetName("valid"),
        new TestCaseData("expired", """{"state":"expired","expiresAt":null,"claimedByToken":null}""").SetName("valid but past its time"),
        new TestCaseData("waiting", """{"state":"waiting","expiresAt":null,"claimedByToken":916402}""").SetName("waiting"),
        new TestCaseData("used", """{"state":"none","expiresAt":null,"claimedByToken":null}""").SetName("used, an older one valid"),
        new TestCaseData("cancelled", """{"state":"none","expiresAt":null,"claimedByToken":null}""").SetName("cancelled"),
    ];

    // TC-CLAIM-R9-01
    [TestCaseSource(nameof(Newest))]
    public async Task The_newest_claim_decides_the_state_and_the_read_changes_nothing(string newest, string expected)
    {
        switch (newest)
        {
            case "valid":
                await ClaimKit.AddClaimAsync(ClaimKit.Code(1));
                break;
            case "expired":
                await ClaimKit.AddClaimAsync(ClaimKit.Code(1), expires: ClaimKit.Start.AddSeconds(-1));
                break;
            case "waiting":
                await ClaimKit.AddClaimAsync(ClaimKit.Code(1), "waiting", claimedBy: ClaimKit.Member);
                break;
            case "used":
                await ClaimKit.AddClaimAsync(ClaimKit.Code(1));
                await ClaimKit.AddClaimAsync(ClaimKit.Code(2), "used", claimedBy: ClaimKit.Other);
                break;
            case "cancelled":
                await ClaimKit.AddClaimAsync(ClaimKit.Code(1), "cancelled");
                break;
        }

        var before = await ClaimKit.ClaimsTextAsync();

        var reply = await claims.StateAsync(ClaimKit.Admin, ClaimKit.Extra);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Body, Is.EqualTo(expected));
        Assert.That(await ClaimKit.ClaimsTextAsync(), Is.EqualTo(before));
    }
}
