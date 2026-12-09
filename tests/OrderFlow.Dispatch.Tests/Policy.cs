using OrderFlow.Domain;
using OrderFlow.Application;

namespace OrderFlow.Dispatch.Tests;

public static class Policy
{
    public static int Number => int.TryParse(Environment.GetEnvironmentVariable("ORDERFLOW_VARIANT"), out var n) && n is >= 1 and <= 30 ? n : 18;
    public static DispatchRules Rules => new VariantOptions { Number = Number }.DispatchRules;
}
