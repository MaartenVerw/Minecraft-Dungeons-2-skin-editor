using Mcd2SkinStudio.Core.Imaging;

namespace Mcd2SkinStudio.Core.Skins;

/// <summary>Sides of a cape. Outside is what others see on the hero's back; left and right are the hero's own.</summary>
public enum CapeFace { Outside, Inside, LeftEdge, RightEdge, Top, Bottom }

/// <summary>One texel of a cape: the square (Col, Row) of a face as seen from outside that face, and
/// where it sits on the texture. Top and Bottom run in the same direction as Outside.</summary>
public sealed record CapeTexel(CapeFace Face, int Col, int Row, int X, int Y);

/// <summary>
/// A cape: a 10×16×1 box on a 32×16 texture. Traced from the game's cape meshes (game 1.2.2.0) by
/// tools/cape_uv_layout.py. All capes share SK_Cape, except Slice Slayer: its mesh has a dripping bottom
/// edge (some squares don't exist), a mirrored inside, and no bottom strip of its own.
/// </summary>
public sealed class CapeModel : PaintModel
{
    public const int FaceW = 10, FaceH = 16, TextureW = 32, TextureH = 16;

    /// <summary>The squares of Slice Slayer's last three rows that exist, as seen from the outside.
    /// Declared before the models: they are built from it.</summary>
    static readonly string[] SliceSlayerDrips = ["#.########", "#..#.#.#.#", ".....#...."];

    public static CapeModel Standard { get; } = new(sliceSlayer: false);
    public static CapeModel SliceSlayer { get; } = new(sliceSlayer: true);

    public IReadOnlyList<CapeTexel> Texels { get; }
    public bool IsSliceSlayer { get; }

    readonly Dictionary<(int, int), CapeTexel> _byTexel;
    readonly EditorPage _page;

    CapeModel(bool sliceSlayer)
    {
        IsSliceSlayer = sliceSlayer;
        Texels = Build(sliceSlayer);
        _byTexel = Texels.ToDictionary(t => (t.X, t.Y));
        _page = BuildPage();
    }

    static List<CapeTexel> Build(bool slice)
    {
        var l = new List<CapeTexel>();
        bool Exists(int col, int row) => !slice || row < 13 || SliceSlayerDrips[row - 13][col] == '#';
        for (int r = 0; r < FaceH; r++)
        {
            for (int c = 0; c < FaceW; c++)
            {
                if (Exists(c, r)) l.Add(new(CapeFace.Outside, c, r, 1 + c, r));
                // from the inside, the outside's column c is at 9 - c
                if (Exists(FaceW - 1 - c, r)) l.Add(new(CapeFace.Inside, c, r, 12 + (slice ? FaceW - 1 - c : c), r));
            }
            if (slice && r == FaceH - 1) continue;   // no drip reaches the edges in the last row
            l.Add(new(CapeFace.LeftEdge, 0, r, 0, r));
            l.Add(new(CapeFace.RightEdge, 0, r, 11, r));
        }
        for (int c = 0; c < FaceW; c++)
        {
            l.Add(slice ? new(CapeFace.Top, c, 0, 22, FaceW - 1 - c) : new(CapeFace.Top, c, 0, 23, c));
            if (!slice) l.Add(new(CapeFace.Bottom, c, 0, 22, c));
        }
        return l;
    }

    /// <summary>The cape unfolded (in squares): left edge, outside, right edge, inside in a row, with the
    /// top and bottom edges above and below the outside. 22×18 squares.</summary>
    public static (int X, int Y) NetOrigin(CapeFace f) => f switch
    {
        CapeFace.Top => (1, 0),
        CapeFace.LeftEdge => (0, 1),
        CapeFace.Outside => (1, 1),
        CapeFace.RightEdge => (1 + FaceW, 1),
        CapeFace.Inside => (2 + FaceW, 1),
        _ => (1, 1 + FaceH),
    };
    public const int NetW = 2 + 2 * FaceW, NetH = 2 + FaceH;

    public static string FaceName(CapeFace f) => f switch
    {
        CapeFace.Outside => "Outside (what others see)",
        CapeFace.Inside => "Inside (against the hero's back)",
        CapeFace.LeftEdge => "Left edge",
        CapeFace.RightEdge => "Right edge",
        CapeFace.Top => "Top edge",
        _ => "Bottom edge",
    };

    EditorPage BuildPage()
    {
        const int titleH = 2;
        var cells = Texels.Select(t =>
        {
            var (x, y) = NetOrigin(t.Face);
            return new EditorCell(0, x + t.Col, titleH + y + t.Row, 1, t.X, t.Y, FaceName(t.Face));
        }).ToList();
        List<EditorOutline> outlines =
        [
            new(0, titleH + 1, 1, IsSliceSlayer ? FaceH - 1 : FaceH, OutlineKind.Face),
            new(1 + FaceW, titleH + 1, 1, IsSliceSlayer ? FaceH - 1 : FaceH, OutlineKind.Face),
            new(1, titleH, FaceW, 1, OutlineKind.Face),
        ];
        // Slice Slayer's drips have no straight outline: only frame its solid part
        int solid = IsSliceSlayer ? FaceH - 3 : FaceH;
        outlines.Add(new(1, titleH + 1, FaceW, solid, OutlineKind.Face));
        outlines.Add(new(2 + FaceW, titleH + 1, FaceW, solid, OutlineKind.Face));
        List<EditorLabel> labels =
        [
            new("OUTSIDE ↓", 1, 0, FaceW, titleH, true, true),
            new("INSIDE ↓", 2 + FaceW, 0, FaceW, titleH, true, true),
            new("← TOP EDGE", 1 + FaceW, titleH, FaceW, 1, false, false),
        ];
        if (!IsSliceSlayer)
        {
            outlines.Add(new(1, titleH + 1 + FaceH, FaceW, 1, OutlineKind.Face));
            labels.Add(new("← BOTTOM EDGE", 1 + FaceW, titleH + 1 + FaceH, FaceW, 1, false, false));
        }
        return new EditorPage(EditorView.Cape, NetW, titleH + NetH, cells, outlines, labels);
    }

    public override int Width => TextureW;
    public override int Height => TextureH;
    public override IReadOnlyList<EditorView> Views { get; } = [EditorView.Cape];
    public override EditorPage Page(EditorView v) => _page;
    public override IEnumerable<(int X, int Y)> UsedTexels() => _byTexel.Keys;
    /// <summary>Every square of the game's own capes is solid.</summary>
    public override bool MayBeEmpty(int tx, int ty) => false;
    public override RgbaImage Front(RgbaImage img) => Side(img, CapeFace.Outside);
    public override RgbaImage Back(RgbaImage img) => Side(img, CapeFace.Inside);

    RgbaImage Side(RgbaImage img, CapeFace f)
    {
        var o = new RgbaImage(FaceW, FaceH);
        foreach (var t in Texels) if (t.Face == f) o.Set(t.Col, t.Row, img.Get(t.X, t.Y));
        return o;
    }

    public override IEnumerable<(bool Front, int X, int Y)> Where(int tx, int ty)
    {
        if (_byTexel.TryGetValue((tx, ty), out var t) && t.Face is CapeFace.Outside or CapeFace.Inside)
            yield return (t!.Face == CapeFace.Outside, t.Col, t.Row);
    }

    public override RgbaImage CreateSheet(RgbaImage img, string name, string key) => CapeSheet.Create(this, img, name, key);
}
