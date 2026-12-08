using Microsoft.EntityFrameworkCore;
using PlantCare.Api.Data;
using PlantCare.Api.Dtos;
using PlantCare.Api.Models;

namespace PlantCare.Api.Services;

public sealed record WateringCheckResult(int SentDigests, int SkippedDuplicates, int Failed, int PlantsInDigest);

public interface IWateringCheckService
{
    Task<WateringCheckResult> RunAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Daily watering check: collects due/overdue plants (skipping muted ones),
/// publishes ONE digest message through every <see cref="INotificationChannel"/>
/// — escalated to high priority when anything is overdue — and records it in
/// <see cref="NotificationDigest"/>. At most one digest per day; a failed send
/// is logged, never thrown.
/// Monthly health-checkup prompts ride the same digest: plants whose last
/// checkup answer is stale get a "checkups due" section, reminded at most
/// once per checkup period per plant (stamped on the plant). Mid-cycle
/// "top up water" prompts for highly permeable soils ride it as their own
/// section (derived schedule, see
/// <see cref="IWateringScheduleService.GetTopUpDueInfo(CareTask?, CareTask?, Plant)"/>).
/// Vacation mode overrides the nags: while the stay window is active nothing is
/// sent at all, and the day before departure one pre-trip digest lists every
/// plant that would otherwise go dry away (once per trip, stamped on the
/// settings row).
/// </summary>
public sealed partial class WateringCheckService(
    AppDbContext db,
    IPlantService plants,
    IVacationService vacations,
    IEnumerable<INotificationChannel> channels,
    QuickActionOptions quickActions,
    IAppLocalizer localizer,
    ILogger<WateringCheckService> logger) : IWateringCheckService
{
    public async Task<WateringCheckResult> RunAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(now.Date);

        var vacation = await db.VacationSettings
            .AsNoTracking()
            .Where(v => v.Enabled && v.DepartureDate != null && v.ReturnDate != null)
            .FirstOrDefaultAsync(cancellationToken);
        var departure = vacation?.DepartureDate is { } dep ? DateOnly.FromDateTime(dep.Date) : (DateOnly?)null;
        var returnDay = vacation?.ReturnDate is { } ret ? DateOnly.FromDateTime(ret.Date) : (DateOnly?)null;
        if (departure is not null && returnDay is not null
            && departure <= today && today <= returnDay)
        {
            LogVacationActive(logger, returnDay.Value);
            await LogRunAsync(new WateringCheckResult(0, 0, 0, 0), "vacation-active", cancellationToken);
            return new WateringCheckResult(0, 0, 0, 0);
        }

        // The day before leaving is the pre-trip watering round's day: one digest
        // lists every plant that would otherwise go dry during the absence.
        var preWaterReminder = departure == today.AddDays(1)
            && vacation!.PreWaterReminderSentAt is null;

        var all = await plants.ListAsync(cancellationToken);
        var notified = all
            .Where(p => p.NotifyEnabled && (p.SnoozedUntil is null || p.SnoozedUntil <= now))
            .ToList();

        var due = notified
            .Where(p => p.DueStatus is PlantDueStatus.Overdue or PlantDueStatus.DueToday)
            .ToList();

        var topUps = notified
            .Where(p => p.TopUpWateringEnabled
                && p.TopUpWateringStatus is PlantDueStatus.Overdue or PlantDueStatus.DueToday)
            .ToList();

        var checkupCandidateIds = notified.Where(p => p.CheckupDue).Select(p => p.Id).ToList();
        var reminderDates = await db.Plants
            .Where(p => checkupCandidateIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.CheckupReminderSentAt, cancellationToken);
        var checkups = checkupCandidateIds
            .Where(id => HealthPolicy.IsReminderStale(reminderDates[id], now))
            .Select(id => all.First(p => p.Id == id))
            .ToList();

        if (due.Count == 0 && topUps.Count == 0 && checkups.Count == 0 && !preWaterReminder)
        {
            await LogRunAsync(new WateringCheckResult(0, 0, 0, 0), "nothing-due", cancellationToken);
            return new WateringCheckResult(0, 0, 0, 0);
        }

        var startOfTodayUtc = now.Date;
        if (await db.NotificationDigests.AnyAsync(d => d.SentAt >= startOfTodayUtc, cancellationToken))
        {
            logger.LogInformation("Watering check skipped: digest already sent today.");
            await LogRunAsync(new WateringCheckResult(0, 1, 0, due.Count), "already-sent-today", cancellationToken);
            return new WateringCheckResult(0, 1, 0, due.Count);
        }

        if (preWaterReminder)
        {
            var plan = await vacations.GetAsync(cancellationToken);
            var notifiedIds = notified.Select(p => p.Id).ToHashSet();
            var items = plan.Plan
                .Where(i => notifiedIds.Contains(i.PlantId)
                    && i.Action is VacationAction.PreWater or VacationAction.PreWaterAtRisk)
                .ToList();
            if (items.Count > 0)
            {
                return await SendPreTripDigestAsync(items, cancellationToken);
            }
            if (due.Count == 0 && topUps.Count == 0 && checkups.Count == 0)
            {
                await LogRunAsync(new WateringCheckResult(0, 0, 0, 0), "nothing-due", cancellationToken);
                return new WateringCheckResult(0, 0, 0, 0);
            }
        }

        var overdueCount = due.Count(p => p.DueStatus == PlantDueStatus.Overdue);
        var priority = overdueCount > 0 ? 5 : 3;
        var title = due.Count > 0
            ? localizer.Tp("digest.title", due.Count)
            : topUps.Count > 0
                ? localizer.Tp("digest.topups.title", topUps.Count)
                : localizer.Tp("digest.checkups.title", checkups.Count);
        if (overdueCount > 0)
        {
            title += localizer.Tp("digest.overdue", overdueCount);
        }

        var message = string.Join("\n", due.Select(p =>
            $"• {p.NickName}{(p.RoomName is null ? "" : $" ({p.RoomName})")} — {p.DueMessage}"
            + (p.ProfileToxicToPets ? localizer.T("digest.toxicPets") : "")
            + (p.ProfileToxicToChildren ? localizer.T("digest.toxicChildren") : "")));

        if (topUps.Count > 0)
        {
            if (message.Length > 0)
            {
                message += "\n\n";
            }
            message += localizer.Tf("digest.topups.header", topUps.Count) + "\n"
                + string.Join("\n", topUps.Select(p =>
                    $"• {p.NickName}{(p.RoomName is null ? "" : $" ({p.RoomName})")}"));
        }

        if (checkups.Count > 0)
        {
            if (message.Length > 0)
            {
                message += "\n\n";
            }
            message += localizer.Tf("digest.checkups.header", checkups.Count) + "\n"
                + string.Join("\n", checkups.Select(p =>
                    $"• {p.NickName}{(p.RoomName is null ? "" : $" ({p.RoomName})")}"));
        }

        string? clickUrl = string.IsNullOrWhiteSpace(quickActions.PublicBaseUrl)
            ? null
            : quickActions.PublicBaseUrl.TrimEnd('/');
        string? buttonUrl = quickActions.Enabled && due.Count == 1
            ? quickActions.QuickWaterUrl(due[0].Id)
            : null;

        var digest = new NotificationMessage(
            title,
            message,
            priority,
            clickUrl,
            buttonUrl,
            localizer.T("digest.button"));
        var delivered = false;
        foreach (var channel in channels)
        {
            try
            {
                await channel.SendAsync(digest, cancellationToken);
                delivered = true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogChannelFailed(logger, ex, channel.Name);
            }
        }

        if (!delivered)
        {
            var failure = new WateringCheckResult(0, 0, Math.Max(1, channels.Count()), due.Count);
            await LogRunAsync(failure, "delivery-failed", cancellationToken);
            return failure;
        }

        db.NotificationDigests.Add(new NotificationDigest
        {
            SentAt = now,
            PlantCount = due.Count,
            OverdueCount = overdueCount,
            Priority = priority,
        });

        // Stamps are written only after a delivery, so a total failure retries next run.
        if (checkups.Count > 0)
        {
            var checkupIds = checkups.Select(c => c.Id).ToList();
            var checkupEntities = await db.Plants
                .Where(p => checkupIds.Contains(p.Id))
                .ToListAsync(cancellationToken);
            foreach (var entity in checkupEntities)
            {
                entity.CheckupReminderSentAt = now;
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        LogDigestSent(logger, due.Count, priority, checkups.Count);
        await LogRunAsync(new WateringCheckResult(1, 0, 0, due.Count), "digest-sent", cancellationToken);
        return new WateringCheckResult(1, 0, 0, due.Count);
    }

    private async Task<WateringCheckResult> SendPreTripDigestAsync(
        IReadOnlyList<VacationPlanItemDto> items,
        CancellationToken cancellationToken)
    {
        var title = localizer.Tp("digest.vacation.title", items.Count);
        var message = string.Join("\n", items.Select(i =>
        {
            var amount = i.AmountMilliliters is { } ml
                ? localizer.Tf("digest.vacation.amount", ml)
                : localizer.T("digest.vacation.deep");
            var aid = i.PassiveWateringMethod is { } method
                ? " " + localizer.Tf("digest.vacation.aid", localizer.T($"digest.vacation.method.{method}"))
                : "";
            return $"• {i.NickName}{(i.RoomName is null ? "" : $" ({i.RoomName})")} — {amount}{aid}"
                + (i.Action == VacationAction.PreWaterAtRisk ? localizer.T("digest.vacation.risk") : "");
        }));

        var clickUrl = string.IsNullOrWhiteSpace(quickActions.PublicBaseUrl)
            ? null
            : quickActions.PublicBaseUrl.TrimEnd('/');
        var digest = new NotificationMessage(title, message, 3, clickUrl, null, null);

        var delivered = false;
        foreach (var channel in channels)
        {
            try
            {
                await channel.SendAsync(digest, cancellationToken);
                delivered = true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogChannelFailed(logger, ex, channel.Name);
            }
        }

        if (!delivered)
        {
            var failure = new WateringCheckResult(0, 0, Math.Max(1, channels.Count()), items.Count);
            await LogRunAsync(failure, "delivery-failed", cancellationToken);
            return failure;
        }

        db.NotificationDigests.Add(new NotificationDigest
        {
            SentAt = DateTime.UtcNow,
            PlantCount = items.Count,
            OverdueCount = 0,
            Priority = 3,
        });
        await vacations.MarkReminderSentAsync(cancellationToken);

        LogPreTripDigestSent(logger, items.Count);
        await LogRunAsync(new WateringCheckResult(1, 0, 0, items.Count), "vacation-pretrip-sent", cancellationToken);
        return new WateringCheckResult(1, 0, 0, items.Count);
    }

    private async Task LogRunAsync(WateringCheckResult result, string outcome, CancellationToken cancellationToken)
    {
        db.JobRuns.Add(new JobRunLog
        {
            RanAt = DateTime.UtcNow,
            SentDigests = result.SentDigests,
            SkippedDuplicates = result.SkippedDuplicates,
            Failed = result.Failed,
            Outcome = outcome,
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Notification channel {Channel} failed to deliver the watering digest.")]
    private static partial void LogChannelFailed(ILogger logger, Exception exception, string channel);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Watering digest sent for {PlantCount} plant(s) at priority {Priority} "
            + "({CheckupCount} checkup reminder(s)).")]
    private static partial void LogDigestSent(ILogger logger, int plantCount, int priority, int checkupCount);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Watering check skipped: vacation mode is active until {ReturnDay}.")]
    private static partial void LogVacationActive(ILogger logger, DateOnly returnDay);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Pre-trip watering digest sent for {PlantCount} plant(s).")]
    private static partial void LogPreTripDigestSent(ILogger logger, int plantCount);
}
