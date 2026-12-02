using Tsr.Shared.Api;

namespace Tsr.Access.Api;

/// <summary>
/// The commands access publishes to other domains (domains/CLAUDE.md rule 3): public static methods that write access's tables on the caller's own transaction. Plain parameters, no public records.
/// </summary>
public static class AccessCommands
{
    /// <summary>
    /// What PHP's delete of an extra student's <c>users</c> row did to <c>roleid</c> (studentlink.php:262): deletes the role row of <paramref name="userId"/>. Run inside the caller's transaction.
    /// No <c>Permissions</c> cache is cleared: <c>Permissions</c> is scoped per request and the person removed is never the caller.
    /// </summary>
    public static async Task RemoveRoleAsync(DbTx tx, int userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);
        await tx.ExecuteAsync($"delete from access.user_roles where user_id = {userId}", ct);
    }
}
