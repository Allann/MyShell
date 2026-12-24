using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using MyShell.PeopleDomain;
using MyShell.Tests;
using Xunit;

namespace People.Tests;

public sealed class IdentityTests : WidgetIdentityContract<MyShell.People.Program>
{
    protected override WebApplicationFactory<MyShell.People.Program> CreateHost() => new PeopleHost();
    protected override string ReadablePath => "/api/people";
    protected override IReadOnlyList<string> RuntimeOnlyPaths => ["/api/snapshot", "/api/facts?after=0"];

    [Theory]
    [InlineData("true", true, HttpStatusCode.Created)]
    [InlineData("false", false, HttpStatusCode.Forbidden)]
    [InlineData(null, false, HttpStatusCode.Forbidden)]
    public async Task OnceSomeoneWithHrCanSignInOnlyTheLocalOwnerKeepsHrRightsWithoutTheDesignation(string? localOwner, bool hrRights, HttpStatusCode creating)
    {
        const string secret = "the-ingress-secret-of-this-installation";
        using var host = new PeopleHost(settings: new() { ["MYSHELL_INGRESS_SECRET"] = secret, ["PEOPLE_ADMINISTRATOR_SUBJECT"] = "administrator" });
        await host.Replicate(directory =>
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            var installer = directory.AccessFor(LoginSubject.Parse("administrator"), LoginSubject.Parse("administrator"), today);
            var hr = PersonId.New();
            var created = Assert.IsType<Result<PeopleDirectory>.Accepted>(directory.CreatePerson(installer, hr, new PersonDetails(Name.Parse("Harriet")!.Value, Name.Parse("Reyes")!.Value), EmploymentType.Employee, today)).Value;
            var linked = Assert.IsType<Result<PeopleDirectory>.Accepted>(created.LinkLogin(installer, hr, Revision.Initial, LoginSubject.Parse("harriet"))).Value;
            return linked.KnowDesignation(hr, Designation.Hr, new DateOnly(2020, 1, 1), true);
        });
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Add("X-MyShell-Ingress", secret);
        client.DefaultRequestHeaders.Add("X-MyShell-Caller", "user");
        client.DefaultRequestHeaders.Add("X-MyShell-Subject", "administrator");
        client.DefaultRequestHeaders.Add("X-MyShell-Role", "platform-administrator");
        if (localOwner is not null) client.DefaultRequestHeaders.Add("X-MyShell-Local-Owner", localOwner);

        var me = (await client.GetFromJsonAsync<JsonObject>("/api/me"))!;
        using var created = await client.PostAsJsonAsync("/api/people", new { legalGivenNames = "Ann", familyName = "Lee", employmentType = "employee", start = new DateOnly(2026, 1, 1) });

        Assert.Equal((hrRights, hrRights, false), (me["hrRights"]!.GetValue<bool>(), me["localOwner"]!.GetValue<bool>(), me["bootstrap"]!.GetValue<bool>()));
        Assert.Equal(creating, created.StatusCode);
    }

    [Theory]
    [InlineData("an-account-id", true)]
    [InlineData("administrator", false)]
    public async Task TheInstallingAdministratorIsTheOneTheRuntimeNames(string subject, bool expected)
    {
        using var host = new PeopleHost(settings: new() { ["MYSHELL_ADMINISTRATOR_SUBJECT"] = "an-account-id", ["PEOPLE_ADMINISTRATOR_SUBJECT"] = "administrator" });
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Add("X-MyShell-Subject", subject);

        var me = (await client.GetFromJsonAsync<JsonObject>("/api/me"))!;

        Assert.Equal(expected, me["hrRights"]!.GetValue<bool>());
    }
}
