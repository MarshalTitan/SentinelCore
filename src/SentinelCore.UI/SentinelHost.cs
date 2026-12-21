using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace SentinelCore.UI;

/// <summary>Command, window and optional Hub endpoints shared by the standalone utilities.</summary>
public sealed class SentinelHost : IDisposable
{
    /// <summary>Reuse the host's lazy font atlas when drawing a floating window of this plugin.</summary>
    public ObsidianFonts Fonts { get; }

    private readonly SentinelPanel panel;
    private readonly Stack<Action> cleanup = new();

    public SentinelHost(IDalamudPluginInterface pi, ICommandManager commands, string id, string title,
        string command, SentinelPreferences settings, Action save, ObsidianPage[] pages,
        Action<int, ObsidianCanvas> content, Action extra, Func<string, bool> handle,
        Func<string> summary, Func<bool>? capture = null)
    {
        cleanup.Push(Appearance.Attach(pi,id).Dispose);
        Fonts = new ObsidianFonts(pi);
        cleanup.Push(Fonts.Dispose);
        panel = new SentinelPanel(settings, title, pages, save, content, Fonts);
        cleanup.Push(panel.Dispose);

        void Draw() { panel.Draw(); extra(); }
        void Show() => panel.Reveal();
        void Run(string _, string args)
        {
            if (!string.IsNullOrWhiteSpace(args))
            {
                if (!handle(args.Trim())) Show();
                return;
            }
            if (panel.Open && !settings.Minimized) panel.Open = false;
            else Show();
        }
        try
        {
            if (commands.AddHandler(command, new CommandInfo(Run) { HelpMessage = $"Open {title}." }))
                cleanup.Push(() => commands.RemoveHandler(command));
            pi.UiBuilder.Draw += Draw;
            cleanup.Push(() => pi.UiBuilder.Draw -= Draw);
            pi.UiBuilder.OpenMainUi += Show;
            cleanup.Push(() => pi.UiBuilder.OpenMainUi -= Show);
            pi.UiBuilder.OpenConfigUi += Show;
            cleanup.Push(() => pi.UiBuilder.OpenConfigUi -= Show);
            void Register<T>(string label, Func<T> get)
            {
                try
                {
                    var provider = pi.GetIpcProvider<T>($"Sentinel.{id}.{label}.v1");
                    provider.RegisterFunc(get);
                    cleanup.Push(provider.UnregisterFunc);
                }
                catch (Exception) { /* Optional. Local commands continue to work. */ }
            }
            Register("Summary", summary);
            if (Ipc.HubDirectory.Find(id) is { } registration && registration.Command == command)
            {
                var metadata = registration.Describe(capture != null);
                Register("Registration", () => metadata);
                Register("OpenSettings", () => { Show(); return true; });
            }
            if (capture != null)
                Register("Capture", () => { if (!capture()) return false; Show(); return true; });
        }
        catch { Dispose(); throw; }
    }

    public void Reveal() => panel.Reveal();

    public void Dispose()
    {
        while (cleanup.TryPop(out var release))
        {
            try { release(); }
            catch (Exception) { /* Continue detaching during plugin shutdown. */ }
        }
    }
}
