type: internal

Update the .NET dependencies (Wolfgang.AuditTrail.EntityFrameworkCore 0.7.0). The audit tables do not change, so there is no migration. When writing the audit rows fails, AuditTrail now puts the change tracker back without an `InvalidOperationException` of its own; the WMS model restricts deletes between audit rows, the mapping that triggered it.
