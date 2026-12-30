using System.Buffers.Binary;
using Mcd2SkinStudio.Core.Imaging;

namespace Mcd2SkinStudio.Core.Skins;

/// <summary>Finds and swaps the BGRA8 mip inside a hero (64×64) or cape (32×16) texture package.</summary>
public static class TextureIO
{
    public const int Size = 64;
    public const int PixelBytes = Size * Size * 4;

    /// <summary>Offset of the mip's pixel data: the bytes that end right before the last (w, h, 1) int32 triple.</summary>
    public static int FindMip(ReadOnlySpan<byte> pkg, int w, int h, int nbytes)
    {
        Span<byte> tail = stackalloc byte[12];
        BinaryPrimitives.WriteInt32LittleEndian(tail, w);
        BinaryPrimitives.WriteInt32LittleEndian(tail[4..], h);
        BinaryPrimitives.WriteInt32LittleEndian(tail[8..], 1);
        int o = pkg.LastIndexOf(tail);
        if (o < nbytes) throw new InvalidDataException($"Could not locate the {w}x{h} texture data in this package.");
        return o - nbytes;
    }

    public static RgbaImage ExtractSkin(ReadOnlySpan<byte> pkg) => Extract(pkg, Size, Size);

    public static RgbaImage Extract(ReadOnlySpan<byte> pkg, int w, int h)
    {
        int n = w * h * 4, o = FindMip(pkg, w, h, n);
        return RgbaImage.FromBgra(pkg.Slice(o, n), w, h);
    }

    public static byte[] PatchSkin(byte[] pkg, RgbaImage skin)
    {
        if (skin.Width != Size || skin.Height != Size) throw new ArgumentException("Skin must be 64x64");
        return Patch(pkg, skin);
    }

    /// <summary>The package with its pixels replaced by an image of the same size.</summary>
    public static byte[] Patch(byte[] pkg, RgbaImage img)
    {
        int o = FindMip(pkg, img.Width, img.Height, img.Width * img.Height * 4);
        var outPkg = (byte[])pkg.Clone();
        img.ToBgra().CopyTo(outPkg, o);
        return outPkg;
    }
}
