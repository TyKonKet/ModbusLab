# Release Notes

This page summarizes user-facing changes by release. It focuses on features, workflow improvements, compatibility notes, and fixes that matter when upgrading or evaluating a new build.

## Unreleased

### Added

- Optional automatic update checks against the latest stable GitHub release when ModbusLab starts.
- Update notification actions to open the release page, skip one version, or disable future checks.
- Versioned project format 2 with deterministic migration from unversioned version 1 projects.
- Guided corrupt-project recovery that preserves the active file, searches backups newest-first, and requires confirmation before repair or default-project creation.
- A shared domain validator used by WPF editors and MCP for server settings, Watches, simulation rules, fault rules, reactions, and Watch values.
- A Windows CI baseline and xUnit regression suite for runtime, validation, persistence, recovery, MCP permissions, and update checks.

### Improved

- Project saves now use a verified temporary file, backup, and atomic replacement. Save failures remain visible without advancing the last-successful-save time.
- Startup memory policies run only after a successful TCP bind and mutate the runtime memory in place. Failed binds no longer clear or restore memory.
- Global response delay is cancellable, applies to successful responses, exceptions, and connection drops, and is additive with the first matching fault-rule delay.
- Address simulations write their full range as one block and invoke local reactions once. UI and MCP now share the same runtime-only simulation arming state.
- Dedicated MCP validation tools return `valid`, a normalized model, and field errors inside a successful validation response. Invalid upserts fail consistently, including in dry-run mode.
- The release pipeline runs tests before screenshot generation and publishing, and builds with warnings treated as errors.

### Security

- MCP remains disabled and bearer-token protection remains enabled by default.
- MCP mutation permission is now disabled by default for new projects and files that omit the property. Existing explicit `true` values remain compatible.
- Read operations and dry runs remain available in read-only mode. MCP clients cannot enable mutation permission themselves, but an already-authorized client may disable it.

### Fixed

- Repeated startup-memory application no longer replaces the data-store memory reference or loses persistent writes.
- Typed Watch increment reactions now honor their configured step instead of reading only the first raw register.
- Multi-address simulations no longer trigger local reactions once per individual element.
- Legacy invalid configurations and duplicate Watch names are preserved and reported in diagnostics instead of being silently rewritten.

### Compatibility Notes

- Existing unversioned project files load as version 1 and migrate in memory to version 2; the next successful save writes the explicit version.
- `ModbusLab.ServerExport` remains at version 1 and its file format is unchanged.
- Future unsupported project versions block startup without automatic recovery or overwrite.

## 1.1.0

### Added

- Local MCP server for LLM-assisted inspection and control of the running ModbusLab workspace.
- MCP resources and tools for servers, memory, watches, simulation rules, fault rules, reactions, traffic diagnostics, stats, logs, and server import/export.
- Secure MCP settings with loopback binding, optional bearer token requirement, mutation control, token copy, endpoint copy, and token regeneration.
- Server import/export as `*.modbuslab-server.json`, including persistent server settings, memory, startup snapshot, watches, simulation rules, fault rules, and reactions.
- Typed simulation targets that can write through existing Watches instead of only raw addresses.
- New simulation modes: Constant, Ramp, SquareWave, Pulse, Sawtooth, and Noise.
- Advanced simulation timing controls: initial delay, duration, max hits, phase offset, and jitter.
- Signal preview and per-rule runtime diagnostics for simulation rules.

### Improved

- Boolean Watches now use a directly clickable checkbox in the Value column.
- Watch values are visually centered for a cleaner mixed-value grid.
- Simulation rule editor now uses a progressive, mode-aware layout that hides irrelevant fields.
- Application Settings now uses a wider, resizable, grouped layout instead of a long single-column form.
- Main view footers now stretch with the window, trim long dynamic values, and expose full values through tooltips.

### Compatibility Notes

- Existing project files continue to load without manual migration.
- Existing simulation rules remain address-target rules unless explicitly changed.
- MCP is disabled by default and requires the WPF app to be running.
- Imported servers are always added as new server instances with a new ID and non-conflicting port.
