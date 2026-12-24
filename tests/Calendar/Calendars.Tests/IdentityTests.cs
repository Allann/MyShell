using Microsoft.AspNetCore.Mvc.Testing;
using MyShell.Tests;

namespace Calendars.Tests;

public sealed class IdentityTests : WidgetIdentityContract<MyShell.Calendars.Program>
{
    protected override WebApplicationFactory<MyShell.Calendars.Program> CreateHost() => new CalendarHost();
    protected override string ReadablePath => "/api/calendars";
    protected override IReadOnlyList<string> RuntimeOnlyPaths => ["/api/snapshot"];
}
