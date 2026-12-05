using Reqnroll;

namespace Runtime.Acceptance.Support;

[Binding]
public sealed class Hooks(RuntimeWorld world)
{
    [AfterScenario]
    public async Task Cleanup()
    {
        // Held simulator work must not keep the runtime from stopping.
        world.Containers.StartGate.Release();
        world.Probe.HealthGate.Release();
        await world.DisposeAsync();
    }
}
