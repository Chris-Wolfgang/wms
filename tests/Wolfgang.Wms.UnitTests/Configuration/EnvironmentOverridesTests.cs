// Copyright (c) Chris Wolfgang. All rights reserved. SPDX-License-Identifier: LicenseRef-TBD

using Microsoft.Extensions.Configuration;
using Wolfgang.Wms.Infrastructure.Database;
using Wolfgang.Wms.Infrastructure.Secrets;
using Wolfgang.Wms.Migrate;

namespace Wolfgang.Wms.UnitTests.Configuration;

/// <summary>
/// E8.4: environment variables (<c>Wms__Database__ConnectionString</c>, <c>Wms__DataProtection__KeyRingPath</c>)
/// override the appsettings values, so container secret stores can supply them. Checked through the loader
/// <c>wms-migrate</c> uses; the hosts use the framework's default order, which is the same.
/// </summary>
public sealed class EnvironmentOverridesTests
{
    [Fact]
    public async Task Environment_variables_win_over_appsettings_for_the_connection_string_and_the_key_ring_path()
    {
        var folder = Directory.CreateTempSubdirectory("wms-config-");
        var database = new DatabaseOptions();
        var keyRing = new KeyRingOptions();
        Environment.SetEnvironmentVariable("WMSTEST_Wms__Database__ConnectionString", "Host=env");
        Environment.SetEnvironmentVariable("WMSTEST_Wms__DataProtection__KeyRingPath", "/from-env");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(folder.FullName, "appsettings.json"), """{ "Wms": { "Database": { "Provider": "PostgreSql", "ConnectionString": "Host=file" }, "DataProtection": { "KeyRingPath": "/from-file" } } }""");
            var configuration = MigrateProgram.DefaultConfiguration(folder.FullName, "WMSTEST_");   // a prefix of its own, so no other test sees these
            configuration.GetSection(DatabaseOptions.SectionName).Bind(database);
            configuration.GetSection(KeyRingOptions.SectionName).Bind(keyRing);
        }
        finally
        {
            Environment.SetEnvironmentVariable("WMSTEST_Wms__Database__ConnectionString", null);
            Environment.SetEnvironmentVariable("WMSTEST_Wms__DataProtection__KeyRingPath", null);
            folder.Delete(recursive: true);
        }

        Assert.Equal("Host=env", database.ConnectionString);
        Assert.Equal("PostgreSql", database.Provider);
        Assert.Equal("/from-env", keyRing.KeyRingPath);
    }
}
