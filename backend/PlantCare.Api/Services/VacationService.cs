using System.Text.Json;
using System.Text.Json.Serialization;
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
/// Vacation mode: a single stored away-trip (enabled + departure/return dates
/// + per-plant passive watering aids) and the pre-departure watering plan
/// derived from it. The shift itself lives in <see cref="WateringScheduleService"/>
/// (due dates inside the window are floored to the day after the return); the
/// plan is computed against the *unshifted* schedule — it answers which plants
/// would go dry during the stay and need a deep drink the day before leaving,
/// how much, and whether the plant survives until home — driven by the species'
/// dry tolerance (<see cref="DryTolerances"/>, estimated from the interval when
/// unset) plus any watering aid the user left (<see cref="PassiveWaterings"/>),
/// all scaled by the stay-window season factor (<see cref="VacationSeasons"/>).
/// </summary>
public sealed class VacationService(
    AppDbContext db,
    IWateringScheduleService schedule,
    IVacationWindows windows,
    FeatureFlags features) : IVacationService
{
    private static readonly JsonSerializerOptions AidSerializerOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly PassiveWateringOptionDto[] PassiveOptions =
        [.. PassiveWaterings.All.Select(o => new PassiveWateringOptionDto(o.Method, o.DefaultDays))];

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
            if (dto.PassiveWatering is not null)
            {
                settings.PassiveWateringJson = await SerializeAidsAsync(dto.PassiveWatering, cancellationToken);
            }
            await db.SaveChangesAsync(cancellationToken);
            windows.Invalidate();
            return new VacationWriteResult(
                VacationWriteStatus.Success, await BuildAsync(settings, cancellationToken));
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

        if (dto.PassiveWatering is not null)
        {
            settings.PassiveWateringJson = await SerializeAidsAsync(dto.PassiveWatering, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        windows.Invalidate();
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

    private async Task<string?> SerializeAidsAsync(
        IReadOnlyList<PassiveWateringChoiceDto> choices,
        CancellationToken cancellationToken)
    {
        var knownPlantIds = await db.Plants
            .AsNoTracking()
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);
        var known = knownPlantIds.ToHashSet();

        var normalized = choices
            .Where(c => known.Contains(c.PlantId))
            .GroupBy(c => c.PlantId)
            .Select(g => g.Last())
            .OrderBy(c => c.PlantId)
            .Select(c => new PassiveWateringChoiceDto
            {
                PlantId = c.PlantId,
                Method = c.Method,
                Days = c.Days is { } days ? Math.Clamp(days, 1, PassiveWaterings.MaxDays) : null,
            })
            .ToList();

        return normalized.Count == 0 ? null : JsonSerializer.Serialize(normalized, AidSerializerOptions);
    }

    private static IReadOnlyDictionary<int, PassiveWateringChoiceDto> ParseAids(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new Dictionary<int, PassiveWateringChoiceDto>();
        }

        try
        {
            var list = JsonSerializer.Deserialize<List<PassiveWateringChoiceDto>>(json, AidSerializerOptions);
            if (list is null)
            {
                return new Dictionary<int, PassiveWateringChoiceDto>();
            }

            return list
                .Where(c => c.PlantId > 0)
                .GroupBy(c => c.PlantId)
                .ToDictionary(g => g.Key, g => g.Last());
        }
        catch (JsonException)
        {
            // A corrupt settings blob must never break the plan — treat it as "no aids".
            return new Dictionary<int, PassiveWateringChoiceDto>();
        }
    }

    private async Task<VacationResponseDto> BuildAsync(
        VacationSettings? settings,
        CancellationToken cancellationToken)
    {
        if (settings is not { Enabled: true }
            || settings.DepartureDate is not { } rawDeparture
            || settings.ReturnDate is not { } rawReturn)
        {
            return new VacationResponseDto(
                false, VacationPhase.Off, null, null, null, null, null, [], PassiveOptions, []);
        }

        var aids = ParseAids(settings.PassiveWateringJson);
        List<PassiveWateringChoiceDto> storedAids = [.. aids.Values.OrderBy(a => a.PlantId)];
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
            [],
            PassiveOptions,
            storedAids);

        if (phase == VacationPhase.Ended)
        {
            return baseResponse;
        }

        // Season factor averaged over the part of the stay ahead (an already
        // started trip is judged from today).
        var coverage = VacationSeasons.AverageCoverage(departure < today ? today : departure, returnDay);
        var waterDay = departure > today ? departure.AddDays(-1) : today;
        var planned = await db.Plants
            .AsNoTracking()
            .Include(p => p.PlantProfile)
            .Include(p => p.Room)
            .Include(p => p.CareTasks)
            .OrderBy(p => p.NickName)
            .ToListAsync(cancellationToken);

        return baseResponse with
        {
            DryingPercent = VacationSeasons.DryingPercent(coverage),
            Plan = [.. planned.Select(p => PlanItem(p, today, waterDay, returnDay, coverage, aids))],
        };
    }

    private VacationPlanItemDto PlanItem(
        Plant plant,
        DateOnly today,
        DateOnly waterDay,
        DateOnly returnDay,
        double coverage,
        IReadOnlyDictionary<int, PassiveWateringChoiceDto> aids)
    {
        // The plan is built on the *unshifted* schedule: what the plant would
        // need if nobody waters it while away. The shifted due dates the rest of
        // the app shows come from the same service with applyVacation: true.
        var watering = plant.CareTasks.FirstOrDefault(t => t.Type == CareTaskType.Watering);
        var due = schedule.GetDueInfo(watering, plant, today, applyVacation: false);
        var hasDevice = features.DevicesEnabled && plant.DeviceId is not null;

        if (due.Status == PlantDueStatus.NotScheduled || due.NextDueDate is not { } dueDate)
        {
            return new VacationPlanItemDto(
                plant.Id, plant.NickName, plant.Room?.Name, VacationAction.NotScheduled,
                null, null, null, null, null, due.Message, hasDevice, null, null, null, false);
        }

        var aid = aids.GetValueOrDefault(plant.Id);
        int? aidDays = aid is null ? null : PassiveWaterings.Reach(aid.Method, aid.Days);
        var toleranceDays = plant.PlantProfile?.DryToleranceDays
            ?? DryTolerances.EstimatedDays(due.IntervalDays ?? 0);
        var toleranceEstimated = plant.PlantProfile?.DryToleranceDays is null;

        // Where the plant actually dries out within the stay window: overdue
        // plants need the drink anyway; upcoming ones get their remaining days
        // scaled by the season (summer pulls the due date closer, winter
        // pushes it away).
        var remaining = dueDate.DayNumber - today.DayNumber;
        var adjustedDue = remaining < 0
            ? today
            : today.AddDays((int)Math.Round(remaining * coverage, MidpointRounding.AwayFromZero));

        if (adjustedDue > returnDay)
        {
            return new VacationPlanItemDto(
                plant.Id, plant.NickName, plant.Room?.Name, VacationAction.NoAction,
                null, null, null, null, dueDate.ToDateTime(TimeOnly.MinValue), due.Message,
                hasDevice, aid?.Method, aidDays, toleranceDays, toleranceEstimated);
        }

        // Survival after the pre-trip drink: the species' dry tolerance, plus the
        // reach of the watering aid if one was assigned — both shrunk or grown by
        // the season (heat consumes an aid's reservoir faster too).
        var coveredDays = Math.Max(
            1,
            (int)Math.Round(toleranceDays * coverage, MidpointRounding.AwayFromZero));
        if (aidDays is { } days)
        {
            coveredDays += Math.Max(1, (int)Math.Round(days * coverage, MidpointRounding.AwayFromZero));
        }

        var coveredUntil = waterDay.AddDays(coveredDays);
        var action = coveredUntil >= returnDay ? VacationAction.PreWater : VacationAction.PreWaterAtRisk;

        return new VacationPlanItemDto(
            plant.Id,
            plant.NickName,
            plant.Room?.Name,
            action,
            waterDay.ToDateTime(TimeOnly.MinValue),
            VacationSeasons.WaterAmountMilliliters(plant.PotSizeCm, coverage),
            coveredUntil.ToDateTime(TimeOnly.MinValue),
            action == VacationAction.PreWaterAtRisk ? returnDay.DayNumber - coveredUntil.DayNumber : null,
            dueDate.ToDateTime(TimeOnly.MinValue),
            due.Message,
            hasDevice,
            aid?.Method,
            aidDays,
            toleranceDays,
            toleranceEstimated);
    }
}
