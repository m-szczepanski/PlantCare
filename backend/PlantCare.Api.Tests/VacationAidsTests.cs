using PlantCare.Api.Models;
using PlantCare.Api.Services;
using Xunit;

namespace PlantCare.Api.Tests;

public class VacationAidsTests
{
    [Theory]
    [InlineData(3, 7)]
    [InlineData(7, 11)]
    [InlineData(10, 16)]
    [InlineData(21, 34)]
    public void Estimated_tolerance_adds_a_buffer_to_the_interval(int interval, int expected)
        => Assert.Equal(expected, DryTolerances.EstimatedDays(interval));

    [Fact]
    public void Estimated_tolerance_is_never_below_the_interval()
    {
        for (var interval = 1; interval <= 30; interval++)
        {
            Assert.True(DryTolerances.EstimatedDays(interval) > interval);
        }
    }

    [Fact]
    public void Passive_options_cover_every_method_with_a_default_reach()
    {
        var methods = Enum.GetValues<PassiveWateringMethod>();

        Assert.Equal(methods.Length, PassiveWaterings.All.Count);
        foreach (var (method, days) in PassiveWaterings.All)
        {
            Assert.InRange(days, 1, 60);
            Assert.Equal(days, PassiveWaterings.Reach(method, null));
        }
    }

    [Fact]
    public void User_days_override_the_method_default_and_clamp()
    {
        Assert.Equal(3, PassiveWaterings.Reach(PassiveWateringMethod.WickingRope, 3));
        Assert.Equal(
            PassiveWaterings.MaxDays,
            PassiveWaterings.Reach(PassiveWateringMethod.CapillaryMat, 5_000));
    }
}
