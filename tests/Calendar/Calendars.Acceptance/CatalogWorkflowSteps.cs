using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MyShell.CalendarsDomain;
using MyShell.CalendarsInfrastructure;
using Reqnroll;
using Xunit;
namespace Calendars.Acceptance;

public sealed partial class CatalogSteps
{
    private string listCollection = ""; private string concurrentCollection = "";
    private JsonObject? previousGenerated; private JsonObject? generated; private JsonObject? monthDates; private JsonObject? yearDates;
    private readonly Dictionary<int, JsonObject> generatedYears = new(); private readonly Dictionary<string, JsonObject> generatedJurisdictions = new();
    private readonly List<(string Collection, JsonObject Record)> durable = [];
    private string relationship = ""; private bool cancelled;
    [Given("more saved {string} than fit on one page")]
    public async Task ListSetup(string records)
    {
        await SavedCalendar(); listCollection = records switch { "jurisdictions" => "jurisdictions", "holiday definitions" => "holiday-definitions", "calendars" => "calendars", "calendar holidays" => "calendar-holidays", _ => throw new ArgumentException(records) };
        foreach (var (name, active) in new[] { ("B Match", true), ("A Match", true), ("C Match", true), ("Other", true), ("Inactive Match", false) })
        {
            var input = listCollection switch { "jurisdictions" => JurisdictionInput(name), "holiday-definitions" => DefinitionInput(Id(jurisdictions["STATE"]), name), "calendars" => CalendarInput(Id(jurisdictions["STATE"]), name), _ => HolidayInput(Id(calendars["Workshop"]), name) }; input["isActive"] = active; var item = await Create(listCollection, input); if (active && name.Contains("Match", StringComparison.Ordinal)) expected.Add(item);
        }
    }
    [When("I filter by a matching name and active state")]
    public void ListFilter() => query = "?search=Match&isActive=true&sortBy=name&pageSize=2";
    [When("I request consecutive pages in name order")]
    public async Task ListPages() { foreach (var page in new[] { 1, 2 }) { var result = await List(listCollection, query + "&page=" + page); Assert.Equal(3, result["total"]!.GetValue<int>()); listed.AddRange(result["items"]!.AsArray().Select(i => i!.AsObject())); } }
    [Then("each matching record appears once across the pages")]
    public void ListOnce() { Assert.Equal(3, listed.Count); Assert.Equal(3, listed.Select(Id).Distinct().Count()); Assert.Equal(expected.Select(Id).Order(), listed.Select(Id).Order()); Assert.Equal(new[] { "A Match", "B Match", "C Match" }, listed.Select(i => i["name"]!.GetValue<string>())); }
    [Then("nonmatching records are absent")]
    public void NonmatchingAbsent() => Assert.All(listed, item => { Assert.True(item["isActive"]!.GetValue<bool>()); Assert.Contains("Match", item["name"]!.GetValue<string>()); });
    [Then("reading a listed record returns its complete editable details")]
    public async Task ListedDetails() { foreach (var item in listed) Assert.True(JsonNode.DeepEquals(item, await Read(listCollection, item))); }
    [Given("a saved definition and jurisdiction")]
    public async Task SavedDefinition() { await GivenHierarchy("TEST > STATE > LOCAL"); definition = await Create("holiday-definitions", DefinitionInput(Id(jurisdictions["TEST"]))); }
    [When("I create an observation rule with a local name, reference notes and effective dates")]
    public async Task CreateObservation() { definition!["jurisdictionRules"]!.AsArray().Add(ObservationInput(Id(jurisdictions["LOCAL"]), localName: "Local fixture", from: "2027-01-01", to: "2027-12-31")); definition = await Update("holiday-definitions", definition); }
    [Then("its saved details can be read and edited")]
    public async Task ObservationDetails() { Assert.True(JsonNode.DeepEquals(definition, await Read("holiday-definitions", definition!))); Assert.Equal("Fixture reference", definition!["jurisdictionRules"]![1]!["notes"]!.GetValue<string>()); }
    [When("I change its substitution, local name, reference notes and effective dates")]
    public async Task EditObservation() { var item = definition!["jurisdictionRules"]![1]!; item["substituteRule"] = "sacredDate"; item["localName"] = "Updated fixture"; item["notes"] = "Updated reference"; item["effectiveTo"] = "2028-12-31"; definition = await Update("holiday-definitions", definition); }
    [Then("later previews use the updated rule")]
    public async Task UpdatedObservation() { var item = Assert.Single((await Generate(Id(jurisdictions["LOCAL"]), 2027))["items"]!.AsArray()); Assert.Equal("Updated fixture", item!["name"]!.GetValue<string>()); Assert.Equal("2027-12-25", item["observedDate"]!.GetValue<string>()); Assert.Equal("Updated reference", (await Read("holiday-definitions", definition!))["jurisdictionRules"]![1]!["notes"]!.GetValue<string>()); }
    [When("I delete the rule using its current version")]
    public async Task DeleteObservation() { definition!["jurisdictionRules"]!.AsArray().RemoveAt(1); definition = await Update("holiday-definitions", definition); }
    [Then("that explicit rule is absent")]
    public async Task ObservationAbsent() => Assert.Single((await Read("holiday-definitions", definition!))["jurisdictionRules"]!.AsArray());
    [Then("inherited observation applies where available")]
    public async Task InheritedObservation() { var item = Assert.Single((await Generate(Id(jurisdictions["LOCAL"]), 2027))["items"]!.AsArray()); Assert.Equal("Fixture day", item!["name"]!.GetValue<string>()); Assert.Equal("2027-12-27", item["observedDate"]!.GetValue<string>()); }
    [Given("an active jurisdiction hierarchy with national and local definitions")]
    public async Task ActiveHierarchy() { await SavedDefinition(); var local = await Create("holiday-definitions", DefinitionInput(Id(jurisdictions["LOCAL"]), "Local day")); expected.Add(definition!); expected.Add(local); await Exists("UNRELATED"); await Create("holiday-definitions", DefinitionInput(Id(jurisdictions["UNRELATED"]), "Unrelated")); }
    [Given("an inactive definition and an explicitly unobserved definition")]
    public async Task InactiveUnobserved() { var input = DefinitionInput(Id(jurisdictions["TEST"]), "Inactive"); input["isActive"] = false; await Create("holiday-definitions", input); input = DefinitionInput(Id(jurisdictions["TEST"]), "Unobserved"); input["jurisdictionRules"]!.AsArray().Add(ObservationInput(Id(jurisdictions["LOCAL"]), false)); await Create("holiday-definitions", input); }
    [When("I generate for the local jurisdiction and Gregorian year {int}")]
    public async Task GenerateLocal(int year) => generated = await Generate(Id(jurisdictions["LOCAL"]), year);
    [Then("inherited and local definitions appear once each")]
    public void GeneratedOnce() => Assert.Equal(expected.Select(Id).Order(), generated!["items"]!.AsArray().Select(i => i!["definitionId"]!.GetValue<string>()).Order());
    [Then("inactive and unobserved definitions are absent")]
    public void ExcludesInactive() => Assert.DoesNotContain(generated!["items"]!.AsArray(), i => i!["name"]!.GetValue<string>() is "Inactive" or "Unobserved");
    [When("I generate for {int} selecting one definition")]
    public async Task SelectedDefinition(int year) => generated = await Generate(Id(jurisdictions["LOCAL"]), year, Id(definition!));
    [Then("only that selected applicable definition's occurrences are returned")]
    public void SelectedOnly() => Assert.Equal(Id(definition!), Assert.Single(generated!["items"]!.AsArray())!["definitionId"]!.GetValue<string>());
    [Then("another jurisdiction's unrelated definitions are absent")]
    public void UnrelatedAbsent() => Assert.DoesNotContain(generated!["items"]!.AsArray(), i => i!["name"]!.GetValue<string>() == "Unrelated");
    [Given("a December 25 definition observed nationally with Monday substitution")]
    [Given("a national December 25 definition with Monday substitution")]
    public async Task NationalDefinition() { await Exists("TEST"); await CreateDefinition("National fixture"); }
    [Given("jurisdiction {string} has an explicit rule not to observe that definition")]
    public async Task UnobservedJurisdiction(string code) { await Child(code, "TEST"); definition!["jurisdictionRules"]!.AsArray().Add(ObservationInput(Id(jurisdictions[code]), false)); definition = await Update("holiday-definitions", definition); }
    [Given("sibling jurisdiction {string} inherits the national rule")]
    public Task Sibling(string code) => Child(code, "TEST");
    [When("I generate holidays for each jurisdiction for {int}")]
    public async Task AllJurisdictions(int year) { foreach (var pair in jurisdictions) generatedJurisdictions[pair.Key] = await Generate(Id(pair.Value), year); }
    [Then("{string} has no occurrence of that definition")]
    public void UnobservedNoOccurrence(string code) => Assert.Empty(generatedJurisdictions[code]["items"]!.AsArray());
    [Then("{string} has original date {string} observed on {string}")]
    public void JurisdictionDates(string code, string original, string observed) { var item = Assert.Single(generatedJurisdictions[code]["items"]!.AsArray()); Assert.Equal(original, item!["calculatedDate"]!.GetValue<string>()); Assert.Equal(observed, item["observedDate"]!.GetValue<string>()); }
    [Given("{string} inherits through {string} from the national jurisdiction")]
    public async Task Inherits(string local, string state) { await Child(state, "TEST"); await Child(local, state); }
    [Given("{string} has a sacred-date override named {string} effective from {string} through {string}")]
    public async Task EffectiveOverride(string local, string name, string from, string to) { definition!["jurisdictionRules"]!.AsArray().Add(ObservationInput(Id(jurisdictions[local]), substitution: "sacredDate", localName: name, from: from, to: to)); definition = await Update("holiday-definitions", definition); }
    [When("I preview {string} for {int} through {int}")]
    public async Task PreviewJurisdiction(string code, int from, int to) { for (var year = from; year <= to; year++) generatedYears[year] = await Generate(Id(jurisdictions[code]), year); }
    [Then("the 2027 occurrence is named {string} and observed on {string}")]
    public void OverrideDate(string name, string date) { var item = Assert.Single(generatedYears[2027]["items"]!.AsArray()); Assert.Equal(name, item!["name"]!.GetValue<string>()); Assert.Equal(date, item["observedDate"]!.GetValue<string>()); }
    [Then("the {int} occurrence uses the national name and Monday substitution")]
    public void NationalDate(int year) { var item = Assert.Single(generatedYears[year]["items"]!.AsArray()); Assert.Equal("National fixture", item!["name"]!.GetValue<string>()); Assert.Equal(year == 2026 ? "2026-12-25" : "2028-12-25", item["observedDate"]!.GetValue<string>()); }
    [Given("an observed January 1 holiday with Friday substitution")]
    public async Task JanuaryFriday() { await SavedCalendar(); var input = DefinitionInput(Id(jurisdictions["STATE"])); Calendars.TestSupport.CalendarTestDocuments.FixedObservedRule(input, 1, 1, "moveToFriday"); definition = await Create("holiday-definitions", input); }
    [When("I view December 2021 through January 2022")]
    public async Task CrossYear() => responseData = await Dates(calendars["Workshop"], "2021-12-01", "2022-01-31");
    [Then("original date {string} is visible observed on {string}")]
    public void CrossYearDates(string original, string observed) => Assert.Contains(responseData!["items"]!.AsArray().SelectMany(d => d!["holidays"]!.AsArray()), h => h!["calculatedDate"]!.GetValue<string>() == original && h["observedDate"]!.GetValue<string>() == observed);
    [Then("it is included when I request only {string}")]
    public async Task CrossYearSingle(string date) { var dates = await Dates(calendars["Workshop"], date, date); Assert.Single(dates["items"]![0]!["holidays"]!.AsArray()); }
    [Given("a caller using Calendar's public capability boundary")]
    public async Task Caller() => await SavedCalendar();
    [When("a referenced record is missing or validation fails")]
    public async Task MissingReference() { var input = CalendarInput(Guid.NewGuid().ToString()); response = await client.PostAsJsonAsync("/api/calendars", input); responseData = await response.Content.ReadFromJsonAsync<JsonObject>(); }
    [Then("a typed expected failure is returned with useful problem details")]
    public void ProblemDetails() { Assert.Equal(HttpStatusCode.BadRequest, response!.StatusCode); Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType); Assert.Equal("validation_failed", responseData!["code"]!.GetValue<string>()); Assert.NotNull(responseData["errors"]); }
    [When("a catalog change is cancelled before committing")]
    public async Task CancelChange()
    {
        using var cancellation = new CancellationTokenSource(); var catalog = new SqliteCalendarCatalog(Path.Combine(directory, "catalog.db")); var before = await catalog.ReadAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => catalog.ChangeAsync(snapshot => { var input = new RecordData { Name = "Cancelled", Code = "CANCELLED", Type = "federal", DefaultTimeZone = "Australia/Brisbane", IsActive = true }; var change = CatalogRules.Save(snapshot, "jurisdictions", input); cancellation.Cancel(); return change; }, cancellation.Token));
        var after = await catalog.ReadAsync(); Assert.Equal(before.Entries.Select(e => e.Id), after.Entries.Select(e => e.Id)); cancelled = true;
    }
    [Then("cancellation completes without a partial saved change")]
    public void NoPartial() => Assert.True(cancelled);
    [Given("I saved jurisdictions, holiday definitions, observation rules, calendars and calendar holidays")]
    public async Task SaveDurable() { await SavedCalendar(); definition = await Create("holiday-definitions", DefinitionInput(Id(jurisdictions["STATE"]))); await CreateHoliday("Shutdown", "2026-12-24", "Workshop"); foreach (var item in new[] { ("jurisdictions", jurisdictions["STATE"]), ("calendars", calendars["Workshop"]), ("holiday-definitions", definition), ("calendar-holidays", holiday!) }) durable.Add(item); previousGenerated = await Generate(Id(jurisdictions["STATE"]), 2027); }
    [When("the Calendar service stops and restarts with the same durable storage")]
    public void Restart() { client.Dispose(); host.Dispose(); host = new(Path.Combine(directory, "catalog.db")); client = host.CreateClient(); }
    [Then("all saved records and their versions are available")]
    public async Task DurableAvailable() { foreach (var item in durable) Assert.True(JsonNode.DeepEquals(item.Record, await Read(item.Collection, item.Record))); }
    [Then("a 2027 preview gives the same results")]
    public async Task SamePreview() => Assert.True(JsonNode.DeepEquals(previousGenerated, await Generate(Id(jurisdictions["STATE"]), 2027)));
    [Then("an unrelated new caller needs no server-side interaction session")]
    public async Task UnrelatedCaller() { using var another = host.CreateClient(); Assert.Equal(HttpStatusCode.OK, (await another.GetAsync("/api/calendars")).StatusCode); Assert.Empty(another.DefaultRequestHeaders); }
    [Given("two editors read the same saved {string} version")]
    public async Task TwoEditors(string record)
    {
        await SaveDurable(); concurrentCollection = record switch { "jurisdiction" => "jurisdictions", "holiday definition" or "observation rule" => "holiday-definitions", "calendar" => "calendars", "calendar holiday" => "calendar-holidays", _ => throw new ArgumentException(record) }; saved = Copy(durable.Single(x => x.Collection == concurrentCollection).Record); stale = Copy(saved); if (record == "observation rule") collection = "observation";
    }
    [When("the first editor saves a valid change")]
    public async Task FirstEditor() { var item = Copy(saved!); if (collection == "observation") item["jurisdictionRules"]![0]!["notes"] = "First editor"; else item["name"] = "First editor"; firstSave = await Update(concurrentCollection, item); }
    [When("the second editor saves, or deletes or retires, using the old version")]
    public async Task SecondEditor()
    {
        response = await client.PutAsJsonAsync($"/api/{concurrentCollection}/{Id(stale!)}", stale);
        // Calendars are retired, never deleted (event delivery AC-8).
        var removal = concurrentCollection == "calendars"
            ? await client.PostAsJsonAsync($"/api/calendars/{Id(stale!)}/retire", new { version = stale!["version"]!.GetValue<long>() })
            : await client.DeleteAsync($"/api/{concurrentCollection}/{Id(stale!)}?version={stale!["version"]}");
        Assert.Equal(HttpStatusCode.Conflict, removal.StatusCode);
    }
    [Then("the second change reports a conflict")]
    public void Conflict() => Assert.Equal(HttpStatusCode.Conflict, response!.StatusCode);
    [Then("the first editor's saved record remains unchanged")]
    public async Task FirstPreserved() => Assert.True(JsonNode.DeepEquals(firstSave, await Read(concurrentCollection, firstSave!)));
    [Given("the relationship {string} exists")]
    public async Task ReferenceRelationship(string value) { relationship = value; await SaveDurable(); if (value == "a jurisdiction has a child jurisdiction") await Child("LOCAL", "STATE"); }
    [When("I delete {string}")]
    public async Task DeleteParent(string parent) { collection = parent == "jurisdiction" ? "jurisdictions" : "calendars"; saved = parent == "jurisdiction" ? jurisdictions["STATE"] : calendars["Workshop"]; response = await client.DeleteAsync($"/api/{collection}/{Id(saved)}?version={saved["version"]}"); responseData = await response.Content.ReadFromJsonAsync<JsonObject>(); }
    [Then("deletion reports that the record is in use")]
    public void InUse() { Assert.Equal(HttpStatusCode.Conflict, response!.StatusCode); Assert.Equal("record_in_use", responseData!["code"]!.GetValue<string>()); }
    [Then("both records remain available")]
    public async Task ReferencesRemain() { Assert.True(JsonNode.DeepEquals(saved, await Read(collection, saved!))); var referenced = relationship == "a jurisdiction has a child jurisdiction" ? jurisdictions["LOCAL"] : relationship == "a calendar uses a jurisdiction" ? calendars["Workshop"] : holiday!; Assert.NotNull(await Read(relationship == "a jurisdiction has a child jurisdiction" ? "jurisdictions" : relationship == "a calendar uses a jurisdiction" ? "calendars" : "calendar-holidays", referenced)); }
    [Given("a calendar has one custom holiday and no generated holidays")]
    public async Task DependencyOrder() { await TwoCalendars("Workshop", "Other"); await CreateHoliday("Shutdown", "2026-12-24", "Workshop"); await Create("calendar-holidays", HolidayInput(Id(calendars["Other"]), "Other holiday")); }
    [When("I delete the calendar")]
    public async Task DeleteCalendar() { response = await client.DeleteAsync($"/api/calendars/{Id(calendars["Workshop"])}?version={calendars["Workshop"]["version"]}"); responseData = await response.Content.ReadFromJsonAsync<JsonObject>(); }
    [Then("deletion reports that calendars are retired instead")]
    public async Task RetireInstead() { Assert.Equal(HttpStatusCode.MethodNotAllowed, response!.StatusCode); Assert.Equal("retire_instead", responseData!["code"]!.GetValue<string>()); Assert.False((await Read("calendars", calendars["Workshop"]))["isRetired"]!.GetValue<bool>()); }
    [When("I retire the calendar using its displayed version")]
    public async Task RetireCalendar() { response = await client.PostAsJsonAsync($"/api/calendars/{Id(calendars["Workshop"])}/retire", new { version = calendars["Workshop"]["version"]!.GetValue<long>() }); Assert.Equal(HttpStatusCode.OK, response.StatusCode); calendars["Workshop"] = (await response.Content.ReadFromJsonAsync<JsonObject>())!; Assert.True(calendars["Workshop"]["isRetired"]!.GetValue<bool>()); }
    [Then("the calendar is listed only when retired calendars are shown")]
    public async Task RetiredListing()
    {
        static IEnumerable<string> Names(JsonObject page) => page["items"]!.AsArray().Select(i => i!["name"]!.GetValue<string>());
        Assert.DoesNotContain("Workshop", Names(await List("calendars")));
        Assert.Contains("Workshop", Names(await List("calendars", "?includeRetired=true")));
    }
    [Then("the retired calendar keeps its holiday and date queries")]
    public async Task RetiredKeepsHolidays()
    {
        Assert.Equal("Shutdown", (await Read("calendar-holidays", holiday!))["name"]!.GetValue<string>());
        var days = (await List($"calendars/{Id(calendars["Workshop"])}/dates", "?from=2026-12-24&to=2026-12-24"))["items"]!.AsArray();
        Assert.Contains(Assert.Single(days)!["holidays"]!.AsArray(), h => h!["name"]!.GetValue<string>() == "Shutdown");
    }
    [Then("the retired calendar can be neither changed nor retired again")]
    public async Task RetiredIsFinal()
    {
        var retired = calendars["Workshop"];
        var change = retired.DeepClone().AsObject(); change["name"] = "Revived";
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/calendars/{Id(retired)}", change)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/calendars/{Id(retired)}/retire", new { version = retired["version"]!.GetValue<long>() })).StatusCode);
        Assert.True(JsonNode.DeepEquals(retired, await Read("calendars", retired)));
    }
    [Then("other calendars and their holidays remain available")]
    public async Task OtherAvailable() { Assert.NotNull(await Read("calendars", calendars["Other"])); Assert.Single((await List("calendar-holidays", $"?calendarId={Id(calendars["Other"])}"))["items"]!.AsArray()); }
}
