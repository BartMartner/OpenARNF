using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

/// <summary>
/// What occupies one tile of a room. The low three bits are the kind, named below; the high five are a
/// <see cref="RoomTileShapes"/> shape index, zero for a full tile. Read it through
/// <see cref="RoomTileShapes.Kind"/>.
/// </summary>
public enum RoomTile : byte
{
    Empty = 0,
    Solid = 1,
    Door = 2,
    Hazard = 3,
    Water = 4,
}

/// <summary>
/// The shapes a tile's solid part can take: the slopes and half blocks the tilesets define, in every
/// orientation. A shape is a polygon in tile space, 0..1 with y up. Index 0 is the full tile.
/// </summary>
public static class RoomTileShapes
{
    public const int KindBits = 3;
    private const byte KindMask = (1 << KindBits) - 1;

    public static RoomTile Kind(this RoomTile tile) => (RoomTile)((byte)tile & KindMask);

    public static int Shape(this RoomTile tile) => (byte)tile >> KindBits;

    public static RoomTile With(RoomTile kind, int shape) => (RoomTile)(((byte)kind & KindMask) | (shape << KindBits));

    public static readonly Vector2[][] Polygons = Build();

    /// <summary>The names, in index order.</summary>
    public static readonly string[] Names =
    {
        "Full",
        "Slope BL", "Slope BR", "Slope TL", "Slope TR",
        "Shallow floor low, rising left", "Shallow floor high, rising left",
        "Shallow floor low, rising right", "Shallow floor high, rising right",
        "Shallow ceiling low, rising left", "Shallow ceiling high, rising left",
        "Shallow ceiling low, rising right", "Shallow ceiling high, rising right",
        "Steep left wall low", "Steep left wall high", "Steep left wall low, flipped", "Steep left wall high, flipped",
        "Steep right wall low", "Steep right wall high", "Steep right wall low, flipped", "Steep right wall high, flipped",
        "Half bottom", "Half top", "Half left", "Half right",
    };

    private static Vector2[][] Build()
    {
        Vector2 P(float x, float y) => new Vector2(x, y);
        Vector2[] MirrorY(Vector2[] shape) => Array.ConvertAll(shape, v => new Vector2(v.x, 1 - v.y));
        Vector2[] Transpose(Vector2[] shape) => Array.ConvertAll(shape, v => new Vector2(v.y, v.x));

        var full = new[] { P(0, 0), P(1, 0), P(1, 1), P(0, 1) };

        var slopes = new[]
        {
            new[] { P(0, 0), P(1, 0), P(0, 1) },
            new[] { P(0, 0), P(1, 0), P(1, 1) },
            new[] { P(0, 0), P(1, 1), P(0, 1) },
            new[] { P(1, 0), P(1, 1), P(0, 1) },
        };

        //half a tile of rise per tile, so each slope spans two tiles: a low triangle and a high trapezoid
        var shallowFloor = new[]
        {
            new[] { P(0, 0), P(1, 0), P(0, 0.5f) },
            new[] { P(0, 0), P(1, 0), P(1, 0.5f), P(0, 1) },
            new[] { P(0, 0), P(1, 0), P(1, 0.5f) },
            new[] { P(0, 0), P(1, 0), P(1, 1), P(0, 0.5f) },
        };
        var shallowCeiling = Array.ConvertAll(shallowFloor, MirrorY);

        //the same slopes turned on their side: a tile of rise per half tile
        var steep = Array.ConvertAll(shallowFloor, Transpose);
        var steepRight = Array.ConvertAll(shallowCeiling, Transpose);

        var halves = new[]
        {
            new[] { P(0, 0), P(1, 0), P(1, 0.5f), P(0, 0.5f) },
            new[] { P(0, 0.5f), P(1, 0.5f), P(1, 1), P(0, 1) },
            new[] { P(0, 0), P(0.5f, 0), P(0.5f, 1), P(0, 1) },
            new[] { P(0.5f, 0), P(1, 0), P(1, 1), P(0.5f, 1) },
        };

        var all = new List<Vector2[]> { full };
        all.AddRange(slopes);
        all.AddRange(shallowFloor);
        all.AddRange(shallowCeiling);
        all.AddRange(steep);
        all.AddRange(steepRight);
        all.AddRange(halves);
        return all.ToArray();
    }

    /// <summary>The shapes with only straight, axis-aligned edges: the full tile and the half blocks.</summary>
    public static readonly int[] Straight = { 0, 21, 22, 23, 24 };

    public static bool Contains(Vector2[] polygon, Vector2 point)
    {
        var inside = false;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
        {
            var a = polygon[i];
            var b = polygon[j];
            if ((a.y > point.y) != (b.y > point.y) &&
                point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    /// <summary>
    /// Which of <paramref name="samplesPerSide"/> squared points, laid out as the exporter samples a tile -
    /// (i + offset) / side along each axis - fall inside each shape, as bit y * side + x.
    /// </summary>
    public static ulong[] SampleMasks(int samplesPerSide, Vector2 offset)
    {
        var masks = new ulong[Polygons.Length];
        for (var shape = 0; shape < Polygons.Length; shape++)
        {
            for (var y = 0; y < samplesPerSide; y++)
            {
                for (var x = 0; x < samplesPerSide; x++)
                {
                    var point = new Vector2((x + offset.x) / samplesPerSide, (y + offset.y) / samplesPerSide);
                    if (Contains(Polygons[shape], point)) masks[shape] |= 1UL << (y * samplesPerSide + x);
                }
            }
        }

        return masks;
    }

    /// <summary>
    /// For each shape, the samples lying within <paramref name="margin"/> of one of its interior edges.
    /// </summary>
    public static ulong[] NearEdgeMasks(int samplesPerSide, Vector2 offset, float margin)
    {
        var masks = new ulong[Polygons.Length];
        for (var shape = 0; shape < Polygons.Length; shape++)
        {
            var polygon = Polygons[shape];
            for (var y = 0; y < samplesPerSide; y++)
            {
                for (var x = 0; x < samplesPerSide; x++)
                {
                    var point = new Vector2((x + offset.x) / samplesPerSide, (y + offset.y) / samplesPerSide);
                    for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
                    {
                        if (DistanceToEdge(point, polygon[j], polygon[i]) > margin) continue;
                        masks[shape] |= 1UL << (y * samplesPerSide + x);
                        break;
                    }
                }
            }
        }

        return masks;
    }

    /// <summary>
    /// Distance to an edge of the tile's interior. Edges along the tile's own border do not count.
    /// </summary>
    private static float DistanceToEdge(Vector2 point, Vector2 a, Vector2 b)
    {
        bool OnBorder(float u, float v) => (u == 0 && v == 0) || (u == 1 && v == 1);
        if (OnBorder(a.x, b.x) || OnBorder(a.y, b.y)) return float.MaxValue;

        var ab = b - a;
        var t = Mathf.Clamp01(Vector2.Dot(point - a, ab) / ab.sqrMagnitude);
        return Vector2.Distance(point, a + ab * t);
    }

    /// <summary>
    /// A shape drawn at <paramref name="pixels"/> per side: a pixel is filled when at least half of it is
    /// inside, judged from a 4x4 spread of points across it. Row-major from the bottom row.
    /// </summary>
    public static bool[] Glyph(int shape, int pixels)
    {
        const int spread = 4;
        var glyph = new bool[pixels * pixels];
        for (var py = 0; py < pixels; py++)
        {
            for (var px = 0; px < pixels; px++)
            {
                var covered = 0;
                for (var sy = 0; sy < spread; sy++)
                {
                    for (var sx = 0; sx < spread; sx++)
                    {
                        var point = new Vector2((px + (sx + 0.5f) / spread) / pixels, (py + (sy + 0.5f) / spread) / pixels);
                        if (Contains(Polygons[shape], point)) covered++;
                    }
                }

                glyph[py * pixels + px] = covered * 2 >= spread * spread;
            }
        }

        return glyph;
    }
}

/// <summary>
/// A room at one byte per tile: 24 x 14 tiles per grid cell, each one what occupies it and its shape.
/// Stored as the room with every door present, plus, for each door that changes anything, the tiles
/// that differ once it is sealed. <see cref="Resolve"/> puts the two together for the doors in use.
/// </summary>
public sealed class RoomTileMap
{
    public const int TilesPerCellX = (int)Constants.roomWidth;
    public const int TilesPerCellY = (int)Constants.roomHeight;

    public string sceneName;
    public int width;
    public int height;

    /// <summary>Row-major from the bottom row up.</summary>
    public RoomTile[] tiles;

    public readonly List<SealedDoor> sealedDoors = new List<SealedDoor>();

    /// <summary>The tiles that change when one door is left unused, and what they become.</summary>
    public sealed class SealedDoor
    {
        public Direction direction;
        public Int2D localGridPosition;
        public int[] indices;
        public RoomTile[] tiles;
    }

    public RoomTile At(int x, int y) => tiles[y * width + x];

    /// <summary>
    /// The room as it stands with the given doors in use. Null means every door present.
    /// </summary>
    public RoomTile[] Resolve(Func<Direction, Int2D, bool> doorUsed)
    {
        var resolved = (RoomTile[])tiles.Clone();
        if (doorUsed == null) return resolved;

        foreach (var door in sealedDoors)
        {
            if (doorUsed(door.direction, door.localGridPosition)) continue;

            for (var i = 0; i < door.indices.Length; i++)
            {
                resolved[door.indices[i]] = door.tiles[i];
            }
        }

        return resolved;
    }

    /// <summary>A bit per sealed door, set where the door is unused.</summary>
    public long SealedMask(Func<Direction, Int2D, bool> doorUsed)
    {
        if (doorUsed == null) return 0;

        long mask = 0;
        for (var i = 0; i < sealedDoors.Count && i < 64; i++)
        {
            if (!doorUsed(sealedDoors[i].direction, sealedDoors[i].localGridPosition)) mask |= 1L << i;
        }

        return mask;
    }

    #region Serialization

    //2: the high five bits of a tile carry its shape
    private const byte FormatVersion = 2;

    public static byte[] Serialize(IReadOnlyCollection<RoomTileMap> maps)
    {
        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionMode.Compress))
        using (var writer = new BinaryWriter(gzip))
        {
            writer.Write(FormatVersion);
            writer.Write(maps.Count);

            foreach (var map in maps)
            {
                writer.Write(map.sceneName);
                writer.Write((ushort)map.width);
                writer.Write((ushort)map.height);
                foreach (var tile in map.tiles) writer.Write((byte)tile);

                writer.Write((ushort)map.sealedDoors.Count);
                foreach (var door in map.sealedDoors)
                {
                    writer.Write((byte)door.direction);
                    writer.Write((byte)door.localGridPosition.x);
                    writer.Write((byte)door.localGridPosition.y);
                    writer.Write(door.indices.Length);
                    for (var i = 0; i < door.indices.Length; i++)
                    {
                        writer.Write((ushort)door.indices[i]);
                        writer.Write((byte)door.tiles[i]);
                    }
                }
            }
        }

        return buffer.ToArray();
    }

    public static List<RoomTileMap> Deserialize(byte[] data)
    {
        var maps = new List<RoomTileMap>();

        using var gzip = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        using var reader = new BinaryReader(gzip);

        var version = reader.ReadByte();
        if (version != FormatVersion)
        {
            Debug.LogError($"RoomTileMaps is format {version}; this build reads {FormatVersion}. Re-export the tile maps.");
            return maps;
        }

        var count = reader.ReadInt32();
        for (var m = 0; m < count; m++)
        {
            var map = new RoomTileMap
            {
                sceneName = reader.ReadString(),
                width = reader.ReadUInt16(),
                height = reader.ReadUInt16(),
            };

            map.tiles = new RoomTile[map.width * map.height];
            for (var i = 0; i < map.tiles.Length; i++) map.tiles[i] = (RoomTile)reader.ReadByte();

            var doors = reader.ReadUInt16();
            for (var d = 0; d < doors; d++)
            {
                var door = new SealedDoor
                {
                    direction = (Direction)reader.ReadByte(),
                    localGridPosition = new Int2D(reader.ReadByte(), reader.ReadByte()),
                };

                var changed = reader.ReadInt32();
                door.indices = new int[changed];
                door.tiles = new RoomTile[changed];
                for (var i = 0; i < changed; i++)
                {
                    door.indices[i] = reader.ReadUInt16();
                    door.tiles[i] = (RoomTile)reader.ReadByte();
                }

                map.sealedDoors.Add(door);
            }

            maps.Add(map);
        }

        return maps;
    }

    #endregion
}

/// <summary>
/// The shipped tile maps, loaded once, and turned into textures on request. Textures are cached per room,
/// combination of sealed doors, and environment.
/// </summary>
public static class RoomTileMaps
{
    public const string ResourceName = "RoomTileMaps";

    /// <summary>
    /// Pixels per tile side in a drawn map.
    /// </summary>
    public const int PixelsPerTile = 4;

    private static Dictionary<string, RoomTileMap> _maps;
    private static readonly Dictionary<(string, long, EnvironmentType), Texture2D> Textures = new();
    private static bool[][] _glyphs;

    public static RoomTileMap Get(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName)) return null;
        if (_maps == null) Load();
        return _maps.TryGetValue(sceneName, out var map) ? map : null;
    }

    /// <summary>Drops everything loaded, so the next request rereads the resource.</summary>
    public static void Reload()
    {
        _maps = null;
        foreach (var texture in Textures.Values)
        {
            if (texture != null) UnityEngine.Object.DestroyImmediate(texture);
        }

        Textures.Clear();
    }

    private static void Load()
    {
        _maps = new Dictionary<string, RoomTileMap>();
        var asset = Resources.Load<TextAsset>(ResourceName);
        if (asset == null) return;

        foreach (var map in RoomTileMap.Deserialize(asset.bytes))
        {
            _maps[map.sceneName] = map;
        }

        Resources.UnloadAsset(asset);
    }

    /// <summary>A placed room as it stands in its layout: doors the layout does not use are drawn sealed.</summary>
    public static Texture2D Texture(RoomAbstract room)
    {
        var info = room?.assignedRoomInfo;
        if (info == null) return null;
        return Texture(info.sceneName, info.environmentType, (direction, local) =>
            room.exits.Exists(e => e.direction == direction && e.localGridPosition == local));
    }

    /// <summary>A room on its own, with <paramref name="doorUsed"/> deciding its doors; null draws every door present.</summary>
    public static Texture2D Texture(string sceneName, EnvironmentType environment, Func<Direction, Int2D, bool> doorUsed = null)
    {
        var map = Get(sceneName);
        if (map == null) return null;

        var key = (sceneName, map.SealedMask(doorUsed), environment);
        if (Textures.TryGetValue(key, out var cached) && cached != null) return cached;

        var resolved = map.Resolve(doorUsed);
        _glyphs ??= new bool[RoomTileShapes.Polygons.Length][];

        const int n = PixelsPerTile;
        var width = map.width * n;
        var pixels = new Color32[width * map.height * n];
        var background = ColorOf(RoomTile.Empty, environment);

        for (var ty = 0; ty < map.height; ty++)
        {
            for (var tx = 0; tx < map.width; tx++)
            {
                var tile = resolved[ty * map.width + tx];
                var colour = ColorOf(tile, environment);
                var shape = tile.Shape();
                var glyph = shape == 0 || shape >= _glyphs.Length ? null : _glyphs[shape] ??= RoomTileShapes.Glyph(shape, n);

                for (var py = 0; py < n; py++)
                {
                    for (var px = 0; px < n; px++)
                    {
                        var filled = glyph == null || glyph[py * n + px];
                        pixels[(ty * n + py) * width + tx * n + px] = filled ? colour : background;
                    }
                }
            }
        }

        var texture = new Texture2D(width, map.height * n, TextureFormat.RGBA32, false)
        {
            name = sceneName + " tiles",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.DontSave,
        };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);

        Textures[key] = texture;
        return texture;
    }

    /// <summary>
    /// A tile's colour: terrain in the environment's colour, hazards, water and doors in fixed colours.
    /// </summary>
    public static Color32 ColorOf(RoomTile tile, EnvironmentType environment)
    {
        var terrain = TerrainColor(environment);
        switch (tile.Kind())
        {
            case RoomTile.Solid: return terrain;
            case RoomTile.Door: return new Color32(0x72, 0xF8, 0xA9, 255);
            case RoomTile.Hazard: return new Color32(230, 60, 60, 255);
            case RoomTile.Water: return new Color32(60, 120, 230, 255);
            default: return new Color32((byte)(terrain.r / 4), (byte)(terrain.g / 4), (byte)(terrain.b / 4), 255);
        }
    }

    public static Color32 TerrainColor(EnvironmentType environment)
    {
        var style = LayoutMapStyle.instance;
        return style ? (Color32)style.EnvironmentColor(environment) : new Color32(150, 150, 150, 255);
    }
}
