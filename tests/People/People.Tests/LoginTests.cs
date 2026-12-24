using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using MyShell.PeopleDomain;
using MyShell.Tests;
using Xunit;

namespace People.Tests;

/// <summary>Authentication AC-17 to AC-20 over HTTP, as People runs in the platform.</summary>
public sealed class LoginTests : IDisposable
{
    private const string Administrator = "installing-administrator";
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Now);
    private readonly PeopleHost host = new();
    private readonly WebApplicationFactory<MyShell.People.Program> platform;
    private readonly HttpClient administrator;

    public LoginTests()
    {
        platform = host.InThePlatform(Administrator);
        administrator = platform.SignedIn(Administrator, platformAdministrator: true);
    }

    public void Dispose()
    {
        administrator.Dispose();
        platform.Dispose();
        host.Dispose();
    }

    private static async Task<JsonObject> Get(HttpClient client, string path) => (await client.GetFromJsonAsync<JsonObject>(path))!;

    private static async Task<JsonArray> Logins(HttpClient hr) => (await Get(hr, "/api/logins"))["items"]!.AsArray();

    private async Task<JsonObject> Create(string given, string family, string? workEmail = null)
    {
        using var response = await administrator.PostAsJsonAsync("/api/people", new { legalGivenNames = given, familyName = family, workEmail, employmentType = "employee", start = Today.AddYears(-1) });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static string Id(JsonNode person) => person["id"]!.GetValue<string>();

    [Fact]
    public async Task A_first_sign_in_is_unlinked_until_HR_confirms_the_suggested_person()
    {
        var ann = await Create("Ann", "Lee", "ann@example.com");
        using var signedIn = platform.SignedIn("account-1", username: "ann.lee", email: "ann@example.com");

        var before = await Get(signedIn, "/api/me");
        var login = Assert.Single(await Logins(administrator))!;

        Assert.Null(before["person"]);
        Assert.Equal("ann.lee", before["username"]!.GetValue<string>());
        Assert.Equal(("account-1", "ann.lee", "ann@example.com"), (login["subject"]!.GetValue<string>(), login["username"]!.GetValue<string>(), login["email"]!.GetValue<string>()));
        Assert.Equal(Id(ann), Id(login["suggestion"]!));
        Assert.Null((await Get(signedIn, "/api/me"))["person"]);

        using var confirmed = await administrator.PutAsJsonAsync($"/api/people/{Id(ann)}/login", new { revision = login["suggestion"]!["revision"]!.GetValue<long>(), loginSubject = "account-1" });

        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        Assert.Equal(Id(ann), Id((await Get(signedIn, "/api/me"))["person"]!));
        Assert.Empty(await Logins(administrator));
    }

    [Fact]
    public async Task Only_HR_reads_the_logins_and_nobody_links_themselves()
    {
        var ann = await Create("Ann", "Lee", "ann@example.com");
        using var signedIn = platform.SignedIn("account-1", platformAdministrator: true, email: "ann@example.com");

        Assert.Equal(HttpStatusCode.Forbidden, (await signedIn.GetAsync("/api/logins")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await signedIn.PutAsJsonAsync($"/api/people/{Id(ann)}/login", new { revision = 1, loginSubject = "account-1" })).StatusCode);
    }

    [Fact]
    public async Task The_runtime_and_the_owner_of_a_personal_PC_are_not_listed()
    {
        using var owner = platform.SignedIn("owner", platformAdministrator: true, localOwner: true);
        using var runtime = platform.AsTheRuntime();

        await Get(owner, "/api/me");
        await runtime.GetAsync("/api/me");

        Assert.Empty(await Logins(administrator));
    }

    [Fact]
    public async Task The_sample_needs_HR_rights()
    {
        using var signedIn = platform.SignedIn("account-1", platformAdministrator: true);

        Assert.Equal(HttpStatusCode.Forbidden, (await signedIn.PostAsync("/api/sample", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await administrator.PostAsync("/api/sample", null)).StatusCode);
    }

    [Fact]
    public async Task Other_widgets_learn_links_from_the_snapshot_and_from_facts()
    {
        using var runtime = platform.AsTheRuntime();
        var ann = await Create("Ann", "Lee");
        var bo = await Create("Bo", "Ng");
        var position = (await Get(runtime, "/api/snapshot"))["position"]!.GetValue<long>();
        (await administrator.PutAsJsonAsync($"/api/people/{Id(ann)}/login", new { revision = 1, loginSubject = "account-1" })).EnsureSuccessStatusCode();
        (await administrator.PutAsJsonAsync($"/api/people/{Id(ann)}/login", new { revision = 2, loginSubject = (string?)null })).EnsureSuccessStatusCode();
        (await administrator.PutAsJsonAsync($"/api/people/{Id(bo)}/login", new { revision = 1, loginSubject = "account-2" })).EnsureSuccessStatusCode();

        var facts = (await Get(runtime, $"/api/facts?after={position}"))["items"]!.AsArray().Select(f => (f!["type"]!.GetValue<string>(), f["data"]!["subject"]!.GetValue<string>(), f["data"]!["person"]!.GetValue<string>()));
        var pages = new List<string>();
        for (var page = 1; page <= 2; page++)
            pages.AddRange((await Get(runtime, $"/api/snapshot?page={page}&size=1"))["logins"]!.AsArray().Select(l => l!.ToJsonString()));

        Assert.Equal([("login.linked", "account-1", Id(ann)), ("login.unlinked", "account-1", Id(ann)), ("login.linked", "account-2", Id(bo))], facts);
        Assert.Equal([new JsonObject { ["subject"] = "account-2", ["person"] = Id(bo) }.ToJsonString()], pages);
    }

    [Fact]
    public async Task HR_sees_who_made_a_request_by_name()
    {
        using var signedIn = platform.SignedIn("account-1", username: "ann.lee");
        await Get(signedIn, "/api/me");
        (await signedIn.PostAsJsonAsync("/api/requests", new { legalGivenNames = "Omar", familyName = "Odu", employmentType = "contractor", start = Today })).EnsureSuccessStatusCode();

        var requests = await Get(administrator, "/api/requests");

        Assert.Equal("ann.lee", requests["requesters"]!["account-1"]!.GetValue<string>());
    }
}
