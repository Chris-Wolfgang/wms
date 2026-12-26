// Copyright (c) Chris Wolfgang. All rights reserved. SPDX-License-Identifier: LicenseRef-TBD

namespace Wolfgang.Wms.Core.Http;

/// <summary>
/// Marks an endpoint that checks <c>If-Match</c> (<see cref="Preconditions"/>), so the OpenAPI document tells a client
/// to send it.
/// </summary>
/// <param name="Required">Whether every call needs the header; otherwise only one that changes a stored row does.</param>
public sealed record IfMatchMetadata(bool Required);
