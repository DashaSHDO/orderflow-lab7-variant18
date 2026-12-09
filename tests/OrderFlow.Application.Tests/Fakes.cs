using OrderFlow.Domain;

namespace OrderFlow.Application.Tests;

// The three hand-written doubles of the rewritten suite (Tasks 2–3 reference). No mocking framework is needed:
// the store is a fake (a working in-memory implementation), the mail gateway is a spy (it records what was sent and
// offers the assertions), the clock is a stub whose value the test sets.

/// <summary>A working store over three lists. Ids are assigned when an order is added, as the database would on save.</summary>
public sealed class InMemoryStore : IOrderFlowStore
{
    public List<Product> Products { get; } = new();
    public List<Customer> Customers { get; } = new();
    public List<Order> Orders { get; } = new();
    public Task<List<Order>> OrdersAwaitingDispatchAsync(CancellationToken ct = default) => Task.FromResult(
        Orders.Where(o => o.Status == OrderStatus.Paid).OrderBy(o => o.PaidAtUtc).ThenBy(o => o.Id).ToList());

    public Task<List<Product>> SearchProductsAsync(string? q, CancellationToken ct = default) =>
        Task.FromResult(Products.Where(p => string.IsNullOrWhiteSpace(q)
                                            || p.Name.Contains(q.Trim(), StringComparison.OrdinalIgnoreCase)
                                            || p.Sku.Contains(q.Trim(), StringComparison.OrdinalIgnoreCase))
                                .OrderBy(p => p.Id).ToList());

    public Task<Product?> GetProductAsync(int id, CancellationToken ct = default) =>
        Task.FromResult(Products.FirstOrDefault(p => p.Id == id));

    public Task<List<Customer>> GetCustomersAsync(CancellationToken ct = default) =>
        Task.FromResult(Customers.OrderBy(c => c.Id).ToList());

    public Task<Customer?> GetCustomerAsync(int id, CancellationToken ct = default) =>
        Task.FromResult(Customers.FirstOrDefault(c => c.Id == id));

    public Task<Order?> GetOrderAsync(int id, CancellationToken ct = default) =>
        Task.FromResult(Orders.FirstOrDefault(o => o.Id == id));

    public Task<(List<Order> Items, int Total)> SearchOrdersAsync(
        int? customerId, string? q, bool caseSensitive, int page, int pageSize, CancellationToken ct = default)
    {
        var comparison = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var all = Orders.Where(o => customerId is null || o.CustomerId == customerId)
                        .Where(o => string.IsNullOrWhiteSpace(q) || o.Number.Contains(q.Trim(), comparison)
                                    || (o.Customer?.Name ?? "").Contains(q.Trim(), comparison))
                        .OrderByDescending(o => o.CreatedAtUtc).ThenByDescending(o => o.Id).ToList();
        return Task.FromResult((all.Skip((page - 1) * pageSize).Take(pageSize).ToList(), all.Count));
    }

    public Task<int> CountPlacedOrdersAsync(int customerId, int excludingOrderId, DateTime placedBeforeUtc, CancellationToken ct = default) =>
        Task.FromResult(Orders.Count(o => o.CustomerId == customerId && o.Id != excludingOrderId
                                          && o.PlacedAtUtc != null && o.PlacedAtUtc < placedBeforeUtc
                                          && o.Status != OrderStatus.Cancelled));

    public void Add(Order order)
    {
        if (order.Id == 0)
            order.Id = Orders.Count == 0 ? 1 : Orders.Max(o => o.Id) + 1;
        Orders.Add(order);
    }

    public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;

    public Task ResetAsync(CancellationToken ct = default)
    {
        Products.Clear(); Customers.Clear(); Orders.Clear();
        return Task.CompletedTask;
    }
}

/// <summary>Records every message handed to the gateway, and asserts on what was sent.</summary>
public sealed class SpyEmailSender : IEmailSender
{
    public sealed record Message(string To, string Subject, string Body);

    public List<Message> Sent { get; } = new();

    public Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        Sent.Add(new Message(to, subject, body));
        return Task.CompletedTask;
    }

    public SpyEmailSender ShouldHaveSentOneMessageTo(string to)
    {
        Sent.Should().ContainSingle().Which.To.Should().Be(to);
        return this;
    }

    public SpyEmailSender AboutOrder(string number)
    {
        Sent.Single().Subject.Should().Contain(number);
        Sent.Single().Body.Should().Contain(number);
        return this;
    }

    public SpyEmailSender StatingTheAmountDue(decimal total)
    {
        Sent.Single().Body.Should().Contain(total.ToString("0.00"));
        return this;
    }

    public void ShouldHaveSentNothing() => Sent.Should().BeEmpty();
}

/// <summary>A clock the test sets and moves.</summary>
public sealed class FixedClock(DateTime utcNow) : IClock
{
    public DateTime UtcNow { get; set; } = utcNow;

    public void Advance(TimeSpan by) => UtcNow += by;
}

/// <summary>The demo data the tests start from: two customers, five products.</summary>
public static class Demo
{
    public static Customer Alice() => new() { Id = 1, Name = "Alice Koval", Email = "alice@example.com", Address = "Khreshchatyk St 22, apt 5", City = "Kyiv", Country = "Ukraine", Tier = CustomerTier.VIP };
    public static Customer Bob() => new() { Id = 2, Name = "Bob Melnyk", Email = "bob@example.com", Address = "Svobody Ave 10", City = "Lviv", Country = "Ukraine", Tier = CustomerTier.Regular };

    public static InMemoryStore Store()
    {
        var store = new InMemoryStore();
        store.Customers.AddRange([Alice(), Bob()]);
        store.Products.AddRange(
        [
            new Product { Id = 1, Sku = "STA-001", Name = "Paper clip", Price = 0.10m, Stock = 500 },
            new Product { Id = 6, Sku = "OFF-101", Name = "Stapler", Price = 12.90m, Stock = 40 },
            new Product { Id = 7, Sku = "OFF-102", Name = "Laptop stand", Price = 39.90m, Stock = 2 },
            new Product { Id = 8, Sku = "OFF-103", Name = "Desk lamp", Price = 45.00m, Stock = 25 },
            new Product { Id = 10, Sku = "FUR-202", Name = "Office chair", Price = 189.00m, Stock = 15 },
            new Product { Id = 12, Sku = "FUR-204", Name = "Standing desk", Price = 499.00m, Stock = 10 },
        ]);
        return store;
    }

    /// <summary>Example 1 of the quote policy: 2 × Standing desk, Office chair, Stapler, Paper clip; subtotal 1,200.00.</summary>
    public static (int ProductId, int Quantity)[] Example1 => [(12, 2), (10, 1), (6, 1), (1, 1)];
}
