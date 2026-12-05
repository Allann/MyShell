# Widget Ecosystem

An ecosystem in which widgets can be started, used, stopped, composed, and share
resources, knowledge, and actions.

The [vault](docs/vault/Ecosystem%20Map.md) holds current intent and decisions;
this glossary is a terminology reference. See
[Widget Presentations](docs/vault/Widget%20Presentations.md) for confirmed UI ownership.

## Language

**Widget**:
A unit of functionality within the ecosystem that can cooperate with other
widgets and can itself be made of widgets.
_Avoid_: Plugin when describing the new project's domain; plugin is the name used
in the reference projects.

**Shell**:
The host through which widgets are made available and used while other widgets
may be started or stopped.

**Ecosystem**:
The cooperating shells and widgets across local PCs and shared servers.
