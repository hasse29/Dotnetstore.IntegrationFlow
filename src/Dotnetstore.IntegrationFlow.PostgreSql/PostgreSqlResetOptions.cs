namespace Dotnetstore.IntegrationFlow.PostgreSql;

/// <summary>
/// Selects what <see cref="PostgreSqlResource.ResetAsync(Action{PostgreSqlResetOptions}, CancellationToken)"/>
/// deletes. By default the rows of every table in every user schema are deleted.
/// </summary>
/// <remarks>
/// Names are case-sensitive and must match the database catalog: an unquoted identifier is stored
/// in lower case.
/// </remarks>
public sealed class PostgreSqlResetOptions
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

    /// <summary>Whether sequences owned by the reset tables start over. Default: <see langword="false"/>.</summary>
    public bool RestartSequences { get; set; }
}
