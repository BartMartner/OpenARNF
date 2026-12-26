// This is causing some errors with 2D colliders, enable it under your own responsibility
//#define ENABLE_MERGED_SUBTILE_COLLIDERS

using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace CreativeSpore.SuperTilemapEditor
{
    partial class TilemapChunk
    {

        // Dispatch collision messages to the tilemap parent object
        #region Unity Collision Messages

        private void OnCollisionEnter(Collision collision)
        {
            ParentTilemap.SendMessage("OnCollisionEnter", collision, SendMessageOptions.DontRequireReceiver);
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            ParentTilemap.SendMessage("OnCollisionEnter2D", collision, SendMessageOptions.DontRequireReceiver);
        }

        private void OnCollisionExit(Collision collision)
        {
            ParentTilemap.SendMessage("OnCollisionExit", collision, SendMessageOptions.DontRequireReceiver);
        }

        private void OnCollisionExit2D(Collision2D collision)
        {
            ParentTilemap.SendMessage("OnCollisionExit2D", collision, SendMessageOptions.DontRequireReceiver);
        }

        private void OnCollisionStay(Collision collision)
        {
            ParentTilemap.SendMessage("OnCollisionStay", collision, SendMessageOptions.DontRequireReceiver);
        }

        private void OnCollisionStay2D(Collision2D collision)
        {
            ParentTilemap.SendMessage("OnCollisionStay2D", collision, SendMessageOptions.DontRequireReceiver);
        }

        private void OnTriggerEnter(Collider other)
        {
            ParentTilemap.SendMessage("OnTriggerEnter", other, SendMessageOptions.DontRequireReceiver);
        }

        private void OnTriggerEnter2D(Collider2D collision)
        {
            ParentTilemap.SendMessage("OnTriggerEnter2D", collision, SendMessageOptions.DontRequireReceiver);
        }

        private void OnTriggerExit(Collider other)
        {
            ParentTilemap.SendMessage("OnTriggerExit", other, SendMessageOptions.DontRequireReceiver);
        }

        private void OnTriggerExit2D(Collider2D collision)
        {
            ParentTilemap.SendMessage("OnTriggerExit2D", collision, SendMessageOptions.DontRequireReceiver);
        }

        private void OnTriggerStay(Collider other)
        {
            ParentTilemap.SendMessage("OnTriggerStay", other, SendMessageOptions.DontRequireReceiver);
        }

        private void OnTriggerStay2D(Collider2D collision)
        {
            ParentTilemap.SendMessage("OnTriggerStay2D", collision, SendMessageOptions.DontRequireReceiver);
        }

        #endregion

        /// <summary>
        /// Next time UpdateColliderMesh is called, the collider mesh will be rebuild
        /// </summary>
        public void InvalidateMeshCollider()
        {
            m_needsRebuildColliders = true;
        }

        private bool m_needsRebuildColliders = false;
        public bool UpdateColliders()
        {
            if (ParentTilemap == null)
            {
                ParentTilemap = transform.parent.GetComponent<STETilemap>();
            }
            if (gameObject.layer != ParentTilemap.gameObject.layer)
                gameObject.layer = ParentTilemap.gameObject.layer;
            if (!gameObject.CompareTag(ParentTilemap.gameObject.tag))
                gameObject.tag = ParentTilemap.gameObject.tag;

            //+++ Free unused resources
            if (ParentTilemap.ColliderType != eColliderType._3D)
            {
                if (m_meshCollider != null)
                {
                    if (!s_isOnValidate)
                        DestroyImmediate(m_meshCollider);
                    else
                        m_meshCollider.enabled = false;
                }
            }

            //if (ParentTilemap.ColliderType != eColliderType._2D)
            if(m_needsRebuildColliders)
            {
                if (m_has2DColliders)
                {
                    m_has2DColliders = ParentTilemap.ColliderType == eColliderType._2D;
                    System.Type oppositeCollider2DType = ParentTilemap.Collider2DType != e2DColliderType.EdgeCollider2D ? typeof(EdgeCollider2D) : typeof(PolygonCollider2D);
                    System.Type collidersToDestroy = ParentTilemap.ColliderType != eColliderType._2D ? typeof(Collider2D) : oppositeCollider2DType;
                    var aCollider2D = GetComponents(collidersToDestroy);
                    for (int i = 0; i < aCollider2D.Length; ++i)
                    {
                        if (!s_isOnValidate) 
                            DestroyImmediate(aCollider2D[i]); 
                        else 
                            ((Collider2D)aCollider2D[i]).enabled = false;
                    }
                }
            }
            //---

            if (ParentTilemap.ColliderType == eColliderType._3D)
            {
                if (m_meshCollider == null)
                {
                    m_meshCollider = GetComponent<MeshCollider>();
                    if (m_meshCollider == null && ParentTilemap.ColliderType == eColliderType._3D)
                    {
                        m_meshCollider = gameObject.AddComponent<MeshCollider>();
                    }
                }

                if (ParentTilemap.IsTrigger)
                {
                    m_meshCollider.convex = true;
                    m_meshCollider.isTrigger = true;
                }
                else
                {
                    m_meshCollider.isTrigger = false;
                    m_meshCollider.convex = false;
                }
                m_meshCollider.sharedMaterial = ParentTilemap.PhysicMaterial;

                //NOTE: m_meshCollider.sharedMesh is equal to m_meshFilter.sharedMesh when the script is attached or reset
                if (m_meshCollider != null && (m_meshCollider.sharedMesh == null || m_meshCollider.sharedMesh == m_meshFilter.sharedMesh))
                {
                    m_meshCollider.sharedMesh = new Mesh();
                    m_meshCollider.sharedMesh.hideFlags = HideFlags.DontSave;
                    m_meshCollider.sharedMesh.name = ParentTilemap.name + "_collmesh";
                    m_needsRebuildColliders = true;
                }
            } 
            
            if (m_needsRebuildColliders)
            {
                m_needsRebuildColliders = false;
                bool isEmpty = FillColliderMeshData();
                if (ParentTilemap.ColliderType == eColliderType._3D)
                {
                    Mesh mesh = m_meshCollider.sharedMesh;
                    mesh.Clear();
#if UNITY_5_0 || UNITY_5_1
                    mesh.vertices = s_meshCollVertices.ToArray();
                    mesh.triangles = s_meshCollTriangles.ToArray();
#else
                    mesh.SetVertices(s_meshCollVertices);
                    mesh.SetTriangles(s_meshCollTriangles, 0);
#endif
                    mesh.RecalculateNormals(); // needed by Gizmos.DrawWireMesh
                    m_meshCollider.sharedMesh = null; // for some reason this fix showing the green lines of the collider mesh
                    m_meshCollider.sharedMesh = mesh;
                }
                return isEmpty;
            }
            return true;
        }

        private void DestroyColliderMeshIfNeeded()
        {
            MeshCollider meshCollider = GetComponent<MeshCollider>();
            if (meshCollider != null && meshCollider.sharedMesh != null
                && (meshCollider.sharedMesh.hideFlags & HideFlags.DontSave) != 0)
            {
                //Debug.Log("Destroy Mesh of " + name);
                DestroyImmediate(meshCollider.sharedMesh);
            }
        }        

        private static Vector2[] s_fullCollTileVertices = new Vector2[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
        // The stretches of each shared side that the neighbor's collider runs along: up, right, down, left
        private static readonly List<Vector2>[] s_neighborSideCover = { new List<Vector2>(), new List<Vector2>(), new List<Vector2>(), new List<Vector2>() };
        private static List<LinkedList<Vector2>> s_openEdges = new List<LinkedList<Vector2>>(50);
        private static TileColliderData[] neighborTileCollData = new TileColliderData[4];

        private static void AddNeighborSideSegment(int side, Vector2 a, Vector2 b)
        {
            bool alongX = side == 0 || side == 2;
            float edge = side == 0 || side == 1 ? 0f : 1f; // where the shared side is, seen from the neighbor
            if ((alongX ? a.y : a.x) != edge || (alongX ? b.y : b.x) != edge) return;
            float from = alongX ? Mathf.Min(a.x, b.x) : Mathf.Min(a.y, b.y);
            float to = alongX ? Mathf.Max(a.x, b.x) : Mathf.Max(a.y, b.y);
            if (from < to) s_neighborSideCover[side].Add(new Vector2(from, to));
        }

        private static bool NeighborCoversSide(int side, float from, float to)
        {
            List<Vector2> cover = s_neighborSideCover[side];
            if (cover.Count == 0) return false;
            float reached = from;
            bool advanced = true;
            while (reached < to && advanced)
            {
                advanced = false;
                foreach (Vector2 stretch in cover)
                {
                    if (stretch.x <= reached && stretch.y > reached)
                    {
                        reached = stretch.y;
                        advanced = true;
                    }
                }
            }
            return reached >= to;
        }

        private static bool IsAnticlockwise(Vector2[] vertices)
        {
            float area = 0f;
            for (int i = 0, j = vertices.Length - 1; i < vertices.Length; j = i++)
                area += vertices[j].x * vertices[i].y - vertices[i].x * vertices[j].y;
            return area > 0f;
        }

        // The colliders of the cells drawn as four subtiles, for the chunk being rebuilt. Null where a cell uses its own tile's.
        private static Vector2[][] s_mergedColliders = new Vector2[0][];

        private Vector2[] GetMergedSubtileCollider(int gridX, int gridY, uint tileData)
        {
            if (tileData == Tileset.k_TileData_Empty) return null;
            TilesetBrush brush = Tileset.FindBrush(Tileset.GetBrushIdFromTileData(tileData));
            return brush ? brush.GetMergedSubtileColliderVertices(ParentTilemap, gridX, gridY, tileData) : null;
        }

        private void CacheMergedSubtileColliders()
        {
            if (s_mergedColliders.Length < m_tileDataList.Count) s_mergedColliders = new Vector2[m_tileDataList.Count][];
            for (int i = 0; i < m_tileDataList.Count; ++i)
                s_mergedColliders[i] = GetMergedSubtileCollider(GridPosX + i % m_width, GridPosY + i / m_width, m_tileDataList[i]);
        }

        private bool FillColliderMeshData()
        {
            //Debug.Log( "[" + ParentTilemap.name + "] FillColliderMeshData -> " + name);
            if (Tileset == null || ParentTilemap.ColliderType == eColliderType.None)
            {
                return false;
            }

            System.Type collider2DType = ParentTilemap.Collider2DType == e2DColliderType.EdgeCollider2D ? typeof(EdgeCollider2D) : typeof(PolygonCollider2D);
            Component[] aColliders2D = null;
            if (ParentTilemap.ColliderType == eColliderType._3D)
            {
                int totalTiles = m_width * m_height;
                if (s_meshCollVertices == null)
                {
                    s_meshCollVertices = new List<Vector3>(totalTiles * 4);
                    s_meshCollTriangles = new List<int>(totalTiles * 6);
                }
                else
                {
                    s_meshCollVertices.Clear();
                    s_meshCollTriangles.Clear();
                }
            }
            else //if (ParentTilemap.ColliderType == eColliderType._2D)
            {
                m_has2DColliders = true;
                s_openEdges.Clear();
                aColliders2D = GetComponents(collider2DType); 
            }
            float halvedCollDepth = ParentTilemap.ColliderDepth / 2f;
            bool isEmpty = true;
            CacheMergedSubtileColliders();
            for (int ty = 0, tileIdx = 0; ty < m_height; ++ty)
            {
                for (int tx = 0; tx < m_width; ++tx, ++tileIdx)
                {
                    uint tileData = m_tileDataList[tileIdx];
                    if (tileData != Tileset.k_TileData_Empty)
                    {
                        int tileId = (int)(tileData & Tileset.k_TileDataMask_TileId);
                        Tile tile = Tileset.GetTile(tileId);
                        Vector2[] subTileMergedColliderVertices = s_mergedColliders[tileIdx];
                        if (tile != null || subTileMergedColliderVertices != null)
                        {
                            bool hasMergedColliders = subTileMergedColliderVertices != null;

                            TileColliderData tileCollData = tile != null ? tile.collData : default(TileColliderData);
                            bool isFullTile = !hasMergedColliders && tileCollData.type == eTileCollider.Full;
                            if (hasMergedColliders ? subTileMergedColliderVertices.Length > 0 : tileCollData.type != eTileCollider.None)
                            {
                                isEmpty = false;
                                bool isSurroundedByFullColliders = true;
                                for (int i = 0; i < s_neighborSideCover.Length; ++i)
                                    s_neighborSideCover[i].Clear();
                                System.Array.Clear(neighborTileCollData, 0, neighborTileCollData.Length);

                                if (!hasMergedColliders)
                                {
                                    if ((tileData & (Tileset.k_TileFlag_FlipH | Tileset.k_TileFlag_FlipV | Tileset.k_TileFlag_Rot90)) != 0)
                                    {
                                        tileCollData = tileCollData.Clone();
                                        tileCollData.ApplyFlippingFlags(tileData);
                                    }
                                }
                                {
                                    for (int i = 0; i < 4; ++i)
                                    {
                                        bool isTriggerOrPolygon = ParentTilemap.IsTrigger ||
                                            ParentTilemap.ColliderType == eColliderType._2D &&
                                            ParentTilemap.Collider2DType == e2DColliderType.PolygonCollider2D;
                                        int nx = tx + (i == 1 ? 1 : i == 3 ? -1 : 0); // up, right, down, left
                                        int ny = ty + (i == 0 ? 1 : i == 2 ? -1 : 0);
                                        bool isInChunk = nx >= 0 && nx < m_width && ny >= 0 && ny < m_height;
                                        uint neighborTileData =
                                            isInChunk ? m_tileDataList[ny * m_width + nx] :
                                            isTriggerOrPolygon ? Tileset.k_TileData_Empty :
                                            ParentTilemap.GetTileData(GridPosX + nx, GridPosY + ny);

                                        Vector2[] neighborMerged = isInChunk ? s_mergedColliders[ny * m_width + nx] :
                                            GetMergedSubtileCollider(GridPosX + nx, GridPosY + ny, neighborTileData);
                                        if (neighborMerged != null)
                                        {
                                            isSurroundedByFullColliders = false;
                                            for (int j = 0; j + 1 < neighborMerged.Length; j += 2)
                                                AddNeighborSideSegment(i, neighborMerged[j], neighborMerged[j + 1]);
                                            continue;
                                        }

                                        int neighborTileId = (int)(neighborTileData & Tileset.k_TileDataMask_TileId);
#if UNITY_EDITOR
                                        if(neighborTileId != Tileset.k_TileId_Empty && neighborTileId >= Tileset.Tiles.Count)
                                            Debug.LogWarning("Wrong neighbor tileId " + neighborTileId + " not found in the tileset!");
#endif
                                        if (neighborTileId != Tileset.k_TileId_Empty && neighborTileId < Tileset.Tiles.Count)
                                        {
                                            TileColliderData neighborTileCollider;
                                            neighborTileCollider = Tileset.Tiles[neighborTileId].collData;
                                            if ((neighborTileData & (Tileset.k_TileFlag_FlipH | Tileset.k_TileFlag_FlipV | Tileset.k_TileFlag_Rot90)) != 0)
                                            {
                                                neighborTileCollider = neighborTileCollider.Clone();
                                                if ((neighborTileData & Tileset.k_TileFlag_FlipH) != 0) neighborTileCollider.FlipH();
                                                if ((neighborTileData & Tileset.k_TileFlag_FlipV) != 0) neighborTileCollider.FlipV();
                                                if ((neighborTileData & Tileset.k_TileFlag_Rot90) != 0) neighborTileCollider.Rot90();
                                            }
                                            neighborTileCollData[i] = neighborTileCollider;
                                            isSurroundedByFullColliders &= (neighborTileCollider.type == eTileCollider.Full);

                                            if (neighborTileCollider.type == eTileCollider.Full)
                                            {
                                                s_neighborSideCover[i].Add(new Vector2(0f, 1f));
                                            }
                                            else if (neighborTileCollider.type == eTileCollider.Polygon && neighborTileCollider.vertices != null)
                                            {
                                                Vector2[] v = neighborTileCollider.vertices;
                                                int segmentCount = v.Length == 2 ? 1 : v.Length; // two vertices are a line, more are a ring
                                                for (int j = 0; j < segmentCount; ++j)
                                                    AddNeighborSideSegment(i, v[j], v[(j + 1) % v.Length]);
                                            }
                                        }
                                        else
                                        {
                                            isSurroundedByFullColliders = false;
                                        }
                                    }
                                }
                                // Create Mesh Colliders
                                if (isSurroundedByFullColliders && !hasMergedColliders)
                                {
                                    //Debug.Log(" Surrounded! " + tileIdx);
                                }
                                else
                                {                                    
                                    float px0 = tx * CellSize.x;
                                    float py0 = ty * CellSize.y;
                                    Vector2[] collVertices = subTileMergedColliderVertices;                                    
                                    if (!hasMergedColliders)
                                        collVertices = tileCollData.type == eTileCollider.Full ? s_fullCollTileVertices : tileCollData.vertices;

                                    bool isAnticlockwise = !hasMergedColliders && collVertices.Length > 2 && IsAnticlockwise(collVertices);
                                    if (isAnticlockwise && ParentTilemap.ColliderType == eColliderType._2D)
                                    {
                                        // Outlines are joined head to tail, so they all have to run the same way
                                        collVertices = (Vector2[])collVertices.Clone();
                                        System.Array.Reverse(collVertices);
                                        isAnticlockwise = false;
                                    }
                                                                       
                                    for (int i = 0; i < collVertices.Length; ++i)
                                    {
                                        if (collVertices.Length == 2 && i == 1) continue; // a line, not a ring

                                        Vector2 s0 = collVertices[i];
                                        Vector2 s1 = collVertices[i == (collVertices.Length - 1) ? 0 : i + 1];
                                        if (hasMergedColliders) ++i; // add ++i; in this case to go 2 by 2 because the collVertices for merged colliders will have the segments in pairs

                                        // full collider optimization
                                        if (isFullTile &&
                                            (
                                            (i == 0 && neighborTileCollData[3].type == eTileCollider.Full) || // left tile has collider
                                            (i == 1 && neighborTileCollData[0].type == eTileCollider.Full) || // top tile has collider
                                            (i == 2 && neighborTileCollData[1].type == eTileCollider.Full) || // right tile has collider
                                            (i == 3 && neighborTileCollData[2].type == eTileCollider.Full)  // bottom tile has collider
                                            )
                                        )
                                        {
                                            continue;
                                        }
                                        // polygon collider optimization
                                        else // if( tileCollData.type == eTileCollider.Polygon ) Or Full colliders if neighbor is not Full as well
                                        {
                                            int side = -1;
                                            if (s0.y == 1f && s1.y == 1f) side = 0;
                                            else if (s0.x == 1f && s1.x == 1f) side = 1;
                                            else if (s0.y == 0f && s1.y == 0f) side = 2;
                                            else if (s0.x == 0f && s1.x == 0f) side = 3;
                                            if (side >= 0)
                                            {
                                                bool alongX = side == 0 || side == 2;
                                                float from = alongX ? Mathf.Min(s0.x, s1.x) : Mathf.Min(s0.y, s1.y);
                                                float to = alongX ? Mathf.Max(s0.x, s1.x) : Mathf.Max(s0.y, s1.y);
                                                if (NeighborCoversSide(side, from, to)) continue;
                                            }
                                            else
                                            {
                                                // A diagonal goes when both neighbors at its corner close off the empty side of it
                                                Vector2 d0 = isAnticlockwise ? s1 : s0;
                                                Vector2 d1 = isAnticlockwise ? s0 : s1;
                                                if (d0.y == 1f && d1.x == 1f) // top - right
                                                {
                                                    if (NeighborCoversSide(0, d0.x, 1f) && NeighborCoversSide(1, d1.y, 1f)) continue;
                                                }
                                                else if (d0.x == 1f && d1.y == 0f) // right - bottom
                                                {
                                                    if (NeighborCoversSide(1, 0f, d0.y) && NeighborCoversSide(2, d1.x, 1f)) continue;
                                                }
                                                else if (d0.y == 0f && d1.x == 0f) // bottom - left
                                                {
                                                    if (NeighborCoversSide(2, 0f, d0.x) && NeighborCoversSide(3, 0f, d1.y)) continue;
                                                }
                                                else if (d0.x == 0f && d1.y == 1f) // left - top
                                                {
                                                    if (NeighborCoversSide(3, d0.y, 1f) && NeighborCoversSide(0, 0f, d1.x)) continue;
                                                }
                                            }
                                        }
                                        // Update s0 and s1 to world positions
                                        s0.x = px0 + CellSize.x * s0.x; s0.y = py0 + CellSize.y * s0.y;
                                        s1.x = px0 + CellSize.x * s1.x; s1.y = py0 + CellSize.y * s1.y;
                                        if (ParentTilemap.ColliderType == eColliderType._3D)
                                        {
                                            int collVertexIdx = s_meshCollVertices.Count;
                                            s_meshCollVertices.Add(new Vector3(s0.x, s0.y, -halvedCollDepth));
                                            s_meshCollVertices.Add(new Vector3(s0.x, s0.y, halvedCollDepth));
                                            s_meshCollVertices.Add(new Vector3(s1.x, s1.y, halvedCollDepth));
                                            s_meshCollVertices.Add(new Vector3(s1.x, s1.y, -halvedCollDepth));

                                            s_meshCollTriangles.Add(collVertexIdx + 0);
                                            s_meshCollTriangles.Add(collVertexIdx + 1);
                                            s_meshCollTriangles.Add(collVertexIdx + 2);
                                            s_meshCollTriangles.Add(collVertexIdx + 2);
                                            s_meshCollTriangles.Add(collVertexIdx + 3);
                                            s_meshCollTriangles.Add(collVertexIdx + 0);
                                        }
                                        else //if( ParentTilemap.ColliderType == eColliderType._2D )
                                        {
                                            int linkedSegments = 0;
                                            int segmentIdxToMerge = -1;                                            
                                            for (int edgeIdx = s_openEdges.Count - 1; edgeIdx >= 0 && linkedSegments < 2; --edgeIdx)
                                            {
                                                LinkedList<Vector2> edgeSegments = s_openEdges[edgeIdx];
                                                if (edgeSegments.First.Value == edgeSegments.Last.Value) 
                                                    continue; //skip closed edges
                                                if( edgeSegments.Last.Value == s0 )
                                                {
                                                    if (segmentIdxToMerge >= 0)
                                                    {
                                                        LinkedList<Vector2> segmentToMerge = s_openEdges[segmentIdxToMerge];
                                                        if (s0 == segmentToMerge.First.Value)
                                                        {
                                                            for (LinkedListNode<Vector2> node = segmentToMerge.First.Next; node != null; node = node.Next)
                                                                edgeSegments.AddLast(node.Value);
                                                            s_openEdges.RemoveAt(segmentIdxToMerge);
                                                        }
                                                        /* Cannot join head with head or tail with tail, it will change the segment normal
                                                        else
                                                            for (LinkedListNode<Vector2> node = segmentToMerge.Last.Previous; node != null; node = node.Previous)
                                                                edgeSegments.AddLast(node.Value);*/
                                                    }
                                                    else
                                                    {
                                                        segmentIdxToMerge = edgeIdx;
                                                        edgeSegments.AddLast(s1);
                                                    }
                                                    ++linkedSegments;
                                                }
                                                /* Cannot join head with head or tail with tail, it will change the segment normal
                                                else if( edgeSegments.Last.Value == s1 )                                                
                                                else if (edgeSegments.First.Value == s0)*/                                                
                                                else if (edgeSegments.First.Value == s1)
                                                {
                                                    if (segmentIdxToMerge >= 0)
                                                    {
                                                        LinkedList<Vector2> segmentToMerge = s_openEdges[segmentIdxToMerge];
                                                        if (s1 == segmentToMerge.Last.Value)
                                                        { 
                                                            for (LinkedListNode<Vector2> node = edgeSegments.First.Next; node != null; node = node.Next)
                                                                segmentToMerge.AddLast(node.Value);
                                                            s_openEdges.RemoveAt(edgeIdx);
                                                        }
                                                        /* Cannot join head with head or tail with tail, it will change the segment normal
                                                        else
                                                            for (LinkedListNode<Vector2> node = edgeSegments.First.Next; node != null; node = node.Next)
                                                                segmentToMerge.AddFirst(node.Value);*/
                                            }
                                                    else
                                                    {
                                                        segmentIdxToMerge = edgeIdx;
                                                        edgeSegments.AddFirst(s0);
                                                    }
                                                    ++linkedSegments;
                                                }                                                
                                            }
                                            if (linkedSegments == 0)
                                            {
                                                LinkedList<Vector2> newEdge = new LinkedList<Vector2>();
                                                newEdge.AddFirst(s0);
                                                newEdge.AddLast(s1);
                                                s_openEdges.Add(newEdge);
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }

            if (ParentTilemap.ColliderType == eColliderType._2D)
            {
                //+++ Process Edges
                //(NOTE: this was added to fix issues related with lighting, otherwise leave this commented)                
                {
                    // Remove vertex inside a line
                    RemoveRedundantVertices(s_openEdges);

                    // Split segments (NOTE: This is not working with polygon colliders)
                    /*/ commented unless necessary for performance reasons
                    if (ParentTilemap.Collider2DType == e2DColliderType.EdgeCollider2D)
                    {
                        openEdges = SplitSegments(openEdges);
                    }
                    //*/
                }
                //---

                s_openEdges.RemoveAll(edge => edge.Count < 2);
                bool isPolygon = ParentTilemap.Collider2DType == e2DColliderType.PolygonCollider2D;
                // A single polygon collider holds every outline, because an outline inside another has to cut a hole in it
                int colliderCount = isPolygon ? Mathf.Min(1, s_openEdges.Count) : s_openEdges.Count;
                for (int i = 0; i < colliderCount; ++i)
                {
                    bool reuseCollider = i < aColliders2D.Length;
                    Collider2D collider2D = reuseCollider ? (Collider2D)aColliders2D[i] : (Collider2D)gameObject.AddComponent(collider2DType);
                    collider2D.isTrigger = ParentTilemap.IsTrigger;
                    collider2D.sharedMaterial = ParentTilemap.PhysicMaterial2D;
                    if (isPolygon)
                    {
                        PolygonCollider2D polygon = (PolygonCollider2D)collider2D;
                        polygon.enabled = false; // so the shape is only rebuilt once
                        polygon.pathCount = s_openEdges.Count;
                        for (int j = 0; j < s_openEdges.Count; ++j)
                            polygon.SetPath(j, s_openEdges[j].ToArray());
                    }
                    else
                    {
                        ((EdgeCollider2D)collider2D).points = s_openEdges[i].ToArray();
                    }
                    collider2D.enabled = true;
                }

                //Destroy unused colliders
                for (int i = colliderCount; i < aColliders2D.Length; ++i)
                {
                    if (!s_isOnValidate)
                        DestroyImmediate(aColliders2D[i]);
                    else
                        ((Collider2D)aColliders2D[i]).enabled = false;
                }
            }

            return !isEmpty;
        }

        void RemoveRedundantVertices(List<LinkedList<Vector2>> edgeList)
        {
            for (int i = 0; i < edgeList.Count; ++i)
            {
                RemoveRedundantVertices(edgeList[i]);
            }
        }
        void RemoveRedundantVertices(LinkedList<Vector2> edgeVertices)
        {
            LinkedListNode<Vector2> iter = edgeVertices.First;
            while (iter != edgeVertices.Last)
            {
                float perpDot;
                //Special case for first node if this is a closed edge
                if (iter == edgeVertices.First)
                {
                    if (iter.Value == edgeVertices.Last.Value)
                    {
                        perpDot = PerpDot(iter.Value, edgeVertices.Last.Previous.Value, iter.Next.Value);
                        if (Mathf.Abs(perpDot) <= Vector2.kEpsilon)
                        {
                            edgeVertices.RemoveFirst();
                            edgeVertices.Last.Value = edgeVertices.First.Value;
                            iter = edgeVertices.First;
                        }
                        else
                        {
                            iter = iter.Next;
                        }
                    }
                    else
                    {
                        iter = iter.Next;
                    }
                }
                else
                {
                    perpDot = PerpDot(iter.Value, iter.Previous.Value, iter.Next.Value);
                    iter = iter.Next;
                    if (Mathf.Abs(perpDot) <= Vector2.kEpsilon)
                    {
                        edgeVertices.Remove(iter.Previous);
                    }
                }
            }
            //Remove the last vertex in polygon mode (it is redundant in this case)
            if (ParentTilemap.Collider2DType == e2DColliderType.PolygonCollider2D && edgeVertices.First.Value == edgeVertices.Last.Value)
                edgeVertices.RemoveLast();
        }

        List<LinkedList<Vector2>> SplitSegments(List<LinkedList<Vector2>> edges)
        {
            List<LinkedList<Vector2>> separatedSegmentList = new List<LinkedList<Vector2>>();
            for (int i = 0; i < edges.Count; ++i)
            {
                LinkedList<Vector2> edgeVertices = edges[i];
                LinkedListNode<Vector2> iter = edgeVertices.First;
                while (iter.Next != null)
                {
                    LinkedList<Vector2> segment = new LinkedList<Vector2>();
                    segment.AddFirst(iter.Value);
                    segment.AddLast(iter.Next.Value);
                    separatedSegmentList.Add(segment);
                    iter = iter.Next;
                }
            }
            return separatedSegmentList;
        }

        float PerpDot(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 v0 = a - p;
            Vector2 v1 = b - p;
            return PerpDot(v0, v1);
        }

        float PerpDot(Vector2 v0, Vector2 v1)
        {
            return v0.x * v1.y - v0.y * v1.x;
        }
    }
}
