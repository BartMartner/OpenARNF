using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MegaBeast.Editor.SpawnCorpus
{
    /// <summary>
    /// How far each face of a monster's collider sits from its pivot, read from the collider's serialised
    /// offset and size.
    /// </summary>
    public struct ColliderExtents
    {
        public float bottom;
        public float top;
        public float left;
        public float right;
        public bool valid;

        public float Width => right - left;
        public float Height => top - bottom;

        public static ColliderExtents Point => new() { valid = true };
    }

    /// <summary>Measures a spawn point against the geometry around it.</summary>
    public static class SpawnProbe
    {
        // Terrain layers: 0 Default, 14 DefaultOnly, 30 LightAndDefault.
        public const int TerrainMask = (1 << 0) | (1 << 14) | (1 << 30);

        /// <summary>Sample points across each face.</summary>
        private const int SamplesPerFace = 3;

        /// <summary>Spacing of the samples beyond a face.</summary>
        private const float DepthStep = 0.1f;

        private static readonly Dictionary<string, ColliderExtents> ExtentsCache = new();

        public static void ClearCache() => ExtentsCache.Clear();

        /// <summary>
        /// The union of the colliders of every monster the spawn point can produce, each shifted by that
        /// variant's spawn offset.
        /// </summary>
        public static ColliderExtents ExtentsFor(MonsterSpawnPoint point)
        {
            var union = new ColliderExtents();
            if (point?.spawns == null) { return union; }

            foreach (var info in point.spawns)
            {
                if (info?.prefab == null) { continue; }

                var path = AssetDatabase.GetAssetPath(info.prefab);
                if (string.IsNullOrEmpty(path)) { continue; }

                var e = ExtentsOf(path);
                if (!e.valid) { continue; }

                var bottom = e.bottom + info.offset.y;
                var top = e.top + info.offset.y;
                var left = e.left + info.offset.x;
                var right = e.right + info.offset.x;

                if (!union.valid)
                {
                    union = new ColliderExtents { bottom = bottom, top = top, left = left, right = right, valid = true };
                    continue;
                }

                union.bottom = Mathf.Min(union.bottom, bottom);
                union.top = Mathf.Max(union.top, top);
                union.left = Mathf.Min(union.left, left);
                union.right = Mathf.Max(union.right, right);
            }

            return union;
        }

        public static ColliderExtents ExtentsOf(string enemyPath)
        {
            if (ExtentsCache.TryGetValue(enemyPath, out var cached)) { return cached; }

            var result = new ColliderExtents();
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(enemyPath);
            if (go != null)
            {
                foreach (var collider in Bodies(go))
                {
                    if (!LocalBox(collider, out var min, out var max)) { continue; }

                    for (var t = collider.transform; t != null && t != go.transform; t = t.parent)
                    {
                        min = Vector2.Scale(min, t.localScale) + (Vector2)t.localPosition;
                        max = Vector2.Scale(max, t.localScale) + (Vector2)t.localPosition;
                    }

                    if (!result.valid)
                    {
                        result = new ColliderExtents { bottom = min.y, top = max.y, left = min.x, right = max.x, valid = true };
                        continue;
                    }

                    result.bottom = Mathf.Min(result.bottom, min.y);
                    result.top = Mathf.Max(result.top, max.y);
                    result.left = Mathf.Min(result.left, min.x);
                    result.right = Mathf.Max(result.right, max.x);
                }
            }

            ExtentsCache[enemyPath] = result;
            return result;
        }

        /// <summary>
        /// The colliders that stand for the monster's body, best first: the collider its BoundsCheck names, then
        /// its non-trigger colliders, then any collider.
        /// </summary>
        private static IEnumerable<Collider2D> Bodies(GameObject go)
        {
            var linked = new List<Collider2D>();
            foreach (var check in go.GetComponentsInChildren<BoundsCheck>(true))
            {
                var collider = check.collider2D != null ? check.collider2D : check.GetComponent<Collider2D>();
                if (collider != null && !linked.Contains(collider)) { linked.Add(collider); }
            }

            if (linked.Count > 0) { return linked; }

            var solid = new List<Collider2D>();
            foreach (var collider in go.GetComponentsInChildren<Collider2D>(true))
            {
                if (!collider.isTrigger) { solid.Add(collider); }
            }

            if (solid.Count > 0) { return solid; }

            return go.GetComponentsInChildren<Collider2D>(true);
        }

        private static bool LocalBox(Collider2D collider, out Vector2 min, out Vector2 max)
        {
            switch (collider)
            {
                case BoxCollider2D box:
                    min = box.offset - box.size * 0.5f;
                    max = box.offset + box.size * 0.5f;
                    return true;
                case CircleCollider2D circle:
                    min = circle.offset - Vector2.one * circle.radius;
                    max = circle.offset + Vector2.one * circle.radius;
                    return true;
                case CapsuleCollider2D capsule:
                    min = capsule.offset - capsule.size * 0.5f;
                    max = capsule.offset + capsule.size * 0.5f;
                    return true;
                case PolygonCollider2D polygon:
                    var b = polygon.points;
                    if (b == null || b.Length == 0) { min = max = Vector2.zero; return false; }
                    min = max = b[0] + polygon.offset;
                    foreach (var pt in b)
                    {
                        var v = pt + polygon.offset;
                        min = Vector2.Min(min, v);
                        max = Vector2.Max(max, v);
                    }
                    return true;
                default:
                    min = max = Vector2.zero;
                    return false;
            }
        }

        /// <summary>The world-space axis-aligned box of a collider under the given rotation.</summary>
        public static ColliderExtents Rotate(ColliderExtents extents, Quaternion rotation)
        {
            if (!extents.valid) { return extents; }

            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);

            foreach (var corner in new[]
                     {
                         new Vector2(extents.left, extents.bottom), new Vector2(extents.right, extents.bottom),
                         new Vector2(extents.left, extents.top), new Vector2(extents.right, extents.top),
                     })
            {
                var world = (Vector2)(rotation * new Vector3(corner.x, corner.y, 0f));
                min = Vector2.Min(min, world);
                max = Vector2.Max(max, world);
            }

            return new ColliderExtents { left = min.x, right = max.x, bottom = min.y, top = max.y, valid = true };
        }

        /// <summary>
        /// Distance from each collider face to the nearest geometry under the placement's rotation. Expects
        /// queriesHitTriggers off.
        /// </summary>
        public static SurfaceGaps MeasureGaps(Vector2 pivot, ColliderExtents extents, Quaternion rotation,
            float reach = SpawnPlacement.k_ProbeReach)
        {
            extents = Rotate(extents, rotation);
            if (!extents.valid) { extents = ColliderExtents.Point; }

            var gaps = new SurfaceGaps
            {
                overlapping = Physics2D.OverlapPoint(pivot, TerrainMask) != null,

                down = FaceGap(pivot, extents, Vector2.down, reach),
                up = FaceGap(pivot, extents, Vector2.up, reach),
                left = FaceGap(pivot, extents, Vector2.left, reach),
                right = FaceGap(pivot, extents, Vector2.right, reach),
            };

            return gaps;
        }

        public static SurfaceContact Contact(Vector2 pivot, ColliderExtents extents, Quaternion rotation, float surfaceGap = 0f) =>
            SpawnPlacement.FromGaps(MeasureGaps(pivot, extents, rotation), SpawnPlacement.k_SurfaceTolerance, surfaceGap);

        /// <summary>
        /// Distance beyond a collider face at which solid geometry first appears, in probe steps, so a face flush
        /// with or sunk into a surface reads as the first step. <see cref="SurfaceGaps.NotFound"/> when nothing is
        /// within reach. Sampled with point tests.
        /// </summary>
        private static float FaceGap(Vector2 pivot, ColliderExtents e, Vector2 direction, float reach)
        {
            var toFace = direction == Vector2.down ? -e.bottom
                : direction == Vector2.up ? e.top
                : direction == Vector2.left ? -e.left
                : e.right;

            var span = direction == Vector2.down || direction == Vector2.up ? e.Width : e.Height;
            var inset = Mathf.Min(0.1f, Mathf.Max(span, 0.01f) * 0.25f);

            for (var depth = DepthStep; depth <= reach + 0.001f; depth += DepthStep)
            {
                for (var i = 0; i < SamplesPerFace; i++)
                {
                    var t = SamplesPerFace == 1 ? 0.5f : i / (float)(SamplesPerFace - 1);
                    var lateral = direction == Vector2.down || direction == Vector2.up
                        ? new Vector2(Mathf.Lerp(pivot.x + e.left + inset, pivot.x + e.right - inset, t), pivot.y)
                        : new Vector2(pivot.x, Mathf.Lerp(pivot.y + e.bottom + inset, pivot.y + e.top - inset, t));

                    var probe = lateral + direction * (toFace + depth);
                    if (Physics2D.OverlapPoint(probe, TerrainMask) != null) { return depth; }
                }
            }

            return SurfaceGaps.NotFound;
        }
    }
}
