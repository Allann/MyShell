using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using NATS.Client.Core;
using NATS.Client.JetStream;
using NATS.Net;
using Xunit;
using static EventDelivery.EndToEnd.EndToEndRuntime;

namespace EventDelivery.EndToEnd;

/// <summary>
/// Event delivery end to end: the real runtime, its broker and real Calendar and Organisation containers
/// (AC-1, AC-2, AC-6, and AC-14's live feed). Calendar → Organisation over NATS JetStream.
/// </summary>
[Collection("end to end")]
public sealed class CalendarToOrganisationTests
{
    private static readonly int CalendarPort = MyShell.Calendars.CalendarDefinition.Hosting.ContainerPort;
    private static readonly int OrganisationPort = MyShell.Organisation.OrganisationDefinition.Hosting.ContainerPort;

    private static async Task<JsonObject> Created(HttpClient client, string path, JsonObject body)
    {
        var response = await client.PostAsJsonAsync(path, body);
        Assert.True(response.StatusCode == HttpStatusCode.Created, $"POST {path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static string Id(JsonObject record) => record["id"]!.GetValue<string>();

    private static async Task<JsonObject> CreateCalendarAsync(HttpClient calendar, string jurisdiction, string name, bool isActive = true) =>
        await Created(calendar, "/api/calendars", new JsonObject
        {
            ["name"] = name, ["primaryJurisdictionId"] = jurisdiction, ["timeZone"] = "Australia/Brisbane", ["workingDays"] = 31,
            ["workingDayStart"] = 8, ["workingDayEnd"] = 17, ["isActive"] = isActive,
        });

    private static Task<JsonObject> CreateJurisdictionAsync(HttpClient calendar) => Created(calendar, "/api/jurisdictions", new JsonObject
    {
        ["code"] = "E2E", ["name"] = "End to end", ["type"] = "federal", ["parentJurisdictionId"] = null, ["defaultTimeZone"] = "Australia/Brisbane", ["isActive"] = true,
    });

    /// <summary>Calendar's calendars as it publishes them: id, name and active state.</summary>
    private static async Task<string[]> PublishedAsync(HttpClient calendar) =>
        [.. (await ReadSnapshotAsync(calendar, "/api/snapshot"))!["calendars"]!.AsArray()
            .Select(c => $"{c!["id"]} {c["name"]} active={c["isActive"]} retired={c["isRetired"]}").Order()];

    /// <summary>Organisation's copy of Calendar's calendars, in the same form.</summary>
    private static async Task<string[]> CopiedAsync(HttpClient organisation) =>
        [.. (await organisation.GetFromJsonAsync<JsonArray>("/api/calendars"))!
            .Select(c => $"{c!["id"]} {c["name"]} active={c["isActive"]} retired={c["isRetired"]}").Order()];

    private static async Task AgreeAsync(HttpClient calendar, HttpClient organisation, string what) =>
        await UntilAsync(async () =>
        {
            var (published, copied) = (await PublishedAsync(calendar), await CopiedAsync(organisation));
            return published.Length > 0 && published.SequenceEqual(copied) ? published : null;
        }, what);

    [Fact]
    public async Task Organisation_installed_after_Calendar_bootstraps_from_its_snapshot_then_follows_its_events()
    {
        await using var runtime = await StartAsync();
        using var calendar = await runtime.WidgetClientAsync(await runtime.InstallAsync("calendars"), CalendarPort);
        var jurisdiction = Id(await CreateJurisdictionAsync(calendar));
        var workshop = await CreateCalendarAsync(calendar, jurisdiction, "Workshop");
        await CreateCalendarAsync(calendar, jurisdiction, "Office", isActive: false);

        using var organisation = await runtime.WidgetClientAsync(await runtime.InstallAsync("organisation"), OrganisationPort);
        await AgreeAsync(calendar, organisation, "Organisation's copy to match Calendar's snapshot");

        workshop["name"] = "Workshop renamed";
        (await calendar.PutAsJsonAsync($"/api/calendars/{Id(workshop)}", workshop)).EnsureSuccessStatusCode();
        await AgreeAsync(calendar, organisation, "the rename to reach Organisation");
        Assert.Contains(await CopiedAsync(organisation), c => c.Contains("Workshop renamed", StringComparison.Ordinal));

        // Developer tools: the runtime saw the events cross the broker, envelope only.
        var snapshot = await runtime.SnapshotAsync();
        Assert.Equal("provisioned", snapshot["broker"]!.GetValue<string>());
        var events = snapshot["events"]!.AsArray().OfType<JsonObject>().ToList();
        Assert.Contains(events, e => e["source"]!.GetValue<string>() == "calendars" && e["type"]!.GetValue<string>() == "calendar.changed");
        Assert.All(events, e => Assert.Equal(["id", "sequence", "source", "time", "type"], e.Select(p => p.Key).Order()));
        Assert.Equal("connected", (await organisation.GetFromJsonAsync<JsonObject>("/health"))!["events"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_calendar_retired_while_Organisation_is_stopped_is_flagged_once_Organisation_starts_again()
    {
        await using var runtime = await StartAsync();
        using var calendar = await runtime.WidgetClientAsync(await runtime.InstallAsync("calendars"), CalendarPort);
        var jurisdiction = Id(await CreateJurisdictionAsync(calendar));
        var aussie = await CreateCalendarAsync(calendar, jurisdiction, "Aussie");
        var installed = await runtime.InstallAsync("organisation");
        using (var organisation = await runtime.WidgetClientAsync(installed, OrganisationPort))
        {
            await AgreeAsync(calendar, organisation, "Organisation to know Aussie");
            await Created(organisation, "/api/locations", new JsonObject
            {
                ["code"] = "BNE", ["name"] = "Brisbane", ["type"] = "site", ["calendar"] = Id(aussie), ["effectiveFrom"] = "2026-01-01",
            });
        }

        await Podman("stop", "--time", "2", ContainerOf(installed));
        (await calendar.PostAsJsonAsync($"/api/calendars/{Id(aussie)}/retire", new { version = aussie["version"]!.GetValue<long>() })).EnsureSuccessStatusCode();
        await Podman("start", ContainerOf(installed));

        using var restarted = await runtime.WidgetClientAsync(installed, OrganisationPort);
        await UntilAsync(async () =>
        {
            try
            {
                var brisbane = (await restarted.GetFromJsonAsync<JsonArray>("/api/locations?asAt=2026-01-01"))!.Single()!;
                return brisbane["needsAttention"]!.GetValue<bool>() ? brisbane : null;
            }
            catch (HttpRequestException) { return null; }
        }, "Brisbane to need attention");
    }

    [Fact]
    public async Task Uninstalling_Organisation_removes_only_its_broker_access_and_Calendar_keeps_publishing()
    {
        await using var runtime = await StartAsync();
        using var calendar = await runtime.WidgetClientAsync(await runtime.InstallAsync("calendars"), CalendarPort);
        var installed = await runtime.InstallAsync("organisation");
        var organisationPassword = runtime.BrokerPassword(runtime.InstallationOf(installed));
        await using (var admin = await runtime.BrokerAsync())
            Assert.Equal(["organisation"], await ConsumersAsync(admin.CreateJetStreamContext(), "calendars"));

        await runtime.UninstallAsync("organisation");

        await using (var admin = await runtime.BrokerAsync())
        {
            var js = admin.CreateJetStreamContext();
            await UntilAsync(async () => (await ConsumersAsync(js, "calendars")).Length == 0 ? true : (bool?)null, "Organisation's consumer to be removed");
            Assert.Equal("calendars", (await js.GetStreamAsync("calendars")).Info.Config.Name);
        }
        await using (var former = await runtime.BrokerAsync("organisation", organisationPassword))
            await Assert.ThrowsAnyAsync<NatsException>(async () => await former.ConnectAsync());

        var jurisdiction = Id(await CreateJurisdictionAsync(calendar));
        await CreateCalendarAsync(calendar, jurisdiction, "After uninstall");
        await UntilAsync(async () => (await runtime.SnapshotAsync())["events"]!.AsArray()
            .Any(e => e!["source"]!.GetValue<string>() == "calendars" && e["type"]!.GetValue<string>() == "calendar.created") ? true : (bool?)null,
            "Calendar's event to cross the broker after Organisation left");
    }

    private static async Task<string[]> ConsumersAsync(INatsJSContext js, string stream)
    {
        var names = new List<string>();
        await foreach (var name in js.ListConsumerNamesAsync(stream)) names.Add(name);
        return [.. names.Order()];
    }
}
