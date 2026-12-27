# Shared HUD appearance

Use the studio in Prism, HUD or Hub. Each installs independently. Profiles can capture and restore the applied overrides when a user associates them with a profile.

## Contract for consumers

- Connect once with `HudStudio.Connect` and dispose the registration when the plugin unloads. Render `HudStudio.Draw()` inside a scrolling region. Keep renderer-specific layout, visibility, native approval and gameplay controls in the owning plugin.
- Report the configured HUD modules and native groups before applying any ownership rules. Report changes only. Never feed a resolved decision back into a capability report.
- Read `HudStudio.For(id)` to decide whether to draw. Check the renderer's own safety and visibility rules too. Automatic prefers a configured HUD replacement, then a selected and approved native finish. Combined uses one HUD renderer with the live Prism palette. Native leaves the game in charge.
- The versioned endpoint is `Sentinel.<InternalName>.HudStudio.v1`. String messages request capabilities or signal changes and departures. The HUD inspector runs synchronously on the game UI thread. Clients reread a committed revision on notification and never persist a received notification.
- The active character is checked at most once every 300 ms on idle updates. Saves and profile exports check the character again. The path under `pluginConfigs/SentinelShared/HudStudio` uses a hashed content ID. No character name or ID enters the profile attachment. The digest is a local lookup key, not an access credential.

## Persistence and recovery

Schema 1 contains explicit component overrides. Absent fields inherit the original renderer settings. The book keeps one previous appearance and up to 24 named presets per character. Preview drafts are local. A cross-client writer lock and a revision comparison prevent stale writes. Reloading a newer revision invalidates open previews. Automatic file replacement keeps the prior book in a sibling `.bak` file. Recovery validates the backup and retains the damaged book under an `.invalid` suffix.

The Profiles attachment includes just the active snapshot. Profile imports validate the schema, field names, component IDs, ownership capabilities and numeric ranges. An older profile without an attachment leaves HUD overrides alone. Explicit HUD module edits use the existing HUD configuration and layout library. They are outside the shared appearance history.

## Validation

Run the UI test project on Windows with the Dalamud SDK. The focused `--hud-studio` switch runs the ownership matrix, a synthetic string-only IPC bus with isolated assemblies, persistence, conflict, recovery and allocation checks, plus ImGui frames on Windows. Verify live addon bounds, theme rendering and manual visibility in the game after changing client builds.
