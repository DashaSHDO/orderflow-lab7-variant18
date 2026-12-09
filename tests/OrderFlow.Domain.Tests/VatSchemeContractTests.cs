using OrderFlow.Domain;

namespace OrderFlow.Domain.Tests;

// Task 2 reference: the base contract executed over every scheme. Against the shipped hierarchy three rows go red:
// ExportVat at 12,000 (a stronger pre-condition: it throws where the base accepts) and AllowanceVat at 0 and 50
// (a weaker post-condition: negative VAT). The amount 50 alone finds only the second; the large amount is needed for the first.

public class VatSchemeContractTests
{
    public static TheoryData<VatScheme, decimal> SchemesAndAmounts()
    {
        var data = new TheoryData<VatScheme, decimal>();
        VatScheme[] schemes = [new StandardVat(), new ReducedVat(), new ReverseChargeVat(), new ExportVat(), new AllowanceVat()];
        foreach (var scheme in schemes)
            foreach (var amount in new[] { 0m, 50m, 12_000m })
                data.Add(scheme, amount);
        return data;
    }

    [Theory]
    [MemberData(nameof(SchemesAndAmounts))]
    public void Every_scheme_honours_the_base_contract(VatScheme scheme, decimal taxable)
    {
        decimal vat = scheme.VatFor(taxable);                 // allowed by the base pre-condition: taxable ≥ 0

        vat.Should().BeInRange(0m, taxable, $"{scheme.Name}: the base contract promises 0 ≤ VAT ≤ taxable");
    }

    [Fact]
    public void A_small_order_under_the_allowance_scheme_carries_no_VAT()   // the engine as the client of the scheme
    {
        var rules = new QuoteRules { Vat = new AllowanceVat(0.20m, 2000m) };
        var lines = Orders.Lines(("Stapler", 12.90m, 1));

        Quote quote = Quoting.Calculate(lines, CustomerTier.Regular, null, isFirstOrder: false, rules);

        quote.Vat.Should().Be(0m);
        quote.Total.Should().Be(62.90m, "12.90 + 50.00 shipping + no VAT");
    }

    [Fact]
    public void A_large_export_order_is_quoted_without_VAT()
    {
        var rules = new QuoteRules { Vat = new ExportVat() };
        var lines = Orders.Lines(("Standing desk", 499.00m, 30));          // 14,970.00, over the customs limit

        Quote quote = Quoting.Calculate(lines, CustomerTier.Regular, null, isFirstOrder: false, rules);

        quote.Vat.Should().Be(0m);
        quote.Total.Should().Be(quote.Net);
    }
}
