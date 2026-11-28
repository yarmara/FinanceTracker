using System.Globalization;

namespace FinanceTracker;

internal static class PlanDates
{
    // Annual plans repeat on a day/month, but never before the explicitly selected
    // first payment year. Null preserves the behavior of legacy expense plans
    // whose first year was not saved by earlier versions.
    public static DateTime AnnualDueDate(DateTime? firstDueDate, int? dueMonth, int? dueDay, DateTime basis)
    {
        var first = firstDueDate?.Date;
        var year = Math.Max(basis.Year, first?.Year ?? basis.Year);
        var month = Math.Clamp(dueMonth ?? first?.Month ?? 1, 1, 12);
        var day = Math.Clamp(dueDay ?? first?.Day ?? 1, 1, 31);
        var due = SafeDate(year, month, day);
        if (first.HasValue && due < first.Value)
            due = SafeDate(year + 1, month, day);
        return due;
    }

    public static (string Key, DateTime Due) AnnualPeriod(DateTime? firstDueDate, int? dueMonth, int? dueDay, DateTime basis)
    {
        var due = AnnualDueDate(firstDueDate, dueMonth, dueDay, basis);
        // A payment made in advance belongs to the first scheduled year, not to
        // an imaginary occurrence in the transaction's earlier calendar year.
        return (due.Year.ToString(CultureInfo.InvariantCulture), due);
    }

    public static DateTime AnnualEditorDate(DateTime? firstDueDate, int? dueMonth, int? dueDay, DateTime today)
    {
        if (firstDueDate.HasValue) return firstDueDate.Value.Date;
        var month = Math.Clamp(dueMonth ?? today.Month, 1, 12);
        var day = Math.Clamp(dueDay ?? 1, 1, 31);
        var year = today.Year;
        // Do not silently turn a legacy 29-February plan into a 28-February plan,
        // or postpone it into a future year merely by opening the edit dialog.
        if (month == 2 && day == 29)
            while (!DateTime.IsLeapYear(year) && year > 1) year--;
        return SafeDate(year, month, day);
    }

    public static string AnnualScheduleText(DateTime? firstDueDate, int? dueMonth, int? dueDay)
        => firstDueDate.HasValue
            ? $"с {firstDueDate.Value:dd.MM.yyyy}, ежегодно"
            : $"{dueDay.GetValueOrDefault():00}.{dueMonth.GetValueOrDefault():00} ежегодно";

    private static DateTime SafeDate(int year, int month, int day)
        => new(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));
}
