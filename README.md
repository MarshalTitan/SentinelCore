# Sentinel Core

[Appearance guide](docs/APPEARANCE.md) · [Theme gallery](docs/themes/README.md) · Core 0.8.0.1 adds live themes, a portable cosmetic format and optional Hub coordination.

Sentinel Core is the opt-in development foundation for future MarshalTitan Sentinel plugins. It is a set of versioned libraries, not an installable Dalamud plugin, not a catalog entry, and not a shared runtime service.

**SentinelHUD** supplied the first live-tested Sentinel Modern preview and remains the intended first
consumer of the opt-in Sentinel Modern 2 application shell. Existing plugins remain independent
until they are deliberately migrated in separate, tested work.

## Shared HUD appearance

Core 0.12.0.1 adds [HUD Studio](docs/HUD_STUDIO.md). Prism, HUD, Hub and Profiles each ship their own compatible copy. Existing appearance IPC and settings remain available.

## Navigation for new plugins

Use the [native navigation integration](docs/NAVIGATION.md) in Core 0.10.0.0 for movement. Enable MappingTheRealm 2.0+ from [Puni.sh](https://love.puni.sh/ment.json) when a workflow needs it. Shared planning, profiles and diagnostics remain usable independently. See the [Sentinel dependency and migration guide](https://github.com/MarshalTitan/Sentinel/blob/main/docs/MAPPING_THE_REALM.md) for external provider requirements.

## Packages

| Package | Target | Purpose |
|---|---|---|
| `MarshalTitan.SentinelCore` | `net10.0` | Identity/versioning, configuration coordination, diagnostics, lifecycle safety, job-role models, and IPC contracts |
| `MarshalTitan.SentinelCore.Dalamud` | `net10.0-windows` / Dalamud API 15 | Dalamud configuration and logging adapters plus dynamic `ClassJob` metadata |
| `MarshalTitan.SentinelCore.UI` | `net10.0-windows` / Dalamud API 15 | Classic and opt-in Sentinel Modern palettes, application shell, navigation, motion, glass surfaces, controls, role colours, and balanced ImGui scopes |

## Standalone utilities

Use one `SentinelHost` per plugin with a `SentinelPreferences` subclass. The host registers a command, both Dalamud open actions and the optional local `Sentinel.<internal name>.Summary.v1` endpoint. Dispose it before tearing down the feature. `SentinelPanel` also works in native render tests without registering IPC. Geometry uses logical pixels and is saved after dragging.

`SentinelSignals` sends three integers on `Sentinel.SentinelCore.Signal.v1`. Source and kind use stable append-only enum values. The final value is a small count, duration or state code in 0…100000. Do not send identifiers, message text, coordinates or credentials. Consumers must treat these local events as advisory, never as authority to take a game action. Callbacks can arrive on the sender thread. Dispose subscriptions and queue bounded work when needed. There is no persistence or network transport in the channel.

## Modern 3 Obsidian

Version 0.6.0.1 retains assembly binding 0.4.1.0. For a **new** installation initialize the theme to `Obsidian.Theme` (2). Existing configurations keep their numeric choice of Classic (0), Modern 2 (1) or Obsidian (2). Each consumer owns its configuration and a single `ObsidianFonts` constructed with its plugin interface and disposed on unload. A minimal window integration follows.

```cs
// Wrap each window from before Begin to after End, including detached panels.
using var look = settings.Theme == Obsidian.Theme
    ? ObsidianStyle.Push(settings.Design, fonts)
    : default;
var theme = settings.Theme;
if (ObsidianStyle.SelectTheme(ref theme))
{
    settings.Theme = theme;
    Save();
}
if (ObsidianStyle.Active) settings.Design.DrawTextSize(Save);
```

Put the selector in the window body. For WindowSystem use PreDraw and PostDraw for the outer scope. Pass the original Dalamud scale into ObsidianWindow.Draw and use ObsidianStyle.Scale for child controls. Use SentinelThemePalette for nested panels. Text size is stored per plugin in ObsidianOptions and accepts 85–135%. The independent atlas builds asynchronously on first use. Lato Regular and Bold are bundled under the SIL Open Font License in src/SentinelCore.UI/Fonts.

ObsidianArtwork accepts a local manifest path and a texture provider. Only Hub and S Rank ship their respective image packs. The lookup uses territory IDs, hunt DataIds and confirmed SS profiles. No texture wrap survives the draw call. The original atlas API remains available to earlier consumers.

## Sentinel Modern 2

Modern 2 adds a polished application-style shell without replacing the existing configuration
shell. Its canonical shared pieces include:

- a 56px compact header and 64px icon navigation rail;
- an optional 196px secondary settings sidebar;
- an optional 72px action/status dock;
- a unified, full-bleed application surface and single-custom-header window policy;
- retained custom icon rendering for Font Awesome glyphs or consumer-owned textures;
- clean text-only secondary navigation without letter placeholders;
- responsive settings rows that stack controls before text can overlap;
- frame-rate-independent hover, selection, page-reveal, pulse, and ambient motion;
- deterministic reduced-motion behavior;
- more visible procedural blue, violet, and teal background glows and rings;
- glass cards, gradient surfaces, shadows, glows, highlights, separators, pills, progress bars,
  status dots, settings rows, and controller-aware switches.

All measurements are logical pixels and scale with Dalamud UI scaling. Primary and secondary
navigation always remain on the left; the shared layout never stacks navigation above content.
The shell draws inside a consumer-owned Dalamud window, keeping window lifetime, saved position,
resizing, and close/collapse policy under the consumer's control. `SentinelModernWindowChrome`,
`SentinelModernStyleScope.PushAppShell`, and opt-in header dragging provide the canonical frameless
integration without changing older configuration-shell consumers.

## Design rules

- No `IDalamudPlugin` implementation, plugin manifest, installable ZIP, or `repo.json` entry.
- No existing Sentinel plugin is required to reference Core.
- Consumers pin an exact release or commit. Upgrades are explicit per plugin.
- The generic assembly has no Dalamud dependency.
- FFXIV job metadata is discovered from the live `ClassJob` sheet; job IDs are not hard-coded.
- Optional IPC calls fail closed and report a structured result.
- Disposable resources are unwound in reverse registration order and one failure does not prevent later cleanup.

See [ADOPTION.md](ADOPTION.md) for the exact opt-in workflow,
[docs/MODERN_THEME.md](docs/MODERN_THEME.md) for both Modern generations, and
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for component boundaries.

## Build and test

The complete solution needs .NET 10 and current Dalamud development files. Set `DALAMUD_HOME` to the directory containing `Dalamud.dll`, then run:

```powershell
dotnet restore SentinelCore.slnx -m:1
dotnet build SentinelCore.slnx -c Release --no-restore -m:1
dotnet run --project tests/SentinelCore.Tests/SentinelCore.Tests.csproj -c Release --no-build
dotnet run --project tests/SentinelCore.UI.Tests/SentinelCore.UI.Tests.csproj -c Release --no-build
dotnet pack src/SentinelCore/SentinelCore.csproj -c Release --no-build -o artifacts/packages
dotnet pack src/SentinelCore.Dalamud/SentinelCore.Dalamud.csproj -c Release -p:Platform=x64 --no-build -o artifacts/packages
dotnet pack src/SentinelCore.UI/SentinelCore.UI.csproj -c Release -p:Platform=x64 --no-build -o artifacts/packages
```

The single-node restore/build avoids a NuGet SDK resolver race when two Dalamud SDK projects are evaluated together. GitHub Actions downloads current Dalamud development files and performs this build on every push and pull request.

## Production coordination

Acquire a SentinelActivityLease immediately before taking control. Retry only after checking the character, territory, provider availability and task state. The owner can acquire again without nesting. Only that instance can release it. Hold it until the action settles. Dispose it on unload. This is a cooperative in-process guard across plugin contexts, independent of Hub. Older providers require separate readiness checks. Never use a lease as proof that an unrelated movement provider is idle.

Production IPC carries local observations and user-selected navigation requests. Treat unavailable responses as unknown. Storage observations have Unix timestamps in seconds and require verification before transfer. Opening a recipe, item or goal does not authorize a transaction.

## Required Hub registration

Add each plugin to [HubCatalog.json](src/SentinelCore/Ipc/HubCatalog.json). Register the exact internal name, display name, settings-only command, card label, supported icon and optional integrations. The directory also describes missing installations. Use the Summary adapter with SentinelHost. Supply a cached, permission-filtered summary of up to two lines and 160 characters. A disabled feature must never be enabled by rendering, loading or opening settings. The host advertises Registration.v1, Summary.v1 and OpenSettings.v1 under the plugin namespace. Capabilities describe available user actions. Hub accepts only reviewed settings routes and the existing explicit Rewind preview. The Bridge adapter is for known older releases only.

Before publishing, verify the checklist in [Sentinel](https://github.com/MarshalTitan/Sentinel/blob/main/RELEASE_PROCESS.md). Test direct settings, availability, missing optional integrations, Quick Launch, card layout persistence and Profiles compatibility. Test independently with Hub unloaded.

## Drawing another plugin's settings

Within the current style and opacity scopes, wrap the synchronous provider call in `using var publication = EmbeddedTheme.Publish(localLayout, reducedMotion);`. In the provider wrap the settings in `using var host = EmbeddedTheme.Inherit();`. Use `host.Present` for older peers. The scale already includes DPI. Nested providers forward the outer host. Never keep a scope beyond the synchronous draw or push a second window theme. Use `Appearance.OwnerCurrent` and `OwnerLayout` for native palettes or model previews. Capture and profile persistence remain local. The versioned thread slot carries only visual values and is restored on every exit.
