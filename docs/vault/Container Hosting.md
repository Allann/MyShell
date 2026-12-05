---
status: discussed
status_date: 2026-12-05
---
# Container Hosting

Starting application-container shape agreed on 2026-12-05. ~~Docker/Podman selection,~~ Podman selected for the first shell scenario;
mandatory container hosting, and the remaining recommendations are still open.

## Fit with the ecosystem

Docker or Podman containers are a valid way to host independently running widgets.
A container exposes the widget interface and serves its optional web UI. Local,
remote, and container-hosted callers keep the same business contracts.

Agreed: Windows initially, local Linux-container support, independent widget
updates, and admin-approved releases treated as trusted. Container restrictions
would add containment; they would not change the approval model.

~~Design for potentially untrusted installed widgets.~~ Superseded by admin approval.

## What belongs together

| Contents | Assessment |
| --- | --- |
| Backend + built web assets + data-access code | Agreed starting shape: one application process can supply all three. |
| Backend + embedded database engine | Viable compact widget; durable files belong in a dedicated persistent volume. |
| Backend + separate frontend server + database server in one container | Possible, but couples service lifecycle, supervision, patching, and recovery. |
| Application container + separate database container/service | Useful when database administration, concurrency, or independent scaling warrants it. |

A frontend included in the image is served by the widget; its browser code still
executes in a browser frame or desktop webview, depending on the open shell choice.
It is not protected by the backend's
container sandbox. A headless widget omits web assets.

Data-access code is not the same thing as a database server. Docker recommends
separating service concerns, while allowing multiple processes when justified.
[Docker process guidance](https://docs.docker.com/engine/containers/multi-service_container/).

## Persistence and ownership

- Treat application images and running containers as replaceable.
- Store durable data in named volumes or an external database; do not rely on a container's writable layer.
- A volume persists separately from the container, but still needs backups and explicit deletion policy.
- Each widget owns its records and schema; share capabilities rather than exposing database files to other widgets.
- Clarified 2026-12-05: data storage belongs to the widget; consumers needing that data retain their own ingested version because the source may be unavailable. See [[Widget Cooperation]].
- Keep configuration and secrets separate from published images.
- Schema migration can prevent an older image from using newer data; image rollback alone is not data rollback.
- Moving the same image between machines does not move its data, credentials, or configuration.

[Docker volumes](https://docs.docker.com/engine/storage/volumes/).

SQLite is a candidate for compact, single-instance storage, subject to workload
and concurrency. Client/server databases remain candidates for heavier shared
usage. Multiple users do not automatically require a database server; concurrent
writes and multiple application replicas matter. Do not promise interchangeable
providers without testing their behavior.
[SQLite deployment guidance](https://www.sqlite.org/whentouse.html).

## Isolation and security

Containers can restrict filesystem visibility, process visibility, Linux
capabilities, system calls, and resource usage. Their strength depends on runtime
configuration; they share the Linux kernel of their host or VM.

**Proposed host policy, not yet agreed:** non-root application users, rootless
runtime where supported, restricted capabilities, default syscall filtering,
resource limits, read-only application files, dedicated writable storage, and
controlled networking. Widgets should not receive the runtime socket, broad
host mounts, or privileged mode.

Container control stays with a trusted host-side runner. Shell-side enforcement
of declared permissions remains deferred; a centrally configured runtime policy
could provide a baseline independently. Declaring permissions does not enforce them.

Containers do not prevent misuse of legitimately granted database access,
credentials, or network connections. They do not replace authentication or API
authorization. Each web UI still needs its agreed separate origin and browser
restrictions; container separation does not establish browser-origin separation.

[Docker security](https://docs.docker.com/engine/security/),
[syscall filtering](https://docs.docker.com/engine/security/seccomp/),
[rootless operation](https://docs.docker.com/engine/security/rootless/).

## Benefits and costs

| Benefits | Costs and limitations |
| --- | --- |
| Reproducible dependencies and isolated application files | Images, base-image patching, storage use, and build tooling |
| Independent widget replacement | Active work, reconnection, and schema compatibility still need design |
| Resource and access controls | Useful protection requires explicit configuration |
| Same Linux workload on PC and server | Windows needs a Linux VM/runtime; startup, memory, networking, and support costs |
| Clear deployment unit for contributors | Many widgets and database servers can consume substantial resources |
| Headless tests can exercise packaged behavior | Container checks complement backend tests; they should not be required for every unit test |

Docker Desktop and Podman machine both use Linux VM environments on Windows.
This is normally a shared runtime environment, not a dedicated VM for each widget.
Host-specific devices, Windows-only APIs, and host file integration may require
separate adapters or exceptions.
[Docker platform](https://docs.docker.com/faqs/platform/),
[Podman machine](https://docs.podman.io/en/latest/markdown/podman-machine.1.html).

## Docker versus Podman

- Both can run OCI-based widget images; neither requires a particular backend language or UI framework.
- Docker: common daemon-based tooling and Docker Desktop integration; rootless mode is also available.
- Podman: daemonless engine with rootless support; Windows uses Podman machine.
- Do not assume identical networking, mounts, lifecycle APIs, or Compose behavior. Podman Compose delegates to an external provider.
- Recommendation: select and verify one runtime first. Keep business contracts independent of it; prove a second runtime before claiming support.

[Podman overview](https://docs.podman.io/en/latest/),
[Podman Compose](https://docs.podman.io/en/latest/markdown/podman-compose.1.html).

## Effect on existing decisions

- C# backend preference, gRPC candidacy, and widget-served web UIs remain compatible.
- Local/remote equivalence is at the interface, not identical routing, credentials, latency, or storage placement.
- Container networking and host endpoint publication must preserve gRPC support and separate web origins.
- A release folder can contain an image archive and metadata for automatic local import. A registry is optional; archive format and integrity handling need selection.
- Containers group deployment, not domain ownership. A composed widget must not silently bundle another independently owned widget's data or lifetime.
- A shell that only connects to remotely hosted widgets does not need a local container runtime.
- Browser-first presentation is being explored in [[Browser Shell]]; container and installation control remains host-side.

[Docker image loading](https://docs.docker.com/reference/cli/docker/image/load/),
[Podman image archives](https://docs.podman.io/en/latest/markdown/podman-save.1.html).

## Agreed starting shape and open decisions

Start with one application container per independently hosted widget, containing
backend, built web assets, and data-access code. Give it persistent storage where
needed. Add a separate database service when requirements justify it. Keep the
runtime in the hosting layer and the widget interface independent of that runtime.

The owner accepted this starting recommendation on 2026-12-05. This does not yet
select a runtime, database, containment policy, or requirement for every local PC.

1. Must every PC hosting local widgets have an approved container runtime?
2. What minimum containment policy will administrators configure?
3. Which persistence workloads need an embedded database versus a database service?
4. Who owns durable data, backups, migration, and deletion for each installed instance?
5. Which runtime and image-archive format will be verified first?

~~No container runtime has been installed, selected, or tested for this project.~~ Podman feasibility is verified in [[Podman Spike Usage]] and [[Validation Spike Usage]]; selected for the first shell scenario on 2026-12-05. See [[Technology Direction]].

[[Widget Execution]] · [[Local and Shared Hosting]] · [[Security and Isolation]] · [[Widget Distribution]] · [[Third-Party Widgets]]
