using Microsoft.EntityFrameworkCore;
using PlantCare.Api.Data;

namespace PlantCare.Api.Services;

/// <summary>
/// The stored vacation window (departure..return, inclusive). <see cref="Covers"/>
/// marks days the user is away; the watering schedule floors a due date that
/// falls inside the window to <see cref="FirstDayAfter"/>.
/// </summary>
public sealed record VacationWindow(DateOnly Departure, DateOnly Return)
{
    public DateOnly FirstDayAfter => Return.AddDays(1);

    public bool Covers(DateOnly day) => day >= Departure && day <= Return;
}

/// <summary>Per-request view of the vacation window, read once from settings.</summary>
public interface IVacationWindows
{
    VacationWindow? Read();

    void Invalidate();
}

public sealed class VacationWindows(AppDbContext db) : IVacationWindows
{
    private bool _loaded;
    private VacationWindow? _window;

    public VacationWindow? Read()
    {
        if (_loaded)
        {
            return _window;
        }

        _loaded = true;
        var row = db.VacationSettings
            .AsNoTracking()
            .Where(v => v.Enabled && v.DepartureDate != null && v.ReturnDate != null)
            .Select(v => new { v.DepartureDate, v.ReturnDate })
            .FirstOrDefault();
        _window = row is null
            ? null
            : new VacationWindow(
                DateOnly.FromDateTime(row.DepartureDate!.Value.Date),
                DateOnly.FromDateTime(row.ReturnDate!.Value.Date));
        return _window;
    }

    public void Invalidate()
    {
        _loaded = false;
        _window = null;
    }
}
