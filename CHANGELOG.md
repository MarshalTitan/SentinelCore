# 0.13.0.5

Specialist workflows can enforce their own distance, waypoint and approach limits on every joined ground detour. Added a shared indicator for exhausted obstacle recovery.

# 0.13.0.4

Added shared obstacle recovery for eligible local ground movement. Check alternate ground paths before a permitted flight, keep the original movement owner and destination, and cancel pending calculations on stop or a territory change. Added a per-plugin flight preference and recovery diagnostics. Reviewed waypoint lists remain strict unless the caller explicitly permits rerouting. Live game verification is pending.

# 0.13.0.3

Movement callbacks can distinguish a keyboard or controller interruption from an explicit pause. Existing clients still receive the same pause command and stop the route. No IPC or preference changes.

# 0.13.0.2

Honor the automatic stuck recovery opt-out at the final progress timeout as well as during early detection. A stalled route pauses for review when retries are disabled.

# 0.13.0.1

Share travel settings and guarded Sprint and Peloton decisions. Track route progress, caller ownership, manual overrides and bounded recovery. See docs/NAVIGATION.md.

# 0.12.0.2

Embedded controls now inherit their host's widget palette, layout, scale, motion and opacity for a single synchronous draw. The shared HUD editor and switches follow the active theme. Includes isolated assembly rendering tests, deliberate Modern 2 selection, nested forwarding and failed-draw cleanup.

# 0.12.0.1

Prism, HUD and Hub share one per-character HUD editor and the same rendering decisions. Profiles can attach the shared appearance to a reviewed profile. Saved settings remain in their original plugins until a user chooses an override. Includes presets, recovery, a live module inspector and isolated-host tests.

# 0.11.0.1

Hub can distribute selected visual settings separately from theme choice. Compact navigation is independent of spacing. Explicit text and background values replace local factors without rewriting preferences. The new vendor search opens Exchange results without requesting travel or purchases.

# 0.10.0.1

The MappingTheRealm dependency card now offers the Puni.sh repository only after confirming the provider is missing. Installed copies show Open Settings, with enable or update guidance when needed. The shared UI has no source link action. This change leaves navigation and IPC behavior intact.

# 0.10.0.0

Adds [native MappingTheRealm 2.0 navigation](docs/NAVIGATION.md), coordinated movement leases in each game process, caller-specific route control and read-only previews. Hub can share preferences, inspect owners and request recovery. Rewind can collect bounded technical events. Existing activity leases, coordinator APIs, assembly bindings and settings remain compatible.

# 0.9.2.0

Adds the optional **Prism / Liquid Crystal** preset to Hub, local pickers and Profiles. Existing theme indices, defaults and saved selections stay unchanged. The shared Crystal renderer provides rounded blue-violet glass, bright text and cyan controls without requiring a native UI plugin.

# 0.7.0.1

Registers all 21 Sentinel entries in the shared Hub directory and exposes versioned settings, summary and capability contracts through SentinelHost.

# 0.7.0.0

Adds per-game activity ownership across isolated plugin contexts, local production IPC contracts and inventory bounds. Retains the existing assembly binding version.

# 0.6.1.1

[Shared UI](docs/MODERN_3.md) now includes full-card dependency states, optional table row colors and a scalable floating title bar. Consumers decide which dependencies are required for the active mode. The existing status API and assembly bindings remain compatible.

# 0.5.0.1

Adds the shared Modern 3 Obsidian window, responsive dashboard, controls, regional art resolver and illustrated banners. Existing Modern 2 consumers retain their binding versions and appearance. See [Modern 3](docs/MODERN_3.md) for adoption and artwork coverage.

# 0.4.1.5

Add opt-in Modern 2 canvas opacity, including ambient decoration, for consumers with transparent native window backgrounds. Defaults and foreground controls remain unchanged.

# 0.4.1.1

Replace legacy personal copyright attribution with MarshalTitan in package and assembly metadata. Preserve all runtime source, public APIs, and assembly binding versions from 0.4.1.0.

# Changelog

## 0.3.1.0

- Adds the canonical single-custom-header window policy, full-bleed app-shell style scope, and
  opt-in draggable header region so Modern consumers can remove the duplicate native title bar
  while retaining consumer-owned position, resizing, close, and collapse state.
- Refines Modern 2 into one continuous application surface with quieter separators instead of
  boxed rail/sidebar/content regions; the previous segmented treatment remains selectable.
- Adds retained primary-navigation icon render callbacks for scalable icon fonts or consumer-owned
  textures while Core continues to own hit targets, tooltips, state colours, badges, and motion.
- Adds clean text-only secondary navigation rows so category labels no longer need decorative
  letter prefixes; the existing icon-and-label overload remains available.
- Reworks settings-row geometry into a tested responsive resolver with wrapped descriptions,
  stable control columns, and safe narrow-width stacking so combos and sliders cannot cover text.
- Makes the procedural blue, violet, and teal ambient circles noticeably more visible with a small
  fixed number of layered fills and ring highlights while retaining deterministic reduced motion.
- Keeps Classic Sentinel, the original Modern configuration shell, and every `0.3.0` public entry
  point available so consumers can adopt the polished shell incrementally.

## 0.3.0.0

- Adds the opt-in `SentinelModernAppShell` application layout with a compact single-row header,
  fixed slim icon rail, optional secondary category sidebar, content pane, and optional action dock.
- Adds per-window, frame-rate-independent `SentinelModernMotion` for hover, selected navigation,
  page reveal, status pulse, and ambient drift with deterministic reduced-motion behavior.
- Adds the animated, clipped, asset-free Modern 2 ambient background while preserving the original
  static `DrawRings` API for existing consumers.
- Adds shared glass/gradient surfaces, shadows, glows, highlights, separators, pills, progress bars,
  status dots, glass cards, compact settings rows, and controller-aware switches.
- Adds refined ready, enabled, running, warning, error, neutral, accent, and custom status pills.
- Adds renderer-independent coverage for shell geometry, minimum sizes, non-stacking navigation,
  header scroll policy, UI scaling, reduced motion, motion state lifecycle, and status tones.
- Keeps Classic Sentinel and every `0.2.1` Sentinel Modern API source-compatible and behaviorally
  unchanged so consumers migrate explicitly.

## 0.2.1.0

- Keeps grouped Sentinel Modern navigation in a dedicated left sidebar at every supported window
  size, matching the approved Sentinel HUD configuration layout.
- Retains stacked navigation as an explicit opt-in for non-standard consumers rather than the
  shared shell's narrow-window default.
- Increases the standard header height and prevents the header child from showing scrollbars.
- Adds regression coverage for the left-sidebar default and optional stacked layout.

## 0.2.0.0

- Promotes the approved Sentinel HUD `0.8.3.0` visual language into `SentinelCore.UI` as the opt-in
  Sentinel Modern design system.
- Adds semantic Modern palette tokens, a reusable balanced style scope, responsive configuration
  shell, grouped navigation, cards, section and page headings, switches, status chips, and optional
  procedural ambience.
- Adds renderer-independent theme state and responsive-layout tests.
- Keeps every `0.1.0.0` API and the existing Classic Sentinel theme unchanged.

## 0.1.0.0

- Initial versioned Sentinel development libraries.
# 0.4.1.4

Add optional rail-free Modern 2 application shells for single-page tools using `SentinelModernAppLayoutOptions.Default with { HidePrimaryNavigation = true }`. The header, ambient canvas, scrollable page, close/minimize controls and motion remain shared. Default layouts and assembly binding version are unchanged. Consumers opt in independently.

