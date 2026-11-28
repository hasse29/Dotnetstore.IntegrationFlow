using MassTransit;

namespace MassTransitOrders;

public sealed record NewOrder(int Quantity);

public sealed record OrderSubmitted(Guid OrderId, int Quantity);

public sealed record StockReserved(Guid OrderId);

public sealed class ReserveStockConsumer : IConsumer<OrderSubmitted>
{
    public Task Consume(ConsumeContext<OrderSubmitted> context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // A real system would reserve stock here.
        if (context.Message.Quantity <= 0)
        {
            throw new InvalidOperationException("An order needs a positive quantity.");
        }

        return context.Publish(new StockReserved(context.Message.OrderId), context.CancellationToken);
    }
}
