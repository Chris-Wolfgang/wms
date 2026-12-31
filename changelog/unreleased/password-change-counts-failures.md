type: fix

A wrong current password in a password change counts towards the account lockout and the endpoint shares the sign-in rate limit, so an open session can no longer be used to guess the password; a locked account answers `423 auth.locked_out`.
