using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MegaBeast.Editor.SpawnCorpus
{
    [CustomEditor(typeof(SpawnPlacementRules))]
    public class SpawnPlacementRulesEditor : UnityEditor.Editor
    {
        private string _search = string.Empty;
        private bool _onlyOverridden;
        private Vector2 _scroll;

        public override void OnInspectorGUI()
        {
            var rules = (SpawnPlacementRules)target;
            var digest = DigestCache.Current;

            if (digest == null)
            {
                EditorGUILayout.HelpBox(DigestCache.MissingMessage, MessageType.Warning);
            }

            EditorGUILayout.HelpBox(
                "Auto means \"follow the corpus\", so untouched entries keep tracking the shipped rooms as " +
                "they change. Set a value only where the measurement is wrong or where new content has not " +
                "been placed enough times to speak for itself.",
                MessageType.None);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Sync From Digest")) { SpawnPlacementRulesTools.Sync(rules); }
                if (GUILayout.Button("Reload Digest"))
                {
                    DigestCache.Reload();
                    SpawnRules.Reload();
                    SpawnIcons.Clear();
                }
            }

            _search = EditorGUILayout.TextField("Search", _search);
            _onlyOverridden = EditorGUILayout.ToggleLeft("Only show entries I have changed", _onlyOverridden);

            serializedObject.Update();

            Undo.RecordObject(rules, "Edit Placement Rules");

            EditorGUI.BeginChangeCheck();

            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            DrawEnemyRules(digest);
            EditorGUILayout.Space();
            DrawSpawnRules(rules, digest);

            EditorGUILayout.EndScrollView();
            serializedObject.ApplyModifiedProperties();

            if (EditorGUI.EndChangeCheck())
            {
                EditorUtility.SetDirty(rules);
                SpawnRules.Reload();
            }
        }

        private bool Hidden(string key, bool overridden)
        {
            if (_onlyOverridden && !overridden) { return true; }
            return !string.IsNullOrEmpty(_search) &&
                   (key == null || key.IndexOf(_search, StringComparison.OrdinalIgnoreCase) < 0);
        }

        private void DrawEnemyRules(Digest digest)
        {
            EditorGUILayout.LabelField("Enemies - does terrain stop it?", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "Edits the enemy's MonsterDefinition, which fixes every spawn point that can roll it.", EditorStyles.miniLabel);

            var measured = MeasuredEnemyBehaviours(digest);

            foreach (var definition in MonsterDefinitions.All())
            {
                var key = definition.prefab.name;
                var overridden = definition.terrainBehaviour != TerrainBehaviourOverride.Auto || definition.surfaceGap > 0f;
                if (Hidden(key, overridden)) { continue; }

                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    if (GUILayout.Button(new GUIContent(key, definition.placementNotes),
                            overridden ? EditorStyles.boldLabel : EditorStyles.label, GUILayout.Width(170)))
                    {
                        EditorGUIUtility.PingObject(definition);
                    }

                    EditorGUI.BeginChangeCheck();
                    var behaviour = (TerrainBehaviourOverride)EditorGUILayout.EnumPopup(
                        definition.terrainBehaviour, GUILayout.Width(110));

                    EditorGUILayout.LabelField(new GUIContent("gap", "How far its collider deliberately stops short of " +
                        "the surface it sits on. 0 for nearly everything."), GUILayout.Width(26));
                    var gap = Mathf.Max(0f, EditorGUILayout.FloatField(definition.surfaceGap, GUILayout.Width(40)));

                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(definition, "Edit Monster Definition");
                        definition.terrainBehaviour = behaviour;
                        definition.surfaceGap = gap;
                        EditorUtility.SetDirty(definition);
                    }

                    EditorGUILayout.LabelField(
                        measured.TryGetValue(key, out var detected) ? $"detected: {detected}" : "not in corpus",
                        EditorStyles.miniLabel);
                }
            }
        }

        private void DrawSpawnRules(SpawnPlacementRules rules, Digest digest)
        {
            EditorGUILayout.LabelField("Spawn points - where may it go?", EditorStyles.boldLabel);

            foreach (var rule in rules.spawnRules)
            {
                var overridden = rule.overrideSurfaces || rule.overrideEnvironments ||
                                 rule.insideSolid != InSolidPolicy.Auto;
                if (Hidden(rule.Key, overridden)) { continue; }

                var entry = SpawnCatalog.Find(rule.Key);

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        var icon = GUILayoutUtility.GetRect(24f, 24f, GUILayout.Width(24f), GUILayout.Height(24f));
                        if (entry != null)
                        {
                            SpawnIcons.DrawRow(icon, entry.path, 1);
                            GUI.Label(icon, new GUIContent(string.Empty, SpawnIcons.Tooltip(entry.path)));
                        }

                        EditorGUILayout.LabelField(new GUIContent(rule.Key, rule.notes),
                            overridden ? EditorStyles.boldLabel : EditorStyles.label, GUILayout.Width(150));

                        var wasOverridingSurfaces = rule.overrideSurfaces;
                        rule.overrideSurfaces = EditorGUILayout.ToggleLeft(
                            new GUIContent("set", "State the surfaces yourself instead of taking them from the corpus."),
                            rule.overrideSurfaces, GUILayout.Width(40));

                        if (rule.overrideSurfaces && !wasOverridingSurfaces)
                        {
                            rule.allowedSurfaces = SpawnRules.AllowedSurfacesOf(entry);
                        }

                        using (new EditorGUI.DisabledScope(!rule.overrideSurfaces))
                        {
                            var shown = rule.overrideSurfaces
                                ? rule.allowedSurfaces
                                : SpawnRules.AllowedSurfacesOf(entry);

                            var edited = (SurfaceAffinity)EditorGUILayout.EnumFlagsField(shown, GUILayout.Width(110));
                            if (rule.overrideSurfaces) { rule.allowedSurfaces = edited; }
                        }

                        rule.insideSolid = (InSolidPolicy)EditorGUILayout.EnumPopup(
                            rule.insideSolid, GUILayout.Width(80));
                    }

                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Space(178);
                        var wasOverridingEnvironments = rule.overrideEnvironments;
                        rule.overrideEnvironments = EditorGUILayout.ToggleLeft(
                            new GUIContent("env",
                                "Tick this before editing the list beside it. Until it is ticked the list " +
                                "only reports what the corpus measured and nothing you set there is used."),
                            rule.overrideEnvironments, GUILayout.Width(40));

                        if (rule.overrideEnvironments && !wasOverridingEnvironments)
                        {
                            rule.allowedEnvironments = SpawnRules.AllowedEnvironmentsOf(entry);
                        }

                        using (new EditorGUI.DisabledScope(!rule.overrideEnvironments))
                        {
                            var shown = rule.overrideEnvironments
                                ? rule.allowedEnvironments
                                : SpawnRules.AllowedEnvironmentsOf(entry);

                            var edited = (EnvironmentMask)EditorGUILayout.EnumFlagsField(shown, GUILayout.Width(200));
                            if (rule.overrideEnvironments) { rule.allowedEnvironments = edited; }
                        }
                    }

                    EditorGUILayout.LabelField(
                        entry == null
                            ? "    not in corpus - Auto cannot resolve, so set these explicitly"
                            : $"    corpus: {SpawnPlacement.Describe(entry.allowedSurfaces)} covering {Mathf.RoundToInt(entry.surfaceCoverage * 100f)}% of {entry.uses} placements, terrain {SpawnRules.TerrainBehaviourOf(entry)}  ->  effective {(SpawnRules.RequiresSurface(entry) ? SpawnPlacement.Describe(SpawnRules.AllowedSurfacesOf(entry)) : "anywhere")}{(SpawnRules.AllowsInsideSolid(entry) ? ", may sit in solid" : ", must not sit in solid")}",
                        EditorStyles.miniLabel);
                }
            }
        }

        private static Dictionary<string, string> MeasuredEnemyBehaviours(Digest digest)
        {
            var result = new Dictionary<string, string>();
            if (digest == null) { return result; }

            foreach (var prefab in digest.prefabs)
            {
                if (prefab.variantBehaviours == null) { continue; }
                foreach (var pair in prefab.variantBehaviours) { result[pair.Key] = pair.Value; }
            }

            return result;
        }
    }

    public static class SpawnPlacementRulesTools
    {
        [MenuItem("MegaBeast/Monster Placement/Placement Rules Asset")]
        public static void OpenOrCreate()
        {
            var asset = SpawnRules.Asset;
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<SpawnPlacementRules>();
                Directory.CreateDirectory(Path.GetDirectoryName(SpawnRules.DefaultAssetPath) ?? throw new InvalidOperationException());
                AssetDatabase.CreateAsset(asset, SpawnRules.DefaultAssetPath);
                AssetDatabase.SaveAssets();
                SpawnRules.Reload();
                Sync(asset);
            }

            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
        }

        /// <summary>Adds an Auto entry for every catalog prefab that has none. Existing entries are left alone.</summary>
        public static void Sync(SpawnPlacementRules rules)
        {
            var catalog = SpawnCatalog.All();
            if (catalog.Count == 0)
            {
                Debug.LogError($"Spawn corpus: {DigestCache.MissingMessage}");
                return;
            }

            Undo.RecordObject(rules, "Sync Placement Rules");

            var addedSpawns = 0;
            foreach (var prefab in catalog.OrderByDescending(p => p.uses))
            {
                if (rules.FindSpawnRule(prefab.name) != null) { continue; }

                rules.spawnRules.Add(new SpawnPrefabRule
                {
                    spawnPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefab.path),
                    spawnPrefabName = prefab.name,
                });

                addedSpawns++;
            }

            EditorUtility.SetDirty(rules);
            AssetDatabase.SaveAssets();
            SpawnRules.Reload();

            Debug.Log(
                $"Spawn corpus: rules synced, added {addedSpawns} spawn entries (existing entries untouched).");
        }
    }
}
