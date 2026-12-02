using Tsr.Shared.Api;

namespace Tsr.Assessment.Api;

/// <summary>
/// The commands assessment publishes to other domains (domains/CLAUDE.md rule 3): public static methods that write assessment's tables on the caller's own transaction. Plain parameters, no public records.
/// </summary>
public static class AssessmentCommands
{
    /// <summary>
    /// PHP's extra-student link, the quiz step (studentlink.php MOVES and <c>deleteItem</c> for kind quiz, :296-302): deletes <paramref name="fromToken"/>'s submissions and responses for the quizzes in
    /// <paramref name="dropFromQuizIds"/> and <paramref name="toToken"/>'s for those in <paramref name="dropToQuizIds"/> (the losing side of each conflict), then moves every row left from <paramref name="fromToken"/>
    /// to <paramref name="toToken"/>, submissions first. Takes no quiz lock, as PHP takes none. Run inside the caller's transaction.
    /// </summary>
    public static async Task MoveQuizRecordsAsync(
        DbTx tx, int fromToken, int toToken, IReadOnlyCollection<int> dropFromQuizIds, IReadOnlyCollection<int> dropToQuizIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentNullException.ThrowIfNull(dropFromQuizIds);
        ArgumentNullException.ThrowIfNull(dropToQuizIds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fromToken);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(toToken);
        int[] dropFrom = [.. dropFromQuizIds];
        int[] dropTo = [.. dropToQuizIds];
        await tx.ExecuteAsync($"delete from assessment.spot_quiz_submissions where token = {fromToken} and spot_quiz_id = any({dropFrom})", ct);
        await tx.ExecuteAsync($"delete from assessment.spot_quiz_responses where token = {fromToken} and spot_quiz_id = any({dropFrom})", ct);
        await tx.ExecuteAsync($"delete from assessment.spot_quiz_submissions where token = {toToken} and spot_quiz_id = any({dropTo})", ct);
        await tx.ExecuteAsync($"delete from assessment.spot_quiz_responses where token = {toToken} and spot_quiz_id = any({dropTo})", ct);
        await tx.ExecuteAsync($"update assessment.spot_quiz_submissions set token = {toToken} where token = {fromToken}", ct);
        await tx.ExecuteAsync($"update assessment.spot_quiz_responses set token = {toToken} where token = {fromToken}", ct);
    }
}
