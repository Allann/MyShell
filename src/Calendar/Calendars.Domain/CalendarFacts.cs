using System.Text.Json;
namespace MyShell.CalendarsDomain;

/// <summary>A fact Calendar publishes: its CloudEvents type and JSON data.</summary>
public sealed record CalendarFact(string Type, string Data);

/// <summary>
/// Derives the facts a change publishes by comparing the catalog before and after it. Only what consumers hold is published:
/// a calendar's id, name, active state and version. Other edits advance the version silently.
/// </summary>
public static class CalendarFacts
{
    public static IReadOnlyList<CalendarFact> Between(CatalogSnapshot before, CatalogSnapshot after)
    {
        var previous = before.Entries.OfType<CalendarEntry>().ToDictionary(c => c.Id);
        var facts = new List<CalendarFact>();
        foreach (var calendar in after.Entries.OfType<CalendarEntry>())
        {
            var type = previous.GetValueOrDefault(calendar.Id) switch
            {
                null => "calendar.created",
                { IsRetired: false } when calendar.IsRetired => "calendar.retired",
                { } old when old.Name != calendar.Name || old.IsActive != calendar.IsActive => "calendar.changed",
                _ => null,
            };
            if (type is not null) facts.Add(new(type, Data(calendar)));
        }
        return facts;
    }

    private static string Data(CalendarEntry calendar) => JsonSerializer.Serialize(
        new { id = calendar.Id.Value, name = calendar.Name.Value, isActive = calendar.IsActive, version = calendar.Version.Value }, CatalogJson.Options);
}
