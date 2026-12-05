# Previous shell projects: foundation review

Reviewed: 5 December 2026.

## Scope and limits

This is a static review of selected architecture documents, host contracts,
loading and installation code, representative business integrations, and tests
in `M:/Shell` and `M:/shell.framework`. Neither application was built or run, and
tests were not executed. Findings describe the inspected paths, not an exhaustive
audit of every plugin. Documentation claims are distinguished from observed code.
The old repositories were not changed.

The review asks which concepts advance [the current vision](../../VISION.md).
It does not select a technology stack or claim to establish why individual
contributors made particular decisions.

## M:/Shell

### Concepts worth retaining

**Backend and presentation separation.** The plugin structure separates UI, API,
SDK, infrastructure, and development hosting. The TimeTracker API has its own
application entry point and a testable host entry point. Its tests include
backend integration factories and behavioral tests. This supports developing
business functionality independently of a screen. Some startup integration tests
are explicitly skipped for Docker requirements; their presence is not evidence
that they currently pass.

Sources: [architecture](../../../Shell/docs/architecture.md),
[TimeTracker entry point](../../../Shell/Plugin/TimeTracker/JJs.TimeTracker.Api/Program.cs),
[backend test project](../../../Shell/Plugin/TimeTracker/JJs.TimeTracker.Tests/JJs.TimeTracker.Tests.csproj),
[startup tests](../../../Shell/Plugin/TimeTracker/JJs.TimeTracker.Tests/Integration/ApiStartupTests.cs).

**Discovery without editing the shell for every plugin.** The loader scans for
plugin assemblies, handles discovery metadata, and invokes registration through
an interface. Compatibility checking is a separate concept. Keep discovery,
description, compatibility, and diagnostics; do not assume assemblies must be
the future distribution format.

Sources: [loader](../../../Shell/Shared/Shell.Plugin.Hosting/PluginLoader.cs),
[registration interface](../../../Shell/Shared/Shell.Plugin/IServiceRegistrar.cs),
[compatibility interface](../../../Shell/Shared/Shell.Plugin/IPluginCompatibilityService.cs).

**Visibility of readiness and failure.** Handles and the registry expose whether
a plugin is ready and why it failed. That is useful for an ecosystem where some
functionality can be unavailable. Keep the observable state concept.

Sources: [handle](../../../Shell/Shared/Shell.Plugin.Hosting/Lifecycle/PluginHandle.cs),
[registry](../../../Shell/Shared/Shell.Plugin.Hosting/Lifecycle/PluginRegistry.cs),
[handle tests](../../../Shell/Shared/Shell.Plugin.Tests/Lifecycle/PluginHandleTests.cs).

**Explicit shared context.** The context requirements describe advertised keys,
user-scoped selections, notifications, and explicit propagation to backends.
This is useful precedent for widgets sharing an organisation or individual
selection without making the shell understand the business. This finding is
about the requirements document, not proof of complete implementation.

Source: [shared context requirements](../../../Shell/docs/shared/context/requirements-and-implementation-guide.md).

### Where it falls short of this vision

- The core plugin package references Blazor and MudBlazor.Extensions, and the
  loader selects `.Ui` assemblies and shares UI framework types. Presentation
  technology therefore reaches into the plugin foundation. The new ecosystem
  needs to describe a widget before choosing how it is rendered.
- The inspected handle supports discovered, loading, ready, and failed behavior;
  it does not expose a complete independently restartable widget lifecycle.
  Phase 2 currently yields and signals readiness with the shell service provider.
  This is not proof that a backend is healthy or that its functionality can be
  safely stopped independently.
- The assembly loader has optional reload support, but the inspected discovery
  path creates loaders with `isUnloadable` set to false. Do not interpret
  low-level reload machinery as a demonstrated end-to-end widget update system.
- Calendar UI directly references the Organisation SDK project and registers its
  client. Its organisation-resolution code catches failures and can return no
  result. That is a useful local fallback, but does not establish ecosystem-wide
  capability discovery or automatic disabling of dependent functionality.
- Multi-shell documentation proposes different shells sharing APIs. Symlink
  deployment documentation describes server release directories. Both contain
  useful concepts, but neither document demonstrates the requested running-shell
  folder polling, local installation, and unattended activation flow.

Sources: [plugin package](../../../Shell/Shared/Shell.Plugin/Shell.Plugin.csproj),
[loader](../../../Shell/Shared/Shell.Plugin.Hosting/PluginLoader.cs),
[phase 2](../../../Shell/Shared/Shell.Plugin.Hosting/PluginPhase2BackgroundService.cs),
[Calendar project](../../../Shell/Plugin/Calendars/JJs.CalendarManagement.Ui/JJs.CalendarManagement.Ui.csproj),
[Calendar registration](../../../Shell/Plugin/Calendars/JJs.CalendarManagement.Ui/Extensions/ServiceExtensions.cs),
[organisation resolution](../../../Shell/Plugin/Calendars/JJs.CalendarManagement.Ui/Services/OrganisationResolutionService.cs),
[multi-shell proposal](../../../Shell/docs/proposals/multi-shell/architecture.md),
[deployment strategy](../../../Shell/docs/deployments/symlink-deployment.md).

The architecture tests are a useful precedent for guarding intent, although
source-reference checks alone cannot demonstrate runtime independence or graceful
loss of a dependency. The old constitution also defines Regions as user-facing
areas; that definition should not silently constrain the new meaning of widget.

Sources: [architecture test](../../../Shell/Shell.Architecture.Tests/PluginProjectReferenceTests.cs),
[old constitution](../../../Shell/.jjs/memory/contitution.md).

## M:/shell.framework

### Concepts worth retaining

**Definition versus instance versus placement.** `ModuleDefinition` describes a
module type; `Module` represents an instance; `PageModule` places it on a page.
The distinction is valuable even if pages are not the new composition model.
A released widget type, a configured running widget, and its visible placement
need not be the same thing. The exact new model remains a proposal.

Sources: [definition](../../../shell.framework/Shell.Shared/Models/ModuleDefinition.cs),
[instance](../../../shell.framework/Shell.Shared/Models/Module.cs),
[placement](../../../shell.framework/Shell.Shared/Models/PageModule.cs).

**Remote acquisition with a local cache.** MAUI startup retrieves a list of
assemblies, compares filename timestamps, downloads missing or newer assemblies,
saves local copies, and loads them. This is a concrete precedent for local
installation of remotely supplied widget content.

Source: [MAUI startup](../../../shell.framework/Shell.Maui/MauiProgram.cs).

**Metadata, packages, and notifications.** Definitions include dependency and
runtime metadata. Installation code extracts packages and records assets. An
event distributor finds subscribers and catches errors for each subscriber.
Preserve the ideas of describable releases and decoupled change notifications.

Sources: [definition](../../../shell.framework/Shell.Shared/Models/ModuleDefinition.cs),
[installation manager](../../../shell.framework/Shell.Server/Infrastructure/InstallationManager.cs),
[event distributor](<../../../shell.framework/Shell.Server/Infrastructure/HostedServices/EventDistributorHostedService .cs>).

### Where it falls short of this vision

- Module instances are tied to sites and page placement. `ModuleBase` derives
  from Blazor `ComponentBase` and carries page, site, rendering, and JavaScript
  concerns. This is a page-composition model rather than a demonstrated general
  runtime for cooperating backend widgets.
- MAUI startup explicitly installs a Blazor WebView. Changing the desktop host
  therefore does not remove the Blazor presentation model.
- The inspected acquisition flow runs during application construction and loads
  assemblies into the default assembly context. It does not demonstrate running
  shells continuously checking a published folder or independently replacing
  running widgets.
- The installation manager writes into application locations and has an
  application-wide restart method. Package installation and shell restart are
  different from independently stopping and starting a widget.
- The inspected event distributor uses local loaded assemblies and framework
  sync events. That is useful eventing precedent, but does not establish local
  and shared widgets communicating across machines.
- No test-named source/project files were found in the scoped file inventory
  excluding build outputs and web assets. This is a review limitation, not proof
  that no tests exist anywhere or that backend behavior cannot be tested.

Sources: [module base](../../../shell.framework/Shell.Client/Modules/ModuleBase.cs),
[MAUI startup](../../../shell.framework/Shell.Maui/MauiProgram.cs),
[installation manager](../../../shell.framework/Shell.Server/Infrastructure/InstallationManager.cs).

## Recommended conceptual direction

Make the ecosystem's foundation a small interface through which widgets expose
functionality, discover available capabilities, and observe changes in availability.
Put domain behavior behind that interface and test it there. Presentation can
then consume the same behavior. This is a recommendation, not an agreed design.

Retain backend independence, discovery, compatibility, observable availability,
shared context, instances, local caching, and notifications. Reconsider UI-bound
contracts, page-centric identity, startup-only registration, and application-wide
restart assumptions. Assembly separation alone does not establish fault isolation;
the execution model must eventually satisfy the failure behavior the owner needs.

Do not infer that C# is unsuitable because the two UI approaches were disliked,
or that switching UI libraries would solve lifecycle and composition. Decide the
widget model first, then evaluate candidate stacks against the same scenarios.
No current platform comparison or external technology research was performed.
