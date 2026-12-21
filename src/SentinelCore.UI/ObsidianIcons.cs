using static SentinelCore.UI.Obsidian;

namespace SentinelCore.UI;

public enum ObsidianIcon
{
    None, Crest, Grid, Puzzle, Layers, Shield, Map, Book, Skull, Pulse, Brush, More, Target, Ruler, Plug,
    History, Palette, Tune, Calendar, Rocket, List, Clock, Train, Fork, Bag, Right, Down, Pause, Play,
    Minus, Plus, Close, Stop, BagCheck, Star, Picture, Bell, Search, Gear, Warning
}

public readonly partial record struct ObsidianCanvas
{
    // Continuous line icons keep the same silhouette at rail, widget and launcher sizes.
    public void Icon(ObsidianIcon kind, float x, float y, float diameter, uint color = Ink)
    {
        if (Appearance.Styled) diameter *= Appearance.Current.IconScale;
        var c = new ObsidianCanvas(Point(x - diameter / 2, y - diameter / 2), Scale * diameter / 32, 32, 32);
        var weight = diameter >= 45 ? 1.8f : 2.1f;
        void Path(params ReadOnlySpan<float> points)
        {
            for (int i = 2; i < points.Length; i += 2)
                c.Line(points[i - 2], points[i - 1], points[i], points[i + 1], color, weight);
        }
        void Ring(float x0, float y0, float r) => c.Circle(x0, y0, r, color, weight);
        void Box(float x0, float y0, float w, float h, float r = 2) => c.Edge(x0, y0, w, h, color, r, weight);
        void D(float dx, float dy, float r = 1.5f) => c.Dot(dx, dy, r, color);

        switch (kind)
        {
            case ObsidianIcon.Crest:
            case ObsidianIcon.Shield:
            case ObsidianIcon.BagCheck:
                Path(16, 2, 29, 7, 29, 17, 27, 22, 23, 26, 16, 30, 9, 26, 5, 22, 3, 17, 3, 7, 16, 2);
                if (kind == ObsidianIcon.Crest) Path(22, 10, 16, 8, 10, 11, 10, 14, 22, 17, 22, 20, 16, 23, 10, 21);
                if (kind == ObsidianIcon.BagCheck) Path(10, 15, 15, 20, 23, 12);
                break;
            case ObsidianIcon.Grid:
                for (int i = 0; i < 4; i++) Box(3 + i % 2 * 16, 3 + i / 2 * 16, 10, 10, 1);
                break;
            case ObsidianIcon.Puzzle:
                Path(3, 9, 10, 9, 10, 5, 13, 2, 17, 2, 20, 5, 20, 9, 25, 9, 25, 14, 29, 14, 31, 18, 29, 22, 25, 22, 25, 28, 18, 28, 18, 24, 15, 22, 11, 22, 9, 24, 9, 28, 3, 28, 3, 20, 7, 19, 7, 15, 3, 14, 3, 9);
                break;
            case ObsidianIcon.Layers:
                Path(1, 10, 16, 2, 31, 10, 16, 18, 1, 10);
                Path(1, 16, 16, 24, 31, 16); Path(1, 22, 16, 30, 31, 22);
                break;
            case ObsidianIcon.Map:
                Path(1, 7, 10, 3, 21, 7, 31, 2, 31, 25, 21, 30, 10, 26, 1, 30, 1, 7);
                if (diameter > 40)
                {
                    for (int i = 0; i < 9; i++) D(5 + i * 2, 18 - MathF.Sin(i * .8f) * 3, .6f);
                    Path(23, 10, 27, 14); Path(27, 10, 23, 14);
                }
                else { Path(10, 3, 10, 26); Path(21, 7, 21, 30); }
                break;
            case ObsidianIcon.Book:
                Path(2, 7, 8, 5, 13, 6, 16, 9, 20, 6, 25, 5, 30, 7, 30, 26, 25, 24, 20, 25, 16, 28, 12, 25, 7, 24, 2, 26, 2, 7); Path(16, 9, 16, 28);
                break;
            case ObsidianIcon.Skull:
                Path(9, 29, 8, 25, 3, 22, 2, 15, 4, 9, 8, 5, 13, 3, 19, 3, 24, 5, 28, 9, 30, 15, 29, 22, 24, 25, 23, 29, 9, 29);
                D(11, 17, 3); D(21, 17, 3); Path(14, 26, 14, 31); Path(19, 26, 19, 31);
                break;
            case ObsidianIcon.Pulse: Path(0, 17, 8, 17, 12, 4, 19, 28, 23, 14, 26, 17, 32, 17); break;
            case ObsidianIcon.Brush: Path(10, 19, 18, 9, 28, 2, 30, 4, 23, 15, 15, 22, 15, 26, 12, 29, 2, 29, 5, 25, 6, 21, 10, 19, 15, 22); break;
            case ObsidianIcon.Target:
                Ring(16, 16, 12); Path(16, 0, 16, 10); Path(0, 16, 10, 16); Path(16, 22, 16, 32); Path(22, 16, 32, 16); D(16, 16, 1);
                break;
            case ObsidianIcon.Ruler:
                Path(1, 22, 22, 1, 31, 10, 10, 31, 1, 22);
                for (int i = 0; i < 4; i++) Path(5 + 5 * i, 18 - 5 * i, 9 + 5 * i, 22 - 5 * i);
                break;
            case ObsidianIcon.Plug: Path(5, 10, 27, 10, 27, 19, 23, 24, 16, 26, 9, 24, 5, 19, 5, 10); Path(10, 1, 10, 10); Path(22, 1, 22, 10); Path(16, 26, 16, 32); break;
            case ObsidianIcon.History:
            case ObsidianIcon.Clock:
                Ring(16, 16, 13); Path(16, 7, 16, 16, 22, 19);
                if (kind == ObsidianIcon.History) Path(1, 4, 1, 12, 9, 12);
                break;
            case ObsidianIcon.Palette:
                Path(15, 30, 9, 28, 4, 23, 2, 18, 2, 13, 6, 7, 11, 4, 18, 3, 24, 5, 29, 11, 30, 16, 27, 21, 19, 21, 17, 24, 19, 28, 15, 30);
                D(9, 16, 2); D(14, 10, 2); D(21, 11, 2); D(24, 16, 2); break;
            case ObsidianIcon.Tune:
            case ObsidianIcon.Gear:
                for (int i = 0; i < 3; i++)
                {
                    var p = i == 0 ? 21 : i == 1 ? 11 : 18;
                    Path(1, 6 + 10 * i, p - 3, 6 + 10 * i); Ring(p, 6 + 10 * i, 3); Path(p + 3, 6 + 10 * i, 31, 6 + 10 * i);
                }
                break;
            case ObsidianIcon.Calendar: Box(3, 6, 26, 23, 3); Path(3, 13, 29, 13); Path(9, 2, 9, 9); Path(23, 2, 23, 9); break;
            case ObsidianIcon.Rocket:
                Path(9, 15, 15, 8, 22, 4, 30, 3, 29, 11, 25, 18, 18, 24, 9, 15, 3, 15, 6, 11, 12, 11);
                Path(18, 24, 18, 30, 22, 27, 22, 21); Path(8, 22, 4, 24, 3, 30, 9, 29, 11, 25); Ring(21, 12, 2.5f); break;
            case ObsidianIcon.List:
                for (int i = 0; i < 3; i++) { D(4, 7 + i * 9, 2); Path(11, 7 + i * 9, 30, 7 + i * 9); }
                break;
            case ObsidianIcon.Train:
                Box(6, 17, 22, 8); Box(19, 12, 9, 12); Path(8, 17, 7, 12, 12, 12, 11, 17); Path(6, 25, 2, 29, 30, 29);
                for (int i = 0; i < 4; i++) Ring(9 + i * 5, 27, 2);
                D(12, 8, 2); D(15, 5, 2.5f); D(19, 3, 2.7f); D(24, 3, 3); break;
            case ObsidianIcon.Fork:
                Path(5, 2, 5, 13, 9, 16, 13, 13, 13, 2); Path(9, 2, 9, 30); Path(24, 30, 24, 2, 20, 8, 20, 20, 24, 20); break;
            case ObsidianIcon.Bag: Path(12, 10, 8, 4, 12, 2, 16, 4, 20, 2, 24, 4, 20, 10, 12, 10, 6, 16, 3, 25, 6, 29, 26, 29, 29, 25, 26, 16, 20, 10); break;
            case ObsidianIcon.Right: Path(10, 4, 22, 16, 10, 28); break;
            case ObsidianIcon.Down: Path(4, 10, 16, 22, 28, 10); break;
            case ObsidianIcon.Pause: c.Fill(5, 3, 5, 26, color, 2); c.Fill(22, 3, 5, 26, color, 2); break;
            case ObsidianIcon.Play: Path(7, 3, 27, 16, 7, 29, 7, 3); break;
            case ObsidianIcon.Minus: Path(4, 16, 28, 16); break;
            case ObsidianIcon.Plus: Path(4, 16, 28, 16); Path(16, 4, 16, 28); break;
            case ObsidianIcon.Close: Path(5, 5, 27, 27); Path(5, 27, 27, 5); break;
            case ObsidianIcon.Stop: c.Fill(5, 5, 22, 22, color, 3); break;
            case ObsidianIcon.Star:
                for (int i = 0; i < 16; i++)
                {
                    var a = i * MathF.PI / 8; var b = a + MathF.PI / 8;
                    int ra = i % 2 == 0 ? 16 : 12, rb = 28 - ra;
                    Path(16 + MathF.Cos(a) * ra, 16 + MathF.Sin(a) * ra, 16 + MathF.Cos(b) * rb, 16 + MathF.Sin(b) * rb);
                }
                Ring(16, 16, 11); break;
            case ObsidianIcon.Picture: Box(2, 4, 28, 24); D(21, 10, 3); Path(3, 24, 10, 13, 18, 23, 24, 17, 30, 24); break;
            case ObsidianIcon.Search: Ring(13, 13, 10); Path(20, 20, 30, 30); break;
            case ObsidianIcon.More: D(5, 16, 2); D(16, 16, 2); D(27, 16, 2); break;
            case ObsidianIcon.Bell: Path(4, 24, 7, 18, 7, 10, 11, 5, 16, 3, 21, 5, 25, 10, 25, 18, 28, 24, 4, 24); Path(13, 28, 19, 28); break;
            case ObsidianIcon.Warning: Path(16, 2, 30, 28, 2, 28, 16, 2); Path(16, 10, 16, 19); D(16, 23); break;
        }
    }
}
