---
status: developed
status_date: 2026-12-12
---
# Widget Data Inspection

How a developer looks inside one installed widget's SQLite database. Each widget
owns its data (see [[Data Sharing]]); this is for reading it while debugging, not a
way for anything else to share it.

| Widget | Setting | In its container |
| --- | --- | --- |
| [[Calendar Usage\|Calendar]] | `CALENDARS_DATA_PATH` | `/data/calendars.db` |
| [[Organisation Usage\|Organisation]] | `ORGANISATION_DATA_PATH` | `/data/organisation.db` |
| [[People Usage\|People]] | `PEOPLE_DATA_PATH` | `/data/people.db` |

## Run standalone

The database is the file the setting names. Without the setting, it is
`artifacts/<name>.db` under the build output folder. Open that file directly.

## Installed in the shell

Each installation is its own Podman container. The runtime labels it
`io.myshell.installation=<installation id>`. In the [[Default Scenario Usage|Default scenario]], every container is named
`myshell-default-<installation id>`, so the name doesn't say which widget it is. Its
data-path setting does:

```powershell
foreach ($c in podman ps --all --filter label=io.myshell.installation --format "{{.Names}}") {
  "$c " + ((podman inspect $c --format "{{range .Config.Env}}{{println .}}{{end}}") -match "_DATA_PATH")
}
```

On Windows the volume is inside the Podman machine, so copy the file out, then open
the copy in any SQLite tool:

```powershell
podman cp "<container>:/data/people.db" artifacts/people-inspect.db
```

Verified 2026-12-12 against the Default scenario's People container: the copy is
a valid SQLite file. `/data` held only `people.db`, with no `-wal` file.

These commands use Podman's default connection. If the runtime is configured with
a different one, add `--connection <name>`.

Cautions:
- **Read only.** Writing to a widget's database skips its outbox, so its published
  facts and its state disagree. Make changes through the widget's API.
- **Copy the data out before uninstalling.** `/data` is an anonymous volume. The
  runtime removes the container without `--volumes`, so Podman keeps the volume,
  but nothing reattaches it. A reinstall starts empty. (From the code: not tried
  by hand.)
- **Real HR data.** A copy is outside the widget's visibility rules. Don't leave
  copies of real People data lying around.

[[Usage Index]] · [[Container Hosting]]
