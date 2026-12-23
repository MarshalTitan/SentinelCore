# Sentinel appearance

Open **Appearance → Theme Manager** in Hub or use `/shub themes`. Preview a look and adjust its settings before applying it. Global changes keep individual overrides. Apply to All replaces overrides. A plugin that has never received a preference continues to use its saved theme. A fresh installation uses Obsidian. Classic, Modern 2 and Obsidian keep values 0, 1 and 2. Crystal and Imperial use 3 and 4. A custom look is a named snapshot of its base family. Preset edits do not modify active snapshots until applied.

## Matching Sentinel Prism

Choose **Prism / Liquid Crystal** in the Hub Theme Manager or in an individual plugin’s **Window theme** list. **Apply to All** also replaces per-plugin overrides. Use the regular global option to keep those exceptions. Save the look in Profiles to return to it later. Selecting the preset changes plugin windows only. Prism controls native game windows separately and is optional.

The preset uses the Crystal family and the existing version 1 appearance format. Its colors match Prism’s default blue-violet finish with brighter text accents for compact controls. The existing Modern 4 / Crystal remains available. Performance mode removes material effects.

## Integration

- SentinelHost attaches and detaches automatically. Other hosts retain the disposable returned by `Appearance.Attach(pi, internalName)` through shutdown. Hub supplies the third argument `true`. Register the plugin in the Hub directory.
- Use `Appearance.Resolve(savedTheme)` for legacy layout switches. A result of 2 uses the shared detailed canvas, which renders Obsidian, Crystal or Imperial. A custom look can also use the Classic and Modern shells. Use `ObsidianStyle.Push`, `ObsidianWindow`, `SentinelFloating` and semantic palette roles. Original textures, portraits, gameplay colours and HUD overrides remain independent.
- `Appearance.Preview` scopes an unsaved draft. `ThemeSpec.Export` and `TryImport` carry only the versioned appearance. Imports have a size bound, reject unknown fields, duplicate keys and unsupported values, and never access a file path. Review text contrast against both the card and the window background.
- Hub exposes local IPC `Sentinel.SentinelHub.Appearance.Read.v1`, `Assign.v1` and `Profile.v1` under the same prefix. Each client receives `Sentinel.<internalName>.Appearance.Apply.v1`. Updates are event-driven. The last applied look is stored in each plugin's configuration directory as `appearance.v1.json`. The live Hub is authoritative when it has an explicit selection. Profiles can apply to loaded clients directly when Hub is absent.
- Performance uses solid surfaces and suppresses animation. Balanced uses lightweight highlights. Quality and Ultra add more material details. Reduced motion snaps animated values. Closed panels skip painting and minimized headers skip content.

## Rendering decision

The [Glasswork project](https://gitlab.com/grindless/ffxiv-glasswork) and [published .NET 10 beta](https://www.nuget.org/packages/Glasswork.Dalamud/0.1.0-beta.5) describe a D3D11 scene capture, blur and refraction pipeline. An [API 15 consumer](https://github.com/Abelss0n/GlassChat/blob/6ce97f69b644f5c1c3e08193e32bf7c9135737b0/GlassChat/Ui/GlassHost.cs) illustrates device lifecycle, resizing, materials and fallback. A pane capture adds GPU work, particularly across multiple clients. The producer's warm allocation claim was not benchmarked here. The package lists MIT. The current upstream GitLab notice files could not be fully verified. Do a fresh dependency and attribution review before importing any upstream implementation, shaders, fonts, icons or palettes.

Core uses original draw-list geometry. Crystal uses translucency, gradient diffusion and rim lighting with existing art. Frost diffusion simulates scattering. Core does not sample the game framebuffer or implement optical refraction. Imperial uses bronze edge details, gold trim, embossed controls and ornaments. No Glasswork code or assets were added to Core. Existing Lato licensing remains in Fonts/OFL.txt. Existing consumers with their own optional styling retain their separate notices.

## Verification

Run the Windows UI tests. For live acceptance, switch all families with Hub, S Rank, Goals and Rewind open. Check hovered items, selected navigation, native dropdowns, minimized headers, pins and queue windows at multiple DPI scales. Verify that global changes leave overrides alone, restore clears one, Apply to All clears every override and Cancel discards the preview. Reload a consumer with Hub disabled. Apply a profile on a second character. Compare CPU, GPU and frame times with one and several actual game clients before reporting performance numbers.
