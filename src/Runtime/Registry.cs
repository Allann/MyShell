using MyShell.WidgetContracts;

namespace MyShell.Runtime;

public record Widget(string Id, string Title, string Version, string? Origin, string State,
    string? Container, string? Image, string ReleasePath, WidgetManifest? Manifest, string? Error);
public record Interaction(DateTimeOffset At, string Id, string Message);
public record Snapshot(Widget[] Widgets, Interaction[] Logs, long Revision);

public sealed class Registry
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Widget> _widgets = new();
    private readonly List<Interaction> _logs = [];
    private long _revision;
    public Snapshot Read()
    {
        lock (_gate) return new([.. _widgets.Values], [.. _logs], _revision);
    }
    public void Put(Widget widget)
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
