using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using MyShell.Tests;
using Xunit;

namespace Leave.Tests;

public sealed class IdentityTests : WidgetIdentityContract<MyShell.Leave.Program>
{
    protected override WebApplicationFactory<MyShell.Leave.Program> CreateHost() => new LeaveHost();
    protected override string ReadablePath => "/api/leave-types";
    protected override IReadOnlyList<string> RuntimeOnlyPaths => ["/api/snapshot", "/api/facts?after=0"];

    [Theory]
    [InlineData("true", true, HttpStatusCode.OK)]
    [InlineData("false", false, HttpStatusCode.Forbidden)]
    [InlineData(null, false, HttpStatusCode.Forbidden)]
    public async Task OnceSomeoneHoldsHrOnlyTheLocalOwnerStaysHrAdministratorWithoutTheDesignation(string? localOwner, bool hrAdministrator, HttpStatusCode changing)
    {
        const string secret = "the-ingress-secret-of-this-installation";
        // The sample's Grace Okafor holds HR.
        using var sample = await new LeaveHost().WithSample();
        using var host = sample.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?> { ["MYSHELL_INGRESS_SECRET"] = secret, ["LEAVE_ADMINISTRATOR_SUBJECT"] = "administrator" })));
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Add("X-MyShell-Ingress", secret);
        client.DefaultRequestHeaders.Add("X-MyShell-Caller", "user");
        client.DefaultRequestHeaders.Add("X-MyShell-Subject", "administrator");
        client.DefaultRequestHeaders.Add("X-MyShell-Role", "platform-administrator");
        if (localOwner is not null) client.DefaultRequestHeaders.Add("X-MyShell-Local-Owner", localOwner);
        var types = (await client.GetFromJsonAsync<JsonObject>("/api/leave-types"))!["items"]!.AsArray();
        var revision = types.Single(t => t!["code"]!.GetValue<string>() == "ANNUAL")!["revision"]!.GetValue<long>();

        var me = (await client.GetFromJsonAsync<JsonObject>("/api/me"))!;
        using var changed = await client.PutAsJsonAsync("/api/leave-types/ANNUAL",
            new { revision, name = "Annual leave", annualRateAtFullTime = 152, negativeLimit = 38, requiresApproval = true, isActive = true });

        Assert.Equal(hrAdministrator, me["isHrAdministrator"]!.GetValue<bool>());
        Assert.Equal(changing, changed.StatusCode);
    }

    [Theory]
    [InlineData("an-account-id", true)]
    [InlineData("administrator", false)]
    public async Task TheInstallingAdministratorIsTheOneTheRuntimeNames(string subject, bool expected)
    {
        using var host = new LeaveHost().WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?> { ["MYSHELL_ADMINISTRATOR_SUBJECT"] = "an-account-id", ["LEAVE_ADMINISTRATOR_SUBJECT"] = "administrator" })));
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Add("X-MyShell-Subject", subject);

        var me = (await client.GetFromJsonAsync<JsonObject>("/api/me"))!;

        Assert.Equal(expected, me["isHrAdministrator"]!.GetValue<bool>());
    }
}
