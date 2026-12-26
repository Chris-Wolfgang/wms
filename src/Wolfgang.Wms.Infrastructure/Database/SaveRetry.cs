// Copyright (c) Chris Wolfgang. All rights reserved. SPDX-License-Identifier: LicenseRef-TBD

using Microsoft.EntityFrameworkCore;

namespace Wolfgang.Wms.Infrastructure.Database;

/// <summary>
/// Runs a read-decide-save operation again when another request saved the same row first. For changes the server
/// makes on its own account (counting a failed sign-in, revoking sessions): nobody sent a version to compare, so a
/// lost race is not the caller's <c>412</c>, it only means deciding again on the current row.
/// </summary>
internal static class SaveRetry
{
    /// <summary>
    /// Every round lets one of the competing writers through, so this bounds how many may compete for one row before
    /// the last ones give up with the concurrency exception.
    /// </summary>
    public const int MaxAttempts = 64;



    /// <summary>
    /// Runs <paramref name="operation"/>, which must read everything it changes, until its save is not beaten.
    /// </summary>
    public static async Task<T> RunAsync<T>(WmsDbContext context, Func<Task<T>> operation)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await operation().ConfigureAwait(false);
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxAttempts)
            {
                context.ChangeTracker.Clear();   // the next round reads the row the winner saved
            }
        }
    }
}
