// Copyright (c) Chris Wolfgang. All rights reserved. SPDX-License-Identifier: LicenseRef-TBD

namespace Wolfgang.Wms.Core.Identity;

/// <summary>
/// The result of a password change (E9.1, E9.2).
/// </summary>
/// <param name="Outcome">What happened.</param>
/// <param name="LockedUntil">When a locked account may try again, else null.</param>
public sealed record PasswordChangeResult(PasswordChangeOutcome Outcome, DateTimeOffset? LockedUntil = null);
