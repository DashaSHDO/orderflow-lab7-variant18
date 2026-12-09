using FluentAssertions;
using OrderFlow.Application;
using OrderFlow.Application.Tests;
using OrderFlow.Domain;

namespace OrderFlow.Dispatch.Tests;

public sealed class DispatchServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    private static (InMemoryStore Store, CarrierSpy Carrier, SpyEmailSender Email, DispatchService Service) Fixture()
    {
        var store = Demo.Store();
        var carrier = new CarrierSpy();
        var email = new SpyEmailSender();
        var service = new DispatchService(store, carrier, email, new FixedClock(Now), VariantOptions.DispatchRulesFor(18));
        return (store, carrier, email, service);
    }

    private static Order PaidOrder(InMemoryStore store, OrderStatus status = OrderStatus.Paid) =>
        new()
        {
            Number = "OF-UNIT-1", CustomerId = 2, Customer = store.Customers.Single(c => c.Id == 2),
            Status = status, PaidAtUtc = Now, CreatedAtUtc = Now.AddDays(-1),
            Lines = [new OrderLine { ProductId = 6, ProductName = "Stapler", Quantity = 21, UnitPrice = 12.90m }],
            Invoice = new Invoice { Total = 100m }
        };

    [Fact]
    public async Task Dispatch_saves_the_order_books_the_expected_consignment_and_emails_the_customer()
    {
        var (store, carrier, email, service) = Fixture();
        var order = PaidOrder(store); store.Add(order);

        var shipment = await service.DispatchAsync(order.Id);

        order.Status.Should().Be(OrderStatus.Shipped);
        order.ShippedAtUtc.Should().Be(Now);
        shipment.Parcels.Should().Be(2);
        carrier.Requests.Should().ContainSingle().Which.Should().BeEquivalentTo(new CarrierConsignment(
            order.Number, 2, "standard", "Bob Melnyk", "Svobody Ave 10, Lviv, Ukraine"));
        email.Sent.Should().ContainSingle();
        email.Sent[0].To.Should().Be("bob@example.com");
        email.Sent[0].Body.Should().Contain(shipment.TrackingNumber).And.Contain("2026-12-09");
    }

    [Fact]
    public async Task Unknown_order_fails_without_booking_or_email()
    {
        var (_, carrier, email, service) = Fixture();
        var act = () => service.DispatchAsync(999);
        await act.Should().ThrowAsync<NotFoundException>();
        carrier.Requests.Should().BeEmpty(); email.ShouldHaveSentNothing();
    }

    [Fact]
    public async Task Placed_order_fails_before_the_carrier_is_called()
    {
        var (store, carrier, email, service) = Fixture();
        var order = PaidOrder(store, OrderStatus.Placed); store.Add(order);
        var act = () => service.DispatchAsync(order.Id);
        await act.Should().ThrowAsync<DomainException>().WithMessage("Only a paid order can be dispatched.");
        carrier.Requests.Should().BeEmpty(); email.ShouldHaveSentNothing();
    }

    [Fact]
    public async Task Queue_delegates_the_oldest_paid_orders()
    {
        var (store, _, _, service) = Fixture();
        var later = PaidOrder(store); later.Number = "LATER"; later.PaidAtUtc = Now;
        var earlier = PaidOrder(store); earlier.Number = "EARLIER"; earlier.PaidAtUtc = Now.AddHours(-1);
        var placed = PaidOrder(store, OrderStatus.Placed);
        store.Add(later); store.Add(earlier); store.Add(placed);
        var queue = await service.QueueAsync();
        queue.Select(o => o.Number).Should().ContainInOrder("EARLIER", "LATER");
        queue.Should().NotContain(o => o.Status != OrderStatus.Paid);
    }

    private sealed class CarrierSpy : ICarrierGateway
    {
        public List<CarrierConsignment> Requests { get; } = [];
        public Task<CarrierBooking> BookAsync(CarrierConsignment request, CancellationToken ct = default)
        {
            Requests.Add(request);
            return Task.FromResult(new CarrierBooking("TRACK-UNIT-1", request.Reference));
        }
    }
}
