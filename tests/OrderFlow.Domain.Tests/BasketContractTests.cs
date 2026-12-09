using OrderFlow.Domain;

namespace OrderFlow.Domain.Tests;

// Task 1 reference: one test per pre-condition (the exception and the parameter), the post-conditions through the
// observable state, and the soft return of Remove. Against the shipped Basket (no guards) the five pre-condition rows
// go red with the symptoms the handout asks the student to record; against the basket with contracts all are green.

public class BasketPreconditionTests
{
    private static readonly Product Stapler = new() { Id = 6, Sku = "OFF-101", Name = "Stapler", Price = 12.90m };

    [Fact]
    public void Adding_a_null_product_is_refused_as_the_callers_bug()
    {
        var basket = new Basket();

        Action act = () => basket.Add(null!, 1);

        act.Should().Throw<ArgumentNullException>().WithParameterName("product");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Adding_a_quantity_under_1_is_refused(int quantity)
    {
        var basket = new Basket();

        Action act = () => basket.Add(Stapler, quantity);

        act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("quantity");
    }

    [Fact]
    public void Changing_the_quantity_of_a_product_that_is_not_in_the_basket_is_refused()
    {
        var basket = new Basket();

        Action act = () => basket.ChangeQuantity(Stapler.Id, 2);

        act.Should().Throw<InvalidOperationException>().WithMessage("*not in the basket*");
    }

    [Fact]
    public void Changing_a_quantity_to_zero_is_refused()
    {
        var basket = new Basket();
        basket.Add(Stapler, 2);

        Action act = () => basket.ChangeQuantity(Stapler.Id, 0);

        act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("quantity");
    }
}

public class BasketPostconditionTests
{
    private static readonly Product Stapler = new() { Id = 6, Sku = "OFF-101", Name = "Stapler", Price = 12.90m };
    private static readonly Product Lamp = new() { Id = 8, Sku = "OFF-103", Name = "Desk lamp", Price = 45.00m };

    [Fact]
    public void Adding_a_product_twice_keeps_one_line_and_adds_the_quantities()
    {
        var basket = new Basket();

        basket.Add(Stapler, 2);
        basket.Add(Stapler, 3);

        basket.Lines.Should().ContainSingle(l => l.ProductId == Stapler.Id).Which.Quantity.Should().Be(5);
        basket.ItemCount.Should().Be(5);
    }

    [Fact]
    public void Two_products_make_two_lines_and_the_subtotal_is_the_sum_of_the_line_totals()
    {
        var basket = new Basket();

        basket.Add(Stapler, 3);
        basket.Add(Lamp, 2);

        basket.Lines.Should().HaveCount(2);
        basket.Subtotal.Should().Be(128.70m, "38.70 + 90.00");
    }

    [Fact]
    public void Changing_the_quantity_sets_it_and_the_item_count_follows()
    {
        var basket = new Basket();
        basket.Add(Stapler, 2);

        basket.ChangeQuantity(Stapler.Id, 7);

        basket.Lines.Single().Quantity.Should().Be(7);
        basket.ItemCount.Should().Be(7);
    }

    [Fact]
    public void Removing_a_product_takes_its_line_out()
    {
        var basket = new Basket();
        basket.Add(Stapler, 2);
        basket.Add(Lamp, 1);

        basket.Remove(Stapler.Id);

        basket.Lines.Should().ContainSingle().Which.ProductId.Should().Be(Lamp.Id);
        basket.ItemCount.Should().Be(1);
    }

    [Fact]
    public void Removing_a_product_that_is_not_there_changes_nothing()   // the soft return, a decision
    {
        var basket = new Basket();
        basket.Add(Lamp, 1);

        basket.Remove(Stapler.Id);

        basket.ItemCount.Should().Be(1);
    }

    [Fact]
    public void The_quote_of_the_basket_is_the_quote_of_its_lines()
    {
        var basket = new Basket();
        basket.Add(new Product { Id = 12, Name = "Standing desk", Price = 499.00m }, 2);
        basket.Add(new Product { Id = 10, Name = "Office chair", Price = 189.00m }, 1);
        basket.Add(Stapler, 1);
        basket.Add(new Product { Id = 1, Name = "Paper clip", Price = 0.10m }, 1);

        Quote quote = basket.QuoteFor(CustomerTier.Regular, "WELCOME", isFirstOrder: true, new QuoteRules());

        quote.Should().Be(new Quote(1200.00m, 180.00m, 1020.00m, 1, 50.00m, 214.00m, 1284.00m));
    }
}
