using System.Data;
using Microsoft.EntityFrameworkCore;

namespace Needis.Web.Helpers;

/// <summary>
/// Runs an operation in a SERIALIZABLE transaction on relational providers so that
/// check-then-act sequences (role delete vs. user assign, last-SuperAdmin guard, unique keys)
/// cannot interleave. Returns false when the database aborted the transaction because of a conflict
/// (serialization failure / unique violation) so callers can show a "please retry" message.
/// Non-relational providers (unit tests) just run the operation.
/// </summary>
public static class SerializableTx
{
    public static async Task<bool> TryRunAsync(DbContext db, Func<Task> work)
    {
        if (!db.Database.IsRelational()) { await work(); return true; }

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            await work();
            await tx.CommitAsync();
            return true;
        }
        catch (Exception ex) when (IsConflict(ex))
        {
            // A serialization failure can surface at COMMIT; Npgsql then already completed the transaction
            // and RollbackAsync would throw InvalidOperationException (-> unhandled 500 instead of "please retry").
            try { await tx.RollbackAsync(); } catch (InvalidOperationException) { }
            db.ChangeTracker.Clear();
            return false;
        }
    }

    private static bool IsConflict(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException!)
        {
            if (e is Npgsql.PostgresException pg && pg.SqlState is "40001" or "40P01" or "23505")
                return true;
            if (e.InnerException is null) break;
        }
        return false;
    }
}

public static class SerializableTxOf
{
    /// <summary>Typed variant: returns (false, default) when the database aborted on a conflict.</summary>
    public static async Task<(bool Ok, T? Value)> TryRunAsync<T>(DbContext db, Func<Task<T>> work)
    {
        T? value = default;
        var ok = await SerializableTx.TryRunAsync(db, async () => { value = await work(); });
        return (ok, value);
    }
}
