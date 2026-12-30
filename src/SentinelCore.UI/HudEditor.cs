using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace SentinelCore.UI;

public static partial class HudStudio
{
    /// <summary>Embed in an existing scrolling child on the ImGui thread.</summary>
    public static void Draw()
    {
        if (session is not {} s || !s.IsCurrent())
        {
            ImGui.TextWrapped(session?.Error is {Length:>0} error ? error : "Sign in to edit this character's HUD appearance.");
            if (session is { } offline)
            {
                if (ImGui.Button("Check connection")) offline.Refresh();
                if (offline.CanRecover && ImGui.Button("Recover last good backup")) offline.Recover();
            }
            return;
        }
        ImGui.PushID("Sentinel.HudStudio.v1");
        try { s.Ui.Draw(s); }
        finally { ImGui.PopID(); }
    }

    private sealed class Editor
    {
        private static readonly string[] Modes=["Automatic","Native FFXIV","Prism","Sentinel HUD","Combined"];
        private static readonly string[] Filters=["All components","Overrides","HUD bars","Native plates","Needs attention"];
        private string search="", name="", message="";
        private Snapshot? draft;
        private string? dragging;
        private HudLook transient=Default;
        private int filter;
        private bool stale;
        internal void Reset()
        {
            draft=null;
            dragging=null;
            stale=false;
            search=name=message="";
            filter=0;
        }
        internal void Invalidate()
        {
            if (draft!=null) stale=true;
            if (dragging!=null)
            {
                message="Another window changed the appearance. Review the new settings before editing.";
                dragging=null;
            }
        }
        private void Preview(Snapshot snap)
        {
            draft=snap;
            stale=false;
            message="";
        }
        private void Commit(Session s,Snapshot next)
        {
            if (s.Change(s.Data.Replace(next))) { draft=null; stale=false; message=""; }
        }

        internal void Draw(Session s)
        {
            // Keep continuous edits in the sample. Publish one revision on release.
            if (dragging!=null && !ImGui.IsMouseDown(ImGuiMouseButton.Left) && !ImGui.IsAnyItemActive())
            {
                Set(dragging,transient);
                dragging=null;
            }
            ImGui.TextWrapped("HUD appearance · This character");
            ImGui.TextWrapped("Prism styling affects native borders and plates. Switching styling off leaves gameplay elements and saved HUD layouts intact.");
            if (s.Error.Length!=0) ImGui.TextWrapped(s.Error);
            if (ImGui.Button("Check renderers")) s.Refresh();
            ImGui.SameLine();
            ImGui.TextWrapped($"{(s.PrismState?.Ready==true ? "Prism ready" : "Prism inactive")}  /  {(s.HudState==null ? "HUD unavailable" : "HUD connected")}");
            if (ImGui.CollapsingHeader("Themes, presets and backups")) Library(s);
            if (message!="") ImGui.TextWrapped(message);

            if (draft==null)
            {
                if (ImGui.Button("Preview edits")) Preview(s.Data.Current);
                if (s.Data.Previous!=null)
                {
                    ImGui.SameLine();
                    if (ImGui.Button("Restore previous")) Preview(s.Data.Previous);
                }
            }
            else
            {
                if (stale)
                    ImGui.TextWrapped("Another window changed these settings. Discard this preview to use the new version.");
                else
                {
                    ImGui.TextWrapped("Preview only. Expand a component to inspect the result. Apply to update all connected windows.");
                    if (ImGui.Button("Apply preview")) Commit(s,draft);
                    ImGui.SameLine();
                }
                if (ImGui.Button("Discard preview")) { draft=null; stale=false; }
            }
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##filter","Search HUD components or status",ref search,80);
            ImGui.SetNextItemWidth(-1);
            if (ImGui.BeginCombo("##scope",Filters[filter]))
            {
                for (int i=0;i<Filters.Length;i++)
                    if (ImGui.Selectable(Filters[i],filter==i)) filter=i;
                ImGui.EndCombo();
            }

            var found=false;
            foreach (var id in Ids)
            {
                var look=dragging==id ? transient : (draft??s.Data.Current).Get(id);
                bool hud=SupportsHud(id);
                var decision=draft==null && dragging!=id ? For(id) : Resolve(look,s.HudState?.Enabled.Contains(id)==true,
                    s.PrismState?.Ready==true,s.PrismState?.Enabled.Contains(id)==true,s.PrismState?.Theme);
                if ((filter==1 && look==Default) || (filter==2 && !hud) || (filter==3 && hud) ||
                    (filter==4 && !decision.Status.Contains("unavailable"))) continue;
                if (search!="" && !Name(id).Contains(search,StringComparison.OrdinalIgnoreCase) &&
                    !decision.Status.Contains(search,StringComparison.OrdinalIgnoreCase)) continue;
                found=true;
                ImGui.PushID(id);
                try
                {
                    bool open=ImGui.CollapsingHeader(Name(id));
                    ImGui.TextDisabled(decision.Status);
                    if (open) Component(s,id,look,decision);
                }
                finally { ImGui.PopID(); }
            }
            if (!found) ImGui.TextWrapped("No matching components.");
        }

        private void Library(Session s)
        {
            if (ImGui.Button("Apply Prism theme to all"))
                Preview(new(1,Ids.ToDictionary(id=>id,id=>new HudLook { Mode=Get(id).Mode, Enabled=Get(id).Enabled, FollowTheme=true })));
            if (ImGui.Button("Disable Prism styling on all"))
                Preview(new(1,Ids.ToDictionary(id=>id,id=>Get(id) with { Enabled=false })));
            if (ImGui.Button("Reset all shared overrides")) Preview(Snapshot.Empty());
            ImGui.TextWrapped("These actions open a preview. Presets save the applied appearance and ownership only. HUD layouts and native consent stay separate.");
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##backup","New preset or backup name",ref name,33);
            if (ImGui.Button("Save current"))
            {
                string key=name.Trim();
                var items=new Dictionary<string,Snapshot>(s.Data.Presets);
                if (!GoodName(key)) message="Use 1 to 32 letters, numbers, spaces, dots, hyphens or underscores.";
                else if (items.Count>=24) message="Remove an old preset first. This character can keep 24.";
                else if (items.Keys.Contains(key,StringComparer.OrdinalIgnoreCase)) message="Choose a different name.";
                else
                {
                    items.Add(key,s.Data.Current);
                    if (s.Change(s.Data with {Presets=items})) { name=""; message="Saved "+key; }
                }
            }
            foreach (var (key,item) in s.Data.Presets)
            {
                ImGui.PushID(key);
                ImGui.TextUnformatted(key);
                if (ImGui.SmallButton("Load preview")) Preview(item);
                ImGui.SameLine();
                if (ImGui.SmallButton("Remove")) ImGui.OpenPopup("Delete preset");
                if (ImGui.BeginPopup("Delete preset"))
                {
                    ImGui.TextUnformatted("Remove "+key+"?");
                    if (ImGui.Button("Delete"))
                    {
                        var items=new Dictionary<string,Snapshot>(s.Data.Presets);
                        items.Remove(key);
                        if (s.Change(s.Data with {Presets=items})) message="";
                        ImGui.CloseCurrentPopup();
                    }
                    ImGui.EndPopup();
                }
                ImGui.PopID();
            }
        }

        private void Component(Session s,string id,HudLook original,HudDecision decision)
        {
            bool hud=SupportsHud(id);
            var value=original;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.BeginCombo("##renderer",Modes[(int)value.Mode]))
            {
                for (int i=0;i<(hud ? 5 : 3);i++)
                    if (ImGui.Selectable(Modes[i],(int)value.Mode==i))
                        value=value with { Mode=(HudMode)i, Enabled=i==(int)HudMode.Prism ? true : value.Enabled };
                ImGui.EndCombo();
            }
            bool style=value.Enabled??s.PrismState?.Enabled.Contains(id)==true;
            if (ObsidianStyle.Checkbox("Style native elements with Prism",ref style)) value=value with { Enabled=style };
            if (value.Mode==HudMode.Native) ImGui.TextWrapped("Native FFXIV retains your choices without applying them.");
            if (hud && value.Mode is HudMode.Hud or HudMode.Combined)
                ImGui.TextWrapped("Enable the corresponding HUD module below to use its replacement. Visibility rules still apply.");
            bool follow=value.FollowTheme;
            if (ObsidianStyle.Checkbox("Follow Prism theme",ref follow))
                value=follow ? new(){ Mode=value.Mode, Enabled=value.Enabled, FollowTheme=true } :
                    decision.Look with { FollowTheme=false };
            ImGui.SetNextItemWidth(-1);
            if (ImGui.BeginCombo("##palette","Apply a theme or copy appearance"))
            {
                foreach (var t in ThemeSpec.BuiltIns.Concat(Appearance.Presets))
                    if (ImGui.Selectable(t.Name))
                        value=HudLook.Palette(t) with { Mode=value.Mode, Enabled=value.Enabled };
                ImGui.Separator();
                foreach (var source in Ids)
                    if (id!=source && hud==SupportsHud(source) && ImGui.Selectable("Copy · "+Name(source)))
                        value=(draft??s.Data.Current).Get(source) with { Mode=value.Mode, Enabled=value.Enabled };
                ImGui.EndCombo();
            }
            var sample=decision.Look;
            if (decision.UsePrism && s.PrismState?.Theme is {} native) sample=sample.Over(native);
            sample=sample.Over(HudLook.Palette(Appearance.Current));
            if (id!="map")
            {
                if (Color("Background",sample.Background!.Value,out uint bg)) value=value with { Background=bg };
                if (Slider("Background opacity",sample.Opacity!.Value,0,1,out float opacity)) value=value with { Opacity=opacity };
            }
            if ((hud || id is "limit" or "map" or "chat") && Color("Border",sample.Border!.Value,out uint border))
                value=value with { Border=border };
            if (hud)
            {
                ImGui.TextDisabled("Sentinel HUD bar settings");
                if (Color("Foreground",sample.Foreground!.Value,out uint fg)) value=value with { Foreground=fg };
                if (Color("Text",sample.Text!.Value,out uint text)) value=value with { Text=text };
                if (Slider("Border width",sample.Thickness!.Value,0,6,out float width)) value=value with { Thickness=width };
                if (Slider("Text scale",sample.TextScale!.Value,.5f,2,out float scale)) value=value with { TextScale=scale };
                if (Slider("Rounding",sample.Rounding!.Value,0,20,out float radius)) value=value with { Rounding=radius };
                if (Slider("Glass",sample.Glass!.Value,0,1,out float glass)) value=value with { Glass=glass };
                if (Slider("Frost",sample.Frost!.Value,0,1,out float frost)) value=value with { Frost=frost };
                if (Slider("Gradient",sample.Gradient??0,0,1,out float gradient)) value=value with { Gradient=gradient };
                if (Slider("Glow",sample.Glow!.Value,0,1,out float glow)) value=value with { Glow=glow };
            }
            Sample(sample,hud);
            ImGui.TextWrapped("The sample uses theme colours for inherited fields. Your saved module settings stay active until you override them.");
            if (ImGui.SmallButton("Restore component defaults")) value=Default;
            if (value!=original)
            {
                if (draft!=null) draft=draft.With(id,value);
                else if (ImGui.IsAnyItemActive() || ImGui.IsMouseDown(ImGuiMouseButton.Left))
                {
                    dragging=id;
                    transient=value;
                }
                else { dragging=null; Set(id,value); }
            }
            if (!hud) ImGui.TextWrapped("Native styling requires Prism. Position, scale and visibility follow the game HUD Layout.");
            else if (draft==null && ImGui.CollapsingHeader("HUD module, style and position"))
            {
                if (!s.DrawLocal(id)) ImGui.TextWrapped("Load an updated Sentinel HUD to edit its layout. You can save appearance overrides now.");
            }
            ImGui.Separator();
        }

        private static bool Slider(string label,float initial,float min,float max,out float result)
        {
            result=initial;
            ImGui.SetNextItemWidth(Math.Max(70,ImGui.GetContentRegionAvail().X*.48f));
            return ImGui.SliderFloat(label,ref result,min,max,"%.2f",ImGuiSliderFlags.AlwaysClamp);
        }
        private static bool Color(string label,uint packed,out uint result)
        {
            var color=ImGui.ColorConvertU32ToFloat4(packed);
            var changed=ImGui.ColorEdit4(label,ref color,ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoAlpha);
            result=ImGui.ColorConvertFloat4ToU32(color);
            return changed;
        }
        private static void Sample(HudLook look,bool hud)
        {
            var p=ImGui.GetCursorScreenPos();
            var size=new Vector2(Math.Max(30,ImGui.GetContentRegionAvail().X),ImGui.GetFrameHeight()*1.4f);
            var list=ImGui.GetWindowDrawList();
            var radius=Math.Min(look.Rounding??0,size.Y/2);
            var track=ImGui.ColorConvertU32ToFloat4(look.Background!.Value);
            track=Vector4.Lerp(track,Vector4.One,.22f*(look.Frost??0));
            track.W=look.Opacity??1;
            list.AddRectFilled(p,p+size,ImGui.ColorConvertFloat4ToU32(track),radius);
            if (hud)
            {
                var end=p+new Vector2(size.X*.68f,size.Y);
                list.AddRectFilled(p,end,look.Foreground!.Value,radius);
                var sheen=(uint)(100*(look.Glass??0)+50*(look.Gradient??0))<<24;
                list.AddRectFilled(p,p+new Vector2(size.X*.68f,size.Y*.43f),sheen|0xffffff,radius);
                list.AddText(p+new Vector2(8,(size.Y-ImGui.GetFontSize())/2),look.Text!.Value,"68%");
            }
            if (look.Thickness is >0) list.AddRect(p,p+size,look.Border!.Value,radius,ImDrawFlags.None,look.Thickness.Value);
            ImGui.Dummy(size);
        }
    }
}
