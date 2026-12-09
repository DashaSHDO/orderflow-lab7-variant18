using System.Net.Http.Json;
using OrderFlow.Application;

namespace OrderFlow.Infrastructure;

/// <summary>Translates the business consignment request to the carrier sandbox HTTP contract.</summary>
public sealed class HttpCarrierGateway(HttpClient client) : ICarrierGateway
{
    private sealed record CarrierResponse(string TrackingNumber, string Reference);

    public async Task<CarrierBooking> BookAsync(CarrierConsignment consignment, CancellationToken ct = default)
    {
        var response = await client.PostAsJsonAsync("consignments", new
        {
            consignment.Reference, consignment.Parcels, Service = consignment.Service,
            consignment.Name, consignment.Address
        }, ct);
        response.EnsureSuccessStatusCode();
        var booking = await response.Content.ReadFromJsonAsync<CarrierResponse>(ct)
                      ?? throw new InvalidOperationException("The carrier returned no booking.");
        return new CarrierBooking(booking.TrackingNumber, booking.Reference);
    }
}
