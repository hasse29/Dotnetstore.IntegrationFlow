using System.Xml.Linq;

namespace Dotnetstore.IntegrationFlow.Architecture.Tests;

/// <summary>Enforces the reference table in the implementation plan by reading the project files.</summary>
public class DependencyRuleTests
{
    private const string Prefix = "Dotnetstore.IntegrationFlow.";

    // Add a row when a project is added under src/.
    private static readonly Dictionary<string, (string[] Projects, string[] Packages)> Allowed = new()
    {
        ["Core"] = ([], ["Microsoft.Extensions.Logging.Abstractions"]),
        ["Engine"] = (["Core"], ["Microsoft.Extensions.Logging.Abstractions"]),
        ["MassTransit"] = (["Core"], ["MassTransit"]),
        ["PostgreSql"] = (["Core"], ["Testcontainers.PostgreSql", "Npgsql", "Respawn"]),
        ["RabbitMQ"] = (["Core"], ["Testcontainers.RabbitMq", "RabbitMQ.Client"]),
        ["SqlServer"] = (["Core"], ["Testcontainers.MsSql", "Microsoft.Data.SqlClient", "Respawn"]),
        ["Testing"] = (["Core", "Engine"], []),
        ["Testing.Xunit"] = (["Testing"], ["xunit.v3.extensibility.core"]),
        ["Wolverine"] = (["Core"], ["WolverineFx"]),
    };

    [Fact]
    public void Every_source_project_has_a_rule() =>
        Assert.Equal(
            Allowed.Keys.Order(),
            // Only folders with a project: switching branches can leave bin and obj behind.
            Directory.GetDirectories(SourceRoot())
                .Where(path => Directory.EnumerateFiles(path, "*.csproj").Any())
                .Select(path => Path.GetFileName(path)![Prefix.Length..])
                .Order());

    [Theory]
    [InlineData("Core")]
    [InlineData("Engine")]
    [InlineData("MassTransit")]
    [InlineData("PostgreSql")]
    [InlineData("RabbitMQ")]
    [InlineData("SqlServer")]
    [InlineData("Testing")]
    [InlineData("Testing.Xunit")]
    [InlineData("Wolverine")]
    public void Source_project_has_only_allowed_references(string project)
    {
        var document = XDocument.Load(
            Path.Combine(SourceRoot(), Prefix + project, Prefix + project + ".csproj"));

        var projects = Includes(document, "ProjectReference")
            .Select(include => Path.GetFileNameWithoutExtension(include.Replace('\\', '/'))[Prefix.Length..]);
        var packages = Includes(document, "PackageReference");

        Assert.Equal(Allowed[project].Projects, projects);
        Assert.Equal(Allowed[project].Packages, packages);
    }

    private static IEnumerable<string> Includes(XDocument document, string element) =>
        document.Descendants(element).Select(item => item.Attribute("Include")!.Value);

    private static string SourceRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Dotnetstore.IntegrationFlow.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return Path.Combine(directory.FullName, "src");
    }
}
