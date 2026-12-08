using PlantCare.Api.Dtos;
using PlantCare.Api.Models;
using PlantCare.Api.Services;
using Xunit;

namespace PlantCare.Api.Tests;

public class WateringScheduleServiceTests
{
    private readonly WateringScheduleService _service = new(new AppLocalizer("en"));

    private static readonly DateOnly Today = new(2026, 3, 15);

    private static readonly DateOnly WinterDay = new(2026, 1, 15);

    private static Plant Plant(
        int? intervalDays = null,
        DateTime? lastDoneAt = null,
        PlantProfile? profile = null,
        SoilType? soilType = null,
        DateTime? soilWetUntil = null,
        HealthStatus? health = null,
        DateTime? lastCheckupAt = null)
    {
        var plant = new Plant
        {
            NickName = "Rex",
            AcquiredDate = new DateTime(2026, 1, 1),
            PlantProfile = profile,
            SoilType = soilType,
            SoilWetUntil = soilWetUntil,
            HealthStatus = health,
            LastCheckupAt = lastCheckupAt,
        };
        plant.CareTasks.Add(new CareTask
        {
            Type = CareTaskType.Watering,
            IntervalDays = intervalDays,
            LastDoneAt = lastDoneAt,
        });
        return plant;
    }

    private static CareTask Watering(Plant plant)
        => plant.CareTasks.First(t => t.Type == CareTaskType.Watering);

    [Fact]
    public void NoInterval_ReturnsNotScheduled()
    {
        var plant = Plant();

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(PlantDueStatus.NotScheduled, due.Status);
        Assert.Null(due.IntervalDays);
        Assert.Null(due.DaysUntilDue);
    }

    [Fact]
    public void DueToday_ZeroDays()
    {
        var plant = Plant(intervalDays: 7, lastDoneAt: new DateTime(2026, 3, 8));

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(PlantDueStatus.DueToday, due.Status);
        Assert.Equal(0, due.DaysUntilDue);
        Assert.Equal("Due today", due.Message);
    }

    [Fact]
    public void Overdue_NegativeDays()
    {
        var plant = Plant(intervalDays: 7, lastDoneAt: new DateTime(2026, 3, 3));

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(PlantDueStatus.Overdue, due.Status);
        Assert.Equal(-5, due.DaysUntilDue);
        Assert.Equal("5 days overdue", due.Message);
    }

    [Fact]
    public void DueTomorrow_SingularDay()
    {
        var plant = Plant(intervalDays: 7, lastDoneAt: new DateTime(2026, 3, 9));

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(PlantDueStatus.Upcoming, due.Status);
        Assert.Equal(1, due.DaysUntilDue);
        Assert.Equal("Due tomorrow", due.Message);
    }

    [Fact]
    public void NeverDone_FallsBackToAcquiredDate()
    {
        var plant = Plant(intervalDays: 7);
        plant.AcquiredDate = new DateTime(2026, 3, 8);

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(PlantDueStatus.DueToday, due.Status);
        Assert.Equal(0, due.DaysUntilDue);
    }

    [Fact]
    public void AfterMarkingDone_DueStatusResets()
    {
        var plant = Plant(intervalDays: 7, lastDoneAt: new DateTime(2026, 3, 3));

        Assert.Equal(PlantDueStatus.Overdue, _service.GetDueInfo(Watering(plant), plant, Today).Status);

        Watering(plant).LastDoneAt = Today.ToDateTime(TimeOnly.MinValue);

        var due = _service.GetDueInfo(Watering(plant), plant, Today);
        Assert.Equal(PlantDueStatus.Upcoming, due.Status);
        Assert.Equal(7, due.DaysUntilDue);
    }

    [Fact]
    public void Summer_KeepsIntervalAsIs()
    {
        var plant = Plant(intervalDays: 7, lastDoneAt: new DateTime(2026, 1, 10));
        Watering(plant).ReduceInWinter = true;

        var due = _service.GetDueInfo(Watering(plant), plant, new DateOnly(2026, 6, 15));

        Assert.Equal(7, due.IntervalDays);
        Assert.True(due.DaysUntilDue < 0);
    }

    [Fact]
    public void Winter_DoublesIntervalWhenReductionEnabled()
    {
        var plant = Plant(intervalDays: 7, lastDoneAt: new DateTime(2026, 1, 10));
        Watering(plant).ReduceInWinter = true;

        var due = _service.GetDueInfo(Watering(plant), plant, WinterDay);

        Assert.Equal(14, due.IntervalDays);
        Assert.Equal(9, due.DaysUntilDue);
    }

    [Fact]
    public void Winter_UsesProfileDefaultReductionWhenTaskDoesNotSetIt()
    {
        var profile = new PlantProfile
        {
            CommonName = "Snake Plant",
            DefaultWateringIntervalDays = 10,
            DefaultReduceInWinter = true,
            HumidityNotes = "",
            CareTips = "",
        };
        var plant = Plant(lastDoneAt: new DateTime(2026, 1, 10), profile: profile);

        var due = _service.GetDueInfo(Watering(plant), plant, WinterDay);

        Assert.Equal(20, due.IntervalDays);
    }

    [Fact]
    public void Winter_NoReductionFlag_KeepsInterval()
    {
        var plant = Plant(intervalDays: 7, lastDoneAt: new DateTime(2026, 1, 10));

        var due = _service.GetDueInfo(Watering(plant), plant, WinterDay);

        Assert.Equal(7, due.IntervalDays);
        Assert.Equal(2, due.DaysUntilDue);
    }

    [Fact]
    public void TaskIntervalOverridesProfileDefault()
    {
        var profile = new PlantProfile
        {
            CommonName = "Monstera",
            DefaultWateringIntervalDays = 7,
            HumidityNotes = "",
            CareTips = ""
        };
        var plant = Plant(intervalDays: 14, lastDoneAt: new DateTime(2026, 3, 5), profile: profile);

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(14, due.IntervalDays);
        Assert.Equal(4, due.DaysUntilDue);
    }

    [Fact]
    public void FallsBackToProfileDefaultWhenTaskHasNoInterval()
    {
        var profile = new PlantProfile
        {
            CommonName = "Snake Plant",
            DefaultWateringIntervalDays = 14,
            HumidityNotes = "",
            CareTips = ""
        };
        var plant = Plant(intervalDays: null, lastDoneAt: new DateTime(2026, 3, 11), profile: profile);

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(14, due.IntervalDays);
        Assert.Equal(10, due.DaysUntilDue);
    }

    [Fact]
    public void AllPurposeSoil_KeepsBaseInterval()
    {
        var plant = Plant(intervalDays: 10, lastDoneAt: new DateTime(2026, 3, 10), soilType: SoilType.AllPurpose);

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(10, due.IntervalDays);
        Assert.Equal(5, due.DaysUntilDue);
    }

    [Fact]
    public void NoSoilType_KeepsBaseInterval()
    {
        var plant = Plant(intervalDays: 10, lastDoneAt: new DateTime(2026, 3, 5), soilType: null);

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(10, due.IntervalDays);
    }

    [Theory]
    // Fast-draining mixes keep the base interval; their extra water comes from
    // the mid-cycle top-up (feature/soil-type-schedule follow-up "top up water").
    [InlineData(SoilType.ChunkyBark, 10, 10)]
    [InlineData(SoilType.CactusMix, 10, 10)]
    [InlineData(SoilType.PeatCoco, 10, 12)]
    [InlineData(SoilType.SemiHydro, 10, 13)]
    [InlineData(SoilType.SelfWatering, 10, 15)]
    public void SoilType_ScalesWateringInterval(SoilType soil, int baseInterval, int expected)
    {
        var plant = Plant(intervalDays: baseInterval, lastDoneAt: new DateTime(2026, 3, 5), soilType: soil);

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(expected, due.IntervalDays);
    }

    [Fact]
    public void FastDrainingSoil_KeepsWateringInterval_UnchangedByPermeability()
    {
        // The permeability no longer shortens the cycle (top-ups cover it instead):
        // the 3-7 watering on a 10-day schedule is not due yet on 3-15.
        var plant = Plant(intervalDays: 10, lastDoneAt: new DateTime(2026, 3, 7), soilType: SoilType.CactusMix);

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(PlantDueStatus.Upcoming, due.Status);
        Assert.Equal(2, due.DaysUntilDue);
    }

    [Fact]
    public void SoilType_ScalesProfileDefaultIntervalWhenNoCustom()
    {
        var profile = new PlantProfile
        {
            CommonName = "Monstera",
            DefaultWateringIntervalDays = 10,
            HumidityNotes = "",
            CareTips = ""
        };
        var plant = Plant(
            intervalDays: null,
            lastDoneAt: new DateTime(2026, 3, 5),
            profile: profile,
            soilType: SoilType.SemiHydro);

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(13, due.IntervalDays);
    }

    [Fact]
    public void SoilType_ComposesWithWinterDoubling()
    {
        // Base 10 → SemiHydro 13 → winter doubling 26.
        var plant = Plant(intervalDays: 10, lastDoneAt: new DateTime(2026, 1, 10), soilType: SoilType.SemiHydro);
        Watering(plant).ReduceInWinter = true;

        var due = _service.GetDueInfo(Watering(plant), plant, WinterDay);

        Assert.Equal(26, due.IntervalDays);
    }

    [Fact]
    public void SoilType_DoesNotAffectFertilizingInterval()
    {
        var plant = Plant(soilType: SoilType.SelfWatering);
        plant.CareTasks.Clear();
        plant.CareTasks.Add(new CareTask
        {
            Type = CareTaskType.Fertilizing,
            IntervalDays = 30,
            LastDoneAt = new DateTime(2026, 3, 5),
        });

        var due = _service.GetDueInfo(plant.CareTasks.Single(), plant, Today);

        Assert.Equal(30, due.IntervalDays);
        Assert.Equal(20, due.DaysUntilDue);
    }

    [Fact]
    public void SoilWet_DeferralPushesOverdueWateringOutToRecheckDay()
    {
        // Overdue by 5 days, but "soil wet until 3-18" -> due on 3-18 (3 days out).
        var plant = Plant(
            intervalDays: 7,
            lastDoneAt: new DateTime(2026, 3, 3),
            soilWetUntil: new DateTime(2026, 3, 18));

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(PlantDueStatus.Upcoming, due.Status);
        Assert.Equal(3, due.DaysUntilDue);
        Assert.Equal(new DateOnly(2026, 3, 18), due.NextDueDate);
    }

    [Fact]
    public void SoilWet_RecheckDayToday_ResurfacesAsDueToday()
    {
        // Natural due was 3-10; the wet flag held it until 3-15. The recheck day
        // itself is the due day: "due today", not overdue off the old anchor.
        var plant = Plant(
            intervalDays: 7,
            lastDoneAt: new DateTime(2026, 3, 3),
            soilWetUntil: new DateTime(2026, 3, 15));

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(PlantDueStatus.DueToday, due.Status);
        Assert.Equal(0, due.DaysUntilDue);
        Assert.Equal(new DateOnly(2026, 3, 15), due.NextDueDate);
    }

    [Fact]
    public void SoilWet_ExpiredDeferral_CountsOverdueFromRecheckDay()
    {
        // Deferred until 3-12 though the natural due was 3-08: after the deferral
        // lapses the overdue count runs from the recheck day, never from the
        // schedule the deferral postponed.
        var plant = Plant(
            intervalDays: 5,
            lastDoneAt: new DateTime(2026, 3, 3),
            soilWetUntil: new DateTime(2026, 3, 12));

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(PlantDueStatus.Overdue, due.Status);
        Assert.Equal(-3, due.DaysUntilDue);
        Assert.Equal(new DateOnly(2026, 3, 12), due.NextDueDate);
    }

    [Fact]
    public void SoilWet_ExpiredDeferral_KeepsOverdueStatus()
    {
        var plant = Plant(
            intervalDays: 7,
            lastDoneAt: new DateTime(2026, 3, 3),
            soilWetUntil: new DateTime(2026, 3, 10));

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(PlantDueStatus.Overdue, due.Status);
        Assert.Equal(-5, due.DaysUntilDue);
    }

    [Fact]
    public void SoilWet_EarlierThanNaturalDue_DoesNotBringItForward()
    {
        // Natural next due is 3-20; a wet flag for 3-17 must not move the due date earlier.
        var plant = Plant(
            intervalDays: 7,
            lastDoneAt: new DateTime(2026, 3, 13),
            soilWetUntil: new DateTime(2026, 3, 17));

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(new DateOnly(2026, 3, 20), due.NextDueDate);
        Assert.Equal(5, due.DaysUntilDue);
    }

    [Fact]
    public void SoilWet_DoesNotAffectFertilizing()
    {
        var plant = Plant(soilWetUntil: new DateTime(2026, 3, 25));
        plant.CareTasks.Clear();
        plant.CareTasks.Add(new CareTask
        {
            Type = CareTaskType.Fertilizing,
            IntervalDays = 30,
            LastDoneAt = new DateTime(2026, 3, 1),
        });

        var due = _service.GetDueInfo(plant.CareTasks.Single(), plant, Today);

        // Natural due 3-31 is already past the 3-25 wet flag and stays put.
        Assert.Equal(new DateOnly(2026, 3, 31), due.NextDueDate);
    }

    [Fact]
    public void SoilWet_AppliesAfterSoilTypeAdjustment()
    {
        // 10-day base, semi-hydro x1.3 -> 13 -> natural due 3-18; wet flag for 3-22 pushes out to 3-22.
        var plant = Plant(
            intervalDays: 10,
            lastDoneAt: new DateTime(2026, 3, 5),
            soilType: SoilType.SemiHydro,
            soilWetUntil: new DateTime(2026, 3, 22));

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(13, due.IntervalDays);
        Assert.Equal(new DateOnly(2026, 3, 22), due.NextDueDate);
        Assert.Equal(7, due.DaysUntilDue);
    }

    [Theory]
    [InlineData(HealthStatus.Sick, 10, 15)]
    [InlineData(HealthStatus.Bad, 10, 13)]
    [InlineData(HealthStatus.Good, 10, 10)]
    [InlineData(HealthStatus.Excellent, 10, 8)]
    public void HealthStatus_ScalesWateringInterval(HealthStatus status, int baseInterval, int expected)
    {
        var plant = Plant(
            intervalDays: baseInterval,
            lastDoneAt: new DateTime(2026, 3, 5),
            health: status,
            lastCheckupAt: new DateTime(2026, 3, 10));

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(expected, due.IntervalDays);
    }

    [Fact]
    public void Health_ComposesWithSoilFactor()
    {
        // Base 10 -> semi-hydro 13 -> sick x1.5 -> 19.5 -> 20 (away from zero).
        var plant = Plant(
            intervalDays: 10,
            lastDoneAt: new DateTime(2026, 3, 5),
            soilType: SoilType.SemiHydro,
            health: HealthStatus.Sick,
            lastCheckupAt: new DateTime(2026, 3, 10));

        var due = _service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(20, due.IntervalDays);
    }

    [Fact]
    public void Health_ComposesWithWinterDoubling()
    {
        // Base 10 -> excellent 8 -> winter doubling 16.
        var plant = Plant(
            intervalDays: 10,
            lastDoneAt: new DateTime(2026, 1, 10),
            health: HealthStatus.Excellent,
            lastCheckupAt: new DateTime(2026, 1, 5));
        Watering(plant).ReduceInWinter = true;

        var due = _service.GetDueInfo(Watering(plant), plant, WinterDay);

        Assert.Equal(16, due.IntervalDays);
    }

    [Fact]
    public void Fertilizing_Excellent_ReducesInterval()
    {
        var plant = Plant(health: HealthStatus.Excellent, lastCheckupAt: new DateTime(2026, 3, 10));
        plant.CareTasks.Clear();
        plant.CareTasks.Add(new CareTask
        {
            Type = CareTaskType.Fertilizing,
            IntervalDays = 30,
            LastDoneAt = new DateTime(2026, 3, 5),
        });

        var due = _service.GetDueInfo(plant.CareTasks.Single(), plant, Today);

        Assert.Equal(24, due.IntervalDays);
    }

    [Fact]
    public void Fertilizing_Sick_PausedUntilNextCheckupDay()
    {
        // Would be overdue since 3-03; the sick answer holds it until the next checkup (3-31).
        var plant = Plant(health: HealthStatus.Sick, lastCheckupAt: new DateTime(2026, 3, 1));
        plant.CareTasks.Clear();
        plant.CareTasks.Add(new CareTask
        {
            Type = CareTaskType.Fertilizing,
            IntervalDays = 30,
            LastDoneAt = new DateTime(2026, 2, 1),
        });

        var due = _service.GetDueInfo(plant.CareTasks.Single(), plant, Today);

        Assert.Equal(PlantDueStatus.Upcoming, due.Status);
        Assert.Equal(new DateOnly(2026, 3, 31), due.NextDueDate);
        Assert.Equal(16, due.DaysUntilDue);
    }

    [Fact]
    public void Fertilizing_PauseClamp_NeverBringsDueDateEarlier()
    {
        // Natural due 4-04 is past the resume day 3-31; the pause must not accelerate it.
        var plant = Plant(health: HealthStatus.Bad, lastCheckupAt: new DateTime(2026, 3, 1));
        plant.CareTasks.Clear();
        plant.CareTasks.Add(new CareTask
        {
            Type = CareTaskType.Fertilizing,
            IntervalDays = 30,
            LastDoneAt = new DateTime(2026, 3, 5),
        });

        var due = _service.GetDueInfo(plant.CareTasks.Single(), plant, Today);

        Assert.Equal(new DateOnly(2026, 4, 4), due.NextDueDate);
    }

    [Fact]
    public void Repotting_IsNotHealthAdjusted()
    {
        var plant = Plant(health: HealthStatus.Sick, lastCheckupAt: new DateTime(2026, 3, 1));
        plant.CareTasks.Clear();
        plant.CareTasks.Add(new CareTask
        {
            Type = CareTaskType.Repotting,
            IntervalDays = 365,
            LastDoneAt = new DateTime(2025, 1, 1),
        });

        var due = _service.GetDueInfo(plant.CareTasks.Single(), plant, Today);

        Assert.Equal(365, due.IntervalDays);
        Assert.Equal(PlantDueStatus.Overdue, due.Status);
    }

    private static CareTask? TopUp(Plant plant)
        => plant.CareTasks.FirstOrDefault(t => t.Type == CareTaskType.TopUpWatering);

    [Fact]
    public void TopUp_HalfwayThroughTheWateringCycle()
    {
        // 10-day watering due 3-22; watered 3-12 -> top-up due 3-17 (half of 10).
        var plant = Plant(intervalDays: 10, lastDoneAt: new DateTime(2026, 3, 12));
        plant.CareTasks.Add(new CareTask { Type = CareTaskType.TopUpWatering });

        var due = _service.GetTopUpDueInfo(Watering(plant), TopUp(plant), plant, Today);

        Assert.True(due.Enabled);
        Assert.Equal(new DateOnly(2026, 3, 17), due.NextDueDate);
        Assert.Equal(2, due.DaysUntilDue);
        Assert.Equal(PlantDueStatus.Upcoming, due.Status);
    }

    [Theory]
    [InlineData(SoilType.ChunkyBark, 10)]
    [InlineData(SoilType.CactusMix, 10)]
    [InlineData(SoilType.AllPurpose, 10)]
    public void TopUp_UsesTheUnadjustedBaseCycle_NotTheSoilFactor(SoilType soil, int baseInterval)
    {
        // Watering in permeable soil is due sooner, but the top-up keeps the full
        // (unadjusted) interval — its whole point is to replace a shorter interval.
        var plant = Plant(intervalDays: baseInterval, lastDoneAt: new DateTime(2026, 3, 12), soilType: soil);
        plant.CareTasks.Add(new CareTask { Type = CareTaskType.TopUpWatering });

        var due = _service.GetTopUpDueInfo(Watering(plant), TopUp(plant), plant, Today);

        Assert.Equal(new DateOnly(2026, 3, 17), due.NextDueDate);
    }

    [Fact]
    public void TopUp_ManualIntervalOverridesTheHalfCycle()
    {
        var plant = Plant(intervalDays: 10, lastDoneAt: new DateTime(2026, 3, 10));
        plant.CareTasks.Add(new CareTask { Type = CareTaskType.TopUpWatering, IntervalDays = 3 });

        var due = _service.GetTopUpDueInfo(Watering(plant), TopUp(plant), plant, Today);

        Assert.Equal(new DateOnly(2026, 3, 13), due.NextDueDate);
    }

    [Fact]
    public void TopUp_CycleAlreadyTaken_AbsorbedUntilNextWatering()
    {
        // Watered 3-12 (10-day cycle), top-up done 3-17 -> next top-up would be 3-22,
        // the watering day itself: absorbed until the watering re-anchors the cycle.
        var plant = Plant(intervalDays: 10, lastDoneAt: new DateTime(2026, 3, 12));
        plant.CareTasks.Add(new CareTask { Type = CareTaskType.TopUpWatering, LastDoneAt = new DateTime(2026, 3, 17) });

        var due = _service.GetTopUpDueInfo(Watering(plant), TopUp(plant), plant, Today);

        Assert.Equal(PlantDueStatus.NotScheduled, due.Status);
    }

    [Fact]
    public void TopUp_WithoutWateringTask_IsNotScheduled()
    {
        var plant = Plant();
        plant.CareTasks.Clear();
        plant.CareTasks.Add(new CareTask { Type = CareTaskType.TopUpWatering });

        var due = _service.GetTopUpDueInfo(null, TopUp(plant), plant, Today);

        Assert.True(due.Enabled);
        Assert.Equal(PlantDueStatus.NotScheduled, due.Status);
    }

    [Fact]
    public void TopUp_UsesAcquiredDateAnchorWhenNeverWatered()
    {
        var plant = Plant(intervalDays: 8);
        plant.AcquiredDate = new DateTime(2026, 3, 11);
        plant.CareTasks.Add(new CareTask { Type = CareTaskType.TopUpWatering });

        var due = _service.GetTopUpDueInfo(Watering(plant), TopUp(plant), plant, Today);

        Assert.Equal(new DateOnly(2026, 3, 15), due.NextDueDate);
    }

    [Fact]
    public void TopUp_GetDueInfoOnTopUpTask_ReturnsTheDerivedDate()
    {
        // The generic care-task path must report the same date as GetTopUpDueInfo.
        var plant = Plant(intervalDays: 10, lastDoneAt: new DateTime(2026, 3, 12));
        plant.CareTasks.Add(new CareTask { Type = CareTaskType.TopUpWatering });

        var viaTask = _service.GetDueInfo(TopUp(plant), plant, Today);
        var viaMethod = _service.GetTopUpDueInfo(Watering(plant), TopUp(plant), plant, Today);

        Assert.Equal(viaMethod.NextDueDate, viaTask.NextDueDate);
        Assert.Equal(viaMethod.Status, viaTask.Status);
    }

    [Fact]
    public void TopUp_FastCyclesUnderThreeDays_HaveNoRoom()
    {
        var plant = Plant(intervalDays: 1, lastDoneAt: new DateTime(2026, 3, 15));
        plant.CareTasks.Add(new CareTask { Type = CareTaskType.TopUpWatering });

        var due = _service.GetTopUpDueInfo(Watering(plant), TopUp(plant), plant, Today);

        Assert.Equal(PlantDueStatus.NotScheduled, due.Status);
    }

    [Fact]
    public void SoilTypes_OnlyFastDrainingMixesAreHighlyPermeable()
    {
        Assert.True(SoilTypes.IsHighlyPermeable(SoilType.CactusMix));
        Assert.True(SoilTypes.IsHighlyPermeable(SoilType.ChunkyBark));
        Assert.False(SoilTypes.IsHighlyPermeable(SoilType.AllPurpose));
        Assert.False(SoilTypes.IsHighlyPermeable(SoilType.PeatCoco));
        Assert.False(SoilTypes.IsHighlyPermeable(SoilType.SemiHydro));
        Assert.False(SoilTypes.IsHighlyPermeable(SoilType.SelfWatering));
        Assert.False(SoilTypes.IsHighlyPermeable(null));
    }

    private sealed class FixedVacationWindows(VacationWindow? window) : IVacationWindows
    {
        public VacationWindow? Read() => window;

        public void Invalidate()
        {
        }
    }

    private static WateringScheduleService VacationService(DateOnly departure, DateOnly returnDay)
        => new(new AppLocalizer("en"), new FixedVacationWindows(new VacationWindow(departure, returnDay)));

    [Fact]
    public void Vacation_DueMidTrip_FloorsToDayAfterReturn()
    {
        var plant = Plant(intervalDays: 10, lastDoneAt: new DateTime(2026, 3, 8));
        var service = VacationService(new DateOnly(2026, 3, 16), new DateOnly(2026, 3, 23));

        var due = service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(PlantDueStatus.Upcoming, due.Status);
        Assert.Equal(new DateOnly(2026, 3, 24), due.NextDueDate);
        Assert.Equal(9, due.DaysUntilDue);
    }

    [Fact]
    public void Vacation_DueBeforeDeparture_StaysUnshifted()
    {
        var plant = Plant(intervalDays: 10, lastDoneAt: new DateTime(2026, 3, 8));
        var service = VacationService(new DateOnly(2026, 3, 20), new DateOnly(2026, 3, 28));

        var due = service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(new DateOnly(2026, 3, 18), due.NextDueDate);
    }

    [Fact]
    public void Vacation_DueAfterReturn_StaysUnshifted()
    {
        var plant = Plant(intervalDays: 10, lastDoneAt: new DateTime(2026, 3, 8));
        var service = VacationService(new DateOnly(2026, 3, 16), new DateOnly(2026, 3, 17));

        var due = service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(new DateOnly(2026, 3, 18), due.NextDueDate);
    }

    [Fact]
    public void Vacation_OverdueBeforeDeparture_StaysOverdue()
    {
        var plant = Plant(intervalDays: 7, lastDoneAt: new DateTime(2026, 3, 3));
        var service = VacationService(new DateOnly(2026, 3, 16), new DateOnly(2026, 3, 23));

        var due = service.GetDueInfo(Watering(plant), plant, Today);

        Assert.Equal(PlantDueStatus.Overdue, due.Status);
        Assert.Equal(-5, due.DaysUntilDue);
    }

    [Fact]
    public void Vacation_PastWindow_CountsOverdueFromReturnDay()
    {
        var plant = Plant(intervalDays: 10, lastDoneAt: new DateTime(2026, 2, 18));
        var service = VacationService(new DateOnly(2026, 2, 23), new DateOnly(2026, 3, 2));

        var due = service.GetDueInfo(Watering(plant), plant, Today);

        // Base due 2026-03-04 is inside the trip — overdue counts from the
        // first day back (03-03), never from the pre-vacation schedule.
        Assert.Equal(PlantDueStatus.Overdue, due.Status);
        Assert.Equal(new DateOnly(2026, 3, 3), due.NextDueDate);
        Assert.Equal(-12, due.DaysUntilDue);
    }

    [Fact]
    public void Vacation_PlannerCanReadTheUnshiftedSchedule()
    {
        var plant = Plant(intervalDays: 10, lastDoneAt: new DateTime(2026, 3, 8));
        var service = VacationService(new DateOnly(2026, 3, 16), new DateOnly(2026, 3, 23));

        var due = service.GetDueInfo(Watering(plant), plant, Today, applyVacation: false);

        Assert.Equal(new DateOnly(2026, 3, 18), due.NextDueDate);
    }

    [Fact]
    public void Vacation_FertilizingStaysUnshifted()
    {
        var plant = Plant(intervalDays: 10, lastDoneAt: new DateTime(2026, 3, 8));
        var fertilizing = new CareTask
        {
            Type = CareTaskType.Fertilizing,
            IntervalDays = 10,
            LastDoneAt = new DateTime(2026, 3, 8),
        };
        plant.CareTasks.Add(fertilizing);
        var service = VacationService(new DateOnly(2026, 3, 16), new DateOnly(2026, 3, 23));

        var due = service.GetDueInfo(fertilizing, plant, Today);

        Assert.Equal(new DateOnly(2026, 3, 18), due.NextDueDate);
    }

    [Fact]
    public void Vacation_TopUpMidTrip_FloorsToDayAfterReturn()
    {
        var plant = Plant(intervalDays: 10, lastDoneAt: new DateTime(2026, 3, 13));
        plant.CareTasks.Add(new CareTask { Type = CareTaskType.TopUpWatering });
        var service = VacationService(new DateOnly(2026, 3, 16), new DateOnly(2026, 3, 23));

        // Derived top-up = anchor + 5 days = 2026-03-18, inside the trip.
        var due = service.GetTopUpDueInfo(Watering(plant), TopUp(plant), plant, Today);

        Assert.Equal(new DateOnly(2026, 3, 24), due.NextDueDate);
        Assert.Equal(9, due.DaysUntilDue);
    }
}
