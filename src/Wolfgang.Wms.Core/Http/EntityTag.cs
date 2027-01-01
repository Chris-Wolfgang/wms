// Copyright (c) Chris Wolfgang. All rights reserved. SPDX-License-Identifier: LicenseRef-TBD

using System.Globalization;
using Wolfgang.Wms.Core.Caching;

namespace Wolfgang.Wms.Core.Http;

/// <summary>
/// A strong HTTP entity tag derived from the database row version (E1.12, ADR 0003). A single resource's tag
/// is its <c>row_version</c>; a list's or report's tag is the highest <c>row_version</c> in scope plus the
/// row count, so an insert, an update and a delete each change it. Validation costs one version column
/// read, never a hash of the body.
/// </summary>
/// <remarks>
/// A row version is the row's <c>row_version</c> column: a <c>bigint</c> that both providers take from one sequence
/// for the whole database on every write, so it only grows and two rows never share a version. It is not a count of
/// the row's own changes.
/// </remarks>
public readonly record struct EntityTag
{
    private EntityTag(string value)
    {
        Value = value;
    }



    /// <summary>
    /// The header value, quotes included, ready for <c>ETag</c>.
    /// </summary>
    public string Value { get; }



    /// <summary>
    /// The tag for one resource: its row version.
    /// </summary>
    public static EntityTag FromRowVersion(ulong rowVersion)
    {
        return new EntityTag(string.Create(CultureInfo.InvariantCulture, $"\"{rowVersion:x}\""));
    }



    /// <summary>
    /// The tag for a list or report: the highest row version in scope and the number of rows, so that a
    /// delete (count changes) is as visible as an update (version changes). The two hex numbers are joined
    /// with <c>|</c>; the value is opaque to clients (RFC 9110 allows any visible character but the quote).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    public static EntityTag FromCollection(ulong maxRowVersion, long count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        return new EntityTag(string.Create(CultureInfo.InvariantCulture, $"\"{maxRowVersion:x}|{count:x}\""));
    }



    /// <summary>
    /// The tag for a list or report from the stamp an <see cref="IRowVersionSource"/> read for it.
    /// </summary>
    public static EntityTag FromCollection(RowVersionStamp stamp)
    {
        return FromCollection(stamp.MaxRowVersion, stamp.RowCount);
    }



    /// <summary>
    /// True when an <c>If-None-Match</c> header names this tag: the header is <c>*</c>, or one of its
    /// comma-separated entries equals <see cref="Value"/> after any <c>W/</c> weak marker is dropped
    /// (RFC 9110 weak comparison, which is what <c>If-None-Match</c> uses).
    /// </summary>
    public bool IsMatchedBy(string? ifNoneMatch)
    {
        if (string.IsNullOrWhiteSpace(ifNoneMatch))
        {
            return false;
        }

        var header = ifNoneMatch.AsSpan().Trim();
        if (header.SequenceEqual("*"))
        {
            return true;
        }

        foreach (var range in header.Split(','))
        {
            var candidate = header[range].Trim();
            if (candidate.StartsWith("W/", StringComparison.Ordinal))
            {
                candidate = candidate[2..];
            }

            if (candidate.SequenceEqual(Value))
            {
                return true;
            }
        }

        return false;
    }



    /// <summary>
    /// True when an <c>If-Match</c> header names this tag under the strong comparison RFC 9110 requires for
    /// it: the header is <c>*</c>, or one of its comma-separated entries equals <see cref="Value"/> exactly.
    /// A <c>W/</c> weak entry never matches, so a client that holds only a weak tag cannot pass a
    /// precondition meant to prove it read the current <c>row_version</c>.
    /// </summary>
    public bool IsStronglyMatchedBy(string? ifMatch)
    {
        if (string.IsNullOrWhiteSpace(ifMatch))
        {
            return false;
        }

        var header = ifMatch.AsSpan().Trim();
        if (header.SequenceEqual("*"))
        {
            return true;
        }

        foreach (var range in header.Split(','))
        {
            var candidate = header[range].Trim();
            if (!candidate.StartsWith("W/", StringComparison.Ordinal) && candidate.SequenceEqual(Value))
            {
                return true;
            }
        }

        return false;
    }



    /// <inheritdoc/>
    public override string ToString()
    {
        return Value;
    }
}
