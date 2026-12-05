// Widget contract types are generated from the contract schema and come from the widget SDK.
import type { WidgetManifest } from '@myshell/widget-sdk';
export type { WidgetCapability, WidgetCommand, WidgetManifest, WidgetView } from '@myshell/widget-sdk';

// Runtime registry snapshot. Hand-written until the runtime's closed lifecycle is modelled (alignment step 4).
export type Contribution = { id: string };
export type Widget = { id: string; title: string; version: string; origin: string | null; state: string; container: string | null; image: string | null; releasePath: string; manifest: WidgetManifest | null; error: string | null };
export type Snapshot = { widgets: Widget[]; logs: { at: string; id: string; message: string }[]; revision: number };
