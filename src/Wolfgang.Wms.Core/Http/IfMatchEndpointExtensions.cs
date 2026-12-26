// Copyright (c) Chris Wolfgang. All rights reserved. SPDX-License-Identifier: LicenseRef-TBD

using Microsoft.AspNetCore.Builder;

namespace Wolfgang.Wms.Core.Http;

/// <summary>
/// Declares the precondition of an endpoint.
/// </summary>
public static class IfMatchEndpointExtensions
{
    /// <summary>
    /// Documents that the endpoint checks <c>If-Match</c>; the handler still does the checking.
    /// </summary>
    /// <param name="builder">The endpoint.</param>
    /// <param name="required">Whether every call needs the header.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    public static RouteHandlerBuilder ChecksIfMatch(this RouteHandlerBuilder builder, bool required)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.WithMetadata(new IfMatchMetadata(required));
    }
}
