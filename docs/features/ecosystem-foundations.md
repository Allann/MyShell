# Ecosystem foundation features

Status: Concept proposals for discussion, not agreed implementation specifications.

Current decisions and statuses live in [the vault](../vault/Ecosystem%20Map.md),
the project's central source of truth. This catalogue supplies proposal detail.

Confirmed execution and UI direction: [separate widget processes](../vault/Widget%20Execution.md),
[uniform local/remote interfaces](../vault/Widget%20Connections.md), and
[declarative shell contributions with embedded web UIs](../vault/Shell%20Contributions.md).
Initial platform: Windows with local Linux containers. gRPC and container
hosting policy remain candidates for discussion.

These features advance [the single project goal](../vault/Project%20Goal.md). They draw on
[the previous-project review](../reviews/previous-shells.md). The owner's stated
requirements remain authoritative; recommendations below need discussion before
they become acceptance criteria. No feature described here is implemented in
this repository, and no technology stack is selected.

## F-1: Widgets with independent lifecycles

**Owner requirement:** Start, use, and stop widgets without breaking the shell.

**Proposed concept:** The shell knows which widgets are available and whether
their capabilities can currently be used. Stopping one withdraws its available
functionality. Widgets unrelated to it continue working.

**Why it matters:** A collection of separately packaged screens does not satisfy
the goal if they still share an inseparable lifetime.

**Illustration:** Stop Calendar; Organisation hierarchy remains usable, while
calendar-dependent actions become unavailable. The timesheet loses only the
behavior that actually needs Calendar.

**Foundation question:** Establish what is being started or stopped: an installed
widget type, a configured instance, or execution of that instance. Defer exact
shutdown timing and recovery policies.

## F-2: Discoverable capabilities and optional cooperation

**Owner requirement:** Widgets share resources, knowledge, actions, and more.

**Proposed concept:** Widgets describe what they offer and what they can use.
Other widgets discover those capabilities through an agreed interface instead
of the shell containing business-specific integration logic. Distinguish a
required capability from one that enhances only part of a widget's behavior.

**Why it matters:** An organisation widget should gain calendar-related behavior
when the relevant capability is available without making every organisation
feature depend on a particular calendar implementation.

**Illustration:** Calendar offers calendar creation; Organisation offers location
information. Their integration creates location-specific public-holiday calendars.
Where the integration behavior belongs is still undecided.

**Foundation question:** Agree the minimum vocabulary for sharing: resources
(things exposed), knowledge (information understood), and actions (operations
offered) are useful starting descriptions, not yet a fixed contract schema.

## F-3: Composition of widgets

**Owner requirement:** A widget can be made of numerous other widgets.

**Proposed concept:** A composed widget presents a coherent capability while using
other widgets. Its parts retain defined responsibilities and availability.

**Why it matters:** Build larger workflows from existing functionality rather
than copying it into each new application.

**Illustration:** Timesheet combines individual, organisation, and calendar
capabilities while retaining its own time-recording responsibility.

**Foundation question:** Distinguish a widget containing other widgets from a
widget merely consuming another widget's capability. Do not assume stopping a
parent stops shared children used elsewhere.

## F-4: Backend behavior independent of presentation

**Owner requirement:** Backends are completely testable without a UI and run on
local PCs or on-premises servers.

**Proposed concept:** Business behavior and widget cooperation are usable through
a public interface without loading a UI. Confirmed: widgets may be headless or
have multiple presentations owned by different widgets. See
[Widget Presentations](../vault/Widget%20Presentations.md).

**Why it matters:** A UI framework should not determine the meaning of a widget
or be required to test the ecosystem's central behavior.

**Illustration:** A test starts the relevant backends, supplies locations, creates
a holiday calendar, and verifies the result through their public interfaces with
no browser or desktop view.

**Foundation question:** Establish the contracts for presentation ownership and
cross-widget aggregation.

## F-5: Local and shared widget participation

**Owner requirement:** Support local use, shared servers, and local PCs connecting
to shared widgets.

**Proposed concept:** A widget's offered behavior has consistent meaning whether
its implementation runs locally or remotely. Hosting location is distinct from
the place where its presentation appears. The owner has confirmed this uniform
local/remote interface and accepted the connection overhead tradeoff.

**Why it matters:** A desktop shell can use an organisation maintained on a shared
server without needing an independent local copy of that organisation's data.

**Illustration:** A local timesheet uses a shared organisation capability and
calendar capability. Loss of a remote capability follows the same feature
availability principles as stopping a local one.

**Foundation question:** Establish ownership of widget instances and shared data.
Remote use does not itself imply offline replication or synchronisation.

## F-6: Automatic release discovery and local installation

**Owner requirement:** Publish built widgets to a folder; running shells that can
see it check for updates, copy them locally, and install without user interaction.

**Proposed concept:** Distinguish the published widget release, the shell's local
installed copy, and any running widget instances. Releases describe identity,
version, offered capabilities, and compatibility sufficiently for unattended
installation. The precise package format remains open.

**Why it matters:** Contributors can deliver widgets without hand-integrating
every shell, while shells run from their own installed content.

**Illustration:** Publish an updated Calendar release once; eligible shells find
and install it automatically.

**Foundation question:** Establish what a widget release contains, particularly
when a local presentation uses a backend running elsewhere. Copying a client
release must not be assumed to upgrade a shared backend. Activation timing,
failed-update recovery, and folder access policies are deferred details.

## F-7: Shared context and explicit ownership

**Owner requirement:** Timesheets attach to calendars, organisations, and individuals;
widgets share information within the ecosystem.

**Proposed concept:** Widgets can exchange references and relevant context while
the owning widget remains responsible for its data and actions. Shared selection
does not mean every widget accesses every other widget's database.

**Why it matters:** Cooperation needs stable meaning and ownership, not just an
unstructured global bag of values.

**Illustration:** Selecting an individual and organisation provides context to
Timesheet. Calendar still owns calendar changes; Organisation still owns its
hierarchy and locations.

**Foundation question:** Distinguish selected context from a durable attachment
between business records. Detailed permission and persistence choices come later.

## F-8: Availability-aware shell composition

**Owner requirement:** The shell continues working when widgets stop.

**Proposed concept:** The shell provides a coherent way to access available widget
functionality and understand why dependent functionality is unavailable. Widgets
contribute their presentations and actions through extension points; the shell
does not need to learn calendar or timesheet business rules.

**Why it matters:** Preserve a usable ecosystem as the available set changes.

**Illustration:** Adding Calendar makes its functionality discoverable without
editing shell code. Stopping it removes or disables affected contributions while
the shell and Organisation remain usable.

**Foundation question:** Agree the shell's responsibilities before choosing page,
window, panel, navigation, or theme mechanics. The broad presentation direction
is now confirmed: declared contributions and widget-served embedded web UIs.

## Suggested order of discussion

First resolve the meaning of widget, instance, capability, and composition. Then
agree the shell's responsibility and how local/shared participation fits that
model. Define the release concept after the executable pieces are understood.
Choose technologies only after these foundations give us criteria to compare.

For each agreed feature, produce a dedicated specification with acceptance
criteria and test boundaries. The first implementation proof should exercise
backend cooperation and dependency loss without a UI, followed by presentation
and distribution proofs. This sequence is proposed, not yet an implementation plan.
