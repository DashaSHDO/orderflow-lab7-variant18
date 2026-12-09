namespace OrderFlow.Domain;

public readonly record struct DispatchPlan(int Parcels, string ServiceLevel, DateOnly CollectionDay, DateOnly PromisedDeliveryDate);

/// <summary>Pure decisions for dispatch policy D2–D6.</summary>
public static class Dispatching
{
    public static int Parcels(Order order, DispatchRules rules) =>
        (order.Lines.Sum(line => line.Quantity) + rules.ParcelSize - 1) / rules.ParcelSize;

    public static string ServiceLevel(Order order, DispatchRules rules) =>
        order.Customer?.Tier == CustomerTier.VIP || (order.Invoice?.Total ?? 0m) > rules.ExpressThreshold ? "express" : "standard";

    public static bool IsInternational(Order order, DispatchRules rules) =>
        !string.Equals(order.Customer?.Country, rules.HomeCountry, StringComparison.OrdinalIgnoreCase);

    public static DateOnly CollectionDay(DateTime nowUtc, DispatchRules rules)
    {
        var day = DateOnly.FromDateTime(nowUtc);
        if (nowUtc.Hour >= rules.CutOffHour || day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            day = BusinessDays.Next(day);
        return day;
    }

    public static int TransitDays(string serviceLevel, bool international, DispatchRules rules) =>
        (serviceLevel == "express" ? rules.ExpressTransitDays : rules.StandardTransitDays) +
        (international ? rules.InternationalExtraDays : 0);

    public static DispatchPlan Plan(Order order, DateTime nowUtc, DispatchRules rules)
    {
        var service = ServiceLevel(order, rules);
        var collection = CollectionDay(nowUtc, rules);
        var promised = BusinessDays.Add(collection, TransitDays(service, IsInternational(order, rules), rules));
        return new DispatchPlan(Parcels(order, rules), service, collection, promised);
    }
}

public static class BusinessDays
{
    public static DateOnly Next(DateOnly day)
    {
        do day = day.AddDays(1);
        while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);
        return day;
    }

    public static DateOnly Add(DateOnly day, int count)
    {
        for (var i = 0; i < count; i++) day = Next(day);
        return day;
    }
}
