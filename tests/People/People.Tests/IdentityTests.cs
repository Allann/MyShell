using Microsoft.AspNetCore.Mvc.Testing;
using MyShell.Tests;

namespace People.Tests;

public sealed class IdentityTests : WidgetIdentityContract<MyShell.People.Program>
{
    protected override WebApplicationFactory<MyShell.People.Program> CreateHost() => new PeopleHost();
    protected override string ReadablePath => "/api/people";
    protected override IReadOnlyList<string> RuntimeOnlyPaths => ["/api/snapshot", "/api/facts?after=0"];
}
