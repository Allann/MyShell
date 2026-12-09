using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;
namespace Calendars.Tests;

/// <summary>
/// AC-21–AC-26: the developer-only Australian sample data. The expected dates are the Fair Work
/// Ombudsman's published 2026 and 2027 lists (retrieved 2026-12-06), less the agreed omissions:
/// part-day holidays, holidays observed only in some areas, Victoria's AFL Grand Final Friday and
/// Tasmania's Easter Tuesday.
/// </summary>
public class AustralianHolidayTests
{
    private const string Load = "/api/samples/australian-holidays";

    private static readonly string[] AllButTasmaniaDecember2026 = ["2026-12-25", "2026-12-26", "2026-12-28"];
    private static readonly string[] Christmas2027 = ["2027-12-25", "2027-12-26", "2027-12-27", "2027-12-28"];
    private static readonly string[] Easter2027 = ["2027-03-26", "2027-03-27", "2027-03-28", "2027-03-29"];

    public static readonly TheoryData<string, string[]> Official = new()
    {
        { "ACT", [.. AllButTasmaniaDecember2026, "2027-01-01", "2027-01-26", "2027-03-08", .. Easter2027, "2027-04-25", "2027-04-26", "2027-05-31", "2027-06-14", "2027-10-04", .. Christmas2027] },
        { "NSW", [.. AllButTasmaniaDecember2026, "2027-01-01", "2027-01-26", .. Easter2027, "2027-04-25", "2027-04-26", "2027-06-14", "2027-10-04", .. Christmas2027] },
        { "NT", [.. AllButTasmaniaDecember2026, "2027-01-01", "2027-01-26", .. Easter2027, "2027-04-26", "2027-05-03", "2027-06-14", "2027-08-02", .. Christmas2027] },
        { "QLD", [.. AllButTasmaniaDecember2026, "2027-01-01", "2027-01-26", .. Easter2027, "2027-04-26", "2027-05-03", "2027-10-04", .. Christmas2027] },
        { "SA", [.. AllButTasmaniaDecember2026, "2027-01-01", "2027-01-26", "2027-03-08", .. Easter2027, "2027-04-25", "2027-06-14", "2027-10-04", .. Christmas2027] },
        { "TAS", ["2026-12-25", "2026-12-28", "2027-01-01", "2027-01-26", "2027-03-08", "2027-03-26", "2027-03-29", "2027-04-25", "2027-06-14", "2027-12-25", "2027-12-27", "2027-12-28"] },
        { "VIC", [.. AllButTasmaniaDecember2026, "2027-01-01", "2027-01-26", "2027-03-08", .. Easter2027, "2027-04-25", "2027-06-14", "2027-11-02", .. Christmas2027] },
        { "WA", [.. AllButTasmaniaDecember2026, "2027-01-01", "2027-01-26", "2027-03-01", "2027-03-26", "2027-03-28", "2027-03-29", "2027-04-25", "2027-04-26", "2027-06-07", "2027-09-27", .. Christmas2027] },
    };

    private static async Task<JsonObject> Get(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static async Task<JsonObject> LoadSamples(HttpClient client)
    {
        using var response = await client.PostAsync(Load, null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static async Task<JsonArray> AussieDates(HttpClient client)
    {
        var calendars = (await Get(client, "/api/calendars?search=Aussie"))["items"]!.AsArray();
        var aussie = Assert.Single(calendars, c => c!["name"]!.GetValue<string>() == "Aussie")!;
        return (await Get(client, $"/api/calendars/{aussie["id"]}/dates?from=2026-12-01&to=2027-12-30"))["items"]!.AsArray();
    }

    /// <summary>A day is a holiday for a jurisdiction when one of its holidays applies there and is held on that day.</summary>
    private static bool HeldOn(JsonNode holiday, string date)
    {
        var observed = holiday["observedDate"]!.GetValue<string>() == date;
        var calculated = holiday["calculatedDate"]!.GetValue<string>() == date;
        var keepsCalculated = !holiday["isSubstitute"]!.GetValue<bool>() || holiday["isAdditional"]!.GetValue<bool>();
        return observed || (calculated && keepsCalculated);
    }

    private static string[] HolidayDates(JsonArray days, string code) => days
        .Where(day => day!["holidays"]!.AsArray().Any(h => h!["jurisdictions"]!.AsArray().Any(j => j!.GetValue<string>() == code) && HeldOn(h, day["date"]!.GetValue<string>())))
        .Select(day => day!["date"]!.GetValue<string>()).ToArray();

    [Fact]
    public async Task TheCalendarsViewDeclaresTheLoaderAsItsOnlyDeveloperOnlyCommand()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();
        var views = (await Get(client, "/widget.json"))["views"]!.AsArray();
        var developerOnly = views.SelectMany(v => v!["commands"]!.AsArray().Where(c => c!["developerOnly"]?.GetValue<bool>() == true).Select(c => $"{v["id"]}/{c!["id"]}"));
        Assert.Equal(["calendars/load-australian-holidays"], developerOnly);
    }

    [Fact]
    public async Task LoadingCreatesAustraliaItsStatesAndTheAussieCalendarOnce()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();
        var first = await LoadSamples(client);
        Assert.True(first["created"]!.GetValue<int>() > 0);
        var jurisdictions = (await Get(client, "/api/jurisdictions?pageSize=200"))["items"]!.AsArray();
        var australia = Assert.Single(jurisdictions, j => j!["code"]!.GetValue<string>() == "AU")!;
        Assert.Null(australia["defaultTimeZone"]);
        var states = jurisdictions.Where(j => j!["parentJurisdictionId"]?.GetValue<string>() == australia["id"]!.GetValue<string>()).ToArray();
        Assert.Equal(["ACT", "NSW", "NT", "QLD", "SA", "TAS", "VIC", "WA"], states.Select(s => s!["code"]!.GetValue<string>()).Order());
        Assert.All(states, s => Assert.StartsWith("Australia/", s!["defaultTimeZone"]!.GetValue<string>()));
        var aussie = Assert.Single((await Get(client, "/api/calendars?search=Aussie"))["items"]!.AsArray())!;
        Assert.Equal(("Australia/Sydney", 31, 9, 17, australia["id"]!.GetValue<string>()), (aussie["timeZone"]!.GetValue<string>(), aussie["workingDays"]!.GetValue<int>(),
            aussie["workingDayStart"]!.GetValue<int>(), aussie["workingDayEnd"]!.GetValue<int>(), aussie["primaryJurisdictionId"]!.GetValue<string>()));

        var totals = await Totals(client);
        var second = await LoadSamples(client);
        Assert.Equal(0, second["created"]!.GetValue<int>());
        Assert.Equal(totals, await Totals(client));
    }

    private static async Task<(int, int, int)> Totals(HttpClient client) => (
        (await Get(client, "/api/jurisdictions"))["total"]!.GetValue<int>(),
        (await Get(client, "/api/holiday-definitions"))["total"]!.GetValue<int>(),
        (await Get(client, "/api/calendars"))["total"]!.GetValue<int>());

    [Theory, MemberData(nameof(Official))]
    public async Task TheAussieCalendarShowsEachStatesOfficialHolidays(string code, string[] expected)
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();
        await LoadSamples(client);
        Assert.Equal(expected.Order(), HolidayDates(await AussieDates(client), code).Order());
    }

    [Fact]
    public async Task OnlyNationalHolidaysDecideTheAussieCalendarsWorkingDays()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();
        await LoadSamples(client);
        var days = await AussieDates(client);
        JsonNode Day(string date) => days.Single(d => d!["date"]!.GetValue<string>() == date)!;
        Assert.False(Day("2027-12-28")["isWorkingDay"]!.GetValue<bool>());
        var mayDay = Day("2027-05-03");
        Assert.True(mayDay["isWorkingDay"]!.GetValue<bool>());
        Assert.Contains(mayDay["holidays"]!.AsArray(), h => h!["name"]!.GetValue<string>() == "May Day" && h["jurisdictions"]!.AsArray().Single()!.GetValue<string>() == "NT");
        var kings = Assert.Single(Day("2027-06-14")["holidays"]!.AsArray())!;
        Assert.Equal(["ACT", "NSW", "NT", "SA", "TAS", "VIC"], kings["jurisdictions"]!.AsArray().Select(j => j!.GetValue<string>()));
    }
}
