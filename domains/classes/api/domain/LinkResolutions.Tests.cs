using System.Text;
using NUnit.Framework;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

[TestFixture]
internal sealed class LinkResolutionsTests
{
    private const string Item = """{"kind":"membership","itemId":1,"keep":"member"}""";
    private const string One = "{\"resolutions\":[" + Item + "]}";
    private const string Keyed = "{\"resolutions\":{\"0\":" + Item + ",\"1\":" + Item + "}}";
    private const string Named = "{\"resolutions\":{\"a\":" + Item + "}}";
    private const string FromOne = "{\"resolutions\":{\"1\":" + Item + "}}";
    private const string Swapped = "{\"resolutions\":{\"1\":" + Item + ",\"0\":" + Item + "}}";

    private static readonly Resolution[] ReadBack = [new Resolution("event", 7, false), new Resolution("quiz", 8, true)];

    private static readonly string[] Kinds = ["membership", "attendance", "registration", "event", "quiz"];

    private static JsonBody Body(string json) => JsonBody.Parse(Encoding.UTF8.GetBytes(json)).Value!;

    // TC-LINK-R10-02: what PHP's api_student_link_resolutions accepts.
    [TestCase("{}", 0)]
    [TestCase("""{"resolutions":null}""", 0)]
    [TestCase("[]", 0)]
    [TestCase("""{"resolutions":{}}""", 0)]
    [TestCase("""{"resolutions":[]}""", 0)]
    [TestCase(One, 1)]
    [TestCase(Keyed, 2)]
    [TestCase("""{"resolutions":[{"kind":"quiz","itemId":-3,"keep":"extra","more":true}]}""", 1)]
    public void TryRead_accepts_what_PHP_accepts(string json, int count)
    {
        Assert.That(LinkResolutions.TryRead(Body(json), out var resolutions), Is.True);
        Assert.That(resolutions, Has.Count.EqualTo(count));
    }

    [TestCase("""{"resolutions":"x"}""")]
    [TestCase("""{"resolutions":5}""")]
    [TestCase("""{"resolutions":true}""")]
    [TestCase(Named)]
    [TestCase(FromOne)]
    [TestCase(Swapped)]
    [TestCase("""{"resolutions":[["membership",1,"member"]]}""")]
    [TestCase("""{"resolutions":["x"]}""")]
    [TestCase("""{"resolutions":[null]}""")]
    [TestCase("""{"resolutions":[{"kind":1,"itemId":1,"keep":"member"}]}""")]
    [TestCase("""{"resolutions":[{"kind":"membership","itemId":"5","keep":"member"}]}""")]
    [TestCase("""{"resolutions":[{"kind":"membership","itemId":5.0,"keep":"member"}]}""")]
    [TestCase("""{"resolutions":[{"kind":"membership","itemId":null,"keep":"member"}]}""")]
    [TestCase("""{"resolutions":[{"kind":"membership","itemId":1,"keep":"both"}]}""")]
    [TestCase("""{"resolutions":[{"kind":"membership","itemId":1}]}""")]
    [TestCase("""{"resolutions":[{"itemId":1,"keep":"member"}]}""")]
    public void TryRead_refuses_what_PHP_refuses(string json) =>
        Assert.That(LinkResolutions.TryRead(Body(json), out _), Is.False);

    [Test]
    public void TryRead_reads_the_kind_the_item_and_the_side()
    {
        Assert.That(LinkResolutions.TryRead(Body("""{"resolutions":[{"kind":"event","itemId":7,"keep":"extra"},{"kind":"quiz","itemId":8,"keep":"member"}]}"""), out var list), Is.True);

        Assert.That(list, Is.EqualTo(ReadBack));
    }

    [Test]
    public void WithinModel_allows_500_of_the_five_kinds_and_no_more()
    {
        var five = Kinds.Select(k => new Resolution(k, 1, true)).ToList();
        var most = Enumerable.Range(0, 500).Select(_ => new Resolution("quiz", 1, true)).ToList();

        Assert.That(LinkResolutions.WithinModel(five), Is.True);
        Assert.That(LinkResolutions.WithinModel(most), Is.True);
        Assert.That(LinkResolutions.WithinModel([.. most, new Resolution("quiz", 1, true)]), Is.False);
        Assert.That(LinkResolutions.WithinModel([new Resolution("foo", 1, true)]), Is.False);
    }

    private static LinkConflicts.LinkConflict Conflict(string kind, int item) => new(kind, item, null, string.Empty, [], []);

    // TC-LINK-R9-01
    [Test]
    public void ResolvesExactly_needs_each_conflict_once()
    {
        var conflicts = new[] { Conflict("membership", 1), Conflict("quiz", 2), Conflict("event", 3) };
        var same = new[] { new Resolution("event", 3, true), new Resolution("membership", 1, false), new Resolution("quiz", 2, true) };

        Assert.That(LinkResolutions.ResolvesExactly(conflicts, same), Is.True);
        Assert.That(LinkResolutions.ResolvesExactly(conflicts, same[..2]), Is.False, "one missing");
        Assert.That(LinkResolutions.ResolvesExactly(conflicts, [.. same, new Resolution("quiz", 9, true)]), Is.False, "one extra");
        Assert.That(LinkResolutions.ResolvesExactly(conflicts, [.. same[..2], new Resolution("quiz", 2, true), new Resolution("quiz", 2, false)]), Is.False, "one twice");
        Assert.That(LinkResolutions.ResolvesExactly([], []), Is.True);
    }
}
