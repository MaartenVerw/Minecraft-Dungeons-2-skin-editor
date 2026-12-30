using Mcd2SkinStudio.Core.Imaging;

namespace Mcd2SkinStudio.Core.Skins;

/// <summary>The paintable template of a cape, like <see cref="DesignSheet"/> for heroes: the cape
/// unfolded, one big square per texel, labels only outside the squares.</summary>
public static class CapeSheet
{
    public const int Width = 1000, Height = 1090;
    const int S = 40, NetX = 60, NetY = 240;

    static DesignSheet.Cell CellOf(CapeTexel t)
    {
        var (x, y) = CapeModel.NetOrigin(t.Face);
        return new(NetX + (x + t.Col) * S, NetY + (y + t.Row) * S, S, t.X, t.Y);
    }

    public static RgbaImage Create(CapeModel m, RgbaImage cape, string name, string key)
    {
        var g = new RgbaImage(Width, Height);
        g.FillRect(0, 0, Width, Height, DesignSheet.Paper);
        DesignSheet.WriteMarker(g, key);
        g.Set(5, 0, RgbaImage.Pack((byte)(m.IsSliceSlayer ? 1 : 0), 0, 0, 255));

        void Text(string s, int x, int y, int scale, uint colour) => PixelFont.Draw(g, s, x, y, scale, colour);
        Text(name.ToUpperInvariant() + " - TEMPLATE", NetX, 28, 3, DesignSheet.Ink);
        string[] intro =
        [
            "1  PAINT INSIDE THE SQUARES. EVERY SQUARE IS ONE PIXEL OF THE CAPE.",
            "2  OUTSIDE IS WHAT OTHERS SEE. INSIDE LIES AGAINST THE HERO'S BACK.",
            "3  THE SINGLE ROWS AROUND THE OUTSIDE ARE THE CAPE'S THIN EDGES.",
            "4  DON'T RESIZE, CROP OR MOVE ANYTHING. SAVE AS PNG AND UPLOAD IT IN THE APP.",
        ];
        for (int i = 0; i < intro.Length; i++) Text(intro[i], NetX, 78 + 26 * i, 2, DesignSheet.Ink);
        Text("OUTSIDE ↓", NetX + S, NetY - 26, 2, DesignSheet.Ink);
        Text("INSIDE ↓", NetX + 12 * S, NetY - 26, 2, DesignSheet.Ink);
        Text("← TOP EDGE", NetX + 11 * S + 8, NetY + 12, 2, DesignSheet.Muted);
        if (!m.IsSliceSlayer) Text("← BOTTOM EDGE", NetX + 11 * S + 8, NetY + 17 * S + 12, 2, DesignSheet.Muted);
        foreach (var t in m.Texels) DesignSheet.DrawCell(g, CellOf(t), cape.Get(t.X, t.Y));
        // heavier lines between the outside, the inside and the edges
        int bottom = NetY + 17 * S;
        foreach (int col in new[] { 0, 1, 11, 12, 22 }) g.FillRect(NetX + col * S - 1, NetY + S, 2, bottom - NetY - S, DesignSheet.Edge);
        g.FillRect(NetX, NetY + S - 1, 22 * S, 2, DesignSheet.Edge);
        if (!m.IsSliceSlayer) g.FillRect(NetX, bottom - 1, 22 * S, 2, DesignSheet.Edge);
        Text("KEEP EVERY SQUARE SOLID: NO EMPTY SQUARES.", NetX, Height - 90, 2, DesignSheet.Ink);
        Text("MADE WITH MCD2 SKIN STUDIO", NetX, Height - 50, 1, DesignSheet.Muted);
        return g;
    }

    public static bool IsSheet(RgbaImage img) => img.Width == Width && img.Height == Height;

    public static bool? MadeFor(RgbaImage sheet, string key) => IsSheet(sheet) ? DesignSheet.MarkerMatches(sheet, key) : null;

    /// <summary>The cape a painted template describes. A template of a differently shaped cape works too:
    /// squares it doesn't have keep <paramref name="original"/>'s pixels.</summary>
    public static RgbaImage Read(CapeModel m, RgbaImage sheet, RgbaImage original)
    {
        if (!IsSheet(sheet)) throw new ArgumentException("Not a cape template");
        bool hasMarker = DesignSheet.MarkerMatches(sheet, "") != null;
        var source = !hasMarker ? m : RgbaImage.Unpack(sheet.Get(5, 0)).R == 1 ? CapeModel.SliceSlayer : CapeModel.Standard;
        var there = source.Texels.Select(t => (t.Face, t.Col, t.Row)).ToHashSet();
        var o = original.Clone();
        foreach (var t in m.Texels)
            if (there.Contains((t.Face, t.Col, t.Row))) o.Set(t.X, t.Y, DesignSheet.Sample(sheet, CellOf(t)));
        return o;
    }
}
