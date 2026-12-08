using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PlantCare.Api.Dtos;
using PlantCare.Api.Services;
using Xunit;

namespace PlantCare.Api.Tests;

public class VacationDigestApiTests : IDisposable
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private sealed class RecordingPublisher : INtfyPublisher
    {
        public List<string> Messages { get; } = [];

        public Task PublishAsync(
            string title,
            string message,
            int priority = 3,
            string? clickUrl = null,
            string? buttonLabel = null,
            string? buttonUrl = null,
            CancellationToken cancellationToken = default)
        {
            Messages.Add($"{title}\n{message}");
            return Task.CompletedTask;
        }
    }

    private readonly RecordingPublisher _publisher = new();
    private readonly TempDatabase _database = new();
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public VacationDigestApiTests()
    {
        _factory = _database.CreateFactory(services =>
        {
            services.Remove(services.Single(d => d.ServiceType == typeof(INtfyPublisher)));
            services.AddSingleton<INtfyPublisher>(_publisher);
        });
        _client = _factory.CreateClient();
    }

    private async Task<PlantResponseDto> CreatePlant(
        string nickName,
        int intervalDays,
        int daysSinceWatered,
        bool notifyEnabled = true)
    {
        var created = await _client.PostAsJsonAsync("/api/plants", new
        {
            nickName,
            customWateringIntervalDays = intervalDays,
            lastWateredAt = DateTime.UtcNow.Date.AddDays(-daysSinceWatered),
            notifyEnabled,
        }, Options);
        created.EnsureSuccessStatusCode();
        return (await created.Content.ReadFromJsonAsync<PlantResponseDto>(Options))!;
    }

    private async Task SetVacation(int departureOffset, int returnOffset)
    {
        var response = await _client.PutAsJsonAsync("/api/vacation", new
        {
            enabled = true,
            departureDate = DateTime.UtcNow.Date.AddDays(departureOffset).ToString("yyyy-MM-dd"),
            returnDate = DateTime.UtcNow.Date.AddDays(returnOffset).ToString("yyyy-MM-dd"),
        }, Options);
        response.EnsureSuccessStatusCode();
    }

    private async Task<WateringCheckResult> RunCheckAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IWateringCheckService>().RunAsync();
    }

    [Fact]
    public async Task ActiveVacation_SuppressesTheDigest()
    {
        _ = await CreatePlant("Thirsty", intervalDays: 5, daysSinceWatered: 9);
        await SetVacation(departureOffset: -1, returnOffset: 4);

        var result = await RunCheckAsync();

        Assert.Equal(0, result.SentDigests);
        Assert.Empty(_publisher.Messages);
    }

    [Fact]
    public async Task DayBeforeDeparture_SendsOnePreTripDigest()
    {
        _ = await CreatePlant("PreTrip Philodendron", intervalDays: 4, daysSinceWatered: 3);
        await SetVacation(departureOffset: 1, returnOffset: 6);

        var result = await RunCheckAsync();

        Assert.Equal(1, result.SentDigests);
        var digest = Assert.Single(_publisher.Messages);
        Assert.Contains("Water 1 plant before your trip", digest, StringComparison.Ordinal);
        Assert.Contains("PreTrip Philodendron", digest, StringComparison.Ordinal);

        var again = await RunCheckAsync();
        Assert.Equal(0, again.SentDigests);
        Assert.Single(_publisher.Messages);
    }

    [Fact]
    public async Task PreTripReminder_FiresOncePerTrip()
    {
        _ = await CreatePlant("Reminder target", intervalDays: 4, daysSinceWatered: 3);
        await SetVacation(departureOffset: 1, returnOffset: 6);
        _ = await RunCheckAsync();

        // A second run on a later day must not re-send: the reminder is stamped.
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlantCare.Api.Data.AppDbContext>();
            var digestRow = await db.NotificationDigests.FirstAsync();
            db.NotificationDigests.Remove(digestRow);
            await db.SaveChangesAsync();
        }

        var second = await RunCheckAsync();
        Assert.Equal(0, second.SentDigests);
        Assert.Single(_publisher.Messages);
    }

    [Fact]
    public async Task PreTripDigest_ReschedulesAfterDateChange()
    {
        _ = await CreatePlant("Rescheduled", intervalDays: 4, daysSinceWatered: 3);
        await SetVacation(departureOffset: 1, returnOffset: 6);
        _ = await RunCheckAsync();
        Assert.Contains("Rescheduled", _publisher.Messages.Single(), StringComparison.Ordinal);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlantCare.Api.Data.AppDbContext>();
            foreach (var digestRow in await db.NotificationDigests.ToListAsync())
            {
                db.NotificationDigests.Remove(digestRow);
            }
            await db.SaveChangesAsync();
        }

        await SetVacation(departureOffset: 1, returnOffset: 9);
        var result = await RunCheckAsync();

        Assert.Equal(1, result.SentDigests);
        Assert.Equal(2, _publisher.Messages.Count);
    }

    [Fact]
    public async Task PreTripDigest_SkipsMutedPlants()
    {
        _ = await CreatePlant("Muted minter", intervalDays: 4, daysSinceWatered: 3, notifyEnabled: false);
        await SetVacation(departureOffset: 1, returnOffset: 6);

        var result = await RunCheckAsync();

        Assert.Equal(0, result.SentDigests);
        Assert.Empty(_publisher.Messages);
    }

    [Fact]
    public async Task PreTripDay_WithNothingAtRisk_FallsBackToNormalDigest()
    {
        _ = await CreatePlant("Long lasting", intervalDays: 30, daysSinceWatered: 0);
        await SetVacation(departureOffset: 1, returnOffset: 25);

        var result = await RunCheckAsync();

        // The plant only goes dry well after the return: no pre-trip item and
        // nothing overdue today — a plain no-send run.
        Assert.Equal(0, result.SentDigests);
        Assert.Empty(_publisher.Messages);
    }

    [Fact]
    public async Task PreTripDigest_MentionsWateringAid()
    {
        var plant = await CreatePlant("Aided Annie", intervalDays: 4, daysSinceWatered: 3);

        var response = await _client.PutAsJsonAsync("/api/vacation", new
        {
            enabled = true,
            departureDate = DateTime.UtcNow.Date.AddDays(1).ToString("yyyy-MM-dd"),
            returnDate = DateTime.UtcNow.Date.AddDays(6).ToString("yyyy-MM-dd"),
            passiveWatering = new[] { new { plantId = plant.Id, method = "DripBag", days = (int?)null } },
        }, Options);
        response.EnsureSuccessStatusCode();

        var result = await RunCheckAsync();

        Assert.Equal(1, result.SentDigests);
        Assert.Contains("Aided Annie", _publisher.Messages.Single(), StringComparison.Ordinal);
        Assert.Contains("drip bottle", _publisher.Messages.Single(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task VacationOff_NormalDigestUnaffected()
    {
        _ = await CreatePlant("Ordinary", intervalDays: 5, daysSinceWatered: 9);

        var result = await RunCheckAsync();

        Assert.Equal(1, result.SentDigests);
        Assert.Contains("Ordinary", _publisher.Messages.Single(), StringComparison.Ordinal);
    }

    public void Dispose() => _factory.Dispose();
}
