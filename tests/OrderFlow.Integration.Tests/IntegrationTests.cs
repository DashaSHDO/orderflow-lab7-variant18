using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OrderFlow.Application;
using OrderFlow.Domain;
using OrderFlow.Infrastructure;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace OrderFlow.Integration.Tests;

[CollectionDefinition("Database", DisableParallelization = true)]
public sealed class DatabaseCollection;

[Collection("Database")]
[TestCaseOrderer("OrderFlow.Integration.Tests.ShuffleOrderer", "OrderFlow.Integration.Tests")]
public sealed class IntegrationTests
{
    private static readonly string DatabasePath = Path.Combine(Path.GetTempPath(), "orderflow-lab7-integration.db");
    private readonly DbContextOptions<OrderFlowDbContext> options;
    private readonly CarrierSpy carrier = new();
    private readonly EmailSpy email = new();
    private readonly FixedClock clock = new(new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc));
    private static readonly VariantOptions Variant = new() { Number = 18, Enabled = new HashSet<string>() };
    private static readonly PricingRules Pricing = new() { ThresholdInclusive = Variant.DiscountThresholdInclusive };
    private static readonly DispatchRules Rules = Variant.DispatchRules;

    public IntegrationTests()
    {
        options = new DbContextOptionsBuilder<OrderFlowDbContext>().UseSqlite($"Data Source={DatabasePath}").Options;
        using var db = Context();
        db.Database.EnsureCreated();
        SeedData.EnsureSeeded(db, Pricing, Variant.InvoiceRounding);
        if (!string.Equals(Environment.GetEnvironmentVariable("ORDERFLOW_SKIP_CLEAN"), "1", StringComparison.Ordinal))
            db.Database.ExecuteSqlRaw("DELETE FROM Shipments; DELETE FROM OrderLines; DELETE FROM Invoices; DELETE FROM Orders;");
    }

    private OrderFlowDbContext Context() => new(options);

    private async Task<int> CreatePaidOrder(int quantity = 21, decimal total = 100m, DateTime? paid = null, DateTime? created = null)
    {
        using var db = Context();
        var customer = await db.Customers.FirstAsync(c => c.Id == 2);
        var product = await db.Products.FirstAsync();
        var order = new Order
        {
            Number = $"LAB7-{Guid.NewGuid():N}", Customer = customer, CustomerId = customer.Id,
            Status = OrderStatus.Paid, CreatedAtUtc = created ?? clock.UtcNow.AddDays(-1), PaidAtUtc = paid ?? clock.UtcNow,
            Lines = [new OrderLine { ProductId = product.Id, ProductName = product.Name, UnitPrice = 1m, Quantity = quantity }],
            Invoice = new Invoice { Number = $"INV-{Guid.NewGuid():N}", IssuedAtUtc = clock.UtcNow, BillToName = customer.Name,
                BillToAddress = customer.FullAddress, Subtotal = total, Net = total, Total = total }
        };
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        return order.Id;
    }

    private DispatchService Service() => new(new EfStore(Context(), Pricing, Variant), carrier, email, clock, Rules);

    [Fact]
    public async Task Dispatch_persists_order_and_shipment_and_notifies_customer()
    {
        var id = await CreatePaidOrder();
        var shipment = await Service().DispatchAsync(id);
        using var verifyDb = Context();
        var readBack = await new EfStore(verifyDb, Pricing, Variant).GetOrderAsync(id);
        readBack!.Status.Should().Be(OrderStatus.Shipped);
        readBack.ShippedAtUtc.Should().Be(clock.UtcNow);
        readBack.Shipment!.TrackingNumber.Should().Be(shipment.TrackingNumber);
        readBack.Shipment.Parcels.Should().Be(shipment.Parcels);
        readBack.Shipment.ServiceLevel.Should().Be(shipment.ServiceLevel);
        readBack.Shipment.PromisedDeliveryDate.Should().Be(shipment.PromisedDeliveryDate);
        carrier.Requests.Should().ContainSingle().Which.Should().BeEquivalentTo(new CarrierConsignment(
            readBack.Number, 2, "standard", readBack.Customer!.Name, readBack.Customer.FullAddress));
        var message = email.Messages.Should().ContainSingle().Which;
        message[0].Should().Be(readBack.Customer.Email);
        message[2].Should().Contain(shipment.TrackingNumber).And.Contain("2026-12-09");
    }

    [Fact]
    public async Task Queue_uses_payment_time_not_creation_time()
    {
        var laterCreatedEarlierPaid = await CreatePaidOrder(1, 100m, clock.UtcNow.AddHours(-2), clock.UtcNow);
        var earlierCreatedLaterPaid = await CreatePaidOrder(1, 100m, clock.UtcNow.AddHours(-1), clock.UtcNow.AddDays(-2));
        using var db = Context();
        var queue = await new EfStore(db, Pricing, Variant).OrdersAwaitingDispatchAsync();
        queue.Select(o => o.Id).Should().ContainInOrder(laterCreatedEarlierPaid, earlierCreatedLaterPaid);
    }

    [Fact]
    public async Task Sqlite_unique_index_rejects_second_shipment_for_same_order()
    {
        var id = await CreatePaidOrder(1);
        using var db = Context();
        db.Shipments.AddRange(new Shipment { OrderId = id, TrackingNumber = "A", Parcels = 1, ServiceLevel = "standard", DispatchedAtUtc = clock.UtcNow, PromisedDeliveryDate = DateOnly.FromDateTime(clock.UtcNow) },
            new Shipment { OrderId = id, TrackingNumber = "B", Parcels = 1, ServiceLevel = "standard", DispatchedAtUtc = clock.UtcNow, PromisedDeliveryDate = DateOnly.FromDateTime(clock.UtcNow) });
        var act = () => db.SaveChanges();
        act.Should().Throw<DbUpdateException>().WithInnerException<SqliteException>().Which.Message.Should().Contain("Shipments.OrderId");
    }

    [Fact]
    public async Task Concurrent_dispatches_leave_one_shipment_and_two_carrier_bookings()
    {
        var id = await CreatePaidOrder();
        carrier.HoldBookings();
        var first = Service().DispatchAsync(id);
        var second = Service().DispatchAsync(id);
        await carrier.WaitForBookings(2);
        carrier.ReleaseBookings();
        var outcomes = await Task.WhenAll(Capture(first), Capture(second));
        outcomes.Count(success => success).Should().Be(1);
        outcomes.Count(success => !success).Should().Be(1);
        carrier.Requests.Should().HaveCount(2);
        email.Messages.Should().ContainSingle();
        using var db = Context();
        (await db.Shipments.CountAsync()).Should().Be(1);
        (await db.Orders.Where(o => o.Id == id).Select(o => o.Status).SingleAsync()).Should().Be(OrderStatus.Shipped);
    }

    private static async Task<bool> Capture(Task<Shipment> task)
    {
        try { await task; return true; }
        catch (DomainException) { return false; }
    }

    private sealed class CarrierSpy : ICarrierGateway
    {
        private readonly List<CarrierConsignment> requests = [];
        private TaskCompletionSource? gate;
        private TaskCompletionSource? both;
        private int expectedBookings;
        public IReadOnlyList<CarrierConsignment> Requests { get { lock (requests) return requests.ToArray(); } }
        public Task<CarrierBooking> BookAsync(CarrierConsignment consignment, CancellationToken ct = default)
        {
            int count;
            lock (requests) { requests.Add(consignment); count = requests.Count; }
            if (count >= expectedBookings) both?.TrySetResult();
            return Finish(consignment, count, ct);
        }
        private async Task<CarrierBooking> Finish(CarrierConsignment c, int count, CancellationToken ct)
        {
            if (gate is not null) await gate.Task.WaitAsync(ct);
            return new CarrierBooking($"TRACK-{count:000}", c.Reference);
        }
        public void HoldBookings() { expectedBookings = 2; gate = new(TaskCreationOptions.RunContinuationsAsynchronously); both = new(TaskCreationOptions.RunContinuationsAsynchronously); }
        public Task WaitForBookings(int count) => both!.Task.WaitAsync(TimeSpan.FromSeconds(10));
        public void ReleaseBookings() => gate!.TrySetResult();
    }

    private sealed class EmailSpy : IEmailSender
    {
        public List<string[]> Messages { get; } = [];
        public Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
        { Messages.Add([to, subject, body]); return Task.CompletedTask; }
    }
    private sealed class FixedClock(DateTime now) : IClock { public DateTime UtcNow { get; } = now; }
}

public sealed class ShuffleOrderer : ITestCaseOrderer
{
    public IEnumerable<TTestCase> OrderTestCases<TTestCase>(IEnumerable<TTestCase> testCases) where TTestCase : ITestCase
    {
        int seed = int.TryParse(Environment.GetEnvironmentVariable("ORDERFLOW_SHUFFLE_SEED"), out var parsed) ? parsed : 18;
        var random = new Random(seed);
        return testCases.OrderBy(_ => random.Next()).ToArray();
    }
}
