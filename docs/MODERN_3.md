# Modern 3 Obsidian

SentinelCore.UI 0.5.0.1 adds theme 2. Existing Classic and Modern 2 values, rendering paths and assembly binding versions are unchanged. A host chooses a theme when creating its own configuration. Preserve a saved value during upgrades.

## Using the shell

The host owns its ImGui window, geometry, opacity, selected page, minimize state and callbacks. Pass its scale, pages, status and content to ObsidianWindow.Draw. The scrollable page receives a local ObsidianCanvas. ObsidianDashboard positions the banner and zero to four cards. A compact rail and stacked layout accommodate narrow windows. Artwork preferences are local to the host. The shell uses static drawing with no animated transitions.

## Artwork provenance and lifetime

Obsidian.jpg is an original illustration sheet generated for Sentinel from the supplied design references. It contains a capital skyline, snowy behemoth, golem, gigantoad, fish and ship. The project distributes this sheet with its UI. Neither the interface references nor extracted game images are bundled. Text, status badges, switches and graph bars are drawn live.

Create one ObsidianArtwork per host using its ITextureProvider. The provider resolves the embedded sheet, local job icons and regional loading images asynchronously. Retain only shared requests (up to eight image keys and eight job keys). Acquire each frame's texture via TryGetWrap and let Dalamud manage it. A change of subject selects a different key immediately. Late loads cannot replace the current selection. Disabled, unavailable and corrupt illustrations fall back to the geometric crest and rank or activity icons. No network access, filesystem scan or player-data upload is involved.

## Territory inventory

[Territory-art.csv](Territory-art.csv) lists the 1,290 distinct row IDs found in the [XIVAPI TerritoryType sheet](https://v2.xivapi.com/api/sheet/TerritoryType) during the initial review. Includes unused and unnamed IDs. Group by intended use 13/14 and Mist 136 for housing, 1 for fields, named use 0 for cities, then nonzero ContentFinderCondition for duty-linked rows. These are inventory groups. They do not control runtime selection.

| Group | Rows | With a loading image key |
| --- | ---: | ---: |
| City | 18 | 18 |
| Field | 48 | 48 |
| Housing | 47 | 47 |
| Duty-linked | 795 | 795 |
| Other | 382 | 226 |

The 1,134 native candidates reuse 37 keys. The other 156 rows have no loading image key in this snapshot. One custom skyline covers 130 and 131. The remaining 1,288 rows lack a dedicated illustration. The runtime uses the current local sheet, including future IDs. Client file availability is unverified. Samples 02, 03 and 32 showed why a wide centered crop can lose sky and lower foreground. Inspect the upper-middle crop in game before assigning per-zone focal points. The regional image is shared scenery and does not imply an exact view of a zone.

## Dependency cards

Use `SentinelStatusCard.DrawPlugin` for a dependency. Pass the observed load state and a separate `required` flag calculated from the current mode. A loaded plugin gets the emerald surface. An unsatisfied requirement is marked **REQUIRED** on a red surface. A disabled or absent alternative stays neutral when another provider satisfies the requirement. Include configuration and operational readiness in the description or details. Preserve `SentinelStatusCard.Draw` for generic health, profile and diagnostic cards.

## Compact floating windows

Use `SentinelFloating.Draw` inside an existing custom-header window with zero outer padding, no background and no outer scrolling. The child handles content scrolling. Supply the same DPI-adjusted scale to geometry and drawing. Allow at least `SentinelFloating.MinimumWidth` and use `SentinelFloating.HeaderHeight` while collapsed, both multiplied by the scale. The caller retains ownership of visibility, position, expanded size, opacity and minimized state.

Keep `ObsidianStyle.Push` active with the plugin's existing fonts through the drawing callback. Companion plugins can reuse `SentinelHost.Fonts` without creating another atlas. Use `locked` with the native no-move flag to disable dragging. Set `independentContent` for cards that already have a separate opacity control. An inset in design units can be supplied via `padding`. The slider accepts a drag or Ctrl+click and a whole percentage. It calls the supplied save callback once when editing ends.
