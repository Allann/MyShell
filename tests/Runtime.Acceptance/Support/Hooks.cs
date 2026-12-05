using Reqnroll;

namespace Runtime.Acceptance.Support;

[Binding]
public sealed class Hooks(RuntimeWorld world)
{
    [AfterScenario]
    public async Task Cleanup() => await world.DisposeAsync();
}
