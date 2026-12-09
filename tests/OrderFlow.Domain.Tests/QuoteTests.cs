using FluentAssertions.Execution;
using OrderFlow.Domain;

namespace OrderFlow.Domain.Tests;

// Reference suite for Laboratory Work 4: the tests derived from kit/QUOTE_POLICY.md by the seven steps,
// with the variant's parameters (Policy.Rules). Case numbers (T1…) refer to the design document in the
// teacher's guide. Run against the buggy Quoting.cs, the rows marked "catches B<n>" go red.

public class QuoteLineTests                                                            // rule 1
{
    [Fact]
    public void An_order_without_lines_has_an_empty_quote()                        // T1
    {
        var noLines = new List<OrderLine>();

        Quote quote = Quoting.Calculate(noLines, CustomerTier.VIP, "WELCOME", isFirstOrder: true, Policy.Rules);

        quote.Should().Be(new Quote(0m, 0m, 0m, 0, 0m, 0m, 0m));
    }

    [Fact]
    public void A_missing_list_of_lines_is_refused()                               // T2 (a decision: the caller's bug, not the policy's)
    {
        Action act = () => Quoting.Calculate(null!, CustomerTier.Regular, null, isFirstOrder: false, Policy.Rules);

        act.Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(0)]                                                                // T3 off point below
    [InlineData(101)]                                                              // T4 off point above — catches nothing by itself
    [InlineData(-1)]                                                               // T5 out point
    public void A_quantity_outside_1_to_100_is_refused_and_the_message_names_the_product(int quantity)
    {
        var lines = Orders.Lines(("Stapler", 12.90m, quantity));

        Action act = () => Quoting.Calculate(lines, CustomerTier.Regular, null, isFirstOrder: false, Policy.Rules);

        act.Should().Throw<DomainException>().WithMessage("*Stapler*");
    }

    [Theory]
    [InlineData(1, 12.90)]                                                         // T6 on point below
    [InlineData(100, 1290.00)]                                                     // T7 on point above — catches B6
    public void A_quantity_of_1_and_of_100_is_accepted(int quantity, decimal expectedSubtotal)
    {
        var lines = Orders.Lines(("Stapler", 12.90m, quantity));

        Quote quote = Quoting.Calculate(lines, CustomerTier.Regular, null, isFirstOrder: false, Policy.Rules);

        quote.Subtotal.Should().Be(expectedSubtotal);
    }

    [Fact]
    public void A_negative_unit_price_is_refused()                                 // T8 (a decision: the catalogue never sends one)
    {
        var lines = Orders.Lines(("Stapler", -12.90m, 1));

        Action act = () => Quoting.Calculate(lines, CustomerTier.Regular, null, isFirstOrder: false, Policy.Rules);

        act.Should().Throw<DomainException>().WithMessage("*Stapler*");
    }

    [Fact]
    public void One_invalid_line_refuses_the_whole_quote()                         // T9
    {
        var lines = Orders.Lines(("Stapler", 12.90m, 1), ("Paper clip", 0.10m, 0));

        Action act = () => Quoting.Calculate(lines, CustomerTier.Regular, null, isFirstOrder: false, Policy.Rules);

        act.Should().Throw<DomainException>().WithMessage("*Paper clip*");
    }
}

public class QuoteSubtotalTests                                                        // rule 2
{
    [Fact]
    public void The_subtotal_of_one_line_is_its_unit_price_times_its_quantity()   // T10 (loop: one line)
    {
        var lines = Orders.Lines(("Stapler", 12.90m, 3));

        Quote quote = Quoting.Calculate(lines, CustomerTier.Regular, null, isFirstOrder: false, Policy.Rules);

        quote.Subtotal.Should().Be(38.70m);
    }

    [Fact]
    public void The_subtotal_of_several_lines_is_the_sum_of_the_line_totals()     // T11 (loop: many lines)
    {
        var lines = Orders.Standard();

        Quote quote = Quoting.Calculate(lines, CustomerTier.Regular, null, isFirstOrder: false, Policy.Rules);

        quote.Subtotal.Should().Be(1200.00m, "998.00 + 189.00 + 12.90 + 0.10");
    }
}

public class QuoteVolumeRateTests                                                      // rule 3
{
    [Theory]
    [InlineData(500.00, 0.00)]                                                     // T12 in point of the first band
    [InlineData(1000.00, 0.00)]                                                    // T13 on point of the volume threshold
    [InlineData(1000.01, 0.10)]                                                    // T14 off point
    [InlineData(3000.00, 0.10)]                                                    // T15 in point of the second band
    [InlineData(5000.00, 0.10)]                                                    // T16 on point of the large-order threshold — catches B1
    [InlineData(5000.01, 0.15)]                                                    // T17 off point
    public void A_regular_customer_earns_the_band_rate(decimal subtotal, decimal expectedRate)
    {
        decimal rate = Quoting.VolumeRate(subtotal, CustomerTier.Regular, Policy.Rules);

        rate.Should().Be(expectedRate);
    }

    [Theory]
    [InlineData(1000.00, 0.00)]                                                    // T18 the bonus needs a band rate
    [InlineData(1000.01, 0.15)]                                                    // T19
    [InlineData(5000.00, 0.15)]                                                    // T20 — catches B1
    [InlineData(5000.01, 0.20)]                                                    // T21
    public void A_VIP_customer_earns_5_points_more_whenever_a_band_rate_applies(decimal subtotal, decimal expectedRate)
    {
        decimal rate = Quoting.VolumeRate(subtotal, CustomerTier.VIP, Policy.Rules);

        rate.Should().Be(expectedRate);
    }
}

public class QuotePromoCodeTests                                                       // rule 4
{
    [Theory]
    [InlineData("WELCOME", true)]                                                  // T22
    [InlineData("welcome", true)]                                                  // T23 letter case
    [InlineData(" Welcome ", true)]                                                // T24 surrounding spaces
    [InlineData("WELCOME2", false)]                                                // T25 another code
    [InlineData("", false)]                                                        // T26 empty
    [InlineData("   ", false)]                                                     // T27 only spaces
    [InlineData(null, false)]                                                      // T28 no code entered
    public void Only_the_promo_code_matches_whatever_its_case_and_spacing(string? code, bool expected)
    {
        var rules = Policy.Rules;

        bool applies = Quoting.PromoApplies(code, rules.PromoMinimum + 100m, isFirstOrder: true, CustomerTier.Regular, rules);

        applies.Should().Be(expected);
    }

    public static TheoryData<decimal, bool> Minimum => new()
    {
        { Policy.Rules.PromoMinimum - 0.01m, false },                             // T29 off point
        { Policy.Rules.PromoMinimum, true },                                      // T30 on point — catches B2
        { Policy.Rules.PromoMinimum + 0.01m, true },                              // T31 in point
    };

    [Theory]
    [MemberData(nameof(Minimum))]
    public void The_code_counts_from_the_promo_minimum_up(decimal subtotal, bool expected)
    {
        bool applies = Quoting.PromoApplies("WELCOME", subtotal, isFirstOrder: true, CustomerTier.Regular, Policy.Rules);

        applies.Should().Be(expected);
    }

    [Theory]
    [InlineData(true, CustomerTier.Regular, true)]                                 // T32 first order
    [InlineData(false, CustomerTier.VIP, true)]                                    // T33 VIP on a later order
    [InlineData(false, CustomerTier.Regular, false)]                               // T34 neither
    [InlineData(true, CustomerTier.VIP, true)]                                     // T35 both
    public void The_code_counts_on_a_first_order_or_for_a_VIP(bool isFirstOrder, CustomerTier tier, bool expected)
    {
        var rules = Policy.Rules;

        bool applies = Quoting.PromoApplies("WELCOME", rules.PromoMinimum + 100m, isFirstOrder, tier, rules);

        applies.Should().Be(expected);
    }

    [Fact]
    public void The_promo_rate_is_added_to_the_volume_rate()                       // T36 (example 1 of the policy)
    {
        var lines = Orders.Standard();

        Quote quote = Quoting.Calculate(lines, CustomerTier.Regular, "WELCOME", isFirstOrder: true, Policy.Rules);

        quote.Discount.Should().Be(180.00m, "10 % for the band and 5 % for the code, of 1,200");
    }

    [Fact]
    public void The_promo_rate_alone_applies_under_the_volume_threshold()          // T37
    {
        var rules = Policy.Rules;
        var lines = Orders.Lines(("Desk lamp", rules.PromoMinimum, 1));

        Quote quote = Quoting.Calculate(lines, CustomerTier.Regular, "WELCOME", isFirstOrder: true, rules);

        quote.Discount.Should().Be(Math.Round(rules.PromoMinimum * 0.05m, 2), "5 % of the minimum, no band rate");
    }
}

public class PromoMcdcTests                                                       // Task 4: A && B && (C || D)
{
    // Rows of the truth table (A: code matches, B: subtotal ≥ minimum, C: first order, D: VIP):
    // 2 TTTF→T, 3 TTFT→T, 4 TTFF→F, 6 TFTF→F, 10 FTTF→F. Pairs: A {2,10}, B {2,6}, C {2,4}, D {3,4}.
    public static TheoryData<string, decimal, bool, CustomerTier, bool> Rows => new()
    {
        { "WELCOME", Policy.Rules.PromoMinimum + 50m, true, CustomerTier.Regular, true },       // row 2
        { "WELCOME", Policy.Rules.PromoMinimum + 50m, false, CustomerTier.VIP, true },          // row 3
        { "WELCOME", Policy.Rules.PromoMinimum + 50m, false, CustomerTier.Regular, false },     // row 4
        { "WELCOME", Policy.Rules.PromoMinimum - 0.01m, true, CustomerTier.Regular, false },    // row 6
        { "OTHER", Policy.Rules.PromoMinimum + 50m, true, CustomerTier.Regular, false },        // row 10
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void Every_condition_of_the_promo_rule_changes_the_outcome_on_its_own(
        string code, decimal subtotal, bool isFirstOrder, CustomerTier tier, bool expected)
    {
        bool applies = Quoting.PromoApplies(code, subtotal, isFirstOrder, tier, Policy.Rules);

        applies.Should().Be(expected);
    }
}

public class QuoteParcelTests                                                          // rule 6
{
    public static TheoryData<int, int> Quantities => new()
    {
        { 0, 0 },                                                                  // T38 no items
        { 1, 1 },                                                                  // T39
        { Policy.Rules.ParcelSize, 1 },                                           // T40 on point: a full parcel — catches B3
        { Policy.Rules.ParcelSize + 1, 2 },                                       // T41 off point: a started second parcel
        { 2 * Policy.Rules.ParcelSize, 2 },                                       // T42 — catches B3
        { 2 * Policy.Rules.ParcelSize + 1, 3 },                                   // T43
    };

    [Theory]
    [MemberData(nameof(Quantities))]
    public void Every_started_parcel_counts(int totalQuantity, int expectedParcels)
    {
        int parcels = Quoting.Parcels(totalQuantity, Policy.Rules);

        parcels.Should().Be(expectedParcels);
    }

    [Fact]
    public void The_items_of_all_lines_are_packed_together()                       // T44 via the quote
    {
        var rules = Policy.Rules;
        var lines = Orders.Lines(("Stapler", 12.90m, rules.ParcelSize - 1), ("Paper clip", 0.10m, 2));

        Quote quote = Quoting.Calculate(lines, CustomerTier.Regular, null, isFirstOrder: false, rules);

        quote.Parcels.Should().Be(2, "one item over a full parcel starts a second one");
    }
}

public class QuoteShippingTests                                                        // rule 7
{
    public static TheoryData<decimal, int, decimal> Amounts => new()
    {
        { 0.01m, 1, 50m },                                                         // T45 in point, one parcel
        { Policy.Rules.FreeShippingThreshold, 1, 50m },                           // T46 on point — catches B4
        { Policy.Rules.FreeShippingThreshold + 0.01m, 1, 0m },                    // T47 off point
        { Policy.Rules.FreeShippingThreshold - 0.01m, 3, 150m },                  // T48 three parcels
        { Policy.Rules.FreeShippingThreshold + 0.01m, 3, 0m },                    // T49 free whatever the parcels
    };

    [Theory]
    [MemberData(nameof(Amounts))]
    public void Shipping_is_the_parcel_rate_per_parcel_up_to_the_threshold_and_free_over_it(
        decimal net, int parcels, decimal expectedShipping)
    {
        decimal shipping = Quoting.ShippingFor(net, parcels, Policy.Rules);

        shipping.Should().Be(expectedShipping);
    }

    [Fact]
    public void Free_shipping_is_decided_on_the_net_amount()                       // T50 via the quote
    {
        var rules = Policy.Rules;
        decimal subtotal = Math.Round(rules.FreeShippingThreshold / 0.9m, 2);      // Regular over 1,000: net = subtotal − 10 %
        var lines = Orders.Lines(("Desk lamp", subtotal, 1));

        Quote quote = Quoting.Calculate(lines, CustomerTier.Regular, null, isFirstOrder: false, rules);

        using (new AssertionScope())
        {
            quote.Net.Should().Be(rules.FreeShippingThreshold, "the net amount lands exactly on the threshold");
            quote.Shipping.Should().Be(50m, "exactly the threshold is not over it");
        }
    }
}

public class QuoteRoundingTests                                                        // rule 5
{
    [Fact]
    public void Half_a_cent_in_the_discount_rounds_up()                            // T51 — catches B5
    {
        var lines = Orders.Lines(("Desk lamp", 1000.05m, 1));                       // 10 % = 100.005

        Quote quote = Quoting.Calculate(lines, CustomerTier.Regular, null, isFirstOrder: false, Policy.Rules);

        quote.Discount.Should().Be(100.01m, "100.005 rounds away from zero");
    }

    [Fact]
    public void Half_a_cent_in_the_promo_discount_rounds_up()                      // T52 — catches B5
    {
        var lines = Orders.Lines(("Desk lamp", 300.10m, 1));                        // 5 % = 15.005; 300.10 ≥ every variant's minimum

        Quote quote = Quoting.Calculate(lines, CustomerTier.VIP, "welcome", isFirstOrder: false, Policy.Rules);

        quote.Discount.Should().Be(15.01m, "15.005 rounds away from zero");
    }
}

public class FullQuoteTests                                                       // rules 5, 8 and the examples
{
    [Fact]
    public void Example_1_of_the_policy()                                          // T53
    {
        var lines = Orders.Standard();

        Quote quote = Quoting.Calculate(lines, CustomerTier.Regular, "WELCOME", isFirstOrder: true, Policy.Rules);

        quote.Should().Be(new Quote(Subtotal: 1200.00m, Discount: 180.00m, Net: 1020.00m, Parcels: 1, Shipping: 50.00m,
            Vat: 214.00m, Total: 1284.00m));
    }

    [Fact]
    public void Example_2_of_the_policy()                                          // T54
    {
        var rules = Policy.Rules;
        var lines = Orders.Lines(("Desk lamp", 89.90m, 58));
        int parcels = (58 + rules.ParcelSize - 1) / rules.ParcelSize;

        Quote quote = Quoting.Calculate(lines, CustomerTier.VIP, null, isFirstOrder: false, rules);

        quote.Should().Be(new Quote(Subtotal: 5214.20m, Discount: 1042.84m, Net: 4171.36m, Parcels: parcels, Shipping: 0m,
            Vat: 834.27m, Total: 5005.63m));
    }

    [Fact]
    public void VAT_is_charged_on_the_net_amount_plus_shipping_and_the_total_adds_the_three()   // T55
    {
        var lines = Orders.Lines(("Stapler", 12.90m, 1));

        Quote quote = Quoting.Calculate(lines, CustomerTier.Regular, null, isFirstOrder: false, Policy.Rules);

        using (new AssertionScope())
        {
            quote.Vat.Should().Be(12.58m, "20 % of 12.90 + 50.00");
            quote.Total.Should().Be(75.48m, "12.90 + 50.00 + 12.58");
        }
    }
}
