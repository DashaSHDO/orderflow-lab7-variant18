using FluentAssertions;
using OrderFlow.Domain;

namespace OrderFlow.Dispatch.Tests;

public sealed class DispatchPolicyTests
{
    private static Order Order(int quantity = 1, CustomerTier tier = CustomerTier.Regular, string country = "Ukraine", decimal total = 100m,
        OrderStatus status = OrderStatus.Paid, Shipment? shipment = null) => new()
    {
        Id = 7, Number = "OF-7", Status = status, Shipment = shipment,
        Customer = new Customer { Name = "Bob", Email = "bob@example.com", Address = "Road 1", City = "Lviv", Country = country, Tier = tier },
        Lines = [new OrderLine { Quantity = quantity }], Invoice = new Invoice { Total = total }
    };

    [Theory]
    [InlineData(19, 1)] [InlineData(20, 1)] [InlineData(21, 2)] [InlineData(40, 2)] [InlineData(41, 3)]
    public void D2_parcels_follow_capacity(int quantity, int expected) => Dispatching.Parcels(Order(quantity), Policy.Rules).Should().Be(expected);

    [Fact]
    public void D3_express_threshold_is_strict_and_vip_always_express()
    {
        Dispatching.ServiceLevel(Order(total: Policy.Rules.ExpressThreshold), Policy.Rules).Should().Be("standard");
        Dispatching.ServiceLevel(Order(total: Policy.Rules.ExpressThreshold + .01m), Policy.Rules).Should().Be("express");
        Dispatching.ServiceLevel(Order(tier: CustomerTier.VIP, total: 0), Policy.Rules).Should().Be("express");
    }

    [Fact]
    public void D4_cutoff_weekend_and_friday_collection()
    {
        var h = Policy.Rules.CutOffHour;
        Dispatching.CollectionDay(new DateTime(2026, 12, 7, h - 1, 59, 59, DateTimeKind.Utc), Policy.Rules).Should().Be(new DateOnly(2026, 12, 7));
        Dispatching.CollectionDay(new DateTime(2026, 12, 7, h, 0, 0, DateTimeKind.Utc), Policy.Rules).Should().Be(new DateOnly(2026, 12, 8));
        Dispatching.CollectionDay(new DateTime(2026, 12, 11, h - 1, 0, 0, DateTimeKind.Utc), Policy.Rules).Should().Be(new DateOnly(2026, 12, 11));
        Dispatching.CollectionDay(new DateTime(2026, 12, 12, 9, 0, 0, DateTimeKind.Utc), Policy.Rules).Should().Be(new DateOnly(2026, 12, 14));
        Dispatching.CollectionDay(new DateTime(2026, 12, 13, 9, 0, 0, DateTimeKind.Utc), Policy.Rules).Should().Be(new DateOnly(2026, 12, 14));
    }

    [Theory]
    [InlineData("standard", false, 2)] [InlineData("express", false, 1)]
    [InlineData("standard", true, 4)] [InlineData("express", true, 3)]
    public void D5_transit_adds_international_days(string service, bool intl, int expected) =>
        Dispatching.TransitDays(service, intl, Policy.Rules).Should().Be(expected);

    [Fact]
    public void Plan_returns_all_policy_values_as_one_value()
    {
        var now = new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);
        Dispatching.Plan(Order(21), now, Policy.Rules).Should().Be(new DispatchPlan(2, "standard", new(2026, 12, 7), new(2026, 12, 9)));
        Dispatching.Plan(Order(tier: CustomerTier.VIP), new DateTime(2026, 12, 7, Policy.Rules.CutOffHour, 0, 0, DateTimeKind.Utc), Policy.Rules)
            .Should().Be(new DispatchPlan(1, "express", new(2026, 12, 8), new(2026, 12, 9)));
        Dispatching.Plan(Order(country: "Poland"), now, Policy.Rules).Should().Be(new DispatchPlan(1, "standard", new(2026, 12, 7), new(2026, 12, 11)));
    }

    [Theory]
    [InlineData(OrderStatus.Draft, "Only a paid order can be dispatched.")]
    [InlineData(OrderStatus.Placed, "Only a paid order can be dispatched.")]
    [InlineData(OrderStatus.Shipped, "Only a paid order can be dispatched.")]
    [InlineData(OrderStatus.Cancelled, "Only a paid order can be dispatched.")]
    public void D1_refuses_non_paid_status(OrderStatus status, string reason) => Order(status: status).CanDispatch().Should().Be(reason);

    [Fact]
    public void D1_dispatch_changes_order_and_cannot_dispatch_twice()
    {
        var order = Order(); var now = new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);
        var plan = new DispatchPlan(1, "standard", new(2026, 12, 7), new(2026, 12, 9));
        var shipment = order.Dispatch(plan, "TRACK-001", now);
        order.Status.Should().Be(OrderStatus.Shipped); order.ShippedAtUtc.Should().Be(now);
        shipment.TrackingNumber.Should().Be("TRACK-001"); shipment.PromisedDeliveryDate.Should().Be(new DateOnly(2026, 12, 9));
        order.CanDispatch().Should().Be("Only a paid order can be dispatched.");
        var draft = Order(status: OrderStatus.Draft); var before = draft.Status;
        var act = () => draft.Dispatch(plan, "TRACK-002", now);
        act.Should().Throw<DomainException>().WithMessage("Only a paid order can be dispatched.");
        draft.Status.Should().Be(before); draft.Shipment.Should().BeNull();
    }

    [Fact]
    public void D1_paid_order_that_already_has_a_shipment_is_refused()
    {
        Order(shipment: new Shipment { TrackingNumber = "EXISTING" }).CanDispatch()
            .Should().Be("The order has already been dispatched.");
    }
}
