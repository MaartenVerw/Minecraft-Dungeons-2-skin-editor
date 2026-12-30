using Mcd2SkinStudio.Core.Imaging;

namespace Mcd2SkinStudio.Core.Skins;

/// <summary>
/// What the editor, the skin files and the installer need to know about a kind of texture: its size,
/// which texels the game reads, how they are laid out for painting, and what it looks like.
/// Heroes and capes each have one.
/// </summary>
public abstract class PaintModel
{
    public static PaintModel Hero { get; } = new HeroModel();

    public abstract int Width { get; }
    public abstract int Height { get; }

    /// <summary>The editor pages, in tab order.</summary>
    public abstract IReadOnlyList<EditorView> Views { get; }
    public abstract EditorPage Page(EditorView v);

    /// <summary>Every texel the game reads.</summary>
    public abstract IEnumerable<(int X, int Y)> UsedTexels();
    /// <summary>Texels that may be transparent; everything else must stay solid.</summary>
    public abstract bool MayBeEmpty(int tx, int ty);

    /// <summary>Flat front view (heroes) or the outside (capes).</summary>
    public abstract RgbaImage Front(RgbaImage img);
    /// <summary>Flat back view (heroes) or the inside (capes).</summary>
    public abstract RgbaImage Back(RgbaImage img);
    /// <summary>Every spot where a texel shows up in <see cref="Front"/> or <see cref="Back"/>.</summary>
    public abstract IEnumerable<(bool Front, int X, int Y)> Where(int tx, int ty);

    /// <summary>The big paintable template.</summary>
    public abstract RgbaImage CreateSheet(RgbaImage img, string name, string key);

    /// <summary>The model for a catalog key; works without the game, for the saved skins on the home page.</summary>
    public static PaintModel ForKey(string key) =>
        !SkinCatalog.IsCapeKey(key) ? Hero
        : key.Contains("SliceSlayer", StringComparison.OrdinalIgnoreCase) ? CapeModel.SliceSlayer
        : CapeModel.Standard;

    sealed class HeroModel : PaintModel
    {
        public override int Width => 64;
        public override int Height => 64;
        public override IReadOnlyList<EditorView> Views => EditorLayout.HeroViews;
        public override EditorPage Page(EditorView v) => EditorLayout.Page(v);
        public override IEnumerable<(int X, int Y)> UsedTexels() => SkinImport.UsedTexels();
        public override bool MayBeEmpty(int tx, int ty) => SkinEditor.MayBeEmpty(tx, ty);
        public override RgbaImage Front(RgbaImage img) => SkinRender.Front(img);
        public override RgbaImage Back(RgbaImage img) => SkinRender.Back(img);
        public override IEnumerable<(bool Front, int X, int Y)> Where(int tx, int ty) => SkinRender.Where(tx, ty);
        public override RgbaImage CreateSheet(RgbaImage img, string name, string key) => DesignSheet.Create(img, name, key);
    }
}
