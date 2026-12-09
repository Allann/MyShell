// Generated from src/Platform/Widget.Contracts/widget-contract.schema.json by scripts/contract-types.mjs. Do not edit.

/**
 * 1, or 2 when the manifest declares events. A release and its manifest use the same version.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "ContractVersion".
 */
export type ContractVersion = 1 | 2;
/**
 * Lowercase identifier: a letter, then letters, digits or hyphens; at most 63 characters.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "Id".
 */
export type Id = string;
/**
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "Text".
 */
export type Text = string;
/**
 * A path on the widget's own origin: starts with one '/', contains no backslash.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "OriginRelativePath".
 */
export type OriginRelativePath = string;
/**
 * An event type name such as calendar.created or reportingLine.changed. It needs no widget prefix: events are published under the publishing widget's id.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "EventType".
 */
export type EventType = string;
/**
 * An event type name, or a name prefix ending in .* such as calendar.*.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "EventTypeFilter".
 */
export type EventTypeFilter = string;
/**
 * A widget as the runtime reports it. Fields guaranteed in each lifecycle state are stated by its branch.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "WidgetStatus".
 */
export type WidgetStatus =
  WidgetStarting | WidgetImporting | WidgetReady | WidgetUnavailable | WidgetFailed | WidgetRemoving | WidgetRemoved;

/**
 * What the runtime needs to install and run an approved widget.
 */
export interface WidgetRelease {
  contractVersion: ContractVersion;
  manifest: WidgetManifest;
  hosting: WidgetHosting;
  /**
   * Image name inside the archive.
   */
  image: string;
  /**
   * SHA-256 of image.tar.
   */
  sha256: string;
}
/**
 * What the shell and other widgets see.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "WidgetManifest".
 */
export interface WidgetManifest {
  contractVersion: ContractVersion;
  id: Id;
  title: Text;
  version: Text;
  /**
   * View ids are unique within the manifest.
   */
  views: WidgetView[];
  /**
   * Capability ids are unique within the manifest.
   */
  capabilities: WidgetCapability[];
  events?: WidgetEvents;
}
/**
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "WidgetView".
 */
export interface WidgetView {
  id: Id;
  title: Text;
  path: OriginRelativePath;
  /**
   * Command ids are unique within the view.
   */
  commands: WidgetCommand[];
}
/**
 * A command handled by the open view, delivered through the presentation bridge.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "WidgetCommand".
 */
export interface WidgetCommand {
  id: Id;
  title: Text;
  /**
   * Shown and dispatchable only while the shell's developer tools are open, for example to load test data.
   */
  developerOnly?: boolean;
}
/**
 * A backend operation invoked through the runtime.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "WidgetCapability".
 */
export interface WidgetCapability {
  id: Id;
  title: Text;
  method: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';
  path: OriginRelativePath;
}
/**
 * Version 2 only: the events this widget publishes and consumes. The runtime provisions delivery from it at install.
 */
export interface WidgetEvents {
  publishes: EventType[];
  consumes: EventSubscription[];
  /**
   * A path on the widget's own origin: starts with one '/', contains no backslash.
   */
  snapshot?: string;
}
/**
 * Events consumed from one source widget, which need not be installed.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "EventSubscription".
 */
export interface EventSubscription {
  from: Id;
  /**
   * @minItems 1
   */
  types: [EventTypeFilter, ...EventTypeFilter[]];
}
/**
 * Runtime-facing: how to reach a started widget container.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "WidgetHosting".
 */
export interface WidgetHosting {
  containerPort: number;
  healthPath: OriginRelativePath;
  manifestPath: OriginRelativePath;
}
/**
 * Event declarations. Published types are unique; consumed sources are unique; a snapshot route needs published types.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "WidgetEvents".
 */
export interface WidgetEvents1 {
  publishes: EventType[];
  consumes: EventSubscription[];
  /**
   * A path on the widget's own origin: starts with one '/', contains no backslash.
   */
  snapshot?: string;
}
/**
 * Release being verified, or container started and awaiting readiness.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "WidgetStarting".
 */
export interface WidgetStarting {
  id: string;
  title: string;
  version: string;
  origin: null;
  state: 'starting';
  container: string | null;
  image: string;
  releasePath: string;
  manifest: null;
  error: null;
}
/**
 * Image archive being imported.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "WidgetImporting".
 */
export interface WidgetImporting {
  id: string;
  title: string;
  version: string;
  origin: null;
  state: 'importing';
  container: string;
  image: string;
  releasePath: string;
  manifest: null;
  error: null;
}
/**
 * Serving its views and capabilities.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "WidgetReady".
 */
export interface WidgetReady {
  id: string;
  title: string;
  version: string;
  origin: string;
  state: 'ready';
  container: string;
  image: string;
  releasePath: string;
  manifest: WidgetManifest;
  error: null;
}
/**
 * Installed, but its health check is failing.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "WidgetUnavailable".
 */
export interface WidgetUnavailable {
  id: string;
  title: string;
  version: string;
  origin: string;
  state: 'unavailable';
  container: string;
  image: string;
  releasePath: string;
  manifest: WidgetManifest;
  error: null;
}
/**
 * Release rejected or installation failed; nothing is running.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "WidgetFailed".
 */
export interface WidgetFailed {
  id: string;
  title: string;
  version: string;
  origin: null;
  state: 'failed';
  container: null;
  image: string | null;
  releasePath: string;
  manifest: null;
  error: string;
}
/**
 * Release withdrawn; container cleanup in progress or failed (error). Keeps what the prior state had.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "WidgetRemoving".
 */
export interface WidgetRemoving {
  id: string;
  title: string;
  version: string;
  origin: string | null;
  state: 'removing';
  container: string | null;
  image: string | null;
  releasePath: string;
  manifest: WidgetManifest | null;
  error: string | null;
}
/**
 * Container and owned image removed.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "WidgetRemoved".
 */
export interface WidgetRemoved {
  id: string;
  title: string;
  version: string;
  origin: null;
  state: 'removed';
  container: string | null;
  image: string | null;
  releasePath: string;
  manifest: WidgetManifest | null;
  error: string | null;
}
/**
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "Interaction".
 */
export interface Interaction {
  at: string;
  id: string;
  message: string;
}
/**
 * An event the runtime saw cross the broker: its CloudEvents envelope only, never its data.
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "ObservedEvent".
 */
export interface ObservedEvent {
  time: string;
  /**
   * The publishing widget's id.
   */
  source: string;
  type: string;
  /**
   * The publisher's outbox position.
   */
  sequence: number;
  id: string;
}
/**
 * The runtime registry as the shell receives it (GET /api/snapshot and the change stream).
 *
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "RuntimeSnapshot".
 */
export interface RuntimeSnapshot {
  widgets: WidgetStatus[];
  logs: Interaction[];
  revision: number;
  /**
   * Broker provisioning: no widget declares events, every plan applied, or a failed apply awaiting retry.
   */
  broker: 'none' | 'provisioned' | 'pending';
  /**
   * The most recent events seen since the runtime started, oldest first; kept in memory only.
   *
   * @maxItems 200
   */
  events: ObservedEvent[];
}
