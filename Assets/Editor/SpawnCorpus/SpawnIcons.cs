using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MegaBeast.Editor.SpawnCorpus
{
    /// <summary>Sprites for the monsters a spawn point can roll, read from the enemy prefabs' SpriteRenderers.</summary>
    public static class SpawnIcons
    {
        public struct Variant
        {
            public string name;
            public Sprite sprite;
        }

        private static readonly Dictionary<string, List<Variant>> _cache = new();

        public static void Clear()
        {
            _cache.Clear();
        }

        /// <summary>Every monster this spawn point can produce, in the order it rolls them.</summary>
        public static List<Variant> Variants(string spawnPrefabPath)
        {
            if (string.IsNullOrEmpty(spawnPrefabPath)) { return null; }

            if (_cache.TryGetValue(spawnPrefabPath, out var cached)) { return cached; }

            var result = new List<Variant>();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(spawnPrefabPath);

            if (prefab != null)
            {
                var point = prefab.GetComponentInChildren<MonsterSpawnPoint>(true);
                if (point != null && point.spawns != null)
                {
                    foreach (var info in point.spawns)
                    {
                        if (info == null || info.prefab == null) { continue; }
                        result.Add(new Variant { name = info.prefab.name, sprite = SpriteOf(info.prefab.gameObject) });
                    }
                }

                if (result.Count == 0)
                {
                    var fallback = SpriteOf(prefab);
                    if (fallback != null) { result.Add(new Variant { name = prefab.name, sprite = fallback }); }
                }
            }

            _cache[spawnPrefabPath] = result;
            return result;
        }

        private static Sprite SpriteOf(GameObject root)
        {
            if (root == null) { return null; }

            var renderers = root.GetComponentsInChildren<SpriteRenderer>(true);
            foreach (var renderer in renderers)
            {
                if (renderer.sprite != null) { return renderer.sprite; }
            }

            foreach (var renderer in renderers)
            {
                var sprite = FirstAnimationFrame(renderer.gameObject);
                if (sprite != null) { return sprite; }
            }

            return null;
        }

        private static Sprite FirstAnimationFrame(GameObject go)
        {
            var animator = go.GetComponentInParent<Animator>();
            if (animator == null || animator.runtimeAnimatorController == null) { return null; }

            foreach (var clip in animator.runtimeAnimatorController.animationClips)
            {
                if (clip == null) { continue; }

                foreach (var binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
                {
                    var keys = AnimationUtility.GetObjectReferenceCurve(clip, binding);
                    if (keys == null) { continue; }

                    foreach (var key in keys)
                    {
                        var sprite = key.value as Sprite;
                        if (sprite != null) { return sprite; }
                    }
                }
            }

            return null;
        }

        /// <summary>Draws a sprite fitted inside the rect, keeping its aspect.</summary>
        public static void Draw(Rect rect, Sprite sprite)
        {
            if (sprite == null || sprite.texture == null) { return; }

            var source = sprite.rect;
            if (source.width <= 0f || source.height <= 0f) { return; }

            var scale = Mathf.Min(rect.width / source.width, rect.height / source.height);
            var fitted = new Rect(0f, 0f, source.width * scale, source.height * scale)
            {
                center = rect.center,
            };

            var texture = sprite.texture;
            var coords = new Rect(
                source.x / texture.width,
                source.y / texture.height,
                source.width / texture.width,
                source.height / texture.height);

            GUI.DrawTextureWithTexCoords(fitted, texture, coords, true);
        }

        /// <summary>Draws up to <paramref name="max"/> of a spawn point's monsters side by side.</summary>
        public static void DrawRow(Rect rect, string spawnPrefabPath, int max = 4)
        {
            var variants = Variants(spawnPrefabPath);
            if (variants == null || variants.Count == 0) { return; }

            var shown = Mathf.Min(variants.Count, max);
            var width = rect.width / shown;

            for (var i = 0; i < shown; i++)
            {
                var slot = new Rect(rect.x + i * width, rect.y, width, rect.height);
                Draw(slot, variants[i].sprite);
            }

            if (variants.Count > shown)
            {
                var overflow = new Rect(rect.xMax - 16f, rect.yMax - 12f, 16f, 12f);
                GUI.Label(overflow, $"+{(variants.Count - shown)}", EditorStyles.miniLabel);
            }
        }

        public static string Tooltip(string spawnPrefabPath)
        {
            var variants = Variants(spawnPrefabPath);
            if (variants == null || variants.Count == 0) { return string.Empty; }
            return string.Join(", ", variants.Select(v => v.name).ToArray());
        }
    }
}
