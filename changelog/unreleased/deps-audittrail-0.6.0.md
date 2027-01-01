type: internal

Update the .NET dependencies (Wolfgang.AuditTrail.EntityFrameworkCore 0.6.0). AuditTrail 0.6.0 adds the `audit_seq` and `occurred_at_utc` columns to `core.audit_header` and widens `core.audit_detail.value_type`, so both providers get the `AuditTrail060` migration. It numbers the existing audit rows in the order they were written; on SQL Server it also rebuilds `core.audit_header`, clustered on `audit_seq`.

A new user, role or role assignment is now signed through AuditTrail's rows-written hook, inside the transaction that inserts it: if signing fails, the row is not saved.
