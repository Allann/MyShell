using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;
using static EventDelivery.EndToEnd.EndToEndRuntime;

namespace EventDelivery.EndToEnd;

/// <summary>
/// Authentication AC-20 end to end: with the real runtime, broker and containers, the login links HR confirms and removes in People
/// decide whose leave a login sees in Leave, and who is HR in Organisation. Links made before a widget is installed arrive with
/// People's snapshot, later ones as events.
/// </summary>
[Collection("end to end")]
public sealed class LoginLinkTests
{
    private static async Task<JsonObject> MeAsync(HttpClient widget, string subject)
    {
        using var client = As(widget, subject);
        return (await client.GetFromJsonAsync<JsonObject>("/api/me"))!;
    }

    /// <summary>As the owner, links a person's record to a login, or removes the link.</summary>
    private static async Task LinkAsync(HttpClient people, string name, string? login)
    {
        var person = (await people.GetFromJsonAsync<JsonObject>($"/api/people?text={Uri.EscapeDataString(name)}"))!["items"]!.AsArray().Single()!;
        using var response = await people.PutAsJsonAsync($"/api/people/{person["id"]}/login", new { revision = person["revision"]!.GetValue<long>(), loginSubject = login });
        response.EnsureSuccessStatusCode();
    }

    private static Task UntilLeaveKnowsAsync(HttpClient leave, string login, string? name, string what) =>
        UntilAsync(async () => (await MeAsync(leave, login))["person"] is var person && (name is null ? person is null : person is not null) ? true : (bool?)null, what);

    private static Task UntilMayChangeAsync(HttpClient organisation, string login, bool mayChange, string what) =>
        UntilAsync(async () => (await MeAsync(organisation, login))["canChange"]!.GetValue<bool>() == mayChange ? true : (bool?)null, what);

    [Fact]
    public async Task Confirming_and_removing_a_link_in_People_reaches_Leave_and_Organisation()
    {
        await using var runtime = await StartAsync();
        using var people = await runtime.WidgetClientAsync(await runtime.InstallAsync("people"), MyShell.People.PeopleDefinition.Hosting.ContainerPort);
        (await people.PostAsync("/api/sample", null)).EnsureSuccessStatusCode();
        await LinkAsync(people, "Mei Chen", "account-of-mei");

        using var leave = await runtime.WidgetClientAsync(await runtime.InstallAsync("leave"), MyShell.Leave.LeaveDefinition.Hosting.ContainerPort);
        using var organisation = await runtime.WidgetClientAsync(await runtime.InstallAsync("organisation"), MyShell.Organisation.OrganisationDefinition.Hosting.ContainerPort);

        // Made before either was installed: the links come with People's snapshot.
        await UntilLeaveKnowsAsync(leave, "account-of-mei", "Mei Chen", "Mei's link in Leave from People's snapshot");
        // People's own people must have arrived before Organisation's sample places them, Grace in the HR unit.
        await UntilAsync(async () => (await organisation.GetFromJsonAsync<JsonArray>("/api/people"))!.Count > 0 ? true : (bool?)null, "Organisation's copy of People's people");
        (await organisation.PostAsync("/api/sample", null)).EnsureSuccessStatusCode();
        await UntilMayChangeAsync(organisation, "grace.okafor", true, "Grace to be HR in Organisation");
        Assert.False((await MeAsync(organisation, "account-of-mei"))["canChange"]!.GetValue<bool>());

        // Changed afterwards: the links come as events.
        await LinkAsync(people, "Mei Chen", null);
        await UntilLeaveKnowsAsync(leave, "account-of-mei", null, "Mei's removed link to reach Leave");
        await LinkAsync(people, "Grace Okafor", "new-account-of-grace");
        await UntilMayChangeAsync(organisation, "new-account-of-grace", true, "Grace's new login to reach Organisation");
        await UntilMayChangeAsync(organisation, "grace.okafor", false, "Grace's old login to stop being HR in Organisation");
        await UntilLeaveKnowsAsync(leave, "new-account-of-grace", "Grace Okafor", "Grace's new login to reach Leave");
    }
}
