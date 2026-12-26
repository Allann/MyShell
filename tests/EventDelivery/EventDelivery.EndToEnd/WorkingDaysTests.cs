using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;
using static EventDelivery.EndToEnd.EndToEndRuntime;

namespace EventDelivery.EndToEnd;

/// <summary>
/// Leave slice 2b end to end: the real runtime, its broker and real Calendar, People, Organisation and Leave containers. Leave is
/// requested on Calendar's working days, also while Calendar is stopped (S2-11, S2-12); after Calendar is reinstalled Organisation
/// flags the location and Leave says why nothing can be requested, until HR chooses a new calendar (S2-13, S2-14).
/// </summary>
[Collection("end to end")]
public sealed class WorkingDaysTests
{
    private static readonly int CalendarPort = MyShell.Calendars.CalendarDefinition.Hosting.ContainerPort;
    private static readonly int PeoplePort = MyShell.People.PeopleDefinition.Hosting.ContainerPort;
    private static readonly int OrganisationPort = MyShell.Organisation.OrganisationDefinition.Hosting.ContainerPort;
    private static readonly int LeavePort = MyShell.Leave.LeaveDefinition.Hosting.ContainerPort;

    /// <summary>The containers' today: they run in UTC.</summary>
    private static readonly string Today = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task Ok(HttpResponseMessage response) =>
        Assert.True(response.IsSuccessStatusCode, $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");

    private static async Task<string?> BlockedAsync(HttpClient person) =>
        (await person.GetFromJsonAsync<JsonObject>("/api/my-leave"))!["requestsBlocked"]?.GetValue<string>();

    private static async Task<JsonNode> BrisbaneAsync(HttpClient organisation) =>
        (await organisation.GetFromJsonAsync<JsonArray>("/api/locations?asAt=" + Today))!
            .Single(l => l!["details"]!["code"]!.GetValue<string>() == "BNE")!;

    private static Task UntilTrueAsync(Func<Task<bool>> holds, string what) => UntilAsync(async () => await holds() ? true : (bool?)null, what);

    [Fact]
    public async Task Leave_counts_Calendars_working_days_and_recovers_after_Calendar_is_reinstalled()
    {
        await using var runtime = await StartAsync();
        var installedCalendar = await runtime.InstallAsync("calendars");
        using (var calendar = await runtime.WidgetClientAsync(installedCalendar, CalendarPort)) await Ok(await calendar.PostAsync("/api/samples/australian-holidays", null));
        using var people = await runtime.WidgetClientAsync(await runtime.InstallAsync("people"), PeoplePort);
        await Ok(await people.PostAsync("/api/sample", null));
        using var organisation = await runtime.WidgetClientAsync(await runtime.InstallAsync("organisation"), OrganisationPort);
        await UntilTrueAsync(async () => (await organisation.GetFromJsonAsync<JsonArray>("/api/calendars"))!.Count == 1 && (await organisation.GetFromJsonAsync<JsonArray>("/api/people"))!.Count > 0, "Organisation's copies");
        await Ok(await organisation.PostAsync("/api/sample", null));
        using var leave = await runtime.WidgetClientAsync(await runtime.InstallAsync("leave"), LeavePort);
        using var liam = As(leave, "liam.obrien");
        await UntilTrueAsync(async () => (await liam.GetFromJsonAsync<JsonObject>("/api/my-leave"))!["linked"]!.GetValue<bool>() && await BlockedAsync(liam) is null, "Liam to be able to request leave");

        // The sample's requests return with the working days (S2-16).
        await Ok(await leave.PostAsync("/api/sample", null));
        using var jack = As(leave, "jack.wilson");
        Assert.NotEmpty((await jack.GetFromJsonAsync<JsonObject>("/api/my-leave"))!["leave"]!["requests"]!.AsArray());

        // Christmas next year, with Calendar stopped: only the working days between the holidays count.
        await Podman("stop", "--time", "2", ContainerOf(installedCalendar));
        var year = DateTime.UtcNow.Year + 1;
        var response = await liam.PostAsJsonAsync("/api/requests/preview", new { type = "ANNUAL", from = $"{year}-12-25", to = $"{year}-12-26" });
        Assert.Contains("no working days", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        await Ok(await liam.PostAsJsonAsync("/api/requests/preview", new { type = "ANNUAL", from = $"{year}-12-20", to = $"{year}-12-26" }));

        // Reinstalled, Calendar has another "Aussie", under another id and with its positions starting over.
        await runtime.UninstallAsync("calendars");
        using var reinstalled = await runtime.WidgetClientAsync(await runtime.InstallAsync("calendars"), CalendarPort);
        await Ok(await reinstalled.PostAsync("/api/samples/australian-holidays", null));

        await UntilTrueAsync(async () => (await BrisbaneAsync(organisation))["needsAttention"]!.GetValue<bool>(), "Brisbane to need attention");
        await UntilTrueAsync(async () => await BlockedAsync(liam) is { } why && why.Contains("no longer exists", StringComparison.Ordinal), "Leave to say Liam's calendar is gone");
        var brisbane = await BrisbaneAsync(organisation);
        var replacement = await UntilAsync(async () => (await organisation.GetFromJsonAsync<JsonArray>("/api/calendars"))!.SingleOrDefault(c => !c!["isRetired"]!.GetValue<bool>()), "the new calendar in Organisation");
        var chosen = new JsonObject
        {
            ["revision"] = brisbane["revision"]!.DeepClone(), ["effectiveFrom"] = Today, ["calendar"] = replacement["id"]!.DeepClone(),
        };
        foreach (var field in new[] { "code", "name", "type", "parent", "address", "timeZone" }) chosen[field] = brisbane["details"]![field]?.DeepClone();
        await Ok(await organisation.PutAsJsonAsync($"/api/locations/{brisbane["id"]}", chosen));

        await UntilTrueAsync(async () => await BlockedAsync(liam) is null, "Liam to be able to request leave again");
    }
}
