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

    /// <summary>
    /// The lock every write to one member's grants, role or class access rules takes first (PHP: <c>UPDATE users SET roleid = roleid</c>). Taken by a caller that must not run beside such a write
    /// (the extra-student link, which checks that no grant exists and then deletes the account). Held until the caller's transaction ends; waits at most five seconds. Callers lock several members lowest number first.
    /// </summary>
    public static async Task LockMemberAsync(DbTx tx, int token, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(token);
        await Domain.MemberLock.TakeAsync(tx, token, ct);
    }
}
