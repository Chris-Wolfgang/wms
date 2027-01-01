type: fix

A save that fails with a transient database error is reported as failed instead of being replayed: the replay kept the audit rows, lost the change and answered success.
