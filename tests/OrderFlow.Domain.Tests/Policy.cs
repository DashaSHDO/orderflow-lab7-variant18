using OrderFlow.Domain;

namespace OrderFlow.Domain.Tests;

/// <summary>The policy parameters of a variant: the quote parameters of Laboratory Work 4 and the loyalty parameters of Laboratory Work 5.</summary>
public static class Policy
{
    public static int Number =>
        int.TryParse(Environment.GetEnvironmentVariable("ORDERFLOW_VARIANT"), out var n) && n is >= 1 and <= 30 ? n : 18;

    public static QuoteRules Rules => RulesFor(Number);

    public static QuoteRules RulesFor(int n) => new()
    {
        PromoMinimum = 100m + 50m * ((n - 1) % 5),
        ParcelSize = new[] { 10, 12, 15, 20, 25, 30 }[(n - 1) % 6],
        FreeShippingThreshold = new[] { 1500m, 2000m, 2500m }[(n - 1) % 3],
    };

    public static LoyaltyRules Loyalty => LoyaltyFor(Number);

    public static LoyaltyRules LoyaltyFor(int n) => new()
    {
        PointsStep = new[] { 10m, 20m, 25m, 40m, 50m }[(n - 1) % 5],
        VipMultiplier = new[] { 2, 3 }[(n - 1) % 2],
        MaxPoints = new[] { 300, 500, 1000 }[(n - 1) % 3],
    };
}
