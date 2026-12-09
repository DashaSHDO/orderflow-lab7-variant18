using OrderFlow.Domain;

namespace OrderFlow.Application;

/// <summary>Coordinates persistence, policy, carrier booking and notification for an order dispatch.</summary>
public sealed class DispatchService(IOrderFlowStore store, ICarrierGateway carrier, IEmailSender email, IClock clock, DispatchRules rules)
{
    public async Task<Shipment> DispatchAsync(int orderId, CancellationToken ct = default)
    {
        var order = await store.GetOrderAsync(orderId, ct) ?? throw new NotFoundException("Order not found.");
        if (order.CanDispatch() is { } reason) throw new DomainException(reason);
        var now = clock.UtcNow;
        var plan = Dispatching.Plan(order, now, rules);
        var customer = order.Customer!;
        var booking = await carrier.BookAsync(new CarrierConsignment(order.Number, plan.Parcels, plan.ServiceLevel,
            customer.Name, customer.FullAddress), ct);
        var shipment = order.Dispatch(plan, booking.TrackingNumber, now);
        await store.SaveChangesAsync(ct);
        await email.SendAsync(customer.Email, $"Order {order.Number} shipped",
            $"Dear {customer.Name}, your order {order.Number} was handed to the carrier in {plan.Parcels} parcel(s) ({plan.ServiceLevel}). " +
            $"Tracking number {booking.TrackingNumber}. Expected delivery by {plan.PromisedDeliveryDate:yyyy-MM-dd}.", ct);
        return shipment;
    }

    public Task<List<Order>> QueueAsync(CancellationToken ct = default) => store.OrdersAwaitingDispatchAsync(ct);
}
