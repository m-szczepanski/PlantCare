using PlantCare.Api.Services;
using Xunit;

namespace PlantCare.Api.Tests;

public class VacationSeasonsTests
{
    [Theory]
    [InlineData(7, 0.88)]
    [InlineData(1, 1.10)]
    [InlineData(4, 0.98)]
    public void Monthly_coverage_follows_sun_exposure(int month, double expected)
    {
        var actual = VacationSeasons.CoverageFor(new DateOnly(2026, month, 15));
        Assert.Equal(expected, actual, 0.0001);
    }

    [Fact]
    public void Average_coverage_spans_months_and_handles_single_days()
    {
        var july = VacationSeasons.AverageCoverage(new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31));
        var single = VacationSeasons.AverageCoverage(new DateOnly(2026, 12, 31), new DateOnly(2026, 12, 31));
        Assert.Equal(0.88, july, 0.0001);
        Assert.Equal(1.10, single, 0.0001);

        var junJul = VacationSeasons.AverageCoverage(new DateOnly(2026, 6, 15), new DateOnly(2026, 7, 15));
        Assert.InRange(junJul, 0.88, 0.90);
    }

    [Fact]
    public void Average_coverage_clamps_reversed_windows_to_the_start_day()
    {
        var reversed = VacationSeasons.AverageCoverage(new DateOnly(2026, 6, 10), new DateOnly(2026, 5, 2));
        Assert.Equal(0.90, reversed, 0.0001);
    }

    [Theory]
    [InlineData(0.88, 14)]
    [InlineData(1.10, -9)]
    [InlineData(1.00, 0)]
    public void Drying_percent_is_the_inverse_of_coverage(double coverage, int expected)
        => Assert.Equal(expected, VacationSeasons.DryingPercent(coverage));

    [Fact]
    public void Water_amount_needs_a_pot_size()
    {
        Assert.Null(VacationSeasons.WaterAmountMilliliters(null, 1.0));
        Assert.Null(VacationSeasons.WaterAmountMilliliters(0, 1.0));
    }

    [Fact]
    public void Water_amount_scales_with_pot_size_and_rounds_to_25ml()
    {
        var small = VacationSeasons.WaterAmountMilliliters(10, 1.0);
        var large = VacationSeasons.WaterAmountMilliliters(25, 1.0);

        Assert.NotNull(small);
        Assert.NotNull(large);
        Assert.True(large > small);
        Assert.Equal(0, small % 25);
        Assert.Equal(0, large % 25);
    }

    [Fact]
    public void Water_amount_has_a_floor_and_a_seasonal_bias()
    {
        // A tiny pot still gets a real drink; summer earns more water than winter.
        Assert.Equal(50, VacationSeasons.WaterAmountMilliliters(4, 1.10));
        var summer = VacationSeasons.WaterAmountMilliliters(15, 0.88);
        var winter = VacationSeasons.WaterAmountMilliliters(15, 1.10);
        Assert.True(summer > winter);
    }
}
