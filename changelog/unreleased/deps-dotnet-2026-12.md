type: internal

Update the .NET dependencies (Wolfgang.AuditTrail.EntityFrameworkCore 0.5.0, Wolfgang.TryPattern 0.6.0, bunit 2.16.3, Microsoft.NET.Test.Sdk 18.13.0, xunit.runner.visualstudio 4.0.2). AuditTrail 0.5.0 adds an `ordinal` column and a `(transaction_id, ordinal)` index to `core.audit_header`, so both providers get the `AuditHeaderOrdinal` migration.
