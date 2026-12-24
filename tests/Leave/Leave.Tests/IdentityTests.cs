using Microsoft.AspNetCore.Mvc.Testing;
using MyShell.Tests;

namespace Leave.Tests;

public sealed class IdentityTests : WidgetIdentityContract<MyShell.Leave.Program>
{
    protected override WebApplicationFactory<MyShell.Leave.Program> CreateHost() => new LeaveHost();
    protected override string ReadablePath => "/api/leave-types";
    protected override IReadOnlyList<string> RuntimeOnlyPaths => ["/api/snapshot", "/api/facts?after=0"];
}
