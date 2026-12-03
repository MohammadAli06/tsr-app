using System.Text.Json;
using NUnit.Framework;
using Tsr.Classes.Api.Domain;

namespace Tsr.Classes.Api;

[TestFixture]
internal sealed class ClassesJsonTests
{
    [Test]
    public void The_preview_writes_without_reflection()
    {
        var card = new MemberCard.Card(916402, "Member", 1, "m@example.invalid", null, null, null, "2026-12-01", null, [], []);
        var membership = new Dictionary<string, object?> { ["status"] = "A", ["joinedOn"] = "2026-12-01", ["removedAt"] = null };
        var quiz = new Dictionary<string, object?> { ["answered"] = 1, ["correct"] = 0, ["submittedAt"] = null };
        var preview = new LinkPreview.Preview(
            card,
            new LinkPreview.Extra(916401, "Extra", [new StudentLink.ExtraClass(1, "A", "Class A", true)]),
            [
                new LinkConflicts.LinkConflict("membership", 1, "A", "A", membership, new Dictionary<string, object?>()),
                new LinkConflicts.LinkConflict("quiz", 2, null, 0, quiz, quiz),
            ]);

        var json = JsonSerializer.Serialize(preview, ClassesJson.Answers.LinkPreview);

        const string expected =
            """"
            {"member":{"token":916402,"name":"Member","gender":1,"email":"m@example.invalid","mobile":null,"city":null,"country":null,"registeredOn":"2026-12-01","requestedClass":null,"classesNow":[],"classesLeft":[]},"extra":{"token":916401,"name":"Extra","classes":[{"id":1,"code":"A","name":"Class A","current":true}]},"conflicts":[{"kind":"membership","itemId":1,"classCode":"A","label":"A","member":{"status":"A","joinedOn":"2026-12-01","removedAt":null},"extra":{}},{"kind":"quiz","itemId":2,"classCode":null,"label":0,"member":{"answered":1,"correct":0,"submittedAt":null},"extra":{"answered":1,"correct":0,"submittedAt":null}}]}
            """";
        Assert.That(json, Is.EqualTo(expected));
    }

    [Test]
    public void The_link_answers_audit_and_event_write_without_reflection()
    {
        var done = JsonSerializer.Serialize(new Features.AdminExtraStudentLink.AdminExtraStudentLinkSlice.LinkDone(true, 916402, [1, 2]), ClassesJson.Answers.LinkDone);
        var audit = JsonSerializer.Serialize(new Domain.LinkMove.LinkAudit("student_linked", 916401, 916402), ClassesJson.Default.LinkAudit);
        var linked = JsonSerializer.Serialize(new Domain.LinkMove.StudentLinked(916401, 916402, [1, 2], 916400), ClassesJson.Default.StudentLinked);
        var card = new MemberCard.Card(916402, "Member", 1, "m@example.invalid", null, null, null, "2026-12-01", null, [], []);
        var preview = new LinkPreview.Preview(card, new LinkPreview.Extra(916401, "Extra", []), []);
        var changed = JsonSerializer.Serialize(
            new Features.AdminExtraStudentLink.AdminExtraStudentLinkSlice.LinkRefusedWithPreview("The records changed.", "records_changed", preview),
            ClassesJson.Answers.LinkRefusedWithPreview);

        Assert.That(done, Is.EqualTo("""{"linked":true,"memberToken":916402,"classIds":[1,2]}"""));
        Assert.That(audit, Is.EqualTo("""{"change":"student_linked","fromToken":916401,"toToken":916402}"""));
        Assert.That(linked, Is.EqualTo("""{"fromToken":916401,"toToken":916402,"classIds":[1,2],"linkedBy":916400}"""));
        Assert.That(changed, Does.StartWith("""{"detail":"The records changed.","code":"records_changed","preview":{"member":{"token":916402"""));
    }
    // TC-CLAIM-X-03
    [Test]
    public void The_claim_answers_and_events_write_without_reflection()
    {
        var shared = JsonSerializer.Serialize(
            new Features.AdminExtraStudentClaimShare.AdminExtraStudentClaimShareSlice.Shared("c0de", "https://account.example.invalid/claim/c0de", "2026-12-10T10:15:30"),
            ClassesJson.Answers.ClaimShared);
        var valid = JsonSerializer.Serialize(
            new Features.AdminExtraStudentClaimState.AdminExtraStudentClaimStateSlice.ClaimState("valid", "2026-12-10T10:15:30", null),
            ClassesJson.Answers.ClaimState);
        var waiting = JsonSerializer.Serialize(
            new Features.AdminExtraStudentClaimState.AdminExtraStudentClaimStateSlice.ClaimState("waiting", null, 916402),
            ClassesJson.Answers.ClaimState);
        var sharedEvent = JsonSerializer.Serialize(new StudentClaimShared(7, 916401, 916400), ClassesJson.Default.StudentClaimShared);
        var waitingEvent = JsonSerializer.Serialize(new StudentClaimWaiting(7, 916401, 916402), ClassesJson.Default.StudentClaimWaiting);

        Assert.That(shared, Is.EqualTo("""{"code":"c0de","url":"https://account.example.invalid/claim/c0de","expiresAt":"2026-12-10T10:15:30"}"""));
        Assert.That(valid, Is.EqualTo("""{"state":"valid","expiresAt":"2026-12-10T10:15:30","claimedByToken":null}"""));
        Assert.That(waiting, Is.EqualTo("""{"state":"waiting","expiresAt":null,"claimedByToken":916402}"""));
        Assert.That(sharedEvent, Is.EqualTo("""{"claimId":7,"extraToken":916401,"sharedBy":916400}"""));
        Assert.That(waitingEvent, Is.EqualTo("""{"claimId":7,"extraToken":916401,"memberToken":916402}"""));
    }
}
