using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyShell.Organisation;
using MyShell.OrganisationDomain;
using Xunit;

namespace Organisation.Tests;

public sealed class OrganisationHost : WebApplicationFactory<Program>
{
    public string DatabasePath { get; } = Path.Combine(Path.GetTempPath(), "myshell-organisation-tests", Guid.NewGuid().ToString("N"), "organisation.db");
    private readonly string? overridePath;
    public OrganisationHost(string? databasePath = null) => overridePath = databasePath;

    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.ConfigureAppConfiguration((_, config) =>
        config.AddInMemoryCollection(new Dictionary<string, string?> { ["MYSHELL_STANDALONE"] = "true", ["ORGANISATION_DATA_PATH"] = overridePath ?? DatabasePath }));

    /// <summary>Stands in for People's and Calendar's event streams, which slice 1 does not receive (see Delivery slices).</summary>
    public async Task Replicate(Func<Structure, Structure> apply)
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IOrganisationStore>().ChangeAsync(s => new Result<Structure>.Accepted(apply(s)));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        var folder = Path.GetDirectoryName(DatabasePath)!;
        if (disposing && overridePath is null && Directory.Exists(folder)) Directory.Delete(folder, true);
    }
}

public class HttpTests
{
    private static async Task<JsonObject> Created(HttpClient client, string path, object body)
    {
        var response = await client.PostAsJsonAsync(path, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static async Task<JsonObject> Ok(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal(code, problem["code"]!.GetValue<string>());
    }

    private static string Id(JsonNode node) => node["id"]!.GetValue<string>();
    private static long Revision(JsonNode node) => node["revision"]!.GetValue<long>();

    [Fact]
    public async Task The_manifest_declares_four_views_with_unique_commands_and_each_view_serves_html()
    {
        using var host = new OrganisationHost();
        using var client = host.CreateClient();

        var manifest = (await client.GetFromJsonAsync<JsonObject>("/widget.json"))!;

        Assert.Equal("organisation", manifest["id"]!.GetValue<string>());
        var views = manifest["views"]!.AsArray().Select(v => v!["id"]!.GetValue<string>()).ToArray();
        Assert.Equal(["structure", "unit", "locations", "reporting-line"], views);
        var commands = manifest["views"]!.AsArray().SelectMany(v => v!["commands"]!.AsArray()).ToArray();
        Assert.Equal(commands.Length, commands.Select(c => c!["id"]!.GetValue<string>()).Distinct().Count());
        Assert.Contains(commands, c => c!["id"]!.GetValue<string>() == "load-sample-organisation" && c["developerOnly"]!.GetValue<bool>());
        foreach (var view in views) Assert.Equal("text/html", (await client.GetAsync("/views/" + view)).Content.Headers.ContentType!.MediaType);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/views/unknown")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task Every_declared_command_is_wired_in_the_page_the_views_load()
    {
        using var host = new OrganisationHost();
        using var client = host.CreateClient();

        var html = await client.GetStringAsync("/views/structure");
        Assert.Contains("src=\"/organisation.js\"", html);
        var page = await client.GetStringAsync("/organisation.js");
        var manifest = (await client.GetFromJsonAsync<JsonObject>("/widget.json"))!;
        foreach (var command in manifest["views"]!.AsArray().SelectMany(v => v!["commands"]!.AsArray()))
            Assert.Contains($"\"{command!["id"]!.GetValue<string>()}\"", page);
    }

    [Fact]
    public async Task Units_are_created_changed_from_a_date_corrected_and_closed_with_problem_codes()
    {
        using var host = new OrganisationHost();
        using var client = host.CreateClient();

        var unit = await Created(client, "/api/units", new { code = "PAY", name = "Payroll", type = "team", effectiveFrom = "2026-01-01" });
        await AssertProblem(await client.PostAsJsonAsync("/api/units", new { code = "pay", name = "Again", type = "team", effectiveFrom = "2026-01-01" }), HttpStatusCode.BadRequest, "duplicate_code");
        await AssertProblem(await client.PostAsJsonAsync("/api/units", new { code = "", name = "Blank", type = "team", effectiveFrom = "2026-01-01" }), HttpStatusCode.BadRequest, "validation_failed");

        var changed = await Ok(await client.PutAsJsonAsync($"/api/units/{Id(unit)}", new { revision = 1, effectiveFrom = "2026-03-01", code = "PAY", name = "Pay Services", type = "team" }));
        Assert.Equal(2, Revision(changed));
        await AssertProblem(await client.PutAsJsonAsync($"/api/units/{Id(unit)}", new { revision = 1, effectiveFrom = "2026-03-01", code = "PAY", name = "Clash", type = "team" }), HttpStatusCode.Conflict, "stale_revision");

        await Ok(await client.PutAsJsonAsync($"/api/units/{Id(unit)}/versions/2026-01-01", new { revision = 2, code = "PAY", name = "Payroll Team", type = "team" }));
        var history = (await client.GetFromJsonAsync<JsonObject>($"/api/units/{Id(unit)}"))!;
        Assert.Equal(["Payroll Team", "Pay Services"], history["versions"]!.AsArray().Select(v => v!["details"]!["name"]!.GetValue<string>()));

        var february = (await client.GetFromJsonAsync<JsonArray>("/api/units?asAt=2026-02-01"))!;
        Assert.Equal("Payroll Team", Assert.Single(february)!["details"]!["name"]!.GetValue<string>());

        await Ok(await client.PostAsJsonAsync($"/api/units/{Id(unit)}/close", new { revision = 3, lastDay = "2026-06-30" }));
        Assert.Empty((await client.GetFromJsonAsync<JsonArray>("/api/units?asAt=2026-07-01"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/units/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task A_placed_person_has_a_reporting_line_with_names_through_the_api()
    {
        using var host = new OrganisationHost();
        using var client = host.CreateClient();
        var (ann, bob) = (PersonId.New(), PersonId.New());
        await host.Replicate(s => s.KnowPerson(ann, 1, Name.Parse("Ann Lee")!.Value, new DateOnly(2026, 1, 1), null).KnowPerson(bob, 1, Name.Parse("Bob Roy")!.Value, new DateOnly(2026, 1, 1), null));

        var unit = await Created(client, "/api/units", new { code = "OPS", name = "Operations", type = "department", effectiveFrom = "2026-01-01" });
        var lead = await Created(client, "/api/positions", new { code = "LEAD", title = "Operations lead", fte = 1.0, unit = Id(unit), isHead = true, effectiveFrom = "2026-01-01" });
        var staff = await Created(client, "/api/positions", new { code = "STAFF", title = "Officer", fte = 1.0, unit = Id(unit), isHead = false, effectiveFrom = "2026-01-01" });
        var site = await Created(client, "/api/locations", new { code = "BNE", name = "Brisbane", type = "site", timeZone = "Australia/Brisbane", effectiveFrom = "2026-01-01" });
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/unit-locations", new { unit = Id(unit), location = Id(site), from = "2026-01-01" })).StatusCode);
        await Created(client, "/api/placements", new { person = ann.Value, position = Id(lead), location = Id(site), fte = 1.0, type = "substantive", isPrimary = true, start = "2026-01-01" });
        await Created(client, "/api/placements", new { person = bob.Value, position = Id(staff), location = Id(site), fte = 1.0, type = "substantive", isPrimary = true, start = "2026-01-01" });
        await AssertProblem(await client.PostAsJsonAsync("/api/placements", new { person = Guid.NewGuid(), position = Id(staff), location = Id(site), fte = 1.0, type = "substantive", isPrimary = true, start = "2026-01-01" }), HttpStatusCode.BadRequest, "unknown_person");

        var line = (await client.GetFromJsonAsync<JsonObject>($"/api/people/{bob.Value}/reporting-line?asAt=2026-03-01"))!;

        Assert.Equal("LEAD", line["managingPosition"]!["code"]!.GetValue<string>());
        Assert.Equal("Ann Lee", Assert.Single(line["managers"]!.AsArray())!["name"]!.GetValue<string>());
        Assert.Equal("unitHead", Assert.Single(line["steps"]!.AsArray())!["reason"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/people/{Guid.NewGuid()}/reporting-line?asAt=2026-03-01")).StatusCode);
        var people = (await client.GetFromJsonAsync<JsonArray>("/api/people"))!;
        Assert.Equal(["Ann Lee", "Bob Roy"], people.Select(p => p!["name"]!.GetValue<string>()).Order());
    }

    [Fact]
    public async Task Facts_and_the_snapshot_are_served_and_everything_survives_a_restart()
    {
        using var host = new OrganisationHost();
        using (var client = host.CreateClient())
        {
            await Created(client, "/api/units", new { code = "A", name = "A", type = "company", effectiveFrom = "2026-01-01" });

            var facts = (await client.GetFromJsonAsync<JsonArray>("/api/facts?after=0"))!;
            var fact = Assert.Single(facts)!;
            Assert.Equal((1, "orgUnit.created", "2026-01-01"), (fact["position"]!.GetValue<int>(), fact["type"]!.GetValue<string>(), fact["effective"]!.GetValue<string>()));
            Assert.Equal("A", fact["data"]!["details"]!["code"]!.GetValue<string>());

            var snapshot = (await client.GetFromJsonAsync<JsonObject>("/api/snapshot"))!;
            Assert.Equal(1, snapshot["position"]!.GetValue<int>());
            Assert.Single(snapshot["structure"]!["units"]!.AsArray());
        }
        using var restarted = new OrganisationHost(host.DatabasePath);
        using var second = restarted.CreateClient();
        Assert.Single((await second.GetFromJsonAsync<JsonArray>("/api/units?asAt=2026-01-01"))!);
    }

    [Fact]
    public async Task The_snapshot_carries_every_persons_reporting_line_and_designation_timeline_shaped_as_the_published_facts()
    {
        using var host = new OrganisationHost();
        using var client = host.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/sample", null)).StatusCode);

        var snapshot = (await client.GetFromJsonAsync<JsonObject>("/api/snapshot"))!;
        var published = (await client.GetFromJsonAsync<JsonArray>("/api/facts?after=0&limit=500"))!;
        var lines = snapshot["reportingLines"]!.AsArray();
        var designations = snapshot["designations"]!.AsArray();

        Assert.NotNull(snapshot["structure"]);
        Assert.True(lines.Count >= 24);
        Assert.Equal(3, designations.Where(d => d!["held"]!.GetValue<bool>()).Select(d => d!["person"]!.GetValue<string>()).Distinct().Count());
        // Each entry is exactly what the matching event carries, so a consumer reads both the same way.
        static string Keys(JsonNode node) => string.Join(",", node.AsObject().Select(p => p.Key).Order());
        Assert.Equal(Keys(published.First(f => f!["type"]!.GetValue<string>() == "reportingLine.changed")!["data"]!), Keys(lines[0]!));
        Assert.Equal(Keys(published.First(f => f!["type"]!.GetValue<string>() == "designation.changed")!["data"]!), Keys(designations[0]!));
        Assert.Equal("reportingLine.changed", lines[0]!["type"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_sample_organisation_loads_once_and_a_second_load_adds_nothing()
    {
        using var host = new OrganisationHost();
        using var client = host.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/sample", null)).StatusCode);
        var units = (await client.GetFromJsonAsync<JsonArray>("/api/units"))!.Count;
        var facts = (await client.GetFromJsonAsync<JsonObject>("/api/snapshot"))!["position"]!.GetValue<long>();
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/sample", null)).StatusCode);

        Assert.Equal(11, units);
        Assert.Equal(units, (await client.GetFromJsonAsync<JsonArray>("/api/units"))!.Count);
        Assert.Equal(facts, (await client.GetFromJsonAsync<JsonObject>("/api/snapshot"))!["position"]!.GetValue<long>());
        Assert.Equal(25, (await client.GetFromJsonAsync<JsonArray>("/api/people"))!.Count);
    }
}
