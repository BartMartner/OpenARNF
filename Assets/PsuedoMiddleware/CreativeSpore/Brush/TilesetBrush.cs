using UnityEngine;
using System.Collections;
using System.Collections.Generic;

namespace CreativeSpore.SuperTilemapEditor
{
    [System.Flags]
    public enum eAutotilingMode
    {
        /// <summary>
        /// Autotiles with brushes of the same type
        /// </summary>
        Self = 1,
        /// <summary>
        /// Autotiles  with tiles of different brush or any tile but not with empty cells
        /// </summary>
        Other = 1 << 1,
        /// <summary>
        /// Checks the Group Autotiling Mask to see if the relation between this brush and the neighbor brush is checked to do the autotiling
        /// </summary>
        Group = 1 << 2,
        /// <summary>
        /// Autotiles  with empty cells
        /// </summary>
        EmptyCells = 1 << 3,
        /// <summary>
        /// Autotiles with cells placed out of the tilemap bounds
        /// </summary>
        TilemapBounds = 1 << 4,
        /// <summary>
        /// Avoid autotiling with other brushes
        /// </summary>
        SkipOtherBrushes = 1 << 5,
    }

    public class TilesetBrush : ScriptableObject, IBrush
    {
        public Tileset Tileset;
        public ParameterContainer Params = new ParameterContainer();
        public int Group { get { return m_group; } }
        public eAutotilingMode AutotilingMode { get { return m_autotilingMode; } }
        public bool ShowInPalette { get { return m_showInPalette; } set { m_showInPalette = value; } }

        [SerializeField]
        private int m_group = 0;        
        [SerializeField]
        private eAutotilingMode m_autotilingMode = eAutotilingMode.Self;
        [SerializeField]
        private bool m_showInPalette = true;


        public bool AutotileWith(int selfBrushId, int otherBrushId)
        {
            if (
                ((AutotilingMode & eAutotilingMode.Self) != 0 && selfBrushId == otherBrushId) ||
                ((AutotilingMode & eAutotilingMode.Other) != 0 && otherBrushId != selfBrushId && otherBrushId != (Tileset.k_TileDataMask_BrushId >> 16))
            )
            {
                return true;
            }
            if ((AutotilingMode & eAutotilingMode.Group) != 0)
            {
                TilesetBrush brush = Tileset.FindBrush(otherBrushId);
                if (brush)
                    return Tileset.GetGroupAutotiling(Group, brush.Group);
                else if (otherBrushId == Tileset.k_BrushId_Default)
                    return Tileset.GetGroupAutotiling(Group, 0); //with normal tiles, use default group (0) //TODO: this is old code, now it is possible to change tile group. Check if this method is useful after removing it from TilemapChunk
            }
            return false;
        }

        public bool AutotileWith(STETilemap tilemap, int selfBrushId, int gridX, int gridY)
        {
            bool isOutOfBounds = gridX > tilemap.MaxGridX || gridX < tilemap.MinGridX || gridY > tilemap.MaxGridY || gridY < tilemap.MinGridY;
            if ((AutotilingMode & eAutotilingMode.TilemapBounds) != 0 && isOutOfBounds) return true;
            uint otherTileData = tilemap.GetTileData(gridX, gridY);
            return AutotileWith(tilemap.Tileset, selfBrushId, otherTileData);
        }

        // Linking two different groups in the tileset's group matrix overrides SkipOtherBrushes.
        private bool IsLinkedToOtherGroup(Tileset tileset, int otherBrushId)
        {
            if ((AutotilingMode & eAutotilingMode.Group) == 0) return false;
            TilesetBrush other = tileset.FindBrush(otherBrushId);
            return other && other.Group != Group && tileset.GetGroupAutotiling(Group, other.Group);
        }

        public bool AutotileWith(Tileset tileset, int selfBrushId, uint otherTileData)
        {
            int otherBrushId = (int)((uint)(otherTileData & Tileset.k_TileDataMask_BrushId) >> 16);
            if (otherBrushId != Tileset.k_BrushId_Default && otherBrushId != selfBrushId && (AutotilingMode & eAutotilingMode.SkipOtherBrushes) != 0
                && !IsLinkedToOtherGroup(tileset, otherBrushId))
                return false;
            if ((AutotilingMode & eAutotilingMode.EmptyCells) != 0 && otherTileData == Tileset.k_TileData_Empty) return true;
            if ((AutotilingMode & eAutotilingMode.Group) != 0)
            {
                Tile tile = tileset.GetTile((int)(otherTileData & Tileset.k_TileDataMask_TileId));
                if (tile != null && Tileset.GetGroupAutotiling(Group, tile.autilingGroup)) return true;
            }
            return AutotileWith(selfBrushId, otherBrushId);
        }

        protected static bool s_refreshingLinkedBrush = false; //avoid infinite loop
        /// <summary>
        /// Returns a new tiledata after calling the refresh method of the linked brush. 
        /// This is used to give support for tiles in a brush that are linked to another brush. Ex: a Road Brush with a tile linked to a random brush.
        /// </summary>
        /// <param name="tilemap"></param>
        /// <param name="gridX"></param>
        /// <param name="gridY"></param>
        /// <param name="tileData"></param>
        /// <returns></returns>
        public uint RefreshLinkedBrush(STETilemap tilemap, int gridX, int gridY, uint tileData)
        {
            if (s_refreshingLinkedBrush) return tileData;

            int brushId = Tileset.GetBrushIdFromTileData(tileData);
            TilesetBrush brush = Tileset.FindBrush(brushId);
            if (brush)
            {
                s_refreshingLinkedBrush = true;
                tileData = ApplyAndMergeTileFlags(brush.Refresh(tilemap, gridX, gridY, tileData & ~Tileset.k_TileDataMask_Flags), tileData);
                s_refreshingLinkedBrush = false;
            }
            return tileData;
        }

        /// <summary>
        /// Merge flags and keeps rotation coherence
        /// </summary>
        /// <returns></returns>
        public static uint ApplyAndMergeTileFlags(uint tileData, uint tileDataFlags)
        {
            tileDataFlags &= Tileset.k_TileDataMask_Flags;
            if ((tileData & Tileset.k_TileFlag_Rot90) != 0)
            {
                if ((tileDataFlags & Tileset.k_TileFlag_FlipH) != 0) tileData ^= Tileset.k_TileFlag_FlipV;
                if ((tileDataFlags & Tileset.k_TileFlag_FlipV) != 0) tileData ^= Tileset.k_TileFlag_FlipH;
                if ((tileDataFlags & Tileset.k_TileFlag_Rot90) != 0)
                {
                    tileData ^= 0xE0000000;
                }
            }
            else
            {
                tileData ^= tileDataFlags;
            }
            return tileData;
        }

        #region IBrush

        public virtual uint PreviewTileData()
        {
            return Tileset.k_TileData_Empty;
        }

        public virtual uint OnPaint(TilemapChunk chunk, int chunkGx, int chunkGy, uint tileData)
        {
            return tileData;
        }

        public virtual void OnErase(TilemapChunk chunk, int chunkGx, int chunkGy, uint tileData, int brushId)
        {
            ;
        }

        public virtual uint Refresh(STETilemap tilemap, int gridX, int gridY, uint tileData)
        {
            return tileData;
        }

        public virtual bool IsAnimated()
        {
            return false;
        }

        public virtual Rect GetAnimUV()
        {
            int tileId = (int)(PreviewTileData() & Tileset.k_TileDataMask_TileId);
            return Tileset && tileId != Tileset.k_TileId_Empty ? Tileset.Tiles[tileId].uv : default(Rect);
        }

        public virtual int GetAnimFrameIdx()
        {
            return 0;
        }

        Vector2[] m_uvWithFlags = new Vector2[4];
        int m_lastFrameToken = -1;
        uint m_lastFlagsToken;
        float m_lastInnerPaddingToken;
        public virtual Vector2[] GetAnimUVWithFlags(float innerPadding = 0f, int index = 0, uint flags = 0)
        {
            int frameToken = GetAnimFrameIdx();
            if (frameToken == m_lastFrameToken && flags == m_lastFlagsToken && innerPadding == m_lastInnerPaddingToken)
                return m_uvWithFlags;
            m_lastFrameToken = frameToken;
            m_lastFlagsToken = flags;
            m_lastInnerPaddingToken = innerPadding;

            uint tileData = ApplyAndMergeTileFlags(GetAnimTileData(), flags);
            Rect tileUV = GetAnimUV();

            bool flipH = (tileData & Tileset.k_TileFlag_FlipH) != 0;
            bool flipV = (tileData & Tileset.k_TileFlag_FlipV) != 0;
            bool rot90 = (tileData & Tileset.k_TileFlag_Rot90) != 0;

            //NOTE: xMinMax and yMinMax is opposite if width or height is negative
            float u0 = tileUV.xMin + Tileset.AtlasTexture.texelSize.x * innerPadding;
            float v0 = tileUV.yMin + Tileset.AtlasTexture.texelSize.y * innerPadding;
            float u1 = tileUV.xMax - Tileset.AtlasTexture.texelSize.x * innerPadding;
            float v1 = tileUV.yMax - Tileset.AtlasTexture.texelSize.y * innerPadding;

            if (flipV)
            {
                float v = v0;
                v0 = v1;
                v1 = v;
            }
            if (flipH)
            {
                float u = u0;
                u0 = u1;
                u1 = u;
            }

            if (rot90)
            {
                m_uvWithFlags[0] = new Vector2(u1, v0);
                m_uvWithFlags[1] = new Vector2(u1, v1);
                m_uvWithFlags[2] = new Vector2(u0, v0);
                m_uvWithFlags[3] = new Vector2(u0, v1);
            }
            else
            {
                m_uvWithFlags[0] = new Vector2(u0, v0);
                m_uvWithFlags[1] = new Vector2(u1, v0);
                m_uvWithFlags[2] = new Vector2(u0, v1);
                m_uvWithFlags[3] = new Vector2(u1, v1);
            }
            return m_uvWithFlags;
        }

        public virtual uint GetAnimTileData()
        {
            return PreviewTileData();
        }

        public virtual uint[] GetSubtiles(STETilemap tilemap, int gridX, int gridY, uint tileData)
        {
            return null;
        }

        public virtual Vector2[] GetMergedSubtileColliderVertices(STETilemap tilemap, int gridX, int gridY, uint tileData)
        {
            uint[] subtiles = GetSubtiles(tilemap, gridX, gridY, tileData);
            return subtiles != null && subtiles.Length == 4 ? MergeSubtileColliders(tilemap.Tileset, subtiles) : null;
        }

        private static readonly List<Vector2> s_polygon = new List<Vector2>();
        private static readonly List<Vector2> s_clipped = new List<Vector2>();
        private static readonly List<Vector2> s_merged = new List<Vector2>();
        // Edges lying on the lines that split the cell in half, as (from, to) along the line: vertical, horizontal
        private static readonly List<Vector2>[] s_onSplit = { new List<Vector2>(), new List<Vector2>() };
        private static readonly List<float> s_breaks = new List<float>();

        /// <summary>
        /// The outline, as clockwise segment pairs, of a cell whose quadrants each show that quadrant of a different tile
        /// </summary>
        private static Vector2[] MergeSubtileColliders(Tileset tileset, uint[] subtiles)
        {
            s_merged.Clear();
            s_onSplit[0].Clear();
            s_onSplit[1].Clear();
            for (int q = 0; q < 4; ++q)
            {
                Tile tile = subtiles[q] == Tileset.k_TileData_Empty ? null : tileset.GetTile(Tileset.GetTileIdFromTileData(subtiles[q]));
                if (tile == null || tile.collData.type == eTileCollider.None) continue;
                TileColliderData collData = tile.collData.Clone();
                if (collData.type == eTileCollider.Polygon) collData.ApplyFlippingFlags(subtiles[q]);
                Vector2[] vertices = collData.GetVertices();
                if (vertices == null || vertices.Length < 2) continue;

                bool isLine = vertices.Length == 2;
                float area = 0f;
                for (int i = 0, j = vertices.Length - 1; i < vertices.Length; j = i++)
                    area += vertices[j].x * vertices[i].y - vertices[i].x * vertices[j].y;
                s_polygon.Clear();
                s_polygon.AddRange(vertices);
                if (area > 0f) s_polygon.Reverse();
                ClipToHalf(s_polygon, s_clipped, 0, (q & 1) != 0, isLine);
                ClipToHalf(s_clipped, s_polygon, 1, (q & 2) != 0, isLine);

                for (int i = 0; i < (isLine ? s_polygon.Count - 1 : s_polygon.Count); ++i)
                {
                    Vector2 a = s_polygon[i], b = s_polygon[(i + 1) % s_polygon.Count];
                    if (a == b) continue;
                    if (!isLine && a.x == .5f && b.x == .5f) s_onSplit[0].Add(new Vector2(a.y, b.y));
                    else if (!isLine && a.y == .5f && b.y == .5f) s_onSplit[1].Add(new Vector2(a.x, b.x));
                    else
                    {
                        s_merged.Add(a);
                        s_merged.Add(b);
                    }
                }
            }
            AddSplitLineEdges(0);
            AddSplitLineEdges(1);
            return s_merged.ToArray();
        }

        private static void ClipToHalf(List<Vector2> input, List<Vector2> output, int axis, bool keepHigh, bool isLine)
        {
            output.Clear();
            for (int i = 0; i < input.Count; ++i)
            {
                Vector2 current = input[i], next = input[(i + 1) % input.Count];
                bool currentInside = keepHigh ? current[axis] >= .5f : current[axis] <= .5f;
                bool nextInside = keepHigh ? next[axis] >= .5f : next[axis] <= .5f;
                if (currentInside) output.Add(current);
                if (currentInside == nextInside || isLine && i == input.Count - 1) continue;
                Vector2 cut = current + (next - current) * ((.5f - current[axis]) / (next[axis] - current[axis]));
                cut[axis] = .5f;
                output.Add(cut);
            }
        }

        // Edges two quadrants share run opposite ways and cancel out, which leaves the parts with solid on one side only
        private static void AddSplitLineEdges(int axis)
        {
            List<Vector2> pieces = s_onSplit[axis];
            s_breaks.Clear();
            foreach (Vector2 piece in pieces)
            {
                s_breaks.Add(piece.x);
                s_breaks.Add(piece.y);
            }
            s_breaks.Sort();

            int runSign = 0;
            float runStart = 0f;
            for (int i = 0; i < s_breaks.Count; ++i)
            {
                bool isLast = i == s_breaks.Count - 1;
                if (!isLast && s_breaks[i + 1] - s_breaks[i] <= 1e-5f) continue; // the same point, computed twice
                float middle = isLast ? 0f : (s_breaks[i] + s_breaks[i + 1]) * .5f;
                int sum = 0;
                if (!isLast)
                {
                    foreach (Vector2 piece in pieces)
                        if (middle > Mathf.Min(piece.x, piece.y) && middle < Mathf.Max(piece.x, piece.y))
                            sum += piece.y > piece.x ? 1 : -1;
                }
                int sign = System.Math.Sign(sum);
                if (sign == runSign) continue;
                if (runSign != 0)
                {
                    Vector2 low = axis == 0 ? new Vector2(.5f, runStart) : new Vector2(runStart, .5f);
                    Vector2 high = axis == 0 ? new Vector2(.5f, s_breaks[i]) : new Vector2(s_breaks[i], .5f);
                    s_merged.Add(runSign > 0 ? low : high);
                    s_merged.Add(runSign > 0 ? high : low);
                }
                runStart = s_breaks[i];
                runSign = sign;
            }
        }

        #endregion        
    }
}
