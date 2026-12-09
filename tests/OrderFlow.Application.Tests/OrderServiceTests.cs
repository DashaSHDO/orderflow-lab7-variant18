using OrderFlow.Domain;

namespace OrderFlow.Application.Tests;

// Tasks 2–4 reference: the suite rewritten in the state-based and output-based styles over a fake store, with a spy at
// the one unmanaged edge (the mail gateway) and a clock the test controls. No mocking framework, no reflection, no
// wall clock, no hook in the production code. Against the production code as shipped, every test that places an order
// created at T0 is refused as expired, because the shipped service reads DateTime.UtcNow; against the fixed service all
// are green (teacher/verify_lab6.sh measures both).

public class OrderServiceTests
{
    private static readonly DateTime T0 = new(2026, 3, 10, 9, 30, 0, DateTimeKind.Utc);

    private readonly InMemoryStore _store = Demo.Store();
    private readonly SpyEmailSender _mail = new();
    private readonly FixedClock _clock = new(T0);

    private OrderService Sut() => new(_store, _mail, _clock, new VariantOptions(), new PricingRules(), new StockGate());

    private Product Product(int id) => _store.Products.Single(p => p.Id == id);

    private async Task<Order> PlacedOrderAsync(OrderService sut, int customerId, string? code, params (int ProductId, int Quantity)[] lines)
    {
        var order = await sut.CreateAsync(customerId, code, lines, validateQuantity: true);
        _clock.Advance(TimeSpan.FromMinutes(3));
        return await sut.PlaceAsync(order.Id);
    }

    // ---- creating ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Creating_an_order_records_the_lines_at_catalogue_prices_and_numbers_it_by_the_clock()
    {
        var order = await Sut().CreateAsync(2, null, [(6, 1), (8, 2)], validateQuantity: true);

        _store.Orders.Should().ContainSingle().Which.Should().BeSameAs(order);
        order.Status.Should().Be(OrderStatus.Draft);
        order.CreatedAtUtc.Should().Be(T0);
        order.Number.Should().MatchRegex(@"^OF-20260310-093000\d{2}$");
        order.Lines.Select(l => (l.ProductName, l.UnitPrice, l.Quantity))
            .Should().Equal(("Stapler", 12.90m, 1), ("Desk lamp", 45.00m, 2));
    }

    [Fact]
    public async Task The_same_product_twice_makes_one_line_with_the_quantities_added()
    {
        var order = await Sut().CreateAsync(2, null, [(6, 2), (6, 3)], validateQuantity: true);

        order.Lines.Should().ContainSingle().Which.Quantity.Should().Be(5);
    }

    [Fact]
    public async Task The_promo_code_is_kept_trimmed_and_in_capitals()
    {
        var order = await Sut().CreateAsync(2, " welcome ", [(6, 1)], validateQuantity: true);

        order.PromoCode.Should().Be("WELCOME");
    }

    [Fact]
    public async Task Creating_an_order_for_an_unknown_customer_is_refused_and_nothing_is_stored()
    {
        Func<Task> act = () => Sut().CreateAsync(99, null, [(6, 1)], validateQuantity: true);

        await act.Should().ThrowAsync<NotFoundException>().WithMessage("Customer not found.");
        _store.Orders.Should().BeEmpty();
    }

    [Fact]
    public async Task Adding_a_line_to_a_placed_order_is_refused_and_the_order_is_unchanged()
    {
        var sut = Sut();
        var order = await PlacedOrderAsync(sut, 2, null, (6, 1));

        Func<Task> act = () => sut.AddLineAsync(order.Id, 8, 1, validateQuantity: true);

        await act.Should().ThrowAsync<DomainException>().WithMessage("Lines can only be added to a draft order.");
        order.Lines.Should().ContainSingle().Which.ProductId.Should().Be(6);
    }

    // ---- placing -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Placing_an_order_reduces_the_stock_stamps_the_time_and_confirms_it_to_the_customer()
    {
        var sut = Sut();
        var order = await sut.CreateAsync(2, null, [(6, 2)], validateQuantity: true);
        _clock.Advance(TimeSpan.FromMinutes(3));

        await sut.PlaceAsync(order.Id);

        order.Status.Should().Be(OrderStatus.Placed);
        order.PlacedAtUtc.Should().Be(T0.AddMinutes(3));
        Product(6).Stock.Should().Be(38);
        _mail.ShouldHaveSentOneMessageTo("bob@example.com").AboutOrder(order.Number).StatingTheAmountDue(90.96m);
    }

    [Fact]
    public async Task Placing_an_order_for_more_than_the_stock_is_refused_and_nothing_changes()
    {
        var sut = Sut();
        var order = await sut.CreateAsync(2, null, [(7, 3)], validateQuantity: true);

        Func<Task> act = () => sut.PlaceAsync(order.Id);

        await act.Should().ThrowAsync<DomainException>().WithMessage("Not enough stock for Laptop stand: 2 available.");
        order.Status.Should().Be(OrderStatus.Draft);
        Product(7).Stock.Should().Be(2);
        _mail.ShouldHaveSentNothing();
    }

    [Fact]
    public async Task A_draft_can_still_be_placed_thirty_days_after_it_was_created()
    {
        var sut = Sut();
        var order = await sut.CreateAsync(2, null, [(6, 1)], validateQuantity: true);
        _clock.UtcNow = T0 + OrderService.DraftLifetime;

        await sut.PlaceAsync(order.Id);

        order.Status.Should().Be(OrderStatus.Placed);
    }

    [Fact]
    public async Task A_draft_has_expired_one_second_after_thirty_days()
    {
        var sut = Sut();
        var order = await sut.CreateAsync(2, null, [(6, 1)], validateQuantity: true);
        _clock.UtcNow = T0 + OrderService.DraftLifetime + TimeSpan.FromSeconds(1);

        Func<Task> act = () => sut.PlaceAsync(order.Id);

        await act.Should().ThrowAsync<DomainException>().WithMessage("*expired*");
        order.Status.Should().Be(OrderStatus.Draft);
        Product(6).Stock.Should().Be(40);
        _mail.ShouldHaveSentNothing();
    }

    // ---- paying, shipping, cancelling -------------------------------------------------------------------------------

    [Fact]
    public async Task Paying_a_first_order_with_the_code_issues_the_invoice_with_both_discounts()
    {
        var sut = Sut();
        var order = await PlacedOrderAsync(sut, 2, "WELCOME", Demo.Example1);
        _clock.Advance(TimeSpan.FromHours(2));

        await sut.PayAsync(order.Id);

        order.Status.Should().Be(OrderStatus.Paid);
        order.Invoice.Should().NotBeNull();
        var invoice = order.Invoice!;
        invoice.Number.Should().Be("INV-" + order.Number[3..]);
        invoice.IssuedAtUtc.Should().Be(_clock.UtcNow);
        invoice.BillToName.Should().Be("Bob Melnyk");
        invoice.BillToAddress.Should().Be("Svobody Ave 10, Lviv, Ukraine");
        (invoice.Subtotal, invoice.Discount, invoice.Net, invoice.Shipping, invoice.Vat, invoice.Total)
            .Should().Be((1200.00m, 180.00m, 1020.00m, 50m, 214.00m, 1284.00m), "10 % for the band + 5 % for the code on a first order");
    }

    [Fact]
    public async Task Paying_a_later_order_with_the_code_gives_the_band_discount_only()
    {
        var sut = Sut();
        await PlacedOrderAsync(sut, 2, null, (6, 1));                                  // bob's first order, placed earlier
        var order = await PlacedOrderAsync(sut, 2, "WELCOME", Demo.Example1);

        await sut.PayAsync(order.Id);

        order.Invoice!.Discount.Should().Be(120.00m, "the code counts on a first order only");
        order.Invoice.Total.Should().Be(1356.00m);
    }

    [Fact]
    public async Task Shipping_a_paid_order_stamps_the_time()
    {
        var sut = Sut();
        var order = await PlacedOrderAsync(sut, 2, null, (6, 1));
        await sut.PayAsync(order.Id);
        _clock.Advance(TimeSpan.FromDays(1));

        await sut.ShipAsync(order.Id);

        order.Status.Should().Be(OrderStatus.Shipped);
        order.ShippedAtUtc.Should().Be(_clock.UtcNow);
    }

    [Fact]
    public async Task Cancelling_a_placed_order_restores_the_stock()
    {
        var sut = Sut();
        var order = await PlacedOrderAsync(sut, 2, null, (6, 2));
        Product(6).Stock.Should().Be(38, "the placement took two");

        await sut.CancelAsync(order.Id);

        order.Status.Should().Be(OrderStatus.Cancelled);
        order.CancelledAtUtc.Should().Be(_clock.UtcNow);
        Product(6).Stock.Should().Be(40);
    }

    [Fact]
    public async Task A_shipped_order_cannot_be_cancelled_and_keeps_its_stock_reduction()
    {
        var sut = Sut();
        var order = await PlacedOrderAsync(sut, 2, null, (6, 2));
        await sut.PayAsync(order.Id);
        await sut.ShipAsync(order.Id);

        Func<Task> act = () => sut.CancelAsync(order.Id);

        await act.Should().ThrowAsync<DomainException>().WithMessage("A shipped order cannot be cancelled.");
        order.Status.Should().Be(OrderStatus.Shipped);
        Product(6).Stock.Should().Be(38);
    }

    // ---- totals and the promo code -----------------------------------------------------------------------------------

    [Fact]
    public async Task The_code_counts_on_the_first_order_and_not_on_the_next()
    {
        var sut = Sut();
        var first = await PlacedOrderAsync(sut, 2, "WELCOME", (6, 1));
        var second = await PlacedOrderAsync(sut, 2, "WELCOME", (6, 1));

        (await sut.PromoAppliesAsync(first)).Should().BeTrue();
        (await sut.PromoAppliesAsync(second)).Should().BeFalse();
    }

    [Fact]
    public async Task Totals_take_the_tier_from_the_store_when_the_order_carries_no_customer()
    {
        var order = new Order { Id = 11, CustomerId = 1, Status = OrderStatus.Draft };      // alice's, VIP, loaded without the customer
        foreach (var (id, qty) in Demo.Example1)
            order.Lines.Add(new OrderLine { ProductId = id, ProductName = Product(id).Name, UnitPrice = Product(id).Price, Quantity = qty });

        var totals = await Sut().TotalsAsync(order);

        totals.Discount.Should().Be(180.00m, "a VIP gets 15 % over the threshold");
    }
}
