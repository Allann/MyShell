using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;

namespace MyShell.Runtime;

/// <summary>Registry contents at one revision.</summary>
public sealed record RegistryState(InstalledWidget[] Widgets, Interaction[] Logs, long Revision)
{
    public RuntimeSnapshot ToContract() => new([.. Widgets.Select(widget => widget.ToStatus())], Logs, Revision);
}

public sealed class Registry
{
    private readonly object _gate = new();
    private readonly Dictionary<string, InstalledWidget> _widgets = new();
    private readonly List<Interaction> _logs = [];
    private long _revision;
    public RegistryState Read()
    {
        lock (_gate) return new([.. _widgets.Values], [.. _logs], _revision);
    }
    public void Put(InstalledWidget widget)
    {
        lock (_gate) { _widgets[widget.Id] = widget; _revision++; }
    }
    public void Log(string id, string message)
    {
        lock (_gate)
        {
            _logs.Add(new(DateTimeOffset.UtcNow, id, message));
            if (_logs.Count > 1000) _logs.RemoveAt(0);
            _revision++;
        }
    }
}
