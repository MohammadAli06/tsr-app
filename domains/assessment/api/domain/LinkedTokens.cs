using System.Text.Json.Nodes;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>
/// The quiz sheet import reads a retired number (an extra student since linked to a member) as the member's (issue 169; PHP QuizAdminModel resolvedTokens, withLinkedTokens and withLinkedExcludedTokens, quizadmin.php:1271-1330).
/// The pointers are <c>identity.v_token_aliases</c>. The quiz-info check (<c>QuizEligibility.CanTakePart</c>) stays unmapped, as PHP's canTakePart.
/// </summary>
internal static class LinkedTokens
{
    /// <summary>Tokens looked up in one query: PHP TOKEN_CHUNK and MAX_TOKENS.</summary>
    public const int Chunk = 500;

    /// <summary>Each distinct token mapped to the live token it means: itself, or the member token it was linked to. Looked up in chunks, so each query stays bounded.</summary>
    public static async Task<IReadOnlyDictionary<int, int>> ResolveAsync(DbTx tx, IReadOnlyCollection<int> tokens, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentNullException.ThrowIfNull(tokens);
        var resolved = new Dictionary<int, int>();
        foreach (var token in tokens.Distinct())
        {
            resolved[token] = token;
        }

        foreach (var chunk in resolved.Keys.Chunk(Chunk))
        {
            var rows = await tx.ListAsync(
                $"""select old_token as "Old", member_token as "Member" from identity.v_token_aliases where old_token = any({chunk})""",
                row => (Old: row.Int("Old"), Member: row.Int("Member")),
                ct);
            foreach (var (old, member) in rows)
            {
                resolved[old] = member;
            }
        }

        return resolved;
    }

    /// <summary>PHP <c>intval</c> of a row's token (text or number), as the int the member tables use.</summary>
    private static int TokenOf(JsonNode? token) => (int)Math.Clamp(PhpValue.IntOfText(QuizOverview.Text(token) ?? string.Empty), int.MinValue, int.MaxValue);

    private static IEnumerable<JsonObject> Rows(JsonObject participantsDocument) =>
        participantsDocument.Select(day => day.Value).OfType<JsonArray>().SelectMany(rows => rows.OfType<JsonObject>());

    /// <summary>Every distinct token the document's rows hold, as PHP <c>intval</c> reads them.</summary>
    public static IReadOnlyCollection<int> TokensOf(JsonObject participantsDocument) =>
        [.. Rows(participantsDocument).Select(row => TokenOf(row["token"])).Distinct()];

    /// <summary>
    /// PHP <c>withLinkedTokens</c>: a row whose number maps to another number gets its <c>token</c> replaced by the member's, as a JSON integer (PHP writes <c>$live</c>). Every other row stays as downloaded.
    /// Changes the document in place.
    /// </summary>
    public static void WithLinkedTokens(JsonObject participantsDocument, IReadOnlyDictionary<int, int> resolved)
    {
        ArgumentNullException.ThrowIfNull(participantsDocument);
        ArgumentNullException.ThrowIfNull(resolved);
        foreach (var row in Rows(participantsDocument))
        {
            var token = TokenOf(row["token"]);
            if (resolved.TryGetValue(token, out var live) && live != token)
            {
                row["token"] = JsonValue.Create(live);
            }
        }
    }

    /// <summary>The numbers the draw leaves out, from the settings (PHP excludedTokens): in the order written.</summary>
    public static IReadOnlyList<int> ExcludedOf(QuizSettings settings) => QuizEligibility.ExcludedList(settings);

    /// <summary>
    /// PHP <c>withLinkedExcludedTokens</c>: <c>excluded_tokens</c> replaced, in a copy of the settings, by the mapped numbers, distinct, in first-seen order, joined with ";", so a past winner's old number still excludes the member.
    /// Settings that exclude no one come back as they are. The stored settings are not changed.
    /// </summary>
    public static QuizSettings WithLinkedExcludedTokens(QuizSettings settings, IReadOnlyDictionary<int, int> resolved)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(resolved);
        var excluded = ExcludedOf(settings);
        if (excluded.Count == 0)
        {
            return settings;
        }

        var mapped = excluded.Select(t => resolved.GetValueOrDefault(t, t)).Distinct();
        var copy = (JsonObject)settings.Values.DeepClone();
        copy["excluded_tokens"] = string.Join(';', mapped);
        return new QuizSettings(copy);
    }
}
