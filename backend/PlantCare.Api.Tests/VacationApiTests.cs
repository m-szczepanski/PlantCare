using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using PlantCare.Api.Dtos;
using PlantCare.Api.Models;
using PlantCare.Api.Services;
using Xunit;

namespace PlantCare.Api.Tests;

public class VacationApiTests : IDisposable
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly TempDatabase _database = new();
    private readonly HttpClient _client;

    public VacationApiTests()
    {
        _factory = _database.CreateFactory();
        _client = _factory.CreateClient();
    }

    private readonly WebApplicationFactory<Program> _factory;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.Date);

    private async Task<PlantResponseDto> CreatePlant(
        string nickName,
        int intervalDays,
        int daysSinceWatered,
        int? potSizeCm = null,
        bool notifyEnabled = true)
    {
        var created = await _client.PostAsJsonAsync("/api/plants", new
        {
            nickName,
            customWateringIntervalDays = intervalDays,
            lastWateredAt = DateTime.UtcNow.Date.AddDays(-daysSinceWatered),
            potSizeCm,
            notifyEnabled,
        }, Options);
        created.EnsureSuccessStatusCode();
        return (await created.Content.ReadFromJsonAsync<PlantResponseDto>(Options))!;
    }

    private async Task<VacationResponseDto> SetVacation(
        bool enabled,
        DateOnly? departure,
        DateOnly? returnDay,
        List<object>? aids = null)
    {
        var response = await _client.PutAsJsonAsync("/api/vacation", new
        {
            enabled,
            departureDate = departure?.ToString("yyyy-MM-dd"),
            returnDate = returnDay?.ToString("yyyy-MM-dd"),
            passiveWatering = aids,
        }, Options);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<VacationResponseDto>(Options))!;
    }

    private async Task<VacationResponseDto> GetVacation()
    {
        var response = await _client.GetAsync("/api/vacation");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<VacationResponseDto>(Options))!;
    }

    [Fact]
    public async Task Get_DefaultsToOff()
    {
        var vacation = await GetVacation();

        Assert.False(vacation.Enabled);
        Assert.Equal(VacationPhase.Off, vacation.Phase);
        Assert.Null(vacation.DepartureDate);
        Assert.Null(vacation.ReturnDate);
        Assert.Empty(vacation.Plan);
    }

    [Fact]
    public async Task Update_WithoutDates_IsRejected()
    {
        var response = await _client.PutAsJsonAsync("/api/vacation", new { enabled = true }, Options);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Vacation dates are required.", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Update_ReturnBeforeDeparture_IsRejected()
    {
        var response = await _client.PutAsJsonAsync("/api/vacation", new
        {
            enabled = true,
            departureDate = Today.AddDays(5).ToString("yyyy-MM-dd"),
            returnDate = Today.AddDays(2).ToString("yyyy-MM-dd"),
        }, Options);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var off = await GetVacation();
        Assert.False(off.Enabled);
    }

    [Fact]
    public async Task Update_PersistsDates_AndComputesPlan()
    {
        _ = await CreatePlant("Midway", intervalDays: 7, daysSinceWatered: 5, potSizeCm: 15);
        _ = await CreatePlant("FineForNow", intervalDays: 21, daysSinceWatered: 0);
        _ = await CreatePlant("QuickDry", intervalDays: 4, daysSinceWatered: 3);
        var unscheduled = await _client.PostAsJsonAsync("/api/plants", new { nickName = "NoSchedule" }, Options);
        unscheduled.EnsureSuccessStatusCode();

        var departure = Today.AddDays(3);
        var returnDay = Today.AddDays(14);
        var vacation = await SetVacation(true, departure, returnDay);

        Assert.True(vacation.Enabled);
        Assert.Equal(VacationPhase.Planned, vacation.Phase);
        Assert.Equal(12, vacation.LengthDays);
        Assert.Equal(departure.AddDays(-1).ToDateTime(TimeOnly.MinValue), vacation.PreWaterDay);
        Assert.NotNull(vacation.DryingPercent);
        Assert.Equal(4, vacation.PassiveOptions.Count);

        var coverage = VacationSeasons.AverageCoverage(departure, returnDay);
        var items = vacation.Plan.ToDictionary(i => i.NickName);

        var midway = items["Midway"];
        Assert.Equal(VacationAction.PreWater, midway.Action);
        Assert.Equal(departure.AddDays(-1).ToDateTime(TimeOnly.MinValue), midway.WaterOn);
        Assert.Equal(
            VacationSeasons.WaterAmountMilliliters(15, coverage),
            midway.AmountMilliliters);
        // Coverage now follows the species dry tolerance (estimated from the
        // 7-day interval since the plant has no profile).
        Assert.Equal(DryTolerances.EstimatedDays(7), midway.DryToleranceDays);
        Assert.True(midway.ToleranceEstimated);
        Assert.NotNull(midway.CoveredUntil);

        Assert.Equal(VacationAction.NoAction, items["FineForNow"].Action);
        Assert.NotNull(items["FineForNow"].NextDueDate);

        var quickDry = items["QuickDry"];
        Assert.Equal(VacationAction.PreWaterAtRisk, quickDry.Action);
        Assert.True(quickDry.ShortfallDays > 0);

        Assert.Equal(VacationAction.NotScheduled, items["NoSchedule"].Action);
    }

    [Fact]
    public async Task Update_ActiveTrip_PhaseIsActive_AndWaterDayIsToday()
    {
        _ = await CreatePlant("Parched", intervalDays: 2, daysSinceWatered: 2);

        var vacation = await SetVacation(true, Today.AddDays(-1), Today.AddDays(9));

        Assert.Equal(VacationPhase.Active, vacation.Phase);
        var item = Assert.Single(vacation.Plan);
        Assert.Equal(VacationAction.PreWaterAtRisk, item.Action);
        Assert.Equal(Today.ToDateTime(TimeOnly.MinValue), item.WaterOn);
    }

    [Fact]
    public async Task Plan_UsesProfileDryToleranceOverTheEstimate()
    {
        var profile = await _client.PostAsJsonAsync("/api/plant-profiles", new
        {
            commonName = "Thirsty Test Fern",
            defaultWateringIntervalDays = 5,
            dryToleranceDays = 25,
            humidityNotes = "Likes humidity",
            careTips = "Keep evenly moist",
        }, Options);
        Assert.Equal(HttpStatusCode.Created, profile.StatusCode);
        var profileDto = await profile.Content.ReadFromJsonAsync<PlantProfileResponseDto>(Options);
        Assert.Equal(25, profileDto!.DryToleranceDays);

        await _client.PostAsJsonAsync("/api/plants", new
        {
            nickName = "Tolerant Terry",
            plantProfileId = profileDto.Id,
            lastWateredAt = DateTime.UtcNow.Date,
        }, Options);

        var departure = Today.AddDays(2);
        var returnDay = Today.AddDays(20);
        var vacation = await SetVacation(true, departure, returnDay);

        var item = Assert.Single(vacation.Plan);
        Assert.Equal(VacationAction.PreWater, item.Action);
        Assert.Equal(25, item.DryToleranceDays);
        Assert.False(item.ToleranceEstimated);

        // watered today, interval 5 → thirsty on day 5 of the trip; but the
        // 25-day tolerance (season-scaled) covers the whole stay.
        var coverage = VacationSeasons.AverageCoverage(departure, returnDay);
        var coveredDays = (int)Math.Round(25 * coverage, MidpointRounding.AwayFromZero);
        Assert.Equal(
            departure.AddDays(-1).AddDays(coveredDays).ToDateTime(TimeOnly.MinValue),
            item.CoveredUntil);
    }

    [Fact]
    public async Task PassiveWatering_ExtendsCoverage_AndFlipsRiskFlag()
    {
        var plant = await CreatePlant("Bagged Betty", intervalDays: 4, daysSinceWatered: 3);

        var departure = Today.AddDays(3);
        var returnDay = Today.AddDays(14);
        var withoutAid = await SetVacation(true, departure, returnDay);
        Assert.Equal(VacationAction.PreWaterAtRisk, Assert.Single(withoutAid.Plan).Action);

        var withAid = await SetVacation(
            true, departure, returnDay,
            [new { plantId = plant.Id, method = "WickingRope", days = 10 }]);

        var item = Assert.Single(withAid.Plan);
        Assert.Equal(VacationAction.PreWater, item.Action);
        Assert.Equal("WickingRope", item.PassiveWateringMethod.ToString());
        Assert.Equal(10, item.PassiveWateringDays);

        var stored = Assert.Single(withAid.PassiveWatering);
        Assert.Equal(plant.Id, stored.PlantId);
        Assert.Equal(10, stored.Days);
    }

    [Fact]
    public async Task PassiveWatering_UsesMethodDefaultDays_AndDropsUnknownPlants()
    {
        var plant = await CreatePlant("Spike Steve", intervalDays: 4, daysSinceWatered: 3);

        var vacation = await SetVacation(true, Today.AddDays(3), Today.AddDays(14),
            [
                new { plantId = plant.Id, method = "DripBag", days = (int?)null },
                new { plantId = 999_999, method = "CapillaryMat", days = 5 },
            ]);

        var item = Assert.Single(vacation.Plan);
        var option = vacation.PassiveOptions.Single(o => o.Method == PassiveWateringMethod.DripBag);
        Assert.Equal(option.DefaultDays, item.PassiveWateringDays);

        var stored = Assert.Single(vacation.PassiveWatering);
        Assert.Equal(plant.Id, stored.PlantId);
    }

    [Fact]
    public async Task Update_Disabled_ClearsPlanAndPhase()
    {
        _ = await CreatePlant("Waiting", intervalDays: 7, daysSinceWatered: 5);
        await SetVacation(true, Today.AddDays(3), Today.AddDays(8));

        var off = await SetVacation(false, null, null);

        Assert.False(off.Enabled);
        Assert.Equal(VacationPhase.Off, off.Phase);
        Assert.Empty(off.Plan);
    }

    [Fact]
    public async Task Update_PastTrip_PhaseIsEnded_AndPlanIsEmpty()
    {
        _ = await CreatePlant("Neglected", intervalDays: 3, daysSinceWatered: 9);

        var vacation = await SetVacation(true, Today.AddDays(-10), Today.AddDays(-2));

        Assert.Equal(VacationPhase.Ended, vacation.Phase);
        Assert.Empty(vacation.Plan);
    }

    [Fact]
    public async Task Vacation_ShiftsPlantDueDatesOutOfTheWindow()
    {
        // Watered 7 days ago, interval 10 → base due today+3, inside the trip.
        await CreatePlant("Shifted Sam", intervalDays: 10, daysSinceWatered: 7);

        await SetVacation(true, Today.AddDays(1), Today.AddDays(8));

        var plant = Assert.Single(await GetPlants());
        Assert.Equal(PlantDueStatus.Upcoming, plant.DueStatus);
        Assert.Equal(9, plant.DaysUntilDue);
        Assert.Equal(Today.AddDays(9).ToDateTime(TimeOnly.MinValue), plant.NextDueDate);
    }

    [Fact]
    public async Task Vacation_LeavesPreDepartureDueDatesAlone()
    {
        await CreatePlant("Home Harry", intervalDays: 10, daysSinceWatered: 7);
        await CreatePlant("Overdue Olivia", intervalDays: 7, daysSinceWatered: 9);

        await SetVacation(true, Today.AddDays(5), Today.AddDays(12));

        var plants = await GetPlants();
        var harry = plants.Single(p => p.NickName == "Home Harry");
        Assert.Equal(3, harry.DaysUntilDue);
        var olivia = plants.Single(p => p.NickName == "Overdue Olivia");
        Assert.Equal(PlantDueStatus.Overdue, olivia.DueStatus);
        Assert.Equal(-2, olivia.DaysUntilDue);
    }

    [Fact]
    public async Task Vacation_PastWindow_CountsOverdueFromTheFirstDayBack()
    {
        // Base due 15 days ago lands inside the old trip → overdue from return+1.
        await CreatePlant("Late Linda", intervalDays: 10, daysSinceWatered: 25);

        await SetVacation(true, Today.AddDays(-20), Today.AddDays(-12));

        var plant = Assert.Single(await GetPlants());
        Assert.Equal(PlantDueStatus.Overdue, plant.DueStatus);
        Assert.Equal(-11, plant.DaysUntilDue);
    }

    [Fact]
    public async Task Vacation_Disabled_RestoresTheOriginalSchedule()
    {
        await CreatePlant("Bouncing Bob", intervalDays: 10, daysSinceWatered: 7);
        await SetVacation(true, Today.AddDays(1), Today.AddDays(8));
        await SetVacation(false, null, null);

        var plant = Assert.Single(await GetPlants());
        Assert.Equal(3, plant.DaysUntilDue);
    }

    [Fact]
    public async Task Profile_DryToleranceRejectsInvalidRange()
    {
        var bad = await _client.PostAsJsonAsync("/api/plant-profiles", new
        {
            commonName = "Bad Tolerance",
            defaultWateringIntervalDays = 5,
            dryToleranceDays = 0,
            humidityNotes = "x",
            careTips = "y",
        }, Options);

        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }

    private async Task<List<PlantResponseDto>> GetPlants()
    {
        var response = await _client.GetAsync("/api/plants");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<List<PlantResponseDto>>(Options))!;
    }

    public void Dispose() => _factory.Dispose();
}
