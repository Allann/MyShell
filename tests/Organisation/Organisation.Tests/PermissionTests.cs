using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using MyShell.EventDelivery;
using MyShell.Organisation;
using MyShell.Tests;
using Xunit;

namespace Organisation.Tests;

/// <summary>Authentication AC-20 and AC-21: everyone signed in may read Organisation; HR, by the links People publishes, may change it.</summary>
public sealed class PermissionTests : IDisposable
{
    private const string InstallingAdministrator = "installing-administrator";
    private static readonly string Today = DateTime.Now.ToString("yyyy-MM-dd");
    private readonly OrganisationHost host = new();
    private readonly WebApplicationFactory<Program> platform;
    private readonly EventConsumer people;

    public PermissionTests()
    {
        platform = host.InThePlatform(InstallingAdministrator);
        people = platform.Services.GetRequiredService<OrganisationEvents>().People;
    }

    public void Dispose()
    {
        platform.Dispose();
        host.Dispose();
    }

    /// <summary>Loads the sample company, as the installing administrator, and gives the named people logins as People would.</summary>
    private async Task SampleWithLoginsAsync(params (string Login, string Person)[] logins)
    {
        using var administrator = platform.SignedIn(InstallingAdministrator, platformAdministrator: true);
        Assert.Equal(HttpStatusCode.OK, (await administrator.PostAsync("/api/sample", null)).StatusCode);
        for (var i = 0; i < logins.Length; i++)
            await LoginAsync(i + 1, "login.linked", logins[i].Login, await PersonAsync(administrator, logins[i].Person));
    }

    private static async Task<string> PersonAsync(HttpClient client, string name) =>
        (await client.GetFromJsonAsync<JsonArray>("/api/people"))!.Single(p => p!["name"]!.GetValue<string>().StartsWith(name, StringComparison.Ordinal))!["id"]!.GetValue<string>();

    private async Task LoginAsync(long sequence, string type, string subject, string person) =>
        Assert.True(await people.ApplyAsync(new CloudEvent(Guid.CreateVersion7(), "people", type, DateTimeOffset.UtcNow, sequence, JsonSerializer.SerializeToElement(new { subject, person })), CancellationToken.None));

    private static async Task<bool> CanChangeAsync(HttpClient client) => (await client.GetFromJsonAsync<JsonObject>("/api/me"))!["canChange"]!.GetValue<bool>();

    private static Task<HttpResponseMessage> CreateUnitAsync(HttpClient client, string code) =>
        client.PostAsJsonAsync("/api/units", new { code, name = code, type = "department", effectiveFrom = Today });

    [Theory]
    [InlineData("liam", false)]
    [InlineData("stranger", false)]
    [InlineData("stranger", true)]
    public async Task Managers_users_and_platform_administrators_without_HR_are_refused_every_change(string login, bool platformAdministrator)
    {
        await SampleWithLoginsAsync(("grace", "Grace Okafor"), ("liam", "Liam O'Brien"));
        using var client = platform.SignedIn(login, platformAdministrator);

        var answers = await platform.TryEveryChange(client);

        Assert.True(answers.Count > 15, $"Only {answers.Count} changes were tried.");
        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.Forbidden, answer.Value));
        Assert.False(await CanChangeAsync(client));
        Assert.NotEmpty((await client.GetFromJsonAsync<JsonArray>("/api/units"))!);
    }

    [Fact]
    public async Task Nobody_gives_themselves_HR_by_placing_themselves_in_the_HR_unit()
    {
        await SampleWithLoginsAsync(("grace", "Grace Okafor"), ("liam", "Liam O'Brien"));
        using var liam = platform.SignedIn("liam");
        var position = (await liam.GetFromJsonAsync<JsonArray>("/api/positions"))!.Single(p => p!["details"]!["code"]!.GetValue<string>() == "HR-ADV-1")!["id"]!.GetValue<string>();
        var location = (await liam.GetFromJsonAsync<JsonArray>("/api/locations"))!.Single(l => l!["details"]!["code"]!.GetValue<string>() == "BNE-L10")!["id"]!.GetValue<string>();

        using var response = await liam.PostAsJsonAsync("/api/placements", new
        {
            person = await PersonAsync(liam, "Liam O'Brien"), position, location, fte = 1.0, type = "acting", isPrimary = false, start = Today,
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("Only HR can change Organisation. Ask HR to make this change.", (await response.Content.ReadFromJsonAsync<JsonObject>())!["title"]!.GetValue<string>());
        Assert.False(await CanChangeAsync(liam));
    }

    [Fact]
    public async Task HR_changes_Organisation_and_the_installing_administrator_does_only_while_no_HR_can_sign_in()
    {
        await SampleWithLoginsAsync();
        using var administrator = platform.SignedIn(InstallingAdministrator, platformAdministrator: true);
        using var grace = platform.SignedIn("grace");
        Assert.Equal((true, false), (await CanChangeAsync(administrator), await CanChangeAsync(grace)));

        var person = await PersonAsync(administrator, "Grace Okafor");
        await LoginAsync(1, "login.linked", "grace", person);
        Assert.Equal(HttpStatusCode.Created, (await CreateUnitAsync(grace, "NEW")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await CreateUnitAsync(administrator, "MINE")).StatusCode);

        await LoginAsync(2, "login.unlinked", "grace", person);
        Assert.Equal(HttpStatusCode.Forbidden, (await CreateUnitAsync(grace, "MORE")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await CreateUnitAsync(administrator, "MINE")).StatusCode);
    }

    [Fact]
    public async Task The_owner_of_a_personal_PC_always_may()
    {
        await SampleWithLoginsAsync(("grace", "Grace Okafor"));
        using var owner = platform.SignedIn("owner", platformAdministrator: true, localOwner: true);

        Assert.Equal(HttpStatusCode.Created, (await CreateUnitAsync(owner, "NEW")).StatusCode);
    }

    [Fact]
    public async Task Links_come_with_Peoples_snapshot_and_are_not_published_again()
    {
        await SampleWithLoginsAsync();
        using var administrator = platform.SignedIn(InstallingAdministrator, platformAdministrator: true);
        using var runtime = platform.AsTheRuntime();
        using var grace = platform.SignedIn("grace-account");
        var id = await PersonAsync(administrator, "Grace Okafor");
        var profile = new { id, version = 9, displayName = "Grace Okafor", start = "2020-01-01", end = (string?)null, deleted = false };

        await people.ApplySnapshotAsync(JsonSerializer.SerializeToUtf8Bytes(new { position = 3, profiles = new[] { profile }, logins = new[] { new { subject = "grace-account", person = id } } }), CancellationToken.None);

        Assert.True(await CanChangeAsync(grace));
        Assert.DoesNotContain("grace-account", await runtime.GetStringAsync("/api/snapshot"));
    }
}
