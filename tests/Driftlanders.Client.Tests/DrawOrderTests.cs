using Driftlanders.Client;
using Xunit;

namespace Driftlanders.Client.Tests;

/// <summary>The one rule for what is drawn over what (0.2.4): level, then floor before standing, then north to south.</summary>
public class DrawOrderTests
{
    [Fact]
    public void A_higher_level_is_drawn_after_everything_lower_wherever_it_is()
    {
        Assert.True(DrawOrder.Key(3, DrawOrder.OnFloor, -500f, 0) > DrawOrder.Key(2, DrawOrder.Standing, 500f, 9999));
        Assert.True(DrawOrder.Key(-4, DrawOrder.OnFloor, 0f, 0) > DrawOrder.Key(-5, DrawOrder.Standing, 0f, 0));
    }

    [Fact]
    public void Within_a_level_what_lies_on_the_floor_comes_before_what_stands()
    {
        Assert.True(DrawOrder.Key(1, DrawOrder.OnFloor, 80f, 5) < DrawOrder.Key(1, DrawOrder.Standing, -80f, 0));
    }

    [Fact]
    public void Within_that_it_goes_north_to_south_then_in_the_order_asked()
    {
        Assert.True(DrawOrder.Key(1, DrawOrder.Standing, 10f, 7) < DrawOrder.Key(1, DrawOrder.Standing, 10.01f, 0));
        Assert.True(DrawOrder.Key(1, DrawOrder.Standing, -3.5f, 0) < DrawOrder.Key(1, DrawOrder.Standing, -3.25f, 0));
        Assert.True(DrawOrder.Key(1, DrawOrder.Standing, 10f, 1) < DrawOrder.Key(1, DrawOrder.Standing, 10f, 2));
    }
}
