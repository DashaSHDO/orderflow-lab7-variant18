namespace OrderFlow.Domain;

/// <summary>Parameters of the loyalty policy (kit/LOYALTY_POLICY.md). The defaults are the home market's.</summary>
public sealed class LoyaltyRules
{
    public decimal PointsStep { get; init; } = 10m;
    public int VipMultiplier { get; init; } = 2;
    public int MaxPoints { get; init; } = 500;
}

/// <summary>The loyalty points a quote earns (release 1.4; grown test-first in Laboratory Work 5).</summary>
public static class Loyalty
{
    /// <summary>Rules L1–L5 of the loyalty policy.</summary>
    /// <param name="quote">The quote of the intended order. Its net amount is never negative.</param>
    /// <returns>A whole number of points, never negative, at most <see cref="LoyaltyRules.MaxPoints"/>.</returns>
    public static int PointsFor(Quote quote, CustomerTier tier, bool promoApplied, LoyaltyRules r)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(quote.Net);          // L5: a contract, not a case
        if (promoApplied)
            return 0;                                                    // L3
        int points = (int)(quote.Net / r.PointsStep);                    // L1: full steps only
        if (tier == CustomerTier.VIP)
            points *= r.VipMultiplier;                                   // L2
        return Math.Min(points, r.MaxPoints);                            // L4: after the multiplier
    }
}
