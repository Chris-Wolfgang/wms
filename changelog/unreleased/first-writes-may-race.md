type: fix

Two hosts starting together on a new database no longer race to create the bootstrap administrator and the built-in roles (the loser failed to start), and two administrators creating or renaming a role to the same name at once get the documented `409 auth.role_name_taken` instead of a 500.
