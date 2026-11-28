namespace Dotnetstore.IntegrationFlow.SqlServer;

/// <summary>
/// Selects what <see cref="SqlServerResource.ResetAsync(Action{SqlServerResetOptions}, CancellationToken)"/>
/// deletes. By default the rows of every table in every user schema are deleted.
/// </summary>
/// <remarks>
/// Whether names are case-sensitive follows the collation of the database. The history tables of
/// temporal tables are always left untouched.
/// </remarks>
public sealed class SqlServerResetOptions
{
    /// <summary>
    /// Tables whose rows are kept, such as migration history or reference data. Use
    /// <c>table</c> to match the name in any schema, or <c>schema.table</c> for one schema.
    /// </summary>
    public IList<string> ExcludedTables { get; } = [];

    /// <summary>When not empty, only tables in these schemas are reset.</summary>
    public IList<string> IncludedSchemas { get; } = [];

    /// <summary>Schemas that are left untouched.</summary>
    public IList<string> ExcludedSchemas { get; } = [];

    /// <summary>Whether identity columns of the reset tables start over. Default: <see langword="false"/>.</summary>
    public bool RestartIdentities { get; set; }
}
