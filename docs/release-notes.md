# Release Notes

This page summarizes user-facing changes by release. It focuses on features, workflow improvements, compatibility notes, and fixes that matter when upgrading or evaluating a new build.

## Unreleased

### Added

- Optional automatic update checks against the latest stable GitHub release when ModbusLab starts.
- Update notification actions to open the release page, skip one version, or disable future checks.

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
