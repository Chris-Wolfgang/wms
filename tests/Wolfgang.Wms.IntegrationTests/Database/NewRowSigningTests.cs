// Copyright (c) Chris Wolfgang. All rights reserved. SPDX-License-Identifier: LicenseRef-TBD

using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Wolfgang.Wms.Infrastructure.Database;
using Wolfgang.Wms.Infrastructure.Database.Auditing;
using Wolfgang.Wms.Infrastructure.Identity;
using Wolfgang.Wms.Infrastructure.Integrity;

namespace Wolfgang.Wms.IntegrationTests.Database;

/// <summary>
/// E10.4 on each provider: a new security row and its signature are one transaction. The row is stored signed with its
/// real id, and a signature that cannot be made leaves no row behind, nor anything a later save would sign.
/// </summary>
public sealed class NewRowSigningTests
{
    [SqlServerFact]
    public async Task SqlServer_a_new_row_is_stored_with_its_signature_or_not_at_all()
    {
        await using var database = await SqlServerTestDatabase.StartAsync();

        await AssertSigningAsync("SqlServer", database.ConnectionString, trustServerCertificate: true);
    }



    [DockerFact]
    public async Task PostgreSql_a_new_row_is_stored_with_its_signature_or_not_at_all()
    {
        await using var container = new PostgreSqlBuilder("postgres:16").Build();
        await container.StartAsync();

        await AssertSigningAsync("PostgreSql", container.GetConnectionString(), trustServerCertificate: false);
    }



    private static async Task AssertSigningAsync(string provider, string connectionString, bool trustServerCertificate)
    {
        await TestMigrations.ApplyAsync(provider, connectionString);
        var signer = new SwitchableSigner();
        var interceptor = new IntegritySigningInterceptor(signer);
        var builder = new DbContextOptionsBuilder<WmsDbContext>();
        DatabaseServiceCollectionExtensions.Configure(builder, new DatabaseOptions { Provider = provider, ConnectionString = connectionString, TrustServerCertificate = trustServerCertificate });
        builder.AddInterceptors(interceptor);
        await using var context = new WmsDbContext(builder.Options, SystemAuditUserProvider.Instance, WmsAuditing.Options(), [interceptor]);

        var alice = NewUser("alice");
        context.Add(alice);
        await context.SaveChangesAsync();
        signer.Fails = true;
        context.Add(NewUser("mallory"));
        var refused = await Record.ExceptionAsync(async () => await context.SaveChangesAsync());
        context.ChangeTracker.Clear();
        signer.Fails = false;
        context.Add(NewUser("bob"));
        await context.SaveChangesAsync();

        var stored = await context.Users.AsNoTracking().OrderBy(u => u.Id).ToListAsync();
        Assert.IsType<NotSupportedException>(refused);
        Assert.Equal(["ALICE", "BOB"], stored.Select(u => u.UserNameNormalized));
        foreach (var user in stored)
        {
            Assert.True(await signer.IsValidAsync(user, "core.user", CancellationToken.None), $"{user.UserNameNormalized}: {user.Signature}");
        }

        Assert.Equal(alice.Id, stored[0].Id);
    }



    private static User NewUser(string name)
    {
        return new User { UserName = name, UserNameNormalized = name.ToUpperInvariant(), DisplayName = name };
    }



    private sealed class SwitchableSigner : IIntegritySigner
    {
        public bool Fails { get; set; }



        public Task<string> SignAsync(string content, CancellationToken cancellationToken)
        {
            return Task.FromResult("signed " + content.Split('\n')[0]);   // the id, which is the first line of what is signed
        }



        public Task<bool> IsValidAsync(ISignedEntity entity, string table, CancellationToken cancellationToken)
        {
            return Task.FromResult(string.Equals(entity.Signature, "signed " + entity.Id, StringComparison.Ordinal));
        }



        public async Task SignAllAsync(IEnumerable<ISignedEntity> entities, CancellationToken cancellationToken)
        {
            foreach (var entity in entities)
            {
                if (Fails)
                {
                    throw new NotSupportedException("The key is not available.");
                }

                entity.Signature = await SignAsync(IntegritySigner.Message(entity), cancellationToken);
            }
        }
    }
}
