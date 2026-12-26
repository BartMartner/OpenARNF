using System.Collections.Generic;
using NUnit.Framework;

/// <summary>
/// The tile map format, tile shapes, and how sealed doors reshape a room.
/// </summary>
[TestFixture]
public class RoomTileMapTests
{
    /// <summary>
    /// A 1x1 room: floor along the bottom, a right door on the middle row. Sealing the door fills the
    /// doorway with wall.
    /// </summary>
    private static RoomTileMap Room()
    {
        var map = new RoomTileMap
        {
            sceneName = "Test",
            width = RoomTileMap.TilesPerCellX,
            height = RoomTileMap.TilesPerCellY,
        };

        map.tiles = new RoomTile[map.width * map.height];
        for (var x = 0; x < map.width; x++) map.tiles[x] = RoomTile.Solid;
        map.tiles[5 * map.width + 3] = RoomTile.Hazard;

        var doorway = new[] { 6 * map.width + map.width - 1, 7 * map.width + map.width - 1 };
        map.sealedDoors.Add(new RoomTileMap.SealedDoor
        {
            direction = Direction.Right,
            localGridPosition = Int2D.zero,
            indices = doorway,
            tiles = new[] { RoomTile.Solid, RoomTile.Solid },
        });

        return map;
    }

    [Test]
    public void ACellIsTheRoomsWorldSizeInTiles()
    {
        Assert.AreEqual(24, RoomTileMap.TilesPerCellX);
        Assert.AreEqual(14, RoomTileMap.TilesPerCellY);
    }

    [Test]
    public void TheFormatRoundTrips()
    {
        var original = Room();

        var loaded = RoomTileMap.Deserialize(RoomTileMap.Serialize(new List<RoomTileMap> { original }));

        Assert.AreEqual(1, loaded.Count);
        var map = loaded[0];
        Assert.AreEqual("Test", map.sceneName);
        Assert.AreEqual(original.width, map.width);
        Assert.AreEqual(original.height, map.height);
        CollectionAssert.AreEqual(original.tiles, map.tiles);
        Assert.AreEqual(Direction.Right, map.sealedDoors[0].direction);
        CollectionAssert.AreEqual(original.sealedDoors[0].indices, map.sealedDoors[0].indices);
        CollectionAssert.AreEqual(original.sealedDoors[0].tiles, map.sealedDoors[0].tiles);
    }

    [Test]
    public void AnUnusedDoorIsDrawnSealed()
    {
        var map = Room();
        var doorway = 6 * map.width + map.width - 1;

        var open = map.Resolve((direction, local) => true);
        var closed = map.Resolve((direction, local) => false);

        Assert.AreEqual(RoomTile.Empty, open[doorway]);
        Assert.AreEqual(RoomTile.Solid, closed[doorway]);
        Assert.AreEqual(RoomTile.Hazard, closed[5 * map.width + 3], "only the door's own tiles change");
        Assert.AreEqual(RoomTile.Empty, map.tiles[doorway], "and resolving never touches the stored map");
    }

    [Test]
    public void NoLayoutMeansEveryDoorPresent()
    {
        var map = Room();

        CollectionAssert.AreEqual(map.tiles, map.Resolve(null));
        Assert.AreEqual(0, map.SealedMask(null));
    }

    [Test]
    public void KindAndShapeShareOneByte()
    {
        Assert.Less(RoomTileShapes.Polygons.Length, 1 << (8 - RoomTileShapes.KindBits), "shapes must fit in the high bits");
        Assert.AreEqual(RoomTileShapes.Polygons.Length, RoomTileShapes.Names.Length);

        for (var shape = 0; shape < RoomTileShapes.Polygons.Length; shape++)
        {
            var tile = RoomTileShapes.With(RoomTile.Solid, shape);
            Assert.AreEqual(RoomTile.Solid, tile.Kind());
            Assert.AreEqual(shape, tile.Shape());
        }

        Assert.AreEqual(RoomTile.Solid, RoomTileShapes.With(RoomTile.Solid, 0), "a full tile is the plain kind");
    }

    /// <summary>
    /// Any two shapes differ on at least two of the exporter's samples that neither discounts as near an edge.
    /// </summary>
    [Test]
    public void EveryShapeIsDistinctToTheExportersTrustedSamples()
    {
        var side = RoomTileMapExporter.FineSamplesPerSide;
        var offset = RoomTileMapExporter.SampleOffset;
        var masks = RoomTileShapes.SampleMasks(side, offset);
        var nearEdge = RoomTileShapes.NearEdgeMasks(side, offset, RoomTileMapExporter.EdgeMargin);

        for (var a = 0; a < masks.Length; a++)
        {
            Assert.AreNotEqual(0UL, masks[a] & ~nearEdge[a], $"{RoomTileShapes.Names[a]} has no trusted samples inside it");
            for (var b = a + 1; b < masks.Length; b++)
            {
                var differ = (masks[a] ^ masks[b]) & ~nearEdge[a] & ~nearEdge[b];
                Assert.GreaterOrEqual(BitCount(differ), 2,
                    $"{RoomTileShapes.Names[a]} and {RoomTileShapes.Names[b]} are too alike to tell apart");
            }
        }
    }

    /// <summary>
    /// Samples on a 45 degree diagonal are discounted as near an edge.
    /// </summary>
    [Test]
    public void SamplesOnADiagonalAreNotTrusted()
    {
        var slopeTopLeft = System.Array.IndexOf(RoomTileShapes.Names, "Slope TL");
        var nearEdge = RoomTileShapes.NearEdgeMasks(6, new UnityEngine.Vector2(0.37f, 0.37f), RoomTileMapExporter.EdgeMargin);

        for (var i = 0; i < 6; i++)
        {
            Assert.AreNotEqual(0UL, nearEdge[slopeTopLeft] & (1UL << (i * 6 + i)), $"diagonal sample ({i},{i})");
        }

        Assert.AreEqual(0UL, nearEdge[0], "a full tile has no interior edges to be unsure about");
    }

    private static int BitCount(ulong bits)
    {
        var count = 0;
        for (; bits != 0; bits &= bits - 1) count++;
        return count;
    }

    [Test]
    public void EveryShapeDrawsDifferentlyAtFourPixels()
    {
        var glyphs = new List<string>();
        for (var shape = 0; shape < RoomTileShapes.Polygons.Length; shape++)
        {
            var glyph = RoomTileShapes.Glyph(shape, RoomTileMaps.PixelsPerTile);
            var text = string.Concat(System.Array.ConvertAll(glyph, filled => filled ? "#" : "."));
            CollectionAssert.DoesNotContain(glyphs, text, RoomTileShapes.Names[shape]);
            glyphs.Add(text);
        }
    }

    /// <summary>
    /// A RoomInfo's json never contains its tile map.
    /// </summary>
    [Test]
    public void ARoomInfosTileMapIsNeverSerialized()
    {
        var info = new RoomInfo { sceneName = "Cave1x1AllExits01", size = new Int2D(1, 1) };

        var json = Newtonsoft.Json.JsonConvert.SerializeObject(info, JsonSettings.write);

        StringAssert.DoesNotContain("tileMap", json);
    }

    [Test]
    public void TheSealedMaskTellsPlacementsApart()
    {
        var map = Room();

        Assert.AreEqual(0, map.SealedMask((direction, local) => true));
        Assert.AreEqual(1, map.SealedMask((direction, local) => false));
    }
}
