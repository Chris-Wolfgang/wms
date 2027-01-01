// Copyright (c) Chris Wolfgang. All rights reserved. SPDX-License-Identifier: LicenseRef-TBD

using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Testcontainers.PostgreSql;
using Wolfgang.Wms.Infrastructure.Database;

namespace Wolfgang.Wms.IntegrationTests.Database;

/// <summary>
/// The <c>AuditTrail060</c> migration on a database that already holds audit rows, against each engine: it numbers
/// them in the order they were written, numbers new rows after them, and leaves the detail rows tied to their header,
/// on the way up, down and up again.
/// </summary>
public sealed class AuditSequenceMigrationTests
{
    private const string Before = "OneEverywhereAssignment";

    private const string Migration = "AuditTrail060";

    // The ids run against the order the rows were written in, so numbering by id or by insert order shows.
    private static readonly Guid Third = new("00000000-0000-0000-0000-00000000000a");

    private static readonly Guid Second = new("00000000-0000-0000-0000-000000000055");

    private static readonly Guid First = new("00000000-0000-0000-0000-0000000000ff");

    private static readonly Guid New = new("00000000-0000-0000-0000-000000000001");

    private static readonly Guid Transaction = new("00000000-0000-0000-0000-0000000000aa");

    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);



    [SqlServerFact]
    public async Task SqlServer_audit_rows_from_before_the_upgrade_are_numbered_in_the_order_they_were_written()
    {
        await using var database = await SqlServerTestDatabase.StartAsync();

        await AssertUpgradeAsync("SqlServer", database.ConnectionString, trustServerCertificate: true);
    }



    [DockerFact]
    public async Task PostgreSql_audit_rows_from_before_the_upgrade_are_numbered_in_the_order_they_were_written()
    {
        await using var container = new PostgreSqlBuilder("postgres:16").Build();
        await container.StartAsync();

        await AssertUpgradeAsync("PostgreSql", container.GetConnectionString(), trustServerCertificate: false);
    }



    private static async Task AssertUpgradeAsync(string provider, string connectionString, bool trustServerCertificate)
    {
        var builder = new DbContextOptionsBuilder<WmsDbContext>();
        DatabaseServiceCollectionExtensions.Configure(builder, new DatabaseOptions { Provider = provider, ConnectionString = connectionString, TrustServerCertificate = trustServerCertificate });
        await using var context = new WmsDbContext(builder.Options);
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync(Before);
        await InsertHeaderAsync(context, Third, Start.AddMonths(1), ordinal: 1);
        await InsertHeaderAsync(context, Second, Start.AddMonths(1), ordinal: 0);
        await InsertHeaderAsync(context, First, Start, ordinal: 0);
        await InsertDetailAsync(context, First);

        await migrator.MigrateAsync(Migration);
        await InsertHeaderAsync(context, New, Start.AddMonths(2), ordinal: 0);
        var upgraded = await HeadersInSequenceAsync(context);
        var orphanAfterUpgrade = await Record.ExceptionAsync(() => InsertDetailAsync(context, Guid.NewGuid()));

        await migrator.MigrateAsync(Before);
        var orphanAfterDowngrade = await Record.ExceptionAsync(() => InsertDetailAsync(context, Guid.NewGuid()));
        await migrator.MigrateAsync(Migration);
        var upgradedAgain = await HeadersInSequenceAsync(context);

        Assert.Equal([First, Second, Third, New], upgraded);
        Assert.Equal([First, Second, Third, New], upgradedAgain);
        Assert.IsType<DbException>(orphanAfterUpgrade, exactMatch: false);
        Assert.IsType<DbException>(orphanAfterDowngrade, exactMatch: false);
    }



    private static async Task<List<Guid>> HeadersInSequenceAsync(WmsDbContext context)
    {
        return await context.Database.SqlQueryRaw<Guid>("SELECT header_id AS \"Value\" FROM core.audit_header ORDER BY audit_seq").ToListAsync();
    }



    private static async Task InsertHeaderAsync(WmsDbContext context, Guid id, DateTime auditedAt, int ordinal)
    {
        await context.Database.ExecuteSqlAsync($"INSERT INTO core.audit_header (header_id, transaction_id, audited_at_utc, user_id, entity_type, entity_table, entity_key, operation, ordinal) VALUES ({id}, {Transaction}, {auditedAt}, 'system', 'Setting', 'core.setting', '1', 'U', {ordinal})");
    }



    private static async Task InsertDetailAsync(WmsDbContext context, Guid headerId)
    {
        await context.Database.ExecuteSqlAsync($"INSERT INTO core.audit_detail (header_id, column_name, value_text, value_type) VALUES ({headerId}, 'name', 'a', 'System.String')");
    }
}
