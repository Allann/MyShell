using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using MyShell.Leave;
using Xunit;

namespace Leave.Tests;

public sealed class LeaveHost : WebApplicationFactory<Program>
{
    public string DatabasePath { get; } = Path.Combine(Path.GetTempPath(), "myshell-leave-tests", Guid.NewGuid().ToString("N"), "leave.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.ConfigureAppConfiguration((_, config) =>
        config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MYSHELL_STANDALONE"] = "true",
            ["LEAVE_DATA_PATH"] = DatabasePath,
            ["LEAVE_ADMINISTRATOR_SUBJECT"] = "installer",
        }));

    /// <summary>A client whose requests carry <paramref name="subject"/> as the forwarded login identity.</summary>
    public HttpClient As(string subject)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-MyShell-Subject", subject);
        return client;
    }

    /// <summary>Loads the sample company: Liam O'Brien reports to Marcus Webb; Grace Okafor holds HR.</summary>
    public async Task<LeaveHost> WithSample()
    {
        Assert.Equal(HttpStatusCode.OK, (await CreateClient().PostAsync("/api/sample", null)).StatusCode);
        return this;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        var folder = Path.GetDirectoryName(DatabasePath)!;
        if (disposing && Directory.Exists(folder)) Directory.Delete(folder, true);
    }
}

/// <summary>Each capability over HTTP, acting as the viewer in the X-MyShell-Subject header.</summary>
public class HttpTests
{
    private static readonly object Christmas2027 = new { type = "ANNUAL", from = "2027-12-24", to = "2027-12-31" };

    private static async Task<JsonObject> Ok(HttpResponseMessage response)
    {
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static async Task<JsonObject> Created(HttpResponseMessage response)
    {
        Assert.True(response.StatusCode == HttpStatusCode.Created, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static async Task<string> Problem(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!["code"]!.GetValue<string>();
    }

    [Fact]
    public async Task The_manifest_declares_the_four_views_and_the_developer_only_sample_command()
    {
        using var host = new LeaveHost();

        var manifest = await Ok(await host.CreateClient().GetAsync("/widget.json"));

        Assert.Equal("leave", manifest["id"]!.GetValue<string>());
        Assert.Equal(["my-leave", "approvals", "whos-away", "administration"], manifest["views"]!.AsArray().Select(v => v!["id"]!.GetValue<string>()));
        var sample = manifest["views"]!.AsArray().SelectMany(v => v!["commands"]!.AsArray()).Single(c => c!["id"]!.GetValue<string>() == "load-sample-leave")!;
        Assert.True(sample["developerOnly"]!.GetValue<bool>());
    }

    [Fact]
    public async Task A_login_with_no_linked_person_sees_a_clear_message_not_an_error()
    {
        using var host = await new LeaveHost().WithSample();

        var mine = await Ok(await host.As("stranger").GetAsync("/api/my-leave"));

        Assert.False(mine["linked"]!.GetValue<bool>());
        Assert.Equal("Your login isn't linked to a person", mine["message"]!.GetValue<string>());
    }

    [Fact]
    public async Task Who_am_i_names_the_viewer_and_whether_they_are_an_hr_administrator()
    {
        using var host = await new LeaveHost().WithSample();

        var grace = await Ok(await host.As("grace.okafor").GetAsync("/api/me"));
        var stranger = await Ok(await host.As("stranger").GetAsync("/api/me"));

        Assert.Equal("Grace Okafor", grace["person"]!["displayName"]!.GetValue<string>());
        Assert.True(grace["isHrAdministrator"]!.GetValue<bool>());
        Assert.Null(stranger["person"]);
        Assert.False(stranger["isHrAdministrator"]!.GetValue<bool>());
        Assert.Equal("stranger", stranger["subject"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_person_previews_requests_and_sees_their_leave()
    {
        using var host = await new LeaveHost().WithSample();
        var liam = host.As("liam.obrien");

        var preview = await Ok(await liam.PostAsJsonAsync("/api/requests/preview", Christmas2027));
        var created = await Created(await liam.PostAsJsonAsync("/api/requests", Christmas2027));
        var mine = await Ok(await liam.GetAsync("/api/my-leave"));

        Assert.Equal(30.4m, preview["deduction"]!.GetValue<decimal>());
        Assert.Equal(preview["projectedBalance"]!.GetValue<decimal>() - 30.4m, preview["remaining"]!.GetValue<decimal>());
        Assert.Equal("requested", created["status"]!.GetValue<string>());
        Assert.True(mine["linked"]!.GetValue<bool>());
        Assert.Equal(2, mine["leave"]!["balances"]!.AsArray().Count);
        Assert.Contains(mine["leave"]!["requests"]!.AsArray(), r => r!["number"]!.GetValue<string>() == created["number"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_rejected_request_explains_why()
    {
        using var host = await new LeaveHost().WithSample();
        var liam = host.As("liam.obrien");
        await Created(await liam.PostAsJsonAsync("/api/requests", Christmas2027));

        var again = await liam.PostAsJsonAsync("/api/requests", Christmas2027);
        var holiday = await liam.PostAsJsonAsync("/api/requests", new { type = "ANNUAL", from = "2027-12-27", to = "2027-12-27", partDayHours = 2 });

        Assert.Equal("overlap", await Problem(again, HttpStatusCode.BadRequest));
        var notWorking = (await holiday.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal("not_working_day", notWorking["code"]!.GetValue<string>());
        Assert.Contains("Christmas Day (additional)", notWorking["title"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_manager_approves_from_their_queue_and_the_requester_can_cancel()
    {
        using var host = await new LeaveHost().WithSample();
        var request = await Created(await host.As("liam.obrien").PostAsJsonAsync("/api/requests", Christmas2027));
        var marcus = host.As("marcus.webb");

        var queue = await Ok(await marcus.GetAsync("/api/approvals"));
        var approved = await Ok(await marcus.PostAsJsonAsync($"/api/requests/{request["id"]}/approve", new { revision = request["revision"]!.GetValue<long>() }));
        var cancelled = await Ok(await host.As("liam.obrien").PostAsJsonAsync($"/api/requests/{request["id"]}/cancel", new { revision = approved["revision"]!.GetValue<long>() }));

        Assert.Contains(queue["items"]!.AsArray(), i => i!["request"]!["id"]!.GetValue<string>() == request["id"]!.GetValue<string>());
        Assert.Equal("approved", approved["status"]!.GetValue<string>());
        Assert.Equal("cancelled", cancelled["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task Declining_needs_a_reason_and_only_approvers_decide()
    {
        using var host = await new LeaveHost().WithSample();
        var request = await Created(await host.As("liam.obrien").PostAsJsonAsync("/api/requests", Christmas2027));
        var revision = request["revision"]!.GetValue<long>();

        Assert.Equal("validation_failed", await Problem(await host.As("marcus.webb").PostAsJsonAsync($"/api/requests/{request["id"]}/decline", new { revision }), HttpStatusCode.BadRequest));
        Assert.Equal("forbidden", await Problem(await host.As("mei.chen").PostAsJsonAsync($"/api/requests/{request["id"]}/approve", new { revision }), HttpStatusCode.Forbidden));
        Assert.Equal("not_found", await Problem(await host.As("marcus.webb").PostAsJsonAsync($"/api/requests/{Guid.NewGuid()}/approve", new { revision }), HttpStatusCode.NotFound));
        var declined = await Ok(await host.As("marcus.webb").PostAsJsonAsync($"/api/requests/{request["id"]}/decline", new { revision, reason = "Cover needed" }));
        Assert.Equal("declined", declined["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task Only_hr_administrators_configure_types_and_balances()
    {
        using var host = await new LeaveHost().WithSample();
        var liamId = (await Ok(await host.As("liam.obrien").GetAsync("/api/my-leave")))["leave"]!["person"]!.GetValue<string>();
        var types = await Ok(await host.As("grace.okafor").GetAsync("/api/leave-types"));
        var annual = types["items"]!.AsArray().Single(t => t!["code"]!.GetValue<string>() == "ANNUAL")!;
        var change = new { revision = annual["revision"]!.GetValue<long>(), name = "Annual leave", annualRateAtFullTime = 152, negativeLimit = 38, requiresApproval = true, isActive = true };
        var adjustment = new { type = "ANNUAL", date = "2026-12-01", hours = -7.6, reason = "Correction" };

        Assert.Equal("forbidden", await Problem(await host.As("liam.obrien").PutAsJsonAsync("/api/leave-types/ANNUAL", change), HttpStatusCode.Forbidden));
        Assert.Equal(38m, (await Ok(await host.As("grace.okafor").PutAsJsonAsync("/api/leave-types/ANNUAL", change)))["settings"]!["negativeLimit"]!.GetValue<decimal>());
        Assert.Equal("stale_revision", await Problem(await host.As("grace.okafor").PutAsJsonAsync("/api/leave-types/ANNUAL", change), HttpStatusCode.Conflict));
        Assert.Equal("forbidden", await Problem(await host.As("liam.obrien").PostAsJsonAsync($"/api/people/{liamId}/adjustments", adjustment), HttpStatusCode.Forbidden));
        await Ok(await host.As("grace.okafor").PostAsJsonAsync($"/api/people/{liamId}/adjustments", adjustment));
        await Ok(await host.As("grace.okafor").PutAsJsonAsync($"/api/people/{liamId}/hours-per-day", new { effective = "2027-01-01", hours = 8 }));
        Assert.Equal("opening_balance_exists", await Problem(await host.As("grace.okafor").PostAsJsonAsync($"/api/people/{liamId}/opening-balances", new { type = "ANNUAL", date = "2026-01-01", hours = 10 }), HttpStatusCode.Conflict));
        var people = await Ok(await host.As("grace.okafor").GetAsync("/api/people"));
        Assert.Contains(people["items"]!.AsArray(), p => p!["id"]!.GetValue<string>() == liamId);
        Assert.Equal(2, (await Ok(await host.As("grace.okafor").GetAsync($"/api/people/{liamId}/leave")))["balances"]!.AsArray().Count);
    }

    [Fact]
    public async Task Whos_away_lists_a_units_leave_in_a_range()
    {
        using var host = await new LeaveHost().WithSample();
        var units = await Ok(await host.As("liam.obrien").GetAsync("/api/units"));
        var payroll = units["items"]!.AsArray().Single(u => u!["name"]!.GetValue<string>() == "Payroll")!["id"]!.GetValue<string>();
        var today = DateOnly.FromDateTime(DateTime.Now);

        var away = await Ok(await host.As("liam.obrien").GetAsync($"/api/whos-away?unit={payroll}&from={today:yyyy-MM-dd}&to={today.AddDays(60):yyyy-MM-dd}"));

        Assert.Equal(["Jack Wilson", "Zara Ahmed"], away["items"]!.AsArray().Select(a => a!["displayName"]!.GetValue<string>()).Order());
    }

    [Fact]
    public async Task Facts_and_the_snapshot_are_published()
    {
        using var host = await new LeaveHost().WithSample();

        var facts = await Ok(await host.CreateClient().GetAsync("/api/facts?limit=500"));
        var snapshot = await Ok(await host.CreateClient().GetAsync("/api/snapshot"));

        Assert.Contains(facts["items"]!.AsArray(), f => f!["type"]!.GetValue<string>() == "leave.requested");
        Assert.Equal(6, snapshot["requests"]!.AsArray().Count);
        Assert.Equal(facts["items"]!.AsArray().Count, snapshot["position"]!.GetValue<long>());
    }

    [Fact]
    public async Task Loading_the_sample_again_and_posting_accrual_again_change_nothing()
    {
        using var host = await new LeaveHost().WithSample();
        var before = (await Ok(await host.CreateClient().GetAsync("/api/snapshot")))["position"]!.GetValue<long>();

        await host.WithSample();
        await Ok(await host.CreateClient().PostAsync("/api/accrual", null));

        Assert.Equal(before, (await Ok(await host.CreateClient().GetAsync("/api/snapshot")))["position"]!.GetValue<long>());
    }
}
