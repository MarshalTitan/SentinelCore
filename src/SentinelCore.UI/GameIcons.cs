using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;
using Sheets = Lumina.Excel.Sheets;

namespace SentinelCore.UI;

public enum GameIconKind { Action, Status, Job, Item, Achievement, Mount, Minion, Duty, Currency, Plugin, Raw }

/// <summary>Per-plugin UI-thread cache of borrowed, asynchronously loaded Dalamud textures.
/// Never retain a frame's wrap. Item and Currency use item rows. Raw and Plugin take icon IDs.</summary>
public sealed class GameIcons(ITextureProvider textures, IDataManager data)
{
    private const int Capacity = 256;
    private readonly Dictionary<(GameIconKind,uint), ISharedImmediateTexture> cache = new(Capacity);
    private readonly Queue<(GameIconKind,uint)> order = new(Capacity);
    private uint Resolve(GameIconKind kind, uint id) => kind switch
    {
        GameIconKind.Action => (uint)data.GetExcelSheet<Sheets.Action>().GetRow(id).Icon,
        GameIconKind.Status => (uint)data.GetExcelSheet<Sheets.Status>().GetRow(id).Icon,
        GameIconKind.Job when id <= 100 => 62000 + id,
        GameIconKind.Item or GameIconKind.Currency => (uint)data.GetExcelSheet<Sheets.Item>().GetRow(id).Icon,
        GameIconKind.Achievement => (uint)data.GetExcelSheet<Sheets.Achievement>().GetRow(id).Icon,
        GameIconKind.Mount => (uint)data.GetExcelSheet<Sheets.Mount>().GetRow(id).Icon,
        GameIconKind.Minion => (uint)data.GetExcelSheet<Sheets.Companion>().GetRow(id).Icon,
        GameIconKind.Duty => (uint)data.GetExcelSheet<Sheets.ContentFinderCondition>().GetRow(id).Image,
        GameIconKind.Raw or GameIconKind.Plugin => id,
        _ => 0
    };

    public bool Draw(GameIconKind kind, uint rowId, Vector2 size)
    {
        if (rowId != 0)
        {
            try
            {
                var key = (kind, rowId);
                if (!cache.TryGetValue(key, out var texture))
                {
                    var icon = Resolve(kind, rowId);
                    if (icon != 0 && textures.TryGetFromGameIcon(icon, out texture))
                    {
                        if (cache.Count == Capacity) cache.Remove(order.Dequeue());
                        cache[key] = texture;
                        order.Enqueue(key);
                    }
                }
                if (texture != null && texture.TryGetWrap(out var wrap, out _))
                {
                    ImGui.Image(wrap.Handle, size);
                    return true;
                }
            }
            catch { /* A missing sheet or provider should not prevent the rest of the UI from rendering. */ }
        }
        var canvas = new ObsidianCanvas(ImGui.GetCursorScreenPos(), 1, size.X, size.Y);
        canvas.Icon(kind switch
        {
            GameIconKind.Action => ObsidianIcon.Target,
            GameIconKind.Status => ObsidianIcon.Shield,
            GameIconKind.Currency or GameIconKind.Item => ObsidianIcon.Bag,
            GameIconKind.Achievement => ObsidianIcon.Star,
            GameIconKind.Duty => ObsidianIcon.Map,
            _ => ObsidianIcon.Crest
        }, size.X / 2, size.Y / 2, Math.Min(size.X, size.Y) * .85f);
        ImGui.Dummy(size);
        return false;
    }
}
