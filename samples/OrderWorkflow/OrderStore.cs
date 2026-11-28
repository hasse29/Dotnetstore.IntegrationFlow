using Npgsql;

namespace OrderWorkflow;

public sealed class OrderStore(NpgsqlDataSource database)
{
    public async Task CreateSchemaAsync(CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand(
            """
            CREATE TABLE IF NOT EXISTS orders (
                id uuid PRIMARY KEY,
                product text NOT NULL,
                quantity int NOT NULL,
                status text NOT NULL)
            """);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<Order> AddAsync(NewOrder request, CancellationToken cancellationToken)
    {
        var order = new Order(Guid.NewGuid(), request.Product, request.Quantity, "Pending");

        await using var command = database.CreateCommand("INSERT INTO orders VALUES ($1, $2, $3, $4)");
        command.Parameters.Add(new() { Value = order.Id });
        command.Parameters.Add(new() { Value = order.Product });
        command.Parameters.Add(new() { Value = order.Quantity });
        command.Parameters.Add(new() { Value = order.Status });
        await command.ExecuteNonQueryAsync(cancellationToken);

        return order;
    }

    public async Task<Order?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand(
            "SELECT id, product, quantity, status FROM orders WHERE id = $1");
        command.Parameters.Add(new() { Value = id });
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        return await reader.ReadAsync(cancellationToken)
            ? new Order(reader.GetGuid(0), reader.GetString(1), reader.GetInt32(2), reader.GetString(3))
            : null;
    }

    public async Task MarkProcessedAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand("UPDATE orders SET status = 'Processed' WHERE id = $1");
        command.Parameters.Add(new() { Value = id });
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
