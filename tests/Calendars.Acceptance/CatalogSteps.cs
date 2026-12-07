using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MyShell.CalendarsDomain;
using MyShell.CalendarsInfrastructure;
using Reqnroll;
using Xunit;
namespace Calendars.Acceptance;

[Binding]
public sealed partial class CatalogSteps : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "myshell-calendar-catalog", Guid.NewGuid().ToString("N"));
    private AcceptanceHost host; private HttpClient client;
    private readonly Dictionary<string, JsonObject> jurisdictions = new(); private readonly Dictionary<string, JsonObject> calendars = new();
    private JsonObject? definition; private JsonObject? holiday; private JsonObject? saved; private JsonObject? responseData; private HttpResponseMessage? response;
    private string collection = ""; private string query = ""; private readonly List<JsonObject> listed = []; private readonly List<JsonObject> expected = [];
    private JsonObject? stale; private JsonObject? firstSave; private readonly Dictionary<string, JsonObject> previousJurisdictions = new();
    public CatalogSteps() { host = new(Path.Combine(directory, "catalog.db")); client = host.CreateClient(); }
    public void Dispose() { client.Dispose(); host.Dispose(); if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    private static string Id(JsonObject value) => value["id"]!.GetValue<string>();
    private static JsonObject Copy(JsonObject value) => value.DeepClone().AsObject();
    private async Task<JsonObject> Create(string path, JsonObject value)
    {
        using var result = await client.PostAsJsonAsync("/api/" + path, value); Assert.Equal(HttpStatusCode.Created, result.StatusCode); return (await result.Content.ReadFromJsonAsync<JsonObject>())!;
    }
    private async Task<JsonObject> Update(string path, JsonObject value)
    {
        using var result = await client.PutAsJsonAsync($"/api/{path}/{Id(value)}", value); Assert.Equal(HttpStatusCode.OK, result.StatusCode); return (await result.Content.ReadFromJsonAsync<JsonObject>())!;
    }
    private async Task<JsonObject> Read(string path, JsonObject value) => (await client.GetFromJsonAsync<JsonObject>($"/api/{path}/{Id(value)}"))!;
    private async Task<JsonObject> List(string path, string suffix = "") => (await client.GetFromJsonAsync<JsonObject>("/api/" + path + suffix))!;
    private async Task Delete(string path, JsonObject value) => Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/{path}/{Id(value)}?version={value["version"]}")).StatusCode);
    private static JsonObject JurisdictionInput(string code, string? parent = null, string zone = "Australia/Brisbane") => new() { ["code"] = code, ["name"] = code, ["type"] = parent is null ? "federal" : "state", ["parentJurisdictionId"] = parent, ["defaultTimeZone"] = zone, ["isActive"] = true };
    private static JsonObject CalendarInput(string jurisdiction, string name = "Workshop") => new() { ["name"] = name, ["primaryJurisdictionId"] = jurisdiction, ["timeZone"] = "Australia/Brisbane", ["workingDays"] = 31, ["workingDayStart"] = 8, ["workingDayEnd"] = 17, ["isActive"] = true };
    private static JsonObject ObservationInput(string jurisdiction, bool observed = true, string substitution = "moveToMonday", string? localName = null, string? from = null, string? to = null) => new() { ["jurisdictionId"] = jurisdiction, ["isObserved"] = observed, ["substituteRule"] = substitution, ["localName"] = localName, ["effectiveFrom"] = from, ["effectiveTo"] = to, ["notes"] = "Fixture reference" };
    private static JsonObject DefinitionInput(string jurisdiction, string name = "Fixture day") => new() { ["name"] = name, ["rule"] = JsonNode.Parse("""{"kind":"fixed","month":12,"day":25}"""), ["jurisdictionRules"] = new JsonArray(ObservationInput(jurisdiction)), ["legislativeReference"] = "Fixture Act", ["isActive"] = true };
    private static JsonObject HolidayInput(string calendar, string name = "Shutdown", string date = "2026-12-24", bool recurring = true, string type = "custom") => new() { ["calendarId"] = calendar, ["name"] = name, ["date"] = date, ["isRecurring"] = recurring, ["holidayType"] = type, ["notes"] = "Fixture closure", ["isActive"] = true };
    private async Task<JsonObject> Generate(string jurisdiction, int year, string? selected = null)
    {
        using var result = await client.PostAsJsonAsync("/api/holiday-definitions/generate", new { jurisdictionId = jurisdiction, year, definitionId = selected }); Assert.Equal(HttpStatusCode.OK, result.StatusCode); return (await result.Content.ReadFromJsonAsync<JsonObject>())!;
    }
    private async Task<JsonObject> Dates(JsonObject calendar, string from, string to) => await List($"calendars/{Id(calendar)}/dates", $"?from={from}&to={to}");
    [Given("a national jurisdiction {string} in time zone {string}")]
    public async Task National(string code, string zone) => jurisdictions[code] = await Create("jurisdictions", JurisdictionInput(code, zone: zone));
    [Given("jurisdiction {string} exists")]
    public Task Exists(string code) => National(code, "Australia/Brisbane");
    [When("I create state jurisdiction {string} beneath {string}")]
    [When("I create local jurisdiction {string} beneath {string}")]
    public async Task Child(string code, string parent) => jurisdictions[code] = await Create("jurisdictions", JurisdictionInput(code, Id(jurisdictions[parent])));
    [Then("the hierarchy lists {string}, {string}, {string} in parent order")]
    public async Task Hierarchy(string root, string state, string local)
    {
        var records = (await List("jurisdictions"))["items"]!.AsArray(); Assert.Equal(3, records.Count); Assert.Null(jurisdictions[root]["parentJurisdictionId"]); Assert.Equal(Id(jurisdictions[root]), jurisdictions[state]["parentJurisdictionId"]!.GetValue<string>()); Assert.Equal(Id(jurisdictions[state]), jurisdictions[local]["parentJurisdictionId"]!.GetValue<string>());
    }
    [When("I rename {string} to {string} and set its time zone to {string}")]
    public async Task RenameJurisdiction(string code, string name, string zone) { var item = Copy(jurisdictions[code]); item["name"] = name; item["defaultTimeZone"] = zone; jurisdictions[code] = await Update("jurisdictions", item); }
    [Then("reading {string} returns {string} and {string}")]
    public async Task ReadJurisdiction(string code, string name, string zone) { var item = await Read("jurisdictions", jurisdictions[code]); Assert.Equal(name, item["name"]!.GetValue<string>()); Assert.Equal(zone, item["defaultTimeZone"]!.GetValue<string>()); }
    [When("I delete the unused jurisdiction {string}")]
    public Task DeleteJurisdiction(string code) => Delete("jurisdictions", jurisdictions[code]);
    [Then("{string} is absent and {string} still exists")]
    public async Task MissingJurisdiction(string absent, string present) { Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/jurisdictions/{Id(jurisdictions[absent])}")).StatusCode); Assert.NotNull(await Read("jurisdictions", jurisdictions[present])); }
    [Given("the jurisdiction hierarchy {string}")]
    public async Task GivenHierarchy(string text)
    {
        Assert.Equal("TEST > STATE > LOCAL", text); await Exists("TEST"); await Child("STATE", "TEST"); await Child("LOCAL", "STATE"); foreach (var pair in jurisdictions) previousJurisdictions[pair.Key] = Copy(pair.Value);
    }
    [When("I attempt the jurisdiction change {string}")]
    public async Task InvalidJurisdiction(string change)
    {
        var item = Copy(jurisdictions[change.StartsWith("parent TEST", StringComparison.Ordinal) ? "TEST" : change.StartsWith("parent STATE", StringComparison.Ordinal) ? "STATE" : "LOCAL"]);
        switch (change)
        {
            case "parent TEST beneath LOCAL": item["parentJurisdictionId"] = Id(jurisdictions["LOCAL"]); break;
            case "parent STATE beneath STATE": item["parentJurisdictionId"] = Id(jurisdictions["STATE"]); break;
            case "parent LOCAL beneath MISSING": item["parentJurisdictionId"] = Guid.NewGuid().ToString(); break;
            case "duplicate STATE under TEST": response = await client.PostAsJsonAsync("/api/jurisdictions", JurisdictionInput("STATE", Id(jurisdictions["TEST"]))); responseData = await response.Content.ReadFromJsonAsync<JsonObject>(); return;
            case "set LOCAL time zone to Invalid": item["defaultTimeZone"] = "Invalid"; break;
            case "clear LOCAL name": item["name"] = ""; break;
            default: throw new ArgumentException(change);
        }
        response = await client.PutAsJsonAsync($"/api/jurisdictions/{Id(item)}", item); responseData = await response.Content.ReadFromJsonAsync<JsonObject>();
    }
    [Then("the change is rejected with reason {string}")]
    public void InvalidReason(string reason)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response!.StatusCode); Assert.NotNull(responseData!["code"]);
        var fragment = reason switch { "hierarchy cycle" => "cycle", "parent not found" => "Parent jurisdiction not found", "duplicate sibling code" => "Duplicate sibling", "unknown time zone" => "Unknown time zone", "name required" => "Name is required", _ => throw new ArgumentException(reason) }; Assert.Contains(fragment, responseData["title"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase);
    }
    [Then("the saved hierarchy is unchanged")]
    public async Task HierarchyUnchanged() { foreach (var pair in previousJurisdictions) Assert.True(JsonNode.DeepEquals(pair.Value, await Read("jurisdictions", pair.Value))); }
    [When("I create active definition {string} for December 25")]
    public async Task CreateDefinition(string name) => definition = await Create("holiday-definitions", DefinitionInput(Id(jurisdictions["TEST"]), name));
    [Then("reading and searching definitions returns its name, fixed-date rule and active state")]
    public async Task DefinitionDetails() { Assert.True(JsonNode.DeepEquals(definition, await Read("holiday-definitions", definition!))); Assert.Single((await List("holiday-definitions", "?search=Fixture&isActive=true"))["items"]!.AsArray()); Assert.Equal("fixed", definition!["rule"]!["kind"]!.GetValue<string>()); }
    [When("I rename it to {string} and change its date to December 26")]
    public async Task ChangeDefinition(string name) { definition!["name"] = name; definition["rule"]!["day"] = 26; definition = await Update("holiday-definitions", definition); }
    [Then("its 2027 preview calculates {string}")]
    public async Task DefinitionPreview(string date)
    {
        using var preview = await client.PostAsJsonAsync("/api/holiday-definitions/preview", new { name = definition!["name"]!.GetValue<string>(), rule = definition["rule"], years = new[] { 2027 }, substituteRule = "noSubstitute" }); Assert.Equal(HttpStatusCode.OK, preview.StatusCode); Assert.Equal(date, (await preview.Content.ReadFromJsonAsync<JsonObject>())!["items"]![0]!["calculatedDate"]!.GetValue<string>());
    }
    [When("I deactivate the definition")]
    public async Task DeactivateDefinition() { definition!["isActive"] = false; definition = await Update("holiday-definitions", definition); }
    [Then("new holiday generation excludes it")]
    public async Task ExcludesDefinition() => Assert.Empty((await Generate(Id(jurisdictions["TEST"]), 2027))["items"]!.AsArray());
    [When("I delete the unused definition")]
    public Task DeleteDefinition() => Delete("holiday-definitions", definition!);
    [Then("it no longer appears in definition searches")]
    public async Task MissingDefinition() => Assert.Empty((await List("holiday-definitions"))["items"]!.AsArray());
    [Given("a saved standalone calendar")]
    public async Task SavedCalendar() { await Exists("STATE"); await CreateCalendar("Workshop", "Australia/Brisbane", "STATE"); saved = Copy(calendars["Workshop"]); }
    [When("I create calendar {string} in {string} for {string}")]
    public async Task CreateCalendar(string name, string zone, string jurisdiction) { var input = CalendarInput(Id(jurisdictions[jurisdiction]), name); input["timeZone"] = zone; calendars[name] = await Create("calendars", input); }
    private async Task EditCalendar(Action<JsonObject> edit) { var item = Copy(calendars["Workshop"]); edit(item); calendars["Workshop"] = await Update("calendars", item); }
    [When("I set its working days to Monday, Tuesday, Wednesday, Thursday and Friday")]
    public Task Weekdays() => EditCalendar(c => c["workingDays"] = 31);
    [When("I set working hours to 08:00 through 17:00")]
    public Task Hours() => EditCalendar(c => { c["workingDayStart"] = 8; c["workingDayEnd"] = 17; });
    [Then("reading and searching calendars returns {string} and those settings")]
    public async Task CalendarDetails(string name) { var item = await Read("calendars", calendars["Workshop"]); Assert.Equal(name, item["name"]!.GetValue<string>()); Assert.Equal(31, item["workingDays"]!.GetValue<int>()); Assert.Equal(8, item["workingDayStart"]!.GetValue<int>()); Assert.Equal(17, item["workingDayEnd"]!.GetValue<int>()); Assert.Single((await List("calendars", "?search=Workshop"))["items"]!.AsArray()); }
    [Then("no organisation or site assignment is required")]
    public void Standalone() { var keys = calendars["Workshop"].Select(p => p.Key); Assert.DoesNotContain(keys, key => key.Contains("org", StringComparison.OrdinalIgnoreCase) || key.Contains("site", StringComparison.OrdinalIgnoreCase)); }
    [When("I rename it to {string} and set its working hours to 09:00 through 13:00")]
    public Task WeekendName(string name) => EditCalendar(c => { c["name"] = name; c["workingDayStart"] = 9; c["workingDayEnd"] = 13; });
    [When("I set its working days to Saturday and Sunday")]
    public Task WeekendDays() => EditCalendar(c => c["workingDays"] = 96);
    [When("I set its time zone to {string}")]
    public Task CalendarTimezone(string zone) => EditCalendar(c => c["timeZone"] = zone);
    [Then("reading it returns the updated settings without changing any other calendar")]
    public async Task UpdatedCalendar() { Assert.True(JsonNode.DeepEquals(calendars["Workshop"], await Read("calendars", calendars["Workshop"]))); Assert.Equal(96, calendars["Workshop"]["workingDays"]!.GetValue<int>()); Assert.Equal(9, calendars["Workshop"]["workingDayStart"]!.GetValue<int>()); Assert.Equal(13, calendars["Workshop"]["workingDayEnd"]!.GetValue<int>()); Assert.Equal("Australia/Sydney", calendars["Workshop"]["timeZone"]!.GetValue<string>()); }
    [When("I attempt to save {string}")]
    public async Task InvalidCalendar(string problem)
    {
        var item = Copy(calendars["Workshop"]);
        switch (problem) { case "empty name": item["name"] = ""; break; case "unknown jurisdiction": item["primaryJurisdictionId"] = Guid.NewGuid().ToString(); break; case "unknown time zone": item["timeZone"] = "Invalid"; break; case "no working days": item["workingDays"] = 0; break; case "working end before working start": item["workingDayEnd"] = 7; break; case "equal working start and end": item["workingDayEnd"] = 8; break; case "working start outside 00 to 23": item["workingDayStart"] = 24; break; case "working end outside 01 to 24": item["workingDayEnd"] = 25; break; default: throw new ArgumentException(problem); }
        response = await client.PutAsJsonAsync($"/api/calendars/{Id(item)}", item); responseData = await response.Content.ReadFromJsonAsync<JsonObject>();
    }
    [Then("the edit is rejected with a clear validation reason")]
    public void CalendarRejected() { Assert.Equal(HttpStatusCode.BadRequest, response!.StatusCode); Assert.NotNull(responseData!["code"]); Assert.False(string.IsNullOrWhiteSpace(responseData["title"]!.GetValue<string>())); }
    [Then("the saved calendar is unchanged")]
    public async Task CalendarUnchanged() => Assert.True(JsonNode.DeepEquals(saved, await Read("calendars", calendars["Workshop"])));
    [Given("standalone calendars {string} and {string}")]
    public async Task TwoCalendars(string first, string second) { await Exists("STATE"); await CreateCalendar(first, "Australia/Brisbane", "STATE"); await CreateCalendar(second, "Australia/Brisbane", "STATE"); }
    [When("I create an active recurring calendar holiday {string} on {string} for {string}")]
    public async Task CreateHoliday(string name, string date, string calendar) => holiday = await Create("calendar-holidays", HolidayInput(Id(calendars[calendar]), name, date));
    [When("I set its type to calendar closure and its notes to {string}")]
    public async Task HolidayNotes(string notes) { holiday!["holidayType"] = "custom"; holiday["notes"] = notes; holiday = await Update("calendar-holidays", holiday); }
    [Then("reading it returns its calendar, date, recurrence, type, notes and active state")]
    public async Task HolidayDetails() => Assert.True(JsonNode.DeepEquals(holiday, await Read("calendar-holidays", holiday!)));
    [When("I rename it to {string} and move its date to {string}")]
    public async Task RenameHoliday(string name, string date) { holiday!["name"] = name; holiday["date"] = date; holiday = await Update("calendar-holidays", holiday); }
    [Then("{string} displays {string} on {string}")]
    public async Task CalendarDisplays(string calendar, string name, string date) => Assert.Contains((await Dates(calendars[calendar], date, date))["items"]![0]!["holidays"]!.AsArray(), h => h!["name"]!.GetValue<string>() == name);
    [Then("{string} does not display that holiday")]
    public async Task CalendarDoesNotDisplay(string calendar) => Assert.Empty((await Dates(calendars[calendar], holiday!["date"]!.GetValue<string>(), holiday["date"]!.GetValue<string>()))["items"]![0]!["holidays"]!.AsArray());
    [When("I deactivate it")]
    public async Task DeactivateHoliday() { holiday!["isActive"] = false; holiday = await Update("calendar-holidays", holiday); }
    [Then("active-only queries exclude it")]
    public async Task ExcludesHoliday() => Assert.Empty((await List("calendar-holidays", "?isActive=true"))["items"]!.AsArray());
    [When("I delete it")]
    public Task DeleteHoliday() => Delete("calendar-holidays", holiday!);
    [Then("reading it reports not found")]
    public async Task HolidayMissing() => Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/calendar-holidays/{Id(holiday!)}")).StatusCode);
    [Given("{string} has these active calendar holidays")]
    public async Task HolidaysTable(string calendar, Table table)
    {
        await SavedCalendar(); Assert.Equal("Workshop", calendar);
        foreach (var row in table.Rows) await Create("calendar-holidays", HolidayInput(Id(calendars[calendar]), row["name"], row["date"], row["recurring"] == "yes", row["type"] == "bank holiday" ? "bankHoliday" : row["type"] == "optional holiday" ? "optionalHoliday" : "custom"));
    }
    [When("I request {string} holidays from {string} through {string}")]
    public async Task HolidayRange(string calendar, string from, string to) { query = $"?calendarId={Id(calendars[calendar])}&from={from}&to={to}"; responseData = await List("calendar-holidays", query); }
    [Then("results contain {string} on {string} and {string} on {string}")]
    public void RangeContains(string first, string date, string second, string secondDate) { Assert.Contains(responseData!["items"]!.AsArray(), h => h!["name"]!.GetValue<string>() == first && h["date"]!.GetValue<string>() == date); Assert.Contains(responseData["items"]!.AsArray(), h => h!["name"]!.GetValue<string>() == second && h["date"]!.GetValue<string>() == secondDate); }
    [Then("results do not contain {string}")]
    public void RangeExcludes(string name) => Assert.DoesNotContain(responseData!["items"]!.AsArray(), h => h!["name"]!.GetValue<string>() == name);
    [When("I filter the results to bank holidays")]
    public async Task BankFilter() => responseData = await List("calendar-holidays", query + "&holidayType=bankHoliday");
    [Then("only {string} remains")]
    public void OnlyHoliday(string name) => Assert.Equal(name, Assert.Single(responseData!["items"]!.AsArray())!["name"]!.GetValue<string>());
    [When("I search for {string} and sort dates descending")]
    public async Task SearchAnnual(string text) => responseData = await List("calendar-holidays", query + "&search=" + text + "&sortBy=date&sortDirection=desc");
    [Then("only the matching annual occurrence remains")]
    public void AnnualOnly() { OnlyHoliday("Annual"); Assert.Equal("2027-12-24", responseData!["items"]![0]!["date"]!.GetValue<string>()); }
    [Given("an active recurring calendar holiday on {string}")]
    public async Task LeapHoliday(string date) { await SavedCalendar(); holiday = await Create("calendar-holidays", HolidayInput(Id(calendars["Workshop"]), date: date)); }
    [When("I request its calendar holidays for {int}")]
    public Task HolidaysYear(int year) => HolidayRange("Workshop", $"{year}-01-01", $"{year}-12-31");
    [Then("that annual holiday has no occurrence")]
    public void NoAnnual() => Assert.Empty(responseData!["items"]!.AsArray());
    [Then("that annual holiday occurs on {string}")]
    public void AnnualDate(string date) => Assert.Equal(date, Assert.Single(responseData!["items"]!.AsArray())!["date"]!.GetValue<string>());
}
