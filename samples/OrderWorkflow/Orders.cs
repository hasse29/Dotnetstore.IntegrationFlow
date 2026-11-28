namespace OrderWorkflow;

public sealed record NewOrder(string Product, int Quantity);

public sealed record Order(Guid Id, string Product, int Quantity, string Status);

public sealed record OrderCreated(Guid OrderId);
