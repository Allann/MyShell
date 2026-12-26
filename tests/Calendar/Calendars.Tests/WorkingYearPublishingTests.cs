using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using MyShell.CalendarsDomain;
using MyShell.CalendarsInfrastructure;
using MyShell.EventDelivery;
using Xunit;
using static Calendars.Tests.CatalogTests;
namespace Calendars.Tests;

/// <summary>Leave slice 2b, S2-11 and S2-15: Calendar publishes working years when they change, each January, and to consumers that join later.</summary>
public class WorkingYearPublishingTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static async Task<IReadOnlyList<JsonObject>> Years(string databasePath)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await connection.OpenAsync();
        return [.. (await SqliteOutbox.PendingAsync(connection, 1000)).Where(e => e.Type == "calendar.workingYearChanged").Select(e => JsonNode.Parse(e.Data)!.AsObject())];
    }

    private static int[] YearsOf(IEnumerable<JsonObject> facts) => [.. facts.Select(y => y["year"]!.GetValue<int>())];

    [Fact]
    public async Task Changing_a_calendars_days_publishes_only_the_years_that_changed()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();
        var thisYear = DateTime.UtcNow.Year;
        var (_, calendar) = await CreateCalendar(client);
        Assert.Equal([thisYear, thisYear + 1, thisYear + 2], YearsOf(await Years(host.DatabasePath)));

        var holiday = Holiday(Id(calendar)); holiday["date"] = $"{thisYear + 1}-06-07"; holiday["isRecurring"] = false;
        await Create(client, "calendar-holidays", holiday);
        calendar["name"] = "Renamed";
        (await client.PutAsJsonAsync($"/api/calendars/{Id(calendar)}", calendar)).EnsureSuccessStatusCode();

        var published = await Years(host.DatabasePath);
        Assert.Equal([thisYear, thisYear + 1, thisYear + 2, thisYear + 1], YearsOf(published));
        Assert.Equal("Shutdown", published[^1]["holidays"]![0]!["name"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_snapshot_names_its_database_and_holds_the_published_years()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();
        var (_, calendar) = await CreateCalendar(client);

        var snapshot = (await client.GetFromJsonAsync<JsonObject>("/api/snapshot"))!;

        await using var connection = new SqliteConnection($"Data Source={host.DatabasePath};Pooling=False");
        await connection.OpenAsync();
        Assert.Equal(await SqliteOutbox.OriginAsync(connection, null), snapshot["origin"]!.GetValue<Guid>());
        Assert.Equal((await Years(host.DatabasePath)).Select(y => y.ToJsonString()), snapshot["workingYears"]!.AsArray().Select(y => y!.ToJsonString()));

        (await client.PostAsJsonAsync($"/api/calendars/{Id(calendar)}/retire", new { version = 1 })).EnsureSuccessStatusCode();
        Assert.Empty((await client.GetFromJsonAsync<JsonObject>("/api/snapshot"))!["workingYears"]!.AsArray());
    }

    [Fact]
    public async Task A_new_year_adds_one_year_and_repeating_it_publishes_nothing()
    {
        using var host = new CalendarHost();
        var clock = new Clock(new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));
        var catalog = new SqliteCalendarCatalog(host.DatabasePath, clock);
        await catalog.ChangeAsync(AustralianHolidays.Load);

        await catalog.PublishWorkingYearsAsync();
        clock.Now = clock.Now.AddDays(1);
        await catalog.PublishWorkingYearsAsync();
        await catalog.PublishWorkingYearsAsync();

        var facts = YearsOf(await Years(host.DatabasePath));
        Assert.Equal([2026, 2027, 2028, 2029], facts);
        var published = await catalog.ReadPublishedAsync();
        Assert.Equal([2027, 2028, 2029], published.WorkingYears.Select(y => y.Year));
    }

    [Fact]
    public async Task An_installation_from_before_working_years_publishes_them_when_it_starts()
    {
        using var earlier = new CalendarHost();
        using (var client = earlier.CreateClient()) await CreateCalendar(client);
        await using (var connection = new SqliteConnection($"Data Source={earlier.DatabasePath};Pooling=False"))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "DROP TABLE working_years; DELETE FROM event_outbox WHERE type = 'calendar.workingYearChanged'";
            await command.ExecuteNonQueryAsync();
        }

        using var host = new CalendarHost(earlier.DatabasePath); using var started = host.CreateClient();

        Assert.Equal(3, (await Years(earlier.DatabasePath)).Count);
    }
}
