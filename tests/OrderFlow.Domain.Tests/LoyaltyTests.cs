using OrderFlow.Domain;

namespace OrderFlow.Domain.Tests;

// Task 3 reference: the suite at the end of the TDD session, in the order the tests were written.
// Stages 4 and 8 were green on arrival; the others were red first (teacher/tdd_session.py replays the session).

public class LoyaltyTests
{
    private static readonly LoyaltyRules R = Policy.Loyalty;

    private static Quote WithNet(decimal net) => new(net, 0m, net, 1, 0m, 0m, net);

    [Fact]
    public void The_empty_quote_earns_no_points()                                        // 1
    {
        int points = Loyalty.PointsFor(default, CustomerTier.Regular, promoApplied: false, R);

        points.Should().Be(0);
    }

    [Fact]
    public void One_full_step_earns_one_point()                                          // 2
    {
        int points = Loyalty.PointsFor(WithNet(R.PointsStep), CustomerTier.Regular, promoApplied: false, R);

        points.Should().Be(1);
    }

    [Fact]
    public void Nine_and_a_half_steps_earn_nine_points()                                 // 3
    {
        int points = Loyalty.PointsFor(WithNet(9.5m * R.PointsStep), CustomerTier.Regular, promoApplied: false, R);

        points.Should().Be(9, "the remainder earns nothing");
    }

    [Fact]
    public void Less_than_one_step_earns_nothing()                                       // 4, green on arrival
    {
        int points = Loyalty.PointsFor(WithNet(R.PointsStep - 0.01m), CustomerTier.Regular, promoApplied: false, R);

        points.Should().Be(0);
    }

    [Fact]
    public void A_VIP_earns_the_multiplier()                                             // 5
    {
        int points = Loyalty.PointsFor(WithNet(9.5m * R.PointsStep), CustomerTier.VIP, promoApplied: false, R);

        points.Should().Be(9 * R.VipMultiplier);
    }

    [Fact]
    public void An_order_on_which_the_code_counted_earns_no_points()                     // 6
    {
        int points = Loyalty.PointsFor(WithNet(9.5m * R.PointsStep), CustomerTier.Regular, promoApplied: true, R);

        points.Should().Be(0, "one benefit at a time");
    }

    [Fact]
    public void The_points_of_one_order_are_capped()                                     // 7
    {
        int points = Loyalty.PointsFor(WithNet(2 * R.MaxPoints * R.PointsStep), CustomerTier.Regular, promoApplied: false, R);

        points.Should().Be(R.MaxPoints);
    }

    [Fact]
    public void The_cap_applies_after_the_multiplier()                                   // 8, green on arrival
    {
        int points = Loyalty.PointsFor(WithNet(0.75m * R.MaxPoints * R.PointsStep), CustomerTier.VIP, promoApplied: false, R);

        points.Should().Be(R.MaxPoints, "three quarters of the cap, doubled or tripled, is over it");
    }

    [Fact]
    public void A_negative_net_amount_is_refused()                                       // 9, a contract
    {
        Action act = () => Loyalty.PointsFor(WithNet(-50m), CustomerTier.Regular, promoApplied: false, R);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
