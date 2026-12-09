using OrderFlow.Domain;

namespace OrderFlow.Quote.SuiteA;

// Suite A over the quote engine. Each test should exercise an observable contract.

public class SuiteA_StructuralTests
{
    private static readonly QuoteRules Rules = new();

    private static List<OrderLine> Example1Lines() =>
    [
        new() { ProductName = "Standing desk", UnitPrice = 499m, Quantity = 2 },
        new() { ProductName = "Office chair", UnitPrice = 189m, Quantity = 1 },
        new() { ProductName = "Stapler", UnitPrice = 12.90m, Quantity = 1 },
        new() { ProductName = "Paper clip", UnitPrice = 0.10m, Quantity = 1 },
    ];

    [Fact]
    public void Promo_code_matching_ignores_case_and_surrounding_spaces()
    {
        var quote = Quoting.Calculate(Example1Lines(), CustomerTier.Regular, " welcome ", isFirstOrder: true, Rules);
        quote.Discount.Should().Be(180m);
    }

    [Fact]
    public void VIP_gets_the_bonus_when_volume_discount_applies()
    {
        Quoting.VolumeRate(1200m, CustomerTier.VIP, Rules).Should().Be(0.15m);
    }

    [Fact]
    public void Discount_rounds_half_a_cent_away_from_zero()
    {
        var rules = new QuoteRules { VolumeThreshold = 100m, VolumeRate = 0.10m, PromoMinimum = 1000m };
        var quote = Quoting.Calculate([new OrderLine { ProductName = "Test", UnitPrice = 100.05m, Quantity = 1 }],
            CustomerTier.Regular, null, isFirstOrder: false, rules);
        quote.Discount.Should().Be(10.01m);
    }

    [Fact]
    public void Parcel_count_changes_at_capacity_boundaries()
    {
        Quoting.Parcels(19, Rules).Should().Be(1);
        Quoting.Parcels(20, Rules).Should().Be(1);
        Quoting.Parcels(21, Rules).Should().Be(2);
    }

    [Fact]
    public void The_message_for_a_quantity_out_of_range_is_exactly_as_written()
    {
        var lines = new List<OrderLine> { new() { ProductName = "Stapler", UnitPrice = 12.90m, Quantity = 0 } };

        Action act = () => Quoting.Calculate(lines, CustomerTier.Regular, null, isFirstOrder: false, Rules);

        act.Should().Throw<DomainException>().WithMessage("The quantity of Stapler must be between 1 and 100.");
    }

    [Fact]
    public void A_quote_prints_its_seven_amounts_in_order()
    {
        var lines = new List<OrderLine>
        {
            new() { ProductName = "Standing desk", UnitPrice = 499.00m, Quantity = 2 },
            new() { ProductName = "Office chair", UnitPrice = 189.00m, Quantity = 1 },
            new() { ProductName = "Stapler", UnitPrice = 12.90m, Quantity = 1 },
            new() { ProductName = "Paper clip", UnitPrice = 0.10m, Quantity = 1 },
        };

        OrderFlow.Domain.Quote quote = Quoting.Calculate(lines, CustomerTier.Regular, "WELCOME", isFirstOrder: true, Rules);

        quote.ToString().Should().Be(
            $"Quote {{ Subtotal = {1200m:0.00}, Discount = {180m:0.00}, Net = {1020m:0.00}, Parcels = 1, Shipping = 50, Vat = {214m:0.00}, Total = {1284m:0.00} }}");
    }

}
