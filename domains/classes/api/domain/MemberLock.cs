using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// The advisory lock on a member token (<c>pg_advisory_xact_lock(7200001, token)</c>, the two-key form), held until the transaction ends. Enrolment by token and the extra-student link take it, so a link and an enrolment
/// of either person run one after the other.
/// </summary>
internal static class MemberLock
{
    public const int Class = 7_200_001;

    public static Task TakeAsync(DbTx tx, int token, CancellationToken ct) => tx.ExecuteAsync($"select pg_advisory_xact_lock({Class}, {token})", ct);
}
