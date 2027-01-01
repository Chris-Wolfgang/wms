// Copyright (c) Chris Wolfgang. All rights reserved. SPDX-License-Identifier: LicenseRef-TBD

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Wolfgang.Wms.Core.Authorization;
using Wolfgang.Wms.Core.Identity;
using Wolfgang.Wms.Core.Settings;
using Wolfgang.Wms.Domain.Settings;
using Wolfgang.Wms.Infrastructure.Database;
using Wolfgang.Wms.Infrastructure.Integrity;

namespace Wolfgang.Wms.Infrastructure.Identity;

/// <summary>
/// <see cref="ILocalAccounts"/> over <c>core.user</c> (E9): passwords hashed with ASP.NET Core Identity's
/// PBKDF2 hasher, lockout after the configured number of failures for the configured duration, every attempt
/// logged at Warning with its outcome (E10.6), and the bootstrap administrator created once (E9.1).
/// </summary>
public sealed partial class EfLocalAccounts : ILocalAccounts
{
    private readonly WmsDbContext _context;
    private readonly IPasswordHasher<User> _hasher;
    private readonly ISettings _settings;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<EfLocalAccounts> _logger;
    private readonly IRoles _roles;
    private readonly IIntegritySigner _signer;



    /// <summary>
    /// Creates the accounts.
    /// </summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public EfLocalAccounts(WmsDbContext context, IPasswordHasher<User> hasher, ISettings settings, TimeProvider timeProvider, ILogger<EfLocalAccounts> logger, IRoles roles, IIntegritySigner signer)
    {
        _signer = signer ?? throw new ArgumentNullException(nameof(signer));
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _hasher = hasher ?? throw new ArgumentNullException(nameof(hasher));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _roles = roles ?? throw new ArgumentNullException(nameof(roles));
    }



    /// <inheritdoc/>
    public Task<LocalLoginResult> LoginAsync(string userName, string password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userName);
        ArgumentNullException.ThrowIfNull(password);

        var check = new PasswordCheck(_hasher, password);
        return SaveRetry.RunAsync(_context, () => LoginOnceAsync(userName, password, check, cancellationToken));
    }



    private async Task<LocalLoginResult> LoginOnceAsync(string userName, string password, PasswordCheck check, CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var user = await FindByNameAsync(userName, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return RefuseUnknown(userName, password);
        }

        // E10.4: a found row is verified before anything is read from it, so a hash nulled outside the application
        // is an integrity failure, not an ordinary wrong password.
        if (!await _signer.IsValidAsync(user, UserConfiguration.Schema + "." + UserConfiguration.Table, cancellationToken).ConfigureAwait(false))
        {
            LogAttempt(_logger, userName, LocalLoginOutcome.IntegrityFailure);
            return LocalLoginResult.Refused(LocalLoginOutcome.IntegrityFailure);
        }

        if (user.PasswordHash is null)
        {
            return RefuseUnknown(userName, password);   // a provider account: it has no local password
        }

        if (user.IsDisabled)
        {
            LogAttempt(_logger, userName, LocalLoginOutcome.Disabled);
            return LocalLoginResult.Refused(LocalLoginOutcome.Disabled);
        }

        if (user.LockedUntil is { } lockedUntil && lockedUntil > now)
        {
            LogAttempt(_logger, userName, LocalLoginOutcome.LockedOut);
            return LocalLoginResult.Refused(LocalLoginOutcome.LockedOut, lockedUntil);
        }

        var verification = check.Against(user, user.PasswordHash);
        if (verification == PasswordVerificationResult.Failed)
        {
            return await RecordFailureAsync(user, now, cancellationToken).ConfigureAwait(false);
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = _hasher.HashPassword(user, password);
        }

        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        user.UpdatedAt = now;
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        LogAttempt(_logger, userName, LocalLoginOutcome.Success);
        return LocalLoginResult.Succeeded(await ViewAsync(user, now, cancellationToken).ConfigureAwait(false));
    }



    private LocalLoginResult RefuseUnknown(string userName, string password)
    {
        _hasher.VerifyHashedPassword(new User(), _hasher.HashPassword(new User(), "dummy"), password);   // same cost whether the name exists or not
        LogAttempt(_logger, userName, LocalLoginOutcome.InvalidCredentials);
        return LocalLoginResult.Refused(LocalLoginOutcome.InvalidCredentials);
    }



    /// <inheritdoc/>
    public Task<PasswordChangeResult> ChangePasswordAsync(long userId, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(currentPassword);
        ArgumentNullException.ThrowIfNull(newPassword);

        var check = new PasswordCheck(_hasher, currentPassword);
        return SaveRetry.RunAsync(_context, () => ChangePasswordOnceAsync(userId, newPassword, check, cancellationToken));
    }



    private async Task<PasswordChangeResult> ChangePasswordOnceAsync(long userId, string newPassword, PasswordCheck check, CancellationToken cancellationToken)
    {
        var user = await _context.Set<User>().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return new PasswordChangeResult(PasswordChangeOutcome.UserNotFound);
        }

        if (!await _signer.IsValidAsync(user, UserConfiguration.Schema + "." + UserConfiguration.Table, cancellationToken).ConfigureAwait(false))
        {
            LogPasswordChange(_logger, user.UserName, PasswordChangeOutcome.IntegrityFailure);   // E10.4: never re-sign a row changed outside the application
            return new PasswordChangeResult(PasswordChangeOutcome.IntegrityFailure);
        }

        if (user.PasswordHash is null)
        {
            return new PasswordChangeResult(PasswordChangeOutcome.UserNotFound);
        }

        var now = _timeProvider.GetUtcNow();
        if (user.LockedUntil is { } lockedUntil && lockedUntil > now)
        {
            LogPasswordChange(_logger, user.UserName, PasswordChangeOutcome.LockedOut);
            return new PasswordChangeResult(PasswordChangeOutcome.LockedOut, lockedUntil);
        }

        if (check.Against(user, user.PasswordHash) == PasswordVerificationResult.Failed)
        {
            var failure = await RecordFailureAsync(user, now, cancellationToken).ConfigureAwait(false);
            var outcome = failure.Outcome == LocalLoginOutcome.LockedOut ? PasswordChangeOutcome.LockedOut : PasswordChangeOutcome.CurrentPasswordWrong;
            LogPasswordChange(_logger, user.UserName, outcome);
            return new PasswordChangeResult(outcome, failure.LockedUntil);
        }

        if (PasswordPolicy.Check(newPassword) is not null)
        {
            LogPasswordChange(_logger, user.UserName, PasswordChangeOutcome.NewPasswordRejected);
            return new PasswordChangeResult(PasswordChangeOutcome.NewPasswordRejected);
        }

        user.PasswordHash = _hasher.HashPassword(user, newPassword);
        user.MustChangePassword = false;
        user.FailedLoginCount = 0;
        user.SessionsValidAfter = now;
        user.UpdatedAt = now;
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        LogPasswordChange(_logger, user.UserName, PasswordChangeOutcome.Changed);
        return new PasswordChangeResult(PasswordChangeOutcome.Changed);
    }



    /// <inheritdoc/>
    public async Task<LocalUser?> FindAsync(long userId, CancellationToken cancellationToken)
    {
        var user = await _context.Set<User>().AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken).ConfigureAwait(false);
        if (user is null || !await _signer.IsValidAsync(user, UserConfiguration.Schema + "." + UserConfiguration.Table, cancellationToken).ConfigureAwait(false))
        {
            return null;   // E10.4: a row changed outside the application is treated as absent, its admin flag included
        }

        return await ViewAsync(user, _timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
    }



    /// <inheritdoc/>
    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken)
    {
        return _context.Database.CanConnectAsync(cancellationToken);
    }



    /// <inheritdoc/>
    public Task<bool> EnsureBootstrapAdminAsync(string userName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userName);

        // Every host runs this at startup, so two may find no administrator at once: the loser finds the winner's.
        return SaveRetry.RunAsync(_context, () => EnsureBootstrapAdminOnceAsync(userName, cancellationToken), "ux_user_user_name_normalized");
    }



    private async Task<bool> EnsureBootstrapAdminOnceAsync(string userName, CancellationToken cancellationToken)
    {
        if (await _context.Set<User>().AnyAsync(u => u.IsLocalAdmin, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var now = _timeProvider.GetUtcNow();
        var admin = new User
        {
            UserName = userName,
            UserNameNormalized = Normalize(userName),
            DisplayName = "Administrator",
            MustChangePassword = true,
            IsLocalAdmin = true,
            CreatedAt = now,
            UpdatedAt = now,
        };
        admin.PasswordHash = _hasher.HashPassword(admin, PasswordPolicy.BootstrapDefault);
        await _context.Set<User>().AddAsync(admin, cancellationToken).ConfigureAwait(false);
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        LogBootstrapAdmin(_logger, userName);
        return true;
    }



    /// <summary>
    /// The normalised form of a user name (invariant upper case), the unique sign-in key.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="userName"/> is null.</exception>
    public static string Normalize(string userName)
    {
        ArgumentNullException.ThrowIfNull(userName);
        return userName.Trim().ToUpperInvariant();
    }



    private async Task<LocalLoginResult> RecordFailureAsync(User user, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var threshold = await _settings.GetAsync(AuthSettings.LockoutThreshold, SettingScopeRef.Organization, cancellationToken).ConfigureAwait(false);
        user.FailedLoginCount++;
        user.UpdatedAt = now;
        var outcome = LocalLoginOutcome.InvalidCredentials;
        if (user.FailedLoginCount >= threshold)
        {
            user.LockedUntil = now + await _settings.GetAsync(AuthSettings.LockoutDuration, SettingScopeRef.Organization, cancellationToken).ConfigureAwait(false);
            user.FailedLoginCount = 0;
            outcome = LocalLoginOutcome.LockedOut;
        }

        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        LogAttempt(_logger, user.UserName, outcome);
        return LocalLoginResult.Refused(outcome, user.LockedUntil);
    }



    private Task<User?> FindByNameAsync(string userName, CancellationToken cancellationToken)
    {
        var normalized = Normalize(userName);
        return _context.Set<User>().SingleOrDefaultAsync(u => u.UserNameNormalized == normalized, cancellationToken);
    }



    /// <summary>
    /// The session view: the local administrator holds every permission everywhere (E10.1); everyone's
    /// active role assignments add theirs (E10.2, E10.3).
    /// </summary>
    private async Task<LocalUser> ViewAsync(User user, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var grants = EfSessionGrants.Combine(user.IsLocalAdmin, await _roles.GrantsOfAsync(user.Id, now, cancellationToken).ConfigureAwait(false));
        return new LocalUser(user.Id, user.UserName, user.DisplayName, user.MustChangePassword, user.IsLocalAdmin, user.IsDisabled, grants);
    }



    [LoggerMessage(Level = LogLevel.Warning, Message = "Local sign-in for '{UserName}': {Outcome}.")]
    private static partial void LogAttempt(ILogger logger, string userName, LocalLoginOutcome outcome);



    [LoggerMessage(Level = LogLevel.Warning, Message = "Password change for '{UserName}': {Outcome}.")]
    private static partial void LogPasswordChange(ILogger logger, string userName, PasswordChangeOutcome outcome);



    [LoggerMessage(Level = LogLevel.Information, Message = "Bootstrap administrator '{UserName}' created; sign in with the documented default password and change it (docs/AUTH.md).")]
    private static partial void LogBootstrapAdmin(ILogger logger, string userName);



    /// <summary>
    /// One password against an account's hash, derived again only when the hash changed: a request that has to decide
    /// again after losing a save does not pay for another PBKDF2 derivation.
    /// </summary>
    private sealed class PasswordCheck(IPasswordHasher<User> hasher, string password)
    {
        private string? _hash;
        private PasswordVerificationResult _result;



        public PasswordVerificationResult Against(User user, string hash)
        {
            if (!string.Equals(_hash, hash, StringComparison.Ordinal))
            {
                _result = hasher.VerifyHashedPassword(user, hash, password);
                _hash = hash;
            }

            return _result;
        }
    }
}
