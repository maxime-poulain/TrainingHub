namespace TrainingHub.Shared.Scheduling.Domain;

/// <summary>Occurrence start dates in Belgium, excluding Sundays and the ten statutory holidays.</summary>
internal static class BelgianCalendar
{
    internal static bool IsEligible(DateOnly day)
    {
        if (day.DayOfWeek == DayOfWeek.Sunday
            || (day.Month, day.Day) is (1, 1) or (5, 1) or (7, 21) or (8, 15) or (11, 1) or (11, 11) or (12, 25))
        {
            return false;
        }

        // Easter Monday, Ascension and Whit Monday.
        return day.DayNumber - EasterSunday(day.Year).DayNumber is not (1 or 39 or 50);
    }

    // Gregorian computus (Meeus/Jones/Butcher). The correction moves an exceptional late Easter back a week.
    private static DateOnly EasterSunday(int year)
    {
        var goldenNumber = year % 19;
        var century = year / 100;
        var lunarCorrection = (century - ((century + 8) / 25) + 1) / 3;
        var epact = ((19 * goldenNumber) + century - (century / 4) - lunarCorrection + 15) % 30;
        var withinCentury = year % 100;
        var weekday = (32 + (2 * (century % 4)) + (2 * (withinCentury / 4)) - epact - (withinCentury % 4)) % 7;
        var correction = (goldenNumber + (11 * epact) + (22 * weekday)) / 451;
        var date = epact + weekday - (7 * correction) + 114;
        return new DateOnly(year, date / 31, (date % 31) + 1);
    }
}
