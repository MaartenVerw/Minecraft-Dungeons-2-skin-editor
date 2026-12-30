using Mcd2SkinStudio.Core.Imaging;

namespace Mcd2SkinStudio.Core.Skins;

/// <summary>A user-facing problem with an uploaded image; the message says what to do.</summary>
public sealed class SkinImageException(string message) : Exception(message);

public enum UploadKind { Texture, Preview8x, DesignSheet }

public sealed record Upload(RgbaImage Skin, UploadKind Kind, bool? SheetMatchesSkin);

public static class SkinImport
{
    /// <summary>Turns an uploaded PNG into a skin (or a cape, by <paramref name="skinKey"/>): a painted
    /// design sheet, the texture itself (64×64, capes 32×16), or an exact 8× upscale. <paramref name="original"/> fills texels the sheet doesn't show.</summary>
    public static Upload Load(string path, RgbaImage original, string skinKey)
    {
        if (!File.Exists(path)) throw new SkinImageException("That file no longer exists. Pick it again.");
        RgbaImage img;
        try { img = Png.Decode(File.ReadAllBytes(path)); }
        catch (InvalidDataException)
        {
            throw new SkinImageException("This isn't a PNG image. In Paint, use File > Save as > PNG picture, then upload that file.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new SkinImageException("The file couldn't be opened. Close it in your paint program and try again.");
        }
        return Convert(img, original, skinKey);
    }

    public static Upload Convert(RgbaImage img, RgbaImage original, string skinKey)
    {
        if (PaintModel.ForKey(skinKey) is CapeModel cape) return ConvertCape(cape, img, original, skinKey);
        if (CapeSheet.IsSheet(img) || (img.Width == CapeModel.TextureW && img.Height == CapeModel.TextureH))
            throw new SkinImageException("This is a cape file. Go back to the home screen, choose “Make a new cape” and upload it there.");
        if (DesignSheet.IsSheet(img))
            return new Upload(DesignSheet.Read(img, original), UploadKind.DesignSheet, DesignSheet.MadeFor(img, skinKey));
        if (img.Width == 64 && img.Height == 64) return new Upload(img, UploadKind.Texture, null);
        if (img.Width == 512 && img.Height == 512)
            return new Upload(img.DownscaleExact(8) ?? throw new SkinImageException(
                "This 512×512 image isn't made of clean 8×8 blocks, so it can't be shrunk back without blurring. " +
                "Paint on the template instead (“Download template” in the editor)."), UploadKind.Preview8x, null);
        if (Math.Abs(img.Width * DesignSheet.Height - img.Height * DesignSheet.Width) < img.Width * 4)
            throw new SkinImageException(
                $"This looks like a template, but it was resized to {img.Width}×{img.Height}. It must stay {DesignSheet.Width}×{DesignSheet.Height}. " +
                "Download the template again and paint without resizing.");
        throw new SkinImageException(
            $"The image is {img.Width}×{img.Height} pixels. Upload a template ({DesignSheet.Width}×{DesignSheet.Height}) or a 64×64 skin file. " +
            "Don't resize them: download them again from the editor and paint over them.");
    }

    static Upload ConvertCape(CapeModel m, RgbaImage img, RgbaImage original, string key)
    {
        const int W = CapeModel.TextureW, H = CapeModel.TextureH;
        if (CapeSheet.IsSheet(img)) return new Upload(CapeSheet.Read(m, img, original), UploadKind.DesignSheet, CapeSheet.MadeFor(img, key));
        if (img.Width == W && img.Height == H) return new Upload(img, UploadKind.Texture, null);
        if (img.Width == W * 8 && img.Height == H * 8)
            return new Upload(img.DownscaleExact(8) ?? throw new SkinImageException(
                $"This {W * 8}×{H * 8} image isn't made of clean 8×8 blocks, so it can't be shrunk back without blurring. " +
                "Paint on the template instead (“Download template” in the editor)."), UploadKind.Preview8x, null);
        if (DesignSheet.IsSheet(img) || (img.Width == 64 && img.Height == 64))
            throw new SkinImageException("This is a hero skin, not a cape. Go back to the home screen, choose “Make a new skin” and upload it there.");
        throw new SkinImageException(
            $"The image is {img.Width}×{img.Height} pixels. Upload a cape template ({CapeSheet.Width}×{CapeSheet.Height}) or a {W}×{H} cape file. " +
            "Don't resize them: download them again from the editor and paint over them.");
    }

    /// <summary>
    /// Paint programs without transparency (older Windows Paint) fill transparent areas with white. If
    /// nearly all texels that were transparent in the original are now one opaque colour, returns that
    /// colour so the caller can offer to make them transparent again.
    /// </summary>
    public static uint? LostTransparency(RgbaImage original, RgbaImage edited, PaintModel? model = null)
    {
        var used = (model ?? PaintModel.Hero).UsedTexels();
        var counts = new Dictionary<uint, int>();
        int total = 0;
        foreach (var (x, y) in used)
        {
            if (original.Alpha(x, y) != 0) continue;
            total++;
            uint c = edited.Get(x, y);
            if (c >> 24 == 255) counts[c] = counts.GetValueOrDefault(c) + 1;
        }
        if (total < 8 || counts.Count == 0) return null;
        var (colour, n) = counts.MaxBy(kv => kv.Value);
        return n >= total * 0.9 ? colour : null;
    }

    /// <summary>Makes every texel of exactly <paramref name="colour"/> that was transparent in the original transparent again.</summary>
    public static RgbaImage RestoreTransparency(RgbaImage original, RgbaImage edited, uint colour)
    {
        var o = edited.Clone();
        foreach (var (x, y) in UsedTexels())
            if (original.Alpha(x, y) == 0 && o.Get(x, y) == colour) o.Set(x, y, 0);
        return o;
    }

    /// <summary>
    /// Empty squares on parts that must stay solid (head, body, arms, legs, portrait) get the game's
    /// colour back, like the editor's eraser does. Returns how many squares were filled.
    /// </summary>
    public static int FillHoles(RgbaImage original, RgbaImage edited, PaintModel? model = null)
    {
        model ??= PaintModel.Hero;
        int n = 0;
        foreach (var (x, y) in model.UsedTexels())
        {
            if (edited.Alpha(x, y) != 0 || original.Alpha(x, y) == 0 || model.MayBeEmpty(x, y)) continue;
            edited.Set(x, y, original.Get(x, y));
            n++;
        }
        return n;
    }

    /// <summary>Every hero texel the game reads: all faces, the face animation corner and the portrait.</summary>
    public static IEnumerable<(int X, int Y)> UsedTexels()
    {
        foreach (var f in SkinGeometry.Faces)
            for (int r = 0; r < f.H; r++)
                for (int c = 0; c < f.W; c++)
                    yield return f.Texel(c, r);
        foreach (var t in SkinGeometry.AnimationTexels()) yield return t;
        for (int y = 0; y < SkinGeometry.PortraitSize; y++)
            for (int x = 0; x < SkinGeometry.PortraitSize; x++)
                yield return (SkinGeometry.PortraitX + x, SkinGeometry.PortraitY + y);
    }

    /// <summary>Nothing the game reads changed: installing would just reproduce the stock look.</summary>
    public static bool Unchanged(RgbaImage original, RgbaImage edited, PaintModel? model = null) =>
        (model ?? PaintModel.Hero).UsedTexels().All(t => RgbaImage.SameColour(original.Get(t.X, t.Y), edited.Get(t.X, t.Y)));
}
