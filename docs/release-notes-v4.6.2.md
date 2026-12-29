# Release Notes — Version 4.6.2

## Auto Farm

- **Speculative marches are recalled, not dropped** — node-state inference
  (free node, remaining resource 0, missing/evicted node, timeout) sends
  `MoveBack` and keeps the march tracked until real home evidence
  (`0x2794` / stop-home) or an explicit `0x2791` rejection. Collect reports no
  longer resolve marches by coordinates; reused `MarchIndex` home markers are
  cleared on dispatch.
- **Unified slot state** — per-slot configuration, target, busy/pause,
  quarantine and rejection state live in `FarmSlotLedger`.
- **Manual recall pause / resume** — a manual recall pauses the owning slot;
  the **Resume** button appears only after the recalled march is actually home.
  Automatic recall never pauses the slot.
- **Arrival timing refresh** — node arrival and stationed notices reset the
  no-ETA counter and request fresh target timing; target-data replies are
  correlated even when `MarchEntityId` is absent.
- **Auto Farm status panel** — recalling/returning rows show no ETA and fall
  back to a timeout progress bar: orange during timeout, green during normal
  progress. The panel refreshes values every 250 ms without CSS-style
  transitions.

## UI

- **Selection header** — hidden unless the account selection is partial.
- **Version display** — UI window/version badge and API server version are
  derived from the built assembly. `Directory.Build.props` is the single source
  of the version; release workflow publish jobs override it from the tag.

## Release engineering

- Release workflow now passes the resolved tag version to every publish job
  and validates tag/version props consistently.
- Added **Linux arm64** builds for the client, CLI and API Server
  (`FesticalDoomsdayClient-linux-arm64.7z`, `FesticalDoomsdayClient.Cli-linux-arm64.7z`,
  `FesticalDoomsdayServer-linux-arm64.7z`).
