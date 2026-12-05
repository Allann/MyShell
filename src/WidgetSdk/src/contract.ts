// Generated from src/Widget.Contracts/widget-contract.schema.json by scripts/contract-types.mjs. Do not edit.

/**
 * This interface was referenced by `WidgetRelease`'s JSON-Schema
 * via the `definition` "ContractVersion".
 */
export type ContractVersion = 1;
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
