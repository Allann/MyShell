using Microsoft.AspNetCore.Mvc.Testing;
using MyShell.Tests;

namespace Organisation.Tests;

public sealed class IdentityTests : WidgetIdentityContract<MyShell.Organisation.Program>
{
    protected override WebApplicationFactory<MyShell.Organisation.Program> CreateHost() => new OrganisationHost();
    protected override string ReadablePath => "/api/units";
    protected override IReadOnlyList<string> RuntimeOnlyPaths => ["/api/snapshot", "/api/facts?after=0"];
}
