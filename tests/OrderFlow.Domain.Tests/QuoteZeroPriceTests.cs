using OrderFlow.Domain;

namespace OrderFlow.Domain.Tests;

// The Laboratory Work 4 Task 5 test: it kills the surviving mutant `line.UnitPrice < 0m` → `<= 0m` (line 93). The policy says unit
// prices are never negative; zero is the on point of that rule, and no row of the design suite sat on it.
// Shipped with release 1.4 as part of the reviewed quote tests.

public class QuoteZeroPriceTests
{
    [Fact]
    public void A_free_item_is_accepted()
    {
        var lines = Orders.Lines(("Catalogue", 0.00m, 1));

        Quote quote = Quoting.Calculate(lines, CustomerTier.Regular, null, isFirstOrder: false, Policy.Rules);

        quote.Should().Be(new Quote(0m, 0m, 0m, 1, 50m, 10m, 60m), "a zero unit price is not a negative one; one parcel still ships");
    }
}
