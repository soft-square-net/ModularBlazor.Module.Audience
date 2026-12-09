using System.Reflection;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using soft.square.net.WebApi.Modules.Audience.Infrastructure.Data;

namespace soft.square.net.WebApi.Modules.Audience.IntegrationTests;

/// <summary>
/// The migration sets of the four engines exist and describe the model's tables. They are not run here (that needs the
/// engines); <c>Add-Migration.ps1</c> generated them and a model change needs a new migration per engine.
/// </summary>
public class MigrationShapeTests
{
    public static IEnumerable<object[]> Engines => new[] { "PostgreSql", "SqlServer", "MySql", "Oracle" }.Select(e => new object[] { e });

    [Theory, MemberData(nameof(Engines))]
    public void Each_engine_has_the_initial_migration_and_a_snapshot_with_the_three_tables(string engine)
    {
        var assembly = typeof(AudienceDbContext).Assembly;
        var ns = $"soft.square.net.WebApi.Modules.Audience.Infrastructure.Data.Migrations.{engine}";
        var types = assembly.GetTypes().Where(t => t.Namespace == ns).ToList();

        types.Where(t => t.GetCustomAttribute<MigrationAttribute>() is not null).ShouldNotBeEmpty();
        var snapshotType = types.Single(t => typeof(ModelSnapshot).IsAssignableFrom(t));
        var snapshot = (ModelSnapshot)Activator.CreateInstance(snapshotType)!;
        var tables = snapshot.Model.GetEntityTypes()
            .Select(e => e.FindAnnotation("Relational:TableName")?.Value as string).OrderBy(x => x).ToList();
        // Engines without schemas (MySQL, Oracle) prefix the module's tables.
        var prefix = engine is "MySql" or "Oracle" ? "audience_" : "";
        tables.ShouldBe([prefix + "consent_log", prefix + "consents", prefix + "subscribers"]);
    }

    [Theory, MemberData(nameof(Engines))]
    public void The_snapshot_has_no_column_for_an_ip_or_device(string engine)
    {
        var assembly = typeof(AudienceDbContext).Assembly;
        var snapshotType = assembly.GetTypes().Single(t => t.Namespace is not null && t.Namespace.EndsWith("." + engine) && typeof(ModelSnapshot).IsAssignableFrom(t));
        var snapshot = (ModelSnapshot)Activator.CreateInstance(snapshotType)!;
        var columns = snapshot.Model.GetEntityTypes().SelectMany(e => e.GetProperties()).Select(p => p.Name.ToLowerInvariant()).ToList();
        columns.ShouldNotContain(c => c.Contains("ip") && c.Length <= 12 && (c == "ip" || c == "ipaddress" || c.StartsWith("ip_")));
        columns.ShouldNotContain(c => c.Contains("useragent") || c.Contains("remoteaddress"));
    }
}
