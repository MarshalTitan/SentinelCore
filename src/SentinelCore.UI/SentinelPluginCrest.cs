using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;

namespace SentinelCore.UI;

/// <summary>Requests a bundled icon once. Dalamud owns the shared, frame-scoped texture.</summary>
public sealed class SentinelPluginCrest(ITextureProvider? textures, string assetPath)
{
    private ISharedImmediateTexture? texture;
    private bool requested;

    public void Draw(SentinelModernIconDrawContext context, Action<SentinelModernIconDrawContext> fallback)
    {
        if (!requested)
        {
            requested = true;
            if (textures is not null && File.Exists(assetPath))
                texture = textures.GetFromFile(assetPath);
        }

        if (texture is null || !texture.TryGetWrap(out var image, out _) || image.Width <= 0 || image.Height <= 0)
        {
            fallback(context);
            return;
        }

        var area = context.Maximum - context.Minimum - new Vector2(4f * context.Scale);
        var ratio = MathF.Min(area.X / image.Width, area.Y / image.Height);
        var size = new Vector2(image.Width, image.Height) * ratio;
        var minimum = (context.Minimum + context.Maximum - size) * 0.5f;
        context.DrawList.AddImage(image.Handle, minimum, minimum + size, Vector2.Zero, Vector2.One,
            ImGui.GetColorU32(Vector4.One));
    }
}
