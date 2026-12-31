type: fix

The database refuses a second assignment of one role to one user everywhere (without a site); two requests at once used to create a duplicate that made every later change of that assignment fail. The migration `OneEverywhereAssignment` removes existing duplicates, keeping the newest.
