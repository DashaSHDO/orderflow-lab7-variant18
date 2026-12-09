using System.Diagnostics;

namespace OrderFlow.Domain;

/// <summary>
/// The lines of an intended order, as the quote operation collects them before the quote is computed (release 1.4).
/// A product appears on one line; adding it again adds to that line's quantity. The quote page follows in the next release.
/// </summary>
/// <remarks>
/// Invariants: one line per product; every line has a quantity of at least 1; the subtotal is never negative.
/// The engine, not the basket, enforces the quote policy's quantity range: a basket may hold 150 staplers, the quote refuses them.
/// </remarks>
public sealed class Basket
{
    private readonly List<OrderLine> _lines = new();

    /// <summary>The lines, one per product, in the order the products were first added.</summary>
    public IReadOnlyList<OrderLine> Lines => _lines;

    /// <summary>The number of items over all lines.</summary>
    public int ItemCount => _lines.Sum(l => l.Quantity);

    /// <summary>The sum of unit price × quantity over the lines.</summary>
    public decimal Subtotal => _lines.Sum(l => l.UnitPrice * l.Quantity);

    /// <summary>Adds a quantity of a product. A product already in the basket gets the quantity added to its line.</summary>
    /// <param name="product">The product from the catalogue. Must not be null.</param>
    /// <param name="quantity">The number of items to add. Must be at least 1.</param>
    /// <remarks>Afterwards the product has a line in the basket and the item count has grown by <paramref name="quantity"/>.</remarks>
    public void Add(Product product, int quantity)
    {
        ArgumentNullException.ThrowIfNull(product);                     // pre-condition: a null product is the caller's bug
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);    // pre-condition: the API validates it first; repeated here on purpose
        int itemsBefore = ItemCount;

        var line = _lines.FirstOrDefault(l => l.ProductId == product.Id);
        if (line is null)
            _lines.Add(new OrderLine
            {
                ProductId = product.Id, Product = product, ProductName = product.Name, UnitPrice = product.Price, Quantity = quantity,
            });
        else
            line.Quantity += quantity;

        Debug.Assert(_lines.Any(l => l.ProductId == product.Id), "The product is not in the basket.");          // post-condition
        Debug.Assert(ItemCount == itemsBefore + quantity, "The item count did not grow by the quantity added.");   // post-condition
        Debug.Assert(Invariant(), "The basket invariant does not hold.");
    }

    /// <summary>Sets the quantity on a product's line.</summary>
    /// <param name="productId">A product that is in the basket.</param>
    /// <param name="quantity">The new quantity. Must be at least 1; to take the line out, use <see cref="Remove"/>.</param>
    public void ChangeQuantity(int productId, int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        var line = _lines.FirstOrDefault(l => l.ProductId == productId)
                   ?? throw new InvalidOperationException($"Product {productId} is not in the basket.");   // pre-condition

        line.Quantity = quantity;

        Debug.Assert(line.Quantity == quantity, "The quantity was not set.");
        Debug.Assert(Invariant(), "The basket invariant does not hold.");
    }

    /// <summary>Takes a product's line out of the basket. A product that is not in the basket is already out: nothing happens.</summary>
    public void Remove(int productId)
    {
        // A soft return rather than a pre-condition: the quote page may send the same removal twice, and the second
        // one is not an error. (Aniche's basket requires the product to be present; either is a decision, written down.)
        _lines.RemoveAll(l => l.ProductId == productId);

        Debug.Assert(_lines.All(l => l.ProductId != productId), "The product is still in the basket.");
        Debug.Assert(Invariant(), "The basket invariant does not hold.");
    }

    /// <summary>The quote of the basket under the given policy, for a customer of the given tier.</summary>
    public Quote QuoteFor(CustomerTier tier, string? promoCode, bool isFirstOrder, QuoteRules rules) =>
        Quoting.Calculate(_lines, tier, promoCode, isFirstOrder, rules);

    private bool Invariant() =>
        _lines.All(l => l.Quantity >= 1)
        && _lines.Select(l => l.ProductId).Distinct().Count() == _lines.Count
        && Subtotal >= 0m;
}
