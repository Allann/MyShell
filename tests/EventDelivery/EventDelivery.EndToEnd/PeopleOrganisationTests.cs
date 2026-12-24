using MyShell.WidgetContracts;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;
using static EventDelivery.EndToEnd.EndToEndRuntime;

namespace EventDelivery.EndToEnd;

/// <summary>
/// People slice 2 end to end: the real runtime, its broker and real People and Organisation containers, in both install
/// orders (S2-1 to S2-5, S2-7). People follows Organisation's reporting lines and designations; Organisation follows People's
/// person events; each bootstraps from the other's snapshot, People's in more than one page.
/// </summary>
[Collection("end to end")]
public sealed class PeopleOrganisationTests
{
    private static readonly int PeoplePort = MyShell.People.PeopleDefinition.Hosting.ContainerPort;
    private static readonly int OrganisationPort = MyShell.Organisation.OrganisationDefinition.Hosting.ContainerPort;
    private static readonly string Today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task<JsonObject> Ok(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        Assert.True(response.StatusCode == expected, $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    /// <summary>A client the runtime of a shared installation would identify as <paramref name="subject"/>, so never as a local owner.</summary>
    private static HttpClient As(HttpClient people, string subject)
    {
        var client = new HttpClient { BaseAddress = people.BaseAddress, Timeout = TimeSpan.FromSeconds(10) };
        // Everything the runtime would send for the local owner, its secret included, but for another login.
        foreach (var (name, values) in people.DefaultRequestHeaders) client.DefaultRequestHeaders.TryAddWithoutValidation(name, values);
        client.DefaultRequestHeaders.Remove(IdentityHeaders.Subject);
        client.DefaultRequestHeaders.Add(IdentityHeaders.Subject, subject);
        client.DefaultRequestHeaders.Remove(IdentityHeaders.LocalOwner);
        return client;
    }

    private static async Task<JsonObject> MeAsync(HttpClient people, string subject)
    {
        using var client = As(people, subject);
        return (await client.GetFromJsonAsync<JsonObject>("/api/me"))!;
    }

    private static async Task<JsonObject> FindAsync(HttpClient people, string name) =>
        (await people.GetFromJsonAsync<JsonObject>($"/api/people?text={Uri.EscapeDataString(name)}"))!["items"]!.AsArray().Single()!.AsObject();

    /// <summary>People's published profiles, every page, as Organisation should show them.</summary>
    /// <summary>How a login sees a person: the Finance Manager, who holds no HR, sees a Finance Officer at manager level.</summary>
    private static async Task<string> SeenAsync(HttpClient people, string subject, string name)
    {
        using var client = As(people, subject);
        return (await FindAsync(client, name))["visibility"]!.GetValue<string>();
    }

    private static async Task<string[]> PublishedAsync(HttpClient people)
    {
        var shown = new List<string>();
        for (var page = 1; ; page++)
        {
            var snapshot = (await ReadSnapshotAsync(people, $"/api/snapshot?page={page}"))!;
            shown.AddRange(snapshot["profiles"]!.AsArray().Select(p =>
                $"{p!["id"]} {p["displayName"]}{(p["deleted"]!.GetValue<bool>() ? " (deleted)" : "")} {p["start"]}..{p["end"]}"));
            if (page * snapshot["size"]!.GetValue<int>() >= snapshot["total"]!.GetValue<int>()) return [.. shown.Order()];
        }
    }

    /// <summary>Organisation's copy of People's people, in the same form.</summary>
    private static async Task<string[]> CopiedAsync(HttpClient organisation) =>
        [.. (await organisation.GetFromJsonAsync<JsonArray>("/api/people"))!.Select(p => $"{p!["id"]} {p["name"]} {p["start"]}..{p["end"]}").Order()];

    private static Task AgreeAsync(HttpClient people, HttpClient organisation, string what) =>
        UntilAsync(async () =>
        {
            var (published, copied) = (await PublishedAsync(people), await CopiedAsync(organisation));
            return published.Length > 0 && published.SequenceEqual(copied) ? published : null;
        }, what);

    private static Task UntilHrAsync(HttpClient people, string subject, bool hr, string what) =>
        UntilAsync(async () => (await MeAsync(people, subject))["hrRights"]!.GetValue<bool>() == hr ? true : (bool?)null, what);

    private static async Task<string> IdOfAsync(HttpClient organisation, string path, string code) =>
        (await organisation.GetFromJsonAsync<JsonArray>($"{path}?asAt={Today}"))!.Single(r => r!["details"]!["code"]!.GetValue<string>() == code)!["id"]!.GetValue<string>();

    /// <summary>Places a person, as a secondary placement, in a new position of the unit at the Brisbane office, from today.</summary>
    private static async Task<HttpResponseMessage> PlaceAsync(HttpClient organisation, string person, string unitCode, string positionCode)
    {
        var position = await Ok(await organisation.PostAsJsonAsync("/api/positions", new
        {
            code = positionCode, title = positionCode, fte = 1.0, unit = await IdOfAsync(organisation, "/api/units", unitCode), isHead = false, effectiveFrom = Today,
        }), HttpStatusCode.Created);
        return await organisation.PostAsJsonAsync("/api/placements", new
        {
            person, position = position["id"]!.GetValue<string>(), location = await IdOfAsync(organisation, "/api/locations", "BNE-L10"),
            fte = 1.0, type = "substantive", isPrimary = false, start = Today,
        });
    }

    private static async Task<bool> PlacedAsync(HttpClient organisation, string person, string asAt) =>
        (await organisation.GetFromJsonAsync<JsonArray>($"/api/placements?asAt={asAt}"))!.Any(p => p!["details"]!["person"]!.GetValue<string>() == person);

    [Fact]
    public async Task Organisation_installed_after_People_bootstraps_from_every_page_and_each_then_follows_the_other()
    {
        await using var runtime = await StartAsync();
        var installedPeople = await runtime.InstallAsync("people");
        using var people = await runtime.WidgetClientAsync(installedPeople, PeoplePort);
        await Ok(await people.PostAsync("/api/sample", null));
        // More than one snapshot page (100 profiles a page by default). The unfed sample's HR holders have ended bootstrap mode.
        using var grace = As(people, "grace.okafor");
        for (var i = 0; i < 101; i++)
            await Ok(await grace.PostAsJsonAsync("/api/people", new
            {
                legalGivenNames = "Extra", familyName = "Person " + (char)('A' + i / 26) + (char)('a' + i % 26), employmentType = "employee", start = "2025-01-01",
            }), HttpStatusCode.Created);

        using var organisation = await runtime.WidgetClientAsync(await runtime.InstallAsync("organisation"), OrganisationPort);
        await AgreeAsync(people, organisation, "Organisation's copy to match every page of People's snapshot");

        // Organisation's sample, once fed by People, places People's own people and adds none (S2-6).
        await Ok(await organisation.PostAsync("/api/sample", null));
        Assert.DoesNotContain(await CopiedAsync(organisation), p => p.Contains("(sample)", StringComparison.Ordinal));

        // S2-1: HR comes from Organisation's HR-designated unit, which ends bootstrap mode; managers see their reports.
        await UntilHrAsync(people, "daniel.kim", true, "Daniel Kim's HR rights from Organisation");
        Assert.False((await MeAsync(people, "administrator"))["bootstrap"]!.GetValue<bool>());
        Assert.Equal("manager", await SeenAsync(people, "liam.obrien", "Mei Chen"));

        // Placing someone in the HR unit gives them HR rights in People.
        var liam = Id(await FindAsync(people, "Liam O'Brien"));
        Assert.False((await MeAsync(people, "liam.obrien"))["hrRights"]!.GetValue<bool>());
        await Ok(await PlaceAsync(organisation, liam, "PC", "HR-E2E"), HttpStatusCode.Created);
        await UntilHrAsync(people, "liam.obrien", true, "Liam's HR rights after his HR placement");

        // A departure in People ends the person's placements in Organisation (AC-8).
        using var hr = As(people, "daniel.kim");
        var mei = await FindAsync(hr, "Mei Chen");
        var start = mei["profile"]!["start"]!.GetValue<string>();
        var lastDay = DateTime.Today.AddDays(-3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        await Ok(await hr.PutAsJsonAsync($"/api/people/{Id(mei)}/periods/{start}", new { revision = mei["revision"]!.GetValue<long>(), employmentType = mei["profile"]!["employmentType"]!.GetValue<string>(), start, end = lastDay }));
        await UntilAsync(async () => await PlacedAsync(organisation, Id(mei), lastDay) && !await PlacedAsync(organisation, Id(mei), Today) ? true : (bool?)null,
            "Mei Chen's placement to end on her last day");
        await AgreeAsync(people, organisation, "the departure to reach Organisation's copy");

        // S2-7 (Organisation AC-11): with People stopped, Organisation keeps working for the people it knows.
        await Podman("stop", "--time", "2", ContainerOf(installedPeople));
        Assert.NotEmpty((await organisation.GetFromJsonAsync<JsonArray>($"/api/units?asAt={Today}"))!);
        var sofia = (await organisation.GetFromJsonAsync<JsonArray>("/api/people"))!.Single(p => p!["name"]!.GetValue<string>() == "Sofia Rossi")!["id"]!.GetValue<string>();
        await Ok(await PlaceAsync(organisation, sofia, "FIN", "FIN-E2E"), HttpStatusCode.Created);
    }

    [Fact]
    public async Task People_installed_after_Organisation_bootstraps_its_replica_from_Organisations_snapshot_and_both_agree()
    {
        await using var runtime = await StartAsync();
        using var organisation = await runtime.WidgetClientAsync(await runtime.InstallAsync("organisation"), OrganisationPort);
        // Unfed, Organisation's sample seeds its own sample people.
        await Ok(await organisation.PostAsync("/api/sample", null));

        using var people = await runtime.WidgetClientAsync(await runtime.InstallAsync("people"), PeoplePort);
        await UntilHrAsync(people, "administrator", false, "People to leave bootstrap mode once Organisation's designations arrive");
        // On a personal PC nobody else can sign in as HR, so its owner keeps HR rights even while People is empty.
        Assert.True((await people.GetFromJsonAsync<JsonObject>("/api/me"))!["hrRights"]!.GetValue<bool>());
        // People's sample, once fed by Organisation, seeds no replica of its own (S2-6); the HR holders come from Organisation.
        await Ok(await people.PostAsync("/api/sample", null));
        await UntilHrAsync(people, "daniel.kim", true, "Daniel Kim's HR rights from Organisation's snapshot");
        Assert.Equal("manager", await SeenAsync(people, "liam.obrien", "Mei Chen"));

        // Organisation's sample people become People's: names and dates from People, nobody left unknown.
        await AgreeAsync(people, organisation, "Organisation's copy to match People's profiles");
    }

    private static string Id(JsonObject record) => record["id"]!.GetValue<string>();
}
