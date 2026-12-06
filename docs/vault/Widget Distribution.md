---
status: in-progress
status_date: 2026-12-05
---
# Widget Distribution

- Admins approve widget releases into an installation folder (Software Centre-like).
- Agreed: the shell treats widgets in the installation folder as trusted.
- Agreed 2026-12-05, first shell scenario: the install folder is the admin-approved release folder; placement authorizes runtime installation.
- Agreed completion format: publish `release.json` last beside `image.tar`; validate SHA-256 before and after copying locally. Implemented first-slice behavior; final verification and limits are tracked in [[Shell Usage]]. The `release.json` format is defined by the [[Widget Contract]] schema.
- ~~Open for this slice: whether eligible widget ids also require a runtime allow-list.~~ Agreed 2026-12-05: no separate widget-id allow-list; placement in the admin-approved folder authorizes installation. Release-format and integrity validation still apply.
- ~~Open for this slice: startup and removal policies.~~ Automatic startup agreed; see [[Widget Availability]].
- Agreed 2026-12-05, first shell scenario: deleting a widget release folder means uninstall; stop and remove its container, remove its runtime-owned image tag, and remove its shell entries. Implemented first-slice behavior; final verification and limits are tracked in [[Shell Usage]].
- Data ownership clarified 2026-12-05: the owner rejected shell-managed data-volume preservation on uninstall; widgets store their own data, and dependent widgets retain their own ingested versions. See [[Widget Cooperation]]. This does not authorize deletion of external widget-owned stores.
- ~~Proposed: replace an uninstalled open view with a “Calculator was removed” placeholder.~~ Owner declined for now on 2026-12-05; revisit after usability testing.
- Agreed 2026-12-05, provisional first-slice behavior: removing the active widget returns the shell to its empty/home view. Revisit after usability testing; no removal-message placeholder.
- Agreed 2026-12-05: only disappearance of the entire release folder triggers uninstall. Missing files inside an existing folder report an invalid release and leave an already-running widget alone; incomplete new releases cannot activate.
- Persistent-storage lifecycle is outside this stateless calculator slice.
- Agreed 2026-12-05: a new installation failing validation, image import or readiness remains visible as failed in dev tools, with no usable contributions. Do not retry endlessly; recovery requires removing its folder and republishing the release. Implemented; final verification is tracked in [[Shell Usage]]. For an already-running widget, missing files remain subject to the partial-deletion rule above. Developed 2026-12-06: the rejection is remembered in the installation catalog, so a restart does not retry it either. A release claiming a widget id that another folder already installs is rejected the same way (AC-20); see [[Widget Execution]].
- ~~Proposed: poll the release folder every 500 ms.~~ Agreed 2026-12-05: poll every five seconds for the first shell scenario.
- Agreed 2026-12-05: a complete, valid calculator release becomes Ready within 60 seconds of publication, assuming Podman is already running. Includes polling, validation, import, startup and actual readiness; this is an acceptance target, not verified behavior.
- ~~Proposed: remove shell entries within two seconds of folder deletion.~~ Superseded by five-second polling.
- ~~Agreed 2026-12-05: remove the deleted widget's shell entries within seven seconds of release-folder deletion in all cases.~~ Refined 2026-12-05: target seven seconds with SSE connected, or twelve seconds while five-second fallback polling is active. Includes five-second folder polling and processing/notification allowance. Container cleanup may continue afterward, with progress visible in dev tools. These are acceptance targets, not verified behavior.
- Agreed: releases declare required permissions for admin review; not enforced by the shell.
- Agreed direction 2026-12-05: releases are signed (cosign-style) and the runtime verifies an admin key, so approval means signed, not merely placed. A SHA-256 value beside the archive detects only corruption. First-slice placement-only approval stays until this feature is agreed. See [[Prior Art]].
- Running shells with access check for updates.
- Shells copy releases locally and install without user interaction.
- Proposed direction: protect active work and retain a working version.
- ~~Deferred: package format, activation timing, and recovery details.~~ First-slice completion format agreed above; valid releases start automatically as described in [[Widget Availability]]. Update activation and recovery details remain open.
- Open: distribution of local content versus deployment of shared backends.
- Evaluate update isolation independently of language compilation.
- Separate widget execution and widget-served web UIs support independent releases.
- ~~Open: folder-based installation of container images.~~ Agreed 2026-12-05 for the first shell slice: a widget release in the folder is its manifest plus a container image archive; the runtime imports, starts and reports it once ready.
- Proposed: approved image archives plus release metadata, imported locally; see [[Container Hosting]].
- Resolved conflict: unattended installs versus untrusted widgets; approval happens before the folder.
- Known concern, outside shell scope: approval process, admin roles, and permission review.
- With a browser shell, unattended folder discovery and installation belong to a host-side runtime; see [[Browser Shell]].

## Runtime installation catalog

Agreed 2026-12-05 during [[First Shell Hardening]]: use runtime-owned SQLite for
installation records, container ownership and allocated addresses, so startup can
reconcile durable records with actual execution. This is operational metadata;
it does not choose storage for widget/user data or pre-empt that separate decision.
Schema/migration maintenance is an accepted cost. ~~Implementation and reconciliation
policy are still pending.~~ Developed 2026-12-05. `SqliteInstallationCatalog` stores
the following in `{CacheFolder}/runtime.db`:
- the runtime identity;
- each installation's opaque id, approved folder, release, cached archive path,
  origin, owned container and image names, and phase.

Origins, containers and images are unique. Cached releases live in
`{CacheFolder}/releases/{installation}` until uninstall. Restart reconciliation is
described in [[Widget Execution]].

Verified proof: descriptor-last publication, SHA-256 checked image archives,
local copy/import, unattended activation, data preservation and failed-readiness
rollback. Repeated scans retain working versions. Production package/update
policy ~~and agent restart reconciliation~~ remain open; restart reconciliation was
developed in the first shell (2026-12-05). See [[Validation Spike Usage]].

[[Ecosystem Map]] · [[Shell]] · [[Local and Shared Hosting]] · [[Compilation and Updates]]
