using System.Globalization;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>A Gregorian calendar with a caller-owned selection. Keep one instance per field.</summary>
public sealed class DatePicker
{
    private const int MaximumDaysPerMonth = 31;
    private static readonly string[] Weekdays = ["Su", "Mo", "Tu", "We", "Th", "Fr", "Sa"];
    private static readonly string[] Days = CreateDayLabels();
    private DateOnly _month;
    private DateOnly _last;
    private string? _caption;
    private string? _heading;

    /// <summary>Draws an ISO date field and returns true only when the selected date changes.</summary>
    public bool Changed(string label, ref DateOnly value)
    {
        if (WindowScope.Hidden) return false;
        if (_caption is null || _last != value)
        {
            _last = value;
            _caption = value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        using var combo = ImGuiRaii.Combo(label, _caption, ImGuiComboFlags.HeightLargest);
        if (!combo)
            return false;
        if (_heading is null || ImGui.IsWindowAppearing())
            ShowMonth(new DateOnly(value.Year, value.Month, 1));

        using var id = ImGuiRaii.ID(label);
        var navigation = Ui.Current.Row();
        var previous = navigation.Button("<").Disabled(_month == DateOnly.MinValue);
        navigation.Spacer();
        navigation.Text(_heading!);
        navigation.Spacer();
        var next = navigation.Button(">").Disabled(_month.Year == DateOnly.MaxValue.Year && _month.Month == DateOnly.MaxValue.Month);
        navigation.Submit();
        if (previous.Clicked()) ShowMonth(_month.AddMonths(-1));
        else if (next.Clicked()) ShowMonth(_month.AddMonths(1));

        using var table = ImGuiRaii.Table("##days", Weekdays.Length, ImGuiTableFlags.SizingStretchSame);
        if (!table)
            return false;
        foreach (var day in Weekdays)
        {
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(day);
        }
        for (var i = 0; i < (int)_month.DayOfWeek; i++)
            ImGui.TableNextColumn();
        var count = DateTime.DaysInMonth(_month.Year, _month.Month);
        for (var offset = 0; offset < count; offset++)
        {
            ImGui.TableNextColumn();
            var date = _month.AddDays(offset);
            if (ImGui.Selectable(Days[offset], date == value))
            {
                var changed = date != value;
                value = date;
                return changed;
            }
        }
        return false;
    }

    private void ShowMonth(DateOnly month)
    {
        _month = month;
        _heading = month.ToString("yyyy-MM", CultureInfo.InvariantCulture);
    }

    private static string[] CreateDayLabels()
    {
        var days = new string[MaximumDaysPerMonth];
        for (var i = 0; i < days.Length; i++)
            days[i] = (i + 1).ToString(CultureInfo.InvariantCulture);
        return days;
    }
}
