using System.Collections.Concurrent;
using System.Text;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;

namespace Runtime.Acceptance.Support;

/// <summary>
/// Holds calls until released, counting how many are in flight at once. Open by default; a held gate
/// lets a scenario observe concurrency.
/// </summary>
public sealed class Gate
{
    private TaskCompletionSource _released = Open();
    private int _inFlight, _maximum;
    public int InFlight => Volatile.Read(ref _inFlight);
    public int MaximumInFlight => Volatile.Read(ref _maximum);
    public void Hold() => _released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    public void Release() => _released.TrySetResult();

    public async Task<T> Pass<T>(Func<T> call, CancellationToken token)
    {
        var inFlight = Interlocked.Increment(ref _inFlight);
        for (var maximum = MaximumInFlight; inFlight > maximum; maximum = MaximumInFlight)
            Interlocked.CompareExchange(ref _maximum, inFlight, maximum);
        try
        {
            await _released.Task.WaitAsync(token);
            return call();
        }
        finally { Interlocked.Decrement(ref _inFlight); }
    }

    private static TaskCompletionSource Open()
    {
        var open = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        open.SetResult();
        return open;
    }
}

/// <summary>Ordered record of effects across the simulated container runtime, probe and verifier.</summary>
public sealed class EffectLog
{
    private readonly ConcurrentQueue<string> _entries = new();
    public void Add(string entry) => _entries.Enqueue(entry);
    public IReadOnlyList<string> Entries => [.. _entries];
    public int IndexOf(Func<string, bool> match) => Entries.ToList().FindIndex(entry => match(entry));
}

/// <summary>
/// In-memory container runtime with Podman's observable behaviour: archives load the image they contain,
/// names are unique, ports are published only while running, and external actors can stop, start, remove
/// or add containers. State survives runtime restarts because the world, not the agent, owns it.
/// </summary>
public sealed class SimulatedContainers(EffectLog effects) : IContainerRuntime
{
    /// <summary>The specification each container was last started with, by name.</summary>
    public ConcurrentDictionary<string, ContainerSpec> Specs { get; } = new(StringComparer.Ordinal);

    public sealed class Container(string name, string image, int containerPort, int hostPort, IReadOnlyDictionary<string, string> labels)
    {
        public string Name { get; } = name;
        public string Image { get; } = image;
        public int ContainerPort { get; } = containerPort;
        public int HostPort { get; } = hostPort;
        public IReadOnlyDictionary<string, string> Labels { get; } = labels;
        public bool Running { get; set; } = true;
        public bool Responsive { get; set; } = true;
    }

    private readonly object _gate = new();
    private readonly Dictionary<string, Container> _containers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _imageSources = new(StringComparer.Ordinal);
    private int _nextPort = 41000;

    public int Starts { get; private set; }
    /// <summary>Container starts pass through this gate.</summary>
    public Gate StartGate { get; } = new();
    /// <summary>Containers started from these source images never become responsive.</summary>
    public HashSet<string> UnresponsiveImages { get; } = new(StringComparer.Ordinal);
    public int Loads { get; private set; }
    /// <summary>Archives of these source images fail to import.</summary>
    public HashSet<string> FailingImports { get; } = new(StringComparer.Ordinal);
    /// <summary>Containers started from these source images are created, but their port is never published.</summary>
    public HashSet<string> UnpublishedImages { get; } = new(StringComparer.Ordinal);
    /// <summary>Removing these containers fails once each, as a Podman error would.</summary>
    public HashSet<string> FailingRemovals { get; } = new(StringComparer.Ordinal);
    /// <summary>Containers started from these source images publish this host port, where a real backend may listen.</summary>
    public Dictionary<string, int> HostPorts { get; } = new(StringComparer.Ordinal);
    /// <summary>A start already handed to Podman completes even if the caller cancels it.</summary>
    public bool StartsCompleteDespiteCancellation { get; set; }

    public static byte[] ArchiveFor(string image) => Encoding.UTF8.GetBytes("image:" + image);

    public IReadOnlyList<Container> Containers { get { lock (_gate) return [.. _containers.Values]; } }
    public Container? Find(string name) { lock (_gate) return _containers.GetValueOrDefault(name); }
    public bool HasImage(string image) { lock (_gate) return _imageSources.ContainsKey(image); }
    /// <summary>The image the release originally named, through any owned tags.</summary>
    public string? SourceImage(string image) { lock (_gate) return _imageSources.GetValueOrDefault(image); }
    public Container? ByHostPort(int port) { lock (_gate) return _containers.Values.FirstOrDefault(c => c.HostPort == port); }

    public async Task LoadImage(string archive, CancellationToken token)
    {
        var content = Encoding.UTF8.GetString(await File.ReadAllBytesAsync(archive, token));
        if (!content.StartsWith("image:", StringComparison.Ordinal)) throw new InvalidOperationException("Podman load: not an image archive");
        if (FailingImports.Contains(content["image:".Length..]))
        {
            effects.Add("load failed " + archive);
            throw new InvalidOperationException("Podman load: archive could not be imported");
        }
        lock (_gate) { _imageSources[content["image:".Length..]] = content["image:".Length..]; Loads++; }
        effects.Add("load " + archive);
    }

    public Task TagImage(string source, string target, CancellationToken token)
    {
        lock (_gate)
        {
            if (!_imageSources.TryGetValue(source, out var original)) throw new InvalidOperationException("Podman tag: no image " + source);
            _imageSources[target] = original;
        }
        effects.Add($"tag {source} {target}");
        return Task.CompletedTask;
    }

    public Task StartContainer(ContainerSpec spec, CancellationToken token) => StartGate.Pass(() =>
    {
        lock (_gate)
        {
            if (!_imageSources.TryGetValue(spec.Image, out var source)) throw new InvalidOperationException("Podman run: no image " + spec.Image);
            if (_containers.ContainsKey(spec.Name)) throw new InvalidOperationException("Podman run: name in use " + spec.Name);
            Specs[spec.Name] = spec;
            _containers[spec.Name] = new(spec.Name, spec.Image, spec.ContainerPort, HostPorts.TryGetValue(source, out var port) ? port : _nextPort++, spec.Labels) { Responsive = !UnresponsiveImages.Contains(source) };
            Starts++;
        }
        effects.Add("start " + spec.Name);
        return true;
    }, StartsCompleteDespiteCancellation ? CancellationToken.None : token);

    public Task<string> PublishedAddress(string container, int containerPort, CancellationToken token)
    {
        lock (_gate)
        {
            if (!_containers.TryGetValue(container, out var found) || !found.Running) throw new InvalidOperationException("Podman port: " + container + " is not running");
            if (found.ContainerPort != containerPort || UnpublishedImages.Contains(_imageSources.GetValueOrDefault(found.Image) ?? ""))
                throw new InvalidOperationException("Podman port: no published port " + containerPort);
            return Task.FromResult("http://127.0.0.1:" + found.HostPort);
        }
    }

    public Task<ContainerObservation?> Inspect(string container, CancellationToken token)
    {
        lock (_gate) return Task.FromResult(_containers.TryGetValue(container, out var found) ? Observe(found) : null);
    }

    public Task<IReadOnlyList<ContainerObservation>> ListLabelled(string label, string value, CancellationToken token)
    {
        lock (_gate)
            return Task.FromResult<IReadOnlyList<ContainerObservation>>(
                [.. _containers.Values.Where(c => c.Labels.TryGetValue(label, out var v) && v == value).Select(Observe)]);
    }

    public Task RemoveContainer(string container, CancellationToken token)
    {
        lock (_gate)
        {
            if (FailingRemovals.Remove(container))
            {
                effects.Add("rm failed " + container);
                throw new InvalidOperationException("Podman rm: " + container + " could not be removed");
            }
            _containers.Remove(container);
        }
        effects.Add("rm " + container);
        return Task.CompletedTask;
    }

    public Task RemoveImage(string image, CancellationToken token)
    {
        lock (_gate) _imageSources.Remove(image);
        effects.Add("rmi " + image);
        return Task.CompletedTask;
    }

    /// <summary>A container created by someone else, for example another runtime.</summary>
    public void AddForeign(string name, IReadOnlyDictionary<string, string> labels)
    {
        lock (_gate) _containers[name] = new(name, "localhost/foreign:1", 8080, _nextPort++, labels);
    }

    public void RemoveExternally(string name) { lock (_gate) _containers.Remove(name); }

    private static ContainerObservation Observe(Container container) => new(container.Name, container.Running, container.Labels);
}

/// <summary>Probe of simulated containers: healthy while running and responsive; serves the manifest of the image's release.</summary>
public sealed class SimulatedProbe(SimulatedContainers containers, EffectLog effects, Func<string, WidgetManifest?> manifestOfImage) : IWidgetProbe
{
    /// <summary>Health responses pass through this gate.</summary>
    public Gate HealthGate { get; } = new();

    public Task<bool> IsHealthy(string address, string healthPath, CancellationToken token) => HealthGate.Pass(() =>
    {
        var container = Resolve(address);
        var healthy = container is { Running: true, Responsive: true };
        effects.Add($"health {container?.Name ?? address} {(healthy ? "ok" : "failed")}");
        return healthy;
    }, token);

    public Task<WidgetManifest?> ReadManifest(string address, string manifestPath, CancellationToken token)
    {
        var container = Resolve(address);
        effects.Add("manifest " + (container?.Name ?? address));
        var source = container is null ? null : containers.SourceImage(container.Image);
        return Task.FromResult(source is null ? null : manifestOfImage(source));
    }

    private SimulatedContainers.Container? Resolve(string address) =>
        int.TryParse(address[(address.LastIndexOf(':') + 1)..], out var port) ? containers.ByHostPort(port) : null;
}

/// <summary>Records each verification, then delegates to the real verifier.</summary>
public sealed class RecordingVerifier(IReleaseVerifier inner, EffectLog effects) : IReleaseVerifier
{
    public async Task<bool> Matches(string archive, string sha256, CancellationToken token)
    {
        var matches = await inner.Matches(archive, sha256, token);
        effects.Add($"verify {archive} {(matches ? "ok" : "mismatch")}");
        return matches;
    }
}
