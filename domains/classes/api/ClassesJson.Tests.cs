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
}
