using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using MyShell.EventDelivery;
using MyShell.LeaveDomain;
using MyShell.LeaveInfrastructure;
using MyShell.WidgetContracts;
using Xunit;
using static EventDelivery.EndToEnd.EndToEndRuntime;

namespace EventDelivery.EndToEnd;

/// <summary>
/// Leave slice 2a end to end: the real runtime, its broker and real People, Organisation and Leave containers. Leave's people,
/// HR administrators and units follow their owners (S2-1, S2-3), an installation from before the slice picks everyone up without
/// a reset (S2-9), and Leave works while its sources are stopped and catches up (S2-10).
/// </summary>
[Collection("end to end")]
public sealed class LeaveFeedTests
{
    private static readonly int PeoplePort = MyShell.People.PeopleDefinition.Hosting.ContainerPort;
    private static readonly int OrganisationPort = MyShell.Organisation.OrganisationDefinition.Hosting.ContainerPort;
    private static readonly int LeavePort = MyShell.Leave.LeaveDefinition.Hosting.ContainerPort;
    private static readonly string Today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task<JsonObject> Ok(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        Assert.True(response.StatusCode == expected, $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static string Id(JsonNode record) => record["id"]!.GetValue<string>();

    private static async Task<string> RegisterAsync(HttpClient people, string given, string family) =>
        Id(await Ok(await people.PostAsJsonAsync("/api/people", new { legalGivenNames = given, familyName = family, employmentType = "employee", start = "2025-01-01" }), HttpStatusCode.Created));

    private static async Task<string[]> NamesAsync(HttpClient leave, string path, string field) =>
        [.. (await leave.GetFromJsonAsync<JsonObject>(path))!["items"]!.AsArray().Select(i => i![field]!.GetValue<string>())];

    private static Task<string[]> PeopleOf(HttpClient leave) => NamesAsync(leave, "/api/people", "displayName");
    private static Task<string[]> UnitsOf(HttpClient leave) => NamesAsync(leave, "/api/units", "name");

    private static async Task<bool> IsHrAsync(HttpClient leave, string login)
    {
        using var client = As(leave, login);
        return (await client.GetFromJsonAsync<JsonObject>("/api/me"))!["isHrAdministrator"]!.GetValue<bool>();
    }

    /// <summary>Polls a widget that may still be starting.</summary>
    private static Task UntilTrueAsync(Func<Task<bool>> holds, string what) => UntilAsync(async () =>
    {
        try { return await holds() ? true : (bool?)null; }
        catch (HttpRequestException) { return null; }
    }, what);

    [Fact]
    public async Task Leave_follows_People_and_Organisation_works_while_they_are_stopped_and_catches_up()
    {
        await using var runtime = await StartAsync();
        var installedPeople = await runtime.InstallAsync("people");
        using var people = await runtime.WidgetClientAsync(installedPeople, PeoplePort);
        await Ok(await people.PostAsync("/api/sample", null));
        var installedOrganisation = await runtime.InstallAsync("organisation");
        using var organisation = await runtime.WidgetClientAsync(installedOrganisation, OrganisationPort);
        await UntilTrueAsync(async () => (await organisation.GetFromJsonAsync<JsonArray>("/api/people"))!.Count > 0, "Organisation's copy of People's people");
        await Ok(await organisation.PostAsync("/api/sample", null));

        // From the snapshots: nobody loads Leave's sample.
        var installedLeave = await runtime.InstallAsync("leave");
        var leave = await runtime.WidgetClientAsync(installedLeave, LeavePort);
        await UntilTrueAsync(async () => (await PeopleOf(leave)).Contains("Mei Chen"), "Mei Chen in Leave from People's snapshot");
        await UntilTrueAsync(async () => await IsHrAsync(leave, "grace.okafor"), "Grace to be HR in Leave from Organisation's snapshot");
        Assert.False(await IsHrAsync(leave, "liam.obrien"));

        // From events.
        await RegisterAsync(people, "Nora", "Quinn");
        await UntilTrueAsync(async () => (await PeopleOf(leave)).Contains("Nora Quinn"), "Nora Quinn in Leave");
        await Ok(await organisation.PostAsJsonAsync("/api/units", new { code = "E2E", name = "End to End", type = "team", effectiveFrom = Today }), HttpStatusCode.Created);
        await UntilTrueAsync(async () => (await UnitsOf(leave)).Contains("End to End"), "the new unit in Leave");

        // Leave keeps working from its copies while its sources are stopped.
        await Podman("stop", "--time", "2", ContainerOf(installedPeople));
        Assert.Contains("Nora Quinn", await PeopleOf(leave));
        await Podman("stop", "--time", "2", ContainerOf(installedOrganisation));
        Assert.True(await IsHrAsync(leave, "grace.okafor"));
        Assert.Contains("End to End", await UnitsOf(leave));

        // What changes while Leave is stopped arrives once it is back.
        await Podman("start", ContainerOf(installedPeople));
        await Podman("start", ContainerOf(installedOrganisation));
        await Podman("stop", "--time", "2", ContainerOf(installedLeave));
        leave.Dispose();
        using var peopleAgain = await runtime.WidgetClientAsync(installedPeople, PeoplePort);
        await UntilTrueAsync(async () => (await peopleAgain.GetAsync("/health")).IsSuccessStatusCode, "People to answer again");
        await RegisterAsync(peopleAgain, "Omar", "Reyes");
        await Podman("start", ContainerOf(installedLeave));
        using var leaveAgain = await runtime.WidgetClientAsync(installedLeave, LeavePort);
        await UntilTrueAsync(async () => (await PeopleOf(leaveAgain)).Contains("Omar Reyes"), "Omar Reyes in Leave after it was stopped");
        var names = await PeopleOf(leaveAgain);
        Assert.Equal(names.Length, names.Distinct().Count());
    }

    [Fact]
    public async Task An_installation_that_followed_only_login_links_picks_up_everyone_without_a_reset()
    {
        await using var runtime = await StartAsync();
        using var people = await runtime.WidgetClientAsync(await runtime.InstallAsync("people"), PeoplePort);
        var ann = await RegisterAsync(people, "Ann", "Lee");
        var record = (await people.GetFromJsonAsync<JsonObject>("/api/people?text=Ann"))!["items"]!.AsArray().Single()!;
        await Ok(await people.PutAsJsonAsync($"/api/people/{ann}/login", new { revision = record["revision"]!.GetValue<long>(), loginSubject = "account-of-ann" }));
        using var organisation = await runtime.WidgetClientAsync(await runtime.InstallAsync("organisation"), OrganisationPort);
        await Ok(await organisation.PostAsJsonAsync("/api/units", new { code = "PAY", name = "Payroll", type = "team", effectiveFrom = "2026-01-01" }), HttpStatusCode.Created);
        var installed = await runtime.InstallAsync("leave");
        await Podman("stop", "--time", "2", ContainerOf(installed));
        await PutBackAsync(installed, runtime.CacheFolder, new PersonId(Guid.Parse(ann)));

        await Podman("start", ContainerOf(installed));

        using var leave = await runtime.WidgetClientAsync(installed, LeavePort);
        await UntilTrueAsync(async () => (await PeopleOf(leave)).SequenceEqual(["Ann Lee"]), "Ann Lee in Leave");
        await UntilTrueAsync(async () => (await UnitsOf(leave)).SequenceEqual(["Payroll"]), "Payroll in Leave");
        using var linked = As(leave, "account-of-ann");
        Assert.Equal("Ann Lee", (await linked.GetFromJsonAsync<JsonObject>("/api/my-leave"))!["leave"]!["displayName"]!.GetValue<string>());
    }

    /// <summary>Gives the stopped Leave the database it would have had before slice 2a: past every event, but holding only a login link.</summary>
    private static async Task PutBackAsync(JsonObject installed, string folder, PersonId person)
    {
        var path = Path.Combine(folder, "earlier", "leave.db");
        await new SqliteLeaveStore(path, TimeProvider.System).ChangeAsync(book =>
            new Result<LeaveBook>.Accepted(book.BootstrapLogins([(LoginSubject.Parse("account-of-ann")!.Value, person)])));
        await using (var connection = SqliteLeaveStore.Connect(path))
        {
            await connection.OpenAsync();
            await using var transaction = connection.BeginTransaction();
            await SqliteInbox.EnsureAsync(connection, transaction);
            await SqliteInbox.SetPositionAsync(connection, transaction, "people", 1000);
            await transaction.CommitAsync();
        }
        var container = ContainerOf(installed);
        await Podman("cp", path, container + ":/data/leave.db");
        // The copy belongs to the host's user; Leave runs as the image's own.
        var image = (await Podman("inspect", "--format", "{{.ImageName}}", container)).Trim();
        await Podman("run", "--rm", "--volumes-from", container, "--user", "root", "--entrypoint", "chown", image, "app:app", "/data/leave.db");
    }
}
