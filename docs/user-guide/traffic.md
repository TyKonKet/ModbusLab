# Traffic Analysis

The traffic views show what clients are doing in real time. They are useful for diagnostics, reverse engineering polling behavior, and validating client integrations.

## Clients

![Connected clients](../assets/screenshots/light/traffic-clients.png){ .theme-shot .theme-shot-light }
![Connected clients](../assets/screenshots/dark/traffic-clients.png){ .theme-shot .theme-shot-dark }

The Clients view lists connected and recently disconnected clients.

It shows request counts, error counts, bytes in/out, request rate, latency, connection time, and last activity summary.

## Blocks

![Observed blocks](../assets/screenshots/light/traffic-blocks.png){ .theme-shot .theme-shot-light }
![Observed blocks](../assets/screenshots/dark/traffic-blocks.png){ .theme-shot .theme-shot-dark }

The Blocks view groups requests by:

- client;
- memory area;
- access type;
- function code;
- address range.

This makes polling behavior easier to read than raw logs. Rows use a stable range-first order so active traffic does not constantly reshuffle the table.

## Log

![Traffic log](../assets/screenshots/light/traffic-log.png){ .theme-shot .theme-shot-light }
![Traffic log](../assets/screenshots/dark/traffic-log.png){ .theme-shot .theme-shot-dark }

The Log view groups similar request/response entries so high-traffic sessions stay readable. Each row tracks count, timestamps, client, function, result, and request/response byte sizes.

Open request or response bytes from the footer to inspect the full hex payload.

Use **Freeze updates** when traffic is moving too quickly to inspect a row. The server keeps collecting and aggregating logs, but the visible Log table, selected row, and footer stay fixed until you choose **Resume live**.

![Frozen traffic log](../assets/screenshots/light/traffic-log-frozen.png){ .theme-shot .theme-shot-light }
![Frozen traffic log](../assets/screenshots/dark/traffic-log-frozen.png){ .theme-shot .theme-shot-dark }

## Stats

The Stats view summarizes server-level activity:

- total requests;
- requests per second;
- bytes in/out;
- clients and connections;
- errors and exceptions;
- latency;
- function distribution.

## Diagnostics

Diagnostics provides runtime checks for the selected server configuration, traffic, health, automation, and self-test output.

![Diagnostics view](../assets/screenshots/light/diagnostics.png){ .theme-shot .theme-shot-light }
![Diagnostics view](../assets/screenshots/dark/diagnostics.png){ .theme-shot .theme-shot-dark }

## Table Controls

Clients, Blocks, Log, and Stats use the shared table interactions for row selection, sorting, column layout, row context menus, header context menus, and live update freezing.

See [Table Controls](tables.md) for the common grid controls.
