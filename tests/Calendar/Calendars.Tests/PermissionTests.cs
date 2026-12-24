using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MyShell.Tests;
using Xunit;

namespace Calendars.Tests;

/// <summary>AC-21 of the authentication specification: everyone signed in may read Calendar, and platform administrators may change it.</summary>
public sealed class PermissionTests
{
    [Fact]
    public async Task AUserIsRefusedEveryChangeButMayPreviewAndGenerate()
    {
        using var host = new CalendarHost();
        using var platform = host.InThePlatform();
        using var user = platform.SignedIn("sam");

        var answers = await platform.TryEveryChange(user);

        Assert.Equal(["POST /api/holiday-definitions/generate", "POST /api/holiday-definitions/preview"],
            answers.Where(answer => answer.Value != HttpStatusCode.Forbidden).Select(answer => answer.Key).Order());
        Assert.True(answers.Count > 10, $"Only {answers.Count} changes were tried.");
    }

    [Fact]
    public async Task ARefusalSaysWhoMayChangeCalendar()
    {
        using var host = new CalendarHost();
        using var platform = host.InThePlatform();
        using var user = platform.SignedIn("sam");

        using var response = await user.PostAsJsonAsync("/api/jurisdictions", CatalogTests.Jurisdiction());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal("forbidden", problem["code"]!.GetValue<string>());
        Assert.Equal("Only a platform administrator can change Calendar.", problem["title"]!.GetValue<string>());
    }

    [Fact]
    public async Task APlatformAdministratorChangesWhatAUserCanThenRead()
    {
        using var host = new CalendarHost();
        using var platform = host.InThePlatform();
        using var administrator = platform.SignedIn("ana", platformAdministrator: true);
        using var user = platform.SignedIn("sam");

        var created = await CatalogTests.CreateJurisdiction(administrator);

        var read = await user.GetFromJsonAsync<JsonObject>("/api/jurisdictions/" + CatalogTests.Id(created));
        Assert.Equal("TEST", read!["code"]!.GetValue<string>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ThePageIsToldWhetherItsViewerMayChangeCalendar(bool platformAdministrator)
    {
        using var host = new CalendarHost();
        using var platform = host.InThePlatform();
        using var viewer = platform.SignedIn("sam", platformAdministrator);

        var me = await viewer.GetFromJsonAsync<JsonObject>("/api/me");

        Assert.Equal(platformAdministrator, me!["canChange"]!.GetValue<bool>());
    }
}
