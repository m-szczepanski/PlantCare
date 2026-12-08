using Microsoft.EntityFrameworkCore;
using PlantCare.Api.Data;
using PlantCare.Api.Dtos;
using PlantCare.Api.Models;

namespace PlantCare.Api.Services;

public enum VacationWriteStatus
{
    Success,
    MissingDates,
    ReturnBeforeDeparture,
}

public sealed record VacationWriteResult(VacationWriteStatus Status, VacationResponseDto? Vacation = null);

public interface IVacationService
{
    Task<VacationResponseDto> GetAsync(CancellationToken cancellationToken = default);

    Task<VacationWriteResult> UpdateAsync(UpdateVacationDto dto, CancellationToken cancellationToken = default);

    Task MarkReminderSentAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Vacation mode: a single stored away-trip (enabled + departure/return dates)
/// and the pre-departure watering plan derived from it. The plan reads every
/// plant's due info through <see cref="IPlantService"/> — i.e. the
/// <see cref="WateringScheduleService"/> stays the single source of truth for
/// due dates — and layers the stay-window season factor
/// (<see cref="VacationSeasons"/>) on top to decide which plants need a drink
/// the day before the user leaves, how much, and which ones a single
/// pre-watering will not carry until home.
/// </summary>
public sealed class VacationService(AppDbContext db, IPlantService plants) : IVacationService
{
    public async Task<VacationResponseDto> GetAsync(CancellationToken cancellationToken = default)
    {
        var settings = await db.VacationSettings.AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == VacationSettings.SingletonId, cancellationToken);
        return await BuildAsync(settings, cancellationToken);
    }

    public async Task<VacationWriteResult> UpdateAsync(
        UpdateVacationDto dto,
        CancellationToken cancellationToken = default)
    {
        var settings = await db.VacationSettings
            .FirstOrDefaultAsync(v => v.Id == VacationSettings.SingletonId, cancellationToken);
        if (settings is null)
        {
            settings = new VacationSettings { Id = VacationSettings.SingletonId };
            db.VacationSettings.Add(settings);
        }

        if (!dto.Enabled)
        {
            settings.Enabled = false;
            await db.SaveChangesAsync(cancellationToken);
            return new VacationWriteResult(VacationWriteStatus.Success, await BuildAsync(settings, cancellationToken));
        }

        if (dto.DepartureDate is not { } rawDeparture || dto.ReturnDate is not { } rawReturn)
        {
            return new VacationWriteResult(VacationWriteStatus.MissingDates);
        }

        var departure = DateOnly.FromDateTime(rawDeparture.Date);
        var returnDay = DateOnly.FromDateTime(rawReturn.Date);
        if (returnDay < departure)
        {
            return new VacationWriteResult(VacationWriteStatus.ReturnBeforeDeparture);
        }

        var datesChanged = DateOnly.FromDateTime(settings.DepartureDate ?? default) != departure
            || DateOnly.FromDateTime(settings.ReturnDate ?? default) != returnDay;

        settings.Enabled = true;
        settings.DepartureDate = departure.ToDateTime(TimeOnly.MinValue);
        settings.ReturnDate = returnDay.ToDateTime(TimeOnly.MinValue);
        if (datesChanged)
        {
            settings.PreWaterReminderSentAt = null;
        }

        await db.SaveChangesAsync(cancellationToken);
        return new VacationWriteResult(VacationWriteStatus.Success, await BuildAsync(settings, cancellationToken));
    }

    public async Task MarkReminderSentAsync(CancellationToken cancellationToken = default)
    {
        var settings = await db.VacationSettings
            .FirstOrDefaultAsync(v => v.Id == VacationSettings.SingletonId, cancellationToken);
        if (settings is null)
        {
            return;
        }

        settings.PreWaterReminderSentAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<VacationResponseDto> BuildAsync(
        VacationSettings? settings,
        CancellationToken cancellationToken)
    {
        if (settings is not { Enabled: true }
            || settings.DepartureDate is not { } rawDeparture
            || settings.ReturnDate is not { } rawReturn)
        {
            return new VacationResponseDto(false, VacationPhase.Off, null, null, null, null, null, []);
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var departure = DateOnly.FromDateTime(rawDeparture.Date);
        var returnDay = DateOnly.FromDateTime(rawReturn.Date);
        var phase = departure > today
            ? VacationPhase.Planned
            : returnDay >= today ? VacationPhase.Active : VacationPhase.Ended;
        var baseResponse = new VacationResponseDto(
            true,
            phase,
            departure.ToDateTime(TimeOnly.MinValue),
            returnDay.ToDateTime(TimeOnly.MinValue),
            returnDay.DayNumber - departure.DayNumber + 1,
            departure.AddDays(-1).ToDateTime(TimeOnly.MinValue),
            null,
            []);

        if (phase == VacationPhase.Ended)
        {
            return baseResponse;
        }

        // Season factor averaged over the part of the stay ahead (an already
        // started trip is judged from today).
        var coverage = VacationSeasons.AverageCoverage(departure < today ? today : departure, returnDay);
        var waterDay = departure > today ? departure.AddDays(-1) : today;
        var plan = await plants.ListAsync(cancellationToken);

        return baseResponse with
        {
            DryingPercent = VacationSeasons.DryingPercent(coverage),
            Plan = [.. plan.Select(p => PlanItem(p, today, waterDay, returnDay, coverage))],
        };
    }

    private static VacationPlanItemDto PlanItem(
        PlantResponseDto plant,
        DateOnly today,
        DateOnly waterDay,
        DateOnly returnDay,
        double coverage)
    {
        var dueDate = plant.NextDueDate is { } next ? DateOnly.FromDateTime(next.Date) : (DateOnly?)null;

        if (plant.DueStatus == PlantDueStatus.NotScheduled || dueDate is null || plant.WateringIntervalDays is null)
        {
            return new VacationPlanItemDto(
                plant.Id, plant.NickName, plant.RoomName, VacationAction.NotScheduled,
                null, null, null, null, null, plant.DueMessage, plant.DeviceId is not null);
        }

        var dueDay = dueDate.Value;

        // Where the plant actually dries out within the stay window: overdue
        // plants need the drink anyway; upcoming ones get their remaining days
        // scaled by the season (summer pulls the due date closer, winter
        // pushes it away).
        var remaining = dueDay.DayNumber - today.DayNumber;
        var adjustedDue = remaining < 0
            ? today
            : today.AddDays((int)Math.Round(remaining * coverage, MidpointRounding.AwayFromZero));

        if (adjustedDue > returnDay)
        {
            return new VacationPlanItemDto(
                plant.Id, plant.NickName, plant.RoomName, VacationAction.NoAction,
                null, null, null, null, dueDay.ToDateTime(TimeOnly.MinValue), plant.DueMessage,
                plant.DeviceId is not null);
        }

        var coveredDays = Math.Max(
            1,
            (int)Math.Round(plant.WateringIntervalDays.Value * coverage, MidpointRounding.AwayFromZero));
        var coveredUntil = waterDay.AddDays(coveredDays);
        var action = coveredUntil >= returnDay ? VacationAction.PreWater : VacationAction.PreWaterAtRisk;

        return new VacationPlanItemDto(
            plant.Id,
            plant.NickName,
            plant.RoomName,
            action,
            waterDay.ToDateTime(TimeOnly.MinValue),
            VacationSeasons.WaterAmountMilliliters(plant.PotSizeCm, coverage),
            coveredUntil.ToDateTime(TimeOnly.MinValue),
            action == VacationAction.PreWaterAtRisk ? returnDay.DayNumber - coveredUntil.DayNumber : null,
            dueDay.ToDateTime(TimeOnly.MinValue),
            plant.DueMessage,
            plant.DeviceId is not null);
    }
}
