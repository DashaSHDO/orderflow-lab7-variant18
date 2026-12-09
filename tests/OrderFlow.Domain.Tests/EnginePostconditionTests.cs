using OrderFlow.Domain;

namespace OrderFlow.Domain.Tests;

// Task 1, last step, and Task 2: the post-conditions written into Quoting.Calculate fire when a VAT scheme breaks its
// contract. Under `dotnet test` (Debug) the failed Debug.Assert is reported as a failing test; in a Release build the
// check is compiled out, so this class is too.

#if DEBUG
public class EnginePostconditionTests
{
    [Fact]
    public void A_scheme_that_returns_negative_VAT_trips_the_engines_post_condition()
    {
        var rules = new QuoteRules { Vat = new NegativeVat() };
        var lines = Orders.Lines(("Stapler", 12.90m, 1));

        Action act = () => Quoting.Calculate(lines, CustomerTier.Regular, null, isFirstOrder: false, rules);

        act.Should().Throw<Exception>().WithMessage("*VAT is negative*");
    }

    private sealed class NegativeVat : VatScheme
    {
        public override string Name => "Broken";
        public override decimal VatFor(decimal taxable) => -1m;
    }
}
#endif
