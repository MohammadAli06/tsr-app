using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Assessment.Api.Domain;

[TestFixture]
internal sealed class LinkedTokensTests
{
    private static readonly int[] TokensInDocument = [0, 916501];

    private static readonly Dictionary<int, int> Resolved = new() { [916501] = 916502, [7] = 7 };

    // TC-LINK-R14-03
    [Test]
    public void Mapped_tokens_become_the_members_as_numbers_and_the_rest_stay_as_downloaded()
    {
        var document = JsonNode.Parse("""{"1":[{"token":"916501","score":"3"},{"token":" 900200","score":"2"},{"token":"abc","score":"1"}],"2":[{"token":"7","score":"1"}]}""")!.AsObject();

        LinkedTokens.WithLinkedTokens(document, Resolved);

        Assert.That(document.ToJsonString(), Is.EqualTo("""{"1":[{"token":916502,"score":"3"},{"token":" 900200","score":"2"},{"token":"abc","score":"1"}],"2":[{"token":"7","score":"1"}]}"""));
    }

    [Test]
    public void Tokens_of_the_document_are_every_distinct_number_read_as_PHP_intval()
    {
        var document = JsonNode.Parse("""{"1":[{"token":"916501 ","score":"3"},{"token":916501,"score":"2"},{"token":"abc","score":"1"}]}""")!.AsObject();

        Assert.That(LinkedTokens.TokensOf(document).Order(), Is.EqualTo(TokensInDocument));
    }

    [Test]
    public void Excluded_tokens_are_mapped_distinct_in_first_seen_order_and_the_stored_settings_stay()
    {
        var settings = QuizSettings.FromSheets([["excluded_tokens", "916501;916502;7"], ["mode", "live"]], []);

        var mapped = LinkedTokens.WithLinkedExcludedTokens(settings, Resolved);

        Assert.That(mapped.Str("excluded_tokens"), Is.EqualTo("916502;7"));
        Assert.That(mapped.Str("mode"), Is.EqualTo("live"));
        Assert.That(settings.Str("excluded_tokens"), Is.EqualTo("916501;916502;7"));
    }

    [Test]
    public void Settings_without_excluded_tokens_come_back_as_they_are()
    {
        var settings = QuizSettings.FromSheets([["mode", "live"]], []);

        Assert.That(LinkedTokens.WithLinkedExcludedTokens(settings, Resolved), Is.SameAs(settings));
    }

    private static readonly int[] Excluded = [916501, 7, 916501];

    [Test]
    public void Excluded_tokens_of_the_settings_are_what_the_draw_excludes()
    {
        var settings = QuizSettings.FromSheets([["excluded_tokens", " 916501 ;0;;7;916501"]], []);

        Assert.That(LinkedTokens.ExcludedOf(settings), Is.EqualTo(Excluded));
    }
}
