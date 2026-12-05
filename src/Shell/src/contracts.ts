// Mirrors MyShell.WidgetContracts (contract version 1).
export type WidgetCommand = { id: string; title: string };
export type WidgetView = { id: string; title: string; path: string; commands: WidgetCommand[] };
export type WidgetCapability = { id: string; title: string; method: string; path: string };
export type WidgetHosting = { containerPort: number; healthPath: string; manifestPath: string };
export type Manifest = {
  contractVersion: number; id: string; title: string; version: string;
  hosting: WidgetHosting; views: WidgetView[]; capabilities: WidgetCapability[];
};
export type Contribution = { id: string };
export type Widget = { id: string; title: string; version: string; origin: string | null; state: string; container: string | null; image: string | null; releasePath: string; manifest: Manifest | null; error: string | null };
export type Snapshot = { widgets: Widget[]; logs: { at: string; id: string; message: string }[]; revision: number };
