using System.Threading.Channels;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;

namespace MyShell.Runtime;

/// <summary>Registry contents at one revision.</summary>
public sealed record RegistryState(InstalledWidget[] Widgets, Interaction[] Logs, long Revision, string Broker, ObservedEvent[] Events)
{
    public RuntimeSnapshot ToContract() => new([.. Widgets.Select(widget => widget.ToStatus())], Logs, Revision, Broker, Events);

    /// <summary>What <paramref name="viewer"/> may see: everything for a platform administrator, and for others only what the shell needs to show widgets.</summary>
    public RuntimeSnapshot ToContract(Viewer viewer)
    {
        var everything = ToContract();
        return viewer.PlatformAdministrator ? everything : everything with { Widgets = [.. everything.Widgets.Select(WithoutDeployment)], Logs = [], Events = [] };
    }

    private static WidgetStatus WithoutDeployment(WidgetStatus widget) => widget with
    {
        Container = widget.Container is null ? null : "", Image = widget.Image is null ? null : "", ReleasePath = "",
        Error = widget.Error is null ? null : "This widget is not available.",
    };
}

/// <summary>
/// One observer of registry changes. <see cref="Changes"/> carries revisions through a bounded channel holding at
/// most <see cref="Registry.SubscriberCapacity"/> pending entries; a slow reader skips to the latest revision.
/// Disposing unsubscribes and completes the channel.
/// </summary>
public sealed class RegistrySubscription : IDisposable
{
    private readonly Registry _registry;
    private readonly Channel<long> _channel = Channel.CreateBounded<long>(new BoundedChannelOptions(Registry.SubscriberCapacity)
    {
        FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true, SingleWriter = false,
    });

    internal RegistrySubscription(Registry registry) => _registry = registry;

    public ChannelReader<long> Changes => _channel.Reader;
    /// <summary>Revisions waiting to be read.</summary>
    public int Pending => _channel.Reader.Count;
    /// <summary>Never blocks: a full channel drops its older revision in favour of this one.</summary>
    internal void Notify(long revision) => _channel.Writer.TryWrite(revision);

    public void Dispose()
    {
        _registry.Unsubscribe(this);
        _channel.Writer.TryComplete();
        while (_channel.Reader.TryRead(out _)) { }
    }
}

/// <summary>
/// The runtime's read model: widgets, interaction logs, the broker's provisioning state and the most recent events seen
/// on it (in memory only), with a revision and a change feed.
/// </summary>
public sealed class Registry
{
    /// <summary>Pending change notifications kept per subscriber.</summary>
    public const int SubscriberCapacity = 1;
    /// <summary>Observed events kept for developer tools; older ones are dropped.</summary>
    public const int EventCapacity = 200;

    private readonly object _gate = new();
    private readonly Dictionary<string, InstalledWidget> _widgets = new();
    private readonly List<Interaction> _logs = [];
    private readonly Queue<ObservedEvent> _events = new();
    private string _broker = BrokerProvisioning.None;
    private readonly HashSet<RegistrySubscription> _subscribers = [];
    private long _revision;

    public int SubscriberCount { get { lock (_gate) return _subscribers.Count; } }

    public RegistryState Read()
    {
        lock (_gate) return new([.. _widgets.Values], [.. _logs], _revision, _broker, [.. _events]);
    }

    /// <summary>Subscribes to changes; the current revision is delivered first.</summary>
    public RegistrySubscription Subscribe()
    {
        var subscription = new RegistrySubscription(this);
        lock (_gate)
        {
            _subscribers.Add(subscription);
            subscription.Notify(_revision);
        }
        return subscription;
    }

    internal void Unsubscribe(RegistrySubscription subscription)
    {
        lock (_gate) _subscribers.Remove(subscription);
    }

    /// <summary>Stores the widget. Storing an identical widget is not a change and notifies nobody.</summary>
    public void Put(InstalledWidget widget)
    {
        lock (_gate)
        {
            if (_widgets.TryGetValue(widget.Id, out var current) && current == widget) return;
            _widgets[widget.Id] = widget;
            Changed();
        }
    }

    /// <summary>Replaces the widget only if it is still exactly <paramref name="expected"/>, so a stale update cannot undo a newer one.</summary>
    public bool TryReplace(InstalledWidget expected, InstalledWidget next)
    {
        lock (_gate)
        {
            if (!_widgets.TryGetValue(expected.Id, out var current) || !ReferenceEquals(current, expected)) return false;
            if (current == next) return true;
            _widgets[next.Id] = next;
            Changed();
            return true;
        }
    }

    public void Log(string id, string message)
    {
        lock (_gate)
        {
            _logs.Add(new(DateTimeOffset.UtcNow, id, message));
            if (_logs.Count > 1000) _logs.RemoveAt(0);
            Changed();
        }
    }

    /// <summary>
    /// Records an event seen on the broker, keeping the most recent <see cref="EventCapacity"/>. A resend after a crash
    /// is seen again with the same id and kept once.
    /// </summary>
    public void Observe(ObservedEvent observed)
    {
        lock (_gate)
        {
            if (_events.Any(e => e.Id == observed.Id)) return;
            _events.Enqueue(observed);
            if (_events.Count > EventCapacity) _events.Dequeue();
            Changed();
        }
    }

    /// <summary>Sets the broker's provisioning state (<see cref="BrokerProvisioning"/>); the same state again is not a change.</summary>
    public void SetBroker(string state)
    {
        lock (_gate)
        {
            if (_broker == state) return;
            _broker = state;
            Changed();
        }
    }

    private void Changed()
    {
        _revision++;
        foreach (var subscriber in _subscribers) subscriber.Notify(_revision);
    }
}
