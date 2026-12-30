using Mcd2SkinStudio.Core;
using Mcd2SkinStudio.Core.Imaging;
using Mcd2SkinStudio.Core.IoStore;
using Mcd2SkinStudio.Core.Keys;
using Mcd2SkinStudio.Core.Mods;
using Mcd2SkinStudio.Core.Skins;

namespace Mcd2SkinStudio.Tests;

public class CapeTests
{
    const string Capes = "../../../Dungeons/Content/Spicewood/Art/Characters/Player/Capes/";
    const string R3 = "../../../Dungeons/Plugins/GameFeatures/R3/Content/Spicewood/Art/Characters/Player/Capes/";
    static readonly uint Red = RgbaImage.Pack(255, 0, 0, 255), Blue = RgbaImage.Pack(0, 0, 255, 255);

    public static TheoryData<bool> Shapes => [false, true];
    static CapeModel Model(bool slice) => slice ? CapeModel.SliceSlayer : CapeModel.Standard;
    static string Key(bool slice) => slice ? "Cape_SliceSlayer" : "Cape_Hero";

    /// <summary>A synthetic cape (not game art): every texel its own opaque colour.</summary>
    static RgbaImage Cape()
    {
        var img = new RgbaImage(32, 16);
        for (int y = 0; y < 16; y++) for (int x = 0; x < 32; x++) img.Set(x, y, RgbaImage.Pack((byte)(x * 7), (byte)(y * 15), 90, 255));
        return img;
    }

    static readonly SkinCatalog Catalog = SkinCatalog.Build(
    [
        "../../../Dungeons/Content/Spicewood/Art/Characters/Player/Skins/Tank/T_Tank_Skin.uasset",
        Capes + "SK_Cape.uasset",
        Capes + "Skins/HeroCape/T_HeroCape.uasset", Capes + "Skins/HeroCape/T_HeroCape_MRES.uasset", Capes + "Skins/HeroCape/T_UI_Cape_Hero_Icon.uasset",
        Capes + "Skins/SliceSlayerCape/T_SliceSlayerCape.uasset", Capes + "Skins/SliceSlayerCape/SK_SliceSlayerCape.uasset",
        R3 + "SnowGolemCape/T_SnowGolemCape.uasset",
        "../../../Dungeons/Content/Spicewood/Art/Characters/Enemies/Capes/Skins/BossCape/T_BossCape.uasset",
    ]);

    [Fact]
    public void Finds_capes_in_the_base_game_and_in_content_updates()
    {
        Assert.Equal(["Cape_Hero", "Cape_SliceSlayer", "Cape_SnowGolem"], Catalog.Capes.Select(c => c.Key));
        Assert.Equal(["Tank"], Catalog.Skins.Select(s => s.Key));
        var hero = Catalog.Find("cape_hero")!;
        Assert.True(hero.IsCape);
        Assert.EndsWith("T_HeroCape_MRES.uasset", hero.MresPath);
        Assert.EndsWith("T_UI_Cape_Hero_Icon.uasset", hero.IconPath);
        Assert.Equal("Snow Golem Cape", Catalog.Find("Cape_SnowGolem")!.DisplayName);
        Assert.Same(CapeModel.Standard, hero.Model);
        Assert.Same(CapeModel.SliceSlayer, Catalog.Find("Cape_SliceSlayer")!.Model);
        Assert.Same(PaintModel.Hero, Catalog.Find("Tank")!.Model);
    }

    [Fact]
    public void Reads_cape_names_from_the_item_table()
    {
        const string json = """
        [
          { "Name": "BaseCape", "IconReference": "None" },
          { "Name": "Hero", "IconReference": "/Game/Spicewood/Art/Characters/Player/Capes/Skins/HeroCape/T_UI_Cape_Hero_Icon.T_UI_Cape_Hero_Icon",
            "TypeTextData": { "Texts": { "a": { "Text": "LOCTABLE(\"DT_ItemDefinitionCape.csv\", \"X_Hero_Description\")" }, "b": { "Text": "LOCTABLE(\"DT_ItemDefinitionCape.csv\", \"X_Hero_Name\")" } } } },
          { "Name": "SnowGolem", "IconReference": "/R3/Spicewood/Art/Characters/Player/Capes/SnowGolemCape/T_UI.T_UI",
            "TypeTextData": { "Texts": { "b": { "Text": "LOCTABLE(\"DT_R3ItemDefinitionCape.csv\", \"X_Golem_Name\")" } } } }
        ]
        """;
        var names = SkinNames.ParseCapes(json, new() { ["X_Hero_Description"] = "Shiny.", ["X_Hero_Name"] = "Cape of Heroes", ["X_Golem_Name"] = "Golem Cape" });
        Assert.Equal(2, names.Count);
        var c = Catalog.WithCapeNames(names);
        Assert.Equal("Cape of Heroes", c.Find("Cape_Hero")!.DisplayName);
        Assert.Equal("Golem Cape", c.Find("Cape_SnowGolem")!.DisplayName);
        Assert.Equal("Slice Slayer Cape", c.Find("Cape_SliceSlayer")!.DisplayName);   // no row: folder name
        Assert.Single(c.Skins);
    }

    [Theory, MemberData(nameof(Shapes))]
    public void Every_texel_is_on_the_page_once_and_squares_dont_overlap(bool slice)
    {
        var m = Model(slice);
        var page = m.Page(EditorView.Cape);
        Assert.Equal(slice ? 330 : 372, page.Cells.Count);   // as traced from the meshes
        Assert.Equal(m.UsedTexels().ToHashSet(), page.Cells.Select(c => (c.Tx, c.Ty)).ToHashSet());
        Assert.Equal(page.Cells.Count, page.Cells.Select(c => (c.X, c.Y)).Distinct().Count());
        Assert.All(page.Cells, c => Assert.True(c.X < page.Width && c.Y < page.Height));
    }

    [Theory, MemberData(nameof(Shapes))]
    public void Preview_marks_the_pixel_a_square_paints(bool slice)
    {
        var m = Model(slice);
        foreach (var t in m.Texels.Where(t => t.Face is CapeFace.Outside or CapeFace.Inside))
        {
            var img = Cape();
            img.Set(t.X, t.Y, Red);
            var (front, x, y) = Assert.Single(m.Where(t.X, t.Y));
            Assert.Equal(Red, (front ? m.Front(img) : m.Back(img)).Get(x, y));
        }
        Assert.Empty(m.Where(0, 3));    // an edge
        Assert.Empty(m.Where(30, 3));   // unused texture space
    }

    [Theory, MemberData(nameof(Shapes))]
    public void Eraser_and_upload_holes_give_the_games_colour_back(bool slice)
    {
        var ed = new SkinEditor(Cape(), null, Model(slice));
        ed.Paint(5, 5, Red);
        Assert.False(ed.Unchanged);
        ed.Erase(5, 5);
        Assert.True(ed.Unchanged);
        var holed = Cape();
        holed.Set(5, 5, 0);
        holed.Set(31, 15, 0);   // not on the cape: ignored
        Assert.Equal(1, SkinImport.FillHoles(Cape(), holed, Model(slice)));
        Assert.Equal(Cape().Get(5, 5), holed.Get(5, 5));
    }

    [Theory, MemberData(nameof(Shapes))]
    public void Template_and_cape_file_upload_back_unchanged(bool slice)
    {
        var img = Cape();
        img.Set(3, 3, Red);
        var sheet = SkinImport.Convert(Png.Decode(Png.Encode(Model(slice).CreateSheet(img, "Test", Key(slice)))), Cape(), Key(slice));
        Assert.Equal(UploadKind.DesignSheet, sheet.Kind);
        Assert.True(sheet.SheetMatchesSkin);
        Assert.True(sheet.Skin.SameAs(img));
        Assert.True(SkinImport.Convert(Png.Decode(Png.Encode(img)), Cape(), Key(slice)).Skin.SameAs(img));
        Assert.True(SkinImport.Convert(img.ScaleNearest(8), Cape(), Key(slice)).Skin.SameAs(img));
    }

    [Fact]
    public void Template_of_a_differently_shaped_cape_keeps_the_picture_the_right_way_round()
    {
        // outside column 2 and inside column 2, both as seen by the viewer
        var img = Cape();
        var src = CapeModel.SliceSlayer;
        var dst = CapeModel.Standard;
        (int X, int Y) At(CapeModel m, CapeFace f, int c, int r) => m.Texels.Where(t => (t.Face, t.Col, t.Row) == (f, c, r)).Select(t => (t.X, t.Y)).Single();
        var (ix, iy) = At(src, CapeFace.Inside, 2, 4);
        img.Set(ix, iy, Red);
        var up = SkinImport.Convert(src.CreateSheet(img, "Slice", "Cape_SliceSlayer"), Cape(), "Cape_Hero");
        Assert.False(up.SheetMatchesSkin);
        var (jx, jy) = At(dst, CapeFace.Inside, 2, 4);
        Assert.NotEqual((ix, iy), (jx, jy));
        Assert.Equal(Red, up.Skin.Get(jx, jy));
        // squares the source cape doesn't have keep the game's own pixels, not the paper colour
        var (bx, by) = At(dst, CapeFace.Bottom, 4, 0);
        Assert.Equal(Cape().Get(bx, by), up.Skin.Get(bx, by));
        var (gx, gy) = At(dst, CapeFace.Outside, 1, 14);
        Assert.Equal(Cape().Get(gx, gy), up.Skin.Get(gx, gy));
    }

    [Fact]
    public void Skins_and_capes_cant_be_mixed_up()
    {
        Assert.Contains("hero skin", Assert.Throws<SkinImageException>(() => SkinImport.Convert(new RgbaImage(64, 64), Cape(), "Cape_Hero")).Message);
        Assert.Contains("cape file", Assert.Throws<SkinImageException>(() => SkinImport.Convert(Cape(), new RgbaImage(64, 64), "Tank")).Message);
        Assert.Contains("cape file", Assert.Throws<SkinImageException>(() => SkinImport.Convert(CapeModel.Standard.CreateSheet(Cape(), "x", "Cape_Hero"), new RgbaImage(64, 64), "Tank")).Message);
        Assert.Throws<SkinImageException>(() => SkinImport.Convert(new RgbaImage(100, 50), Cape(), "Cape_Hero"));
    }

    [Fact]
    public void Texture_patch_changes_only_the_pixels()
    {
        // a fake package: header, 2048 pixel bytes, then the mip's (32, 16, 1)
        var pkg = new byte[100 + 2048 + 12 + 5];
        for (int i = 0; i < pkg.Length; i++) pkg[i] = (byte)(i * 31);
        BitConverter.GetBytes(32).CopyTo(pkg, 2148); BitConverter.GetBytes(16).CopyTo(pkg, 2152); BitConverter.GetBytes(1).CopyTo(pkg, 2156);
        var patched = TextureIO.Patch(pkg, Cape());
        Assert.True(TextureIO.Extract(patched, 32, 16).SameAs(Cape()));
        Assert.Equal(pkg[..100], patched[..100]);
        Assert.Equal(pkg[2148..], patched[2148..]);
    }

    static GameArchive Open() => GameArchive.Open(GameTests.Install!, new KeyProvider().Resolve(GameTests.Install!)!.Key);

    [GameFact]
    public void Game_capes_match_the_layout()
    {
        using var a = Open();
        Assert.True(a.Catalog.Capes.Count >= 9);
        Assert.Contains(a.Catalog.Capes, c => c.DisplayName == "Hero Cape");
        foreach (var c in a.Catalog.Capes)
        {
            var img = TextureIO.Extract(a.ReadPackage(c.TexturePath), c.Model.Width, c.Model.Height);
            var used = c.Model.UsedTexels().ToHashSet();
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 32; x++)
                    // the game's artists left exactly the unused texels empty (white on Slice Slayer)
                    if (c.Model == CapeModel.SliceSlayer) { if (used.Contains((x, y))) Assert.NotEqual(0xFFFFFFFFu, img.Get(x, y)); }
                    else Assert.True(used.Contains((x, y)) == (img.Alpha(x, y) != 0), $"{c.Key} {x},{y}");
            var back = SkinImport.Convert(Png.Decode(Png.Encode(c.Model.CreateSheet(img, c.DisplayName, c.Key))), img, c.Key);
            Assert.True(back.Skin.SameAs(img), c.Key);
        }
    }

    [GameFact]
    public void Built_mod_holds_skins_and_capes_together()
    {
        using var a = Open();
        var items = a.Catalog.Capes.Append(a.Catalog.Find("Tank")!).Select(e =>
        {
            var img = TextureIO.Extract(a.ReadPackage(e.TexturePath), e.Model.Width, e.Model.Height);
            img.FillRect(3, 3, 5, 5, Blue);
            return new SkinReplacement(e, img);
        }).ToList();
        var dir = TestData.NewDir("capemod");
        foreach (var (n, d) in ModBuilder.Build(a, items)) File.WriteAllBytes(Path.Combine(dir, n), d);
        using (var r = IoStoreReader.Open(Path.Combine(dir, ModBuilder.ModName + ".utoc"), a.Key))
            foreach (var it in items)
            {
                var path = it.Skin.TexturePath;
                int i = r.Files[ContainerWriter.MountPoint + a.RelativePath(path)];
                Assert.Equal(a.ChunkIdOf(path), r.ChunkId(i));
                var back = r.ReadChunk(i);
                var original = a.ReadPackage(path);
                Assert.Equal(original.Length, back.Length);
                Assert.True(TextureIO.Extract(back, it.Image.Width, it.Image.Height).SameAs(it.Image), it.Skin.Key);
                Assert.True(TextureIO.Patch(back, TextureIO.Extract(original, it.Image.Width, it.Image.Height)).AsSpan().SequenceEqual(original), it.Skin.Key);
            }
        Assert.Throws<ArgumentException>(() => ModBuilder.Build(a, [new SkinReplacement(a.Catalog.Capes[0], new RgbaImage(64, 64))]));
        Directory.Delete(dir, true);
    }
}
