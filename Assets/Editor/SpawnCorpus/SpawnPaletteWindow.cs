using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MegaBeast.Editor.SpawnCorpus
{
    /// <summary>
    /// Lists spawn prefabs filtered by environment, surface and phase, ordered by how often the environment
    /// uses them, and places the chosen one in the open room.
    /// </summary>
    public class SpawnPaletteWindow : EditorWindow
    {
        private const string k_AnyEnvironment = "(any)";

        private Vector2 _scroll;
        private string _search = string.Empty;
        private string _environment = k_AnyEnvironment;
        private int _typeFilter;
        private int _phaseFilter;
        private string[] _environments;

        // A prefab matches a tab when the tab's surface is among those it allows. "Any" filters nothing;
        // "Anywhere" lists prefabs tied to no surface.
        private static readonly string[] k_TypeNames = { "Any", "Floor", "Ceiling", "Wall", "Background", "Anywhere" };

        private static readonly SurfaceAffinity[] k_TypeValues =
        {
            SurfaceAffinity.None, SurfaceAffinity.Floor, SurfaceAffinity.Ceiling,
            SurfaceAffinity.Wall, SurfaceAffinity.Background, SurfaceAffinity.None,
        };

        private static readonly string[] k_PhaseNames = { "Any", "Early", "Late" };

        private static readonly CorruptionPhase[] k_PhaseValues =
        {
            CorruptionPhase.None, CorruptionPhase.Early, CorruptionPhase.Late,
        };

        [MenuItem("MegaBeast/Monster Placement/Spawn Palette")]
        public static void Open()
        {
            GetWindow<SpawnPaletteWindow>("Spawn Palette").minSize = new Vector2(360, 300);
        }

        private void OnEnable()
        {
            _environment = SpawnSceneContext.CurrentEnvironment() ?? k_AnyEnvironment;
            RebuildEnvironmentList();
        }

        private void OnFocus()
        {
            RebuildEnvironmentList();
            Repaint();
        }

        private void RebuildEnvironmentList()
        {
            var names = new List<string> { k_AnyEnvironment };
            names.AddRange(SpawnCatalog.All()
                .SelectMany(p => p.environments.Keys)
                .Distinct()
                .OrderBy(n => n));

            _environments = names.ToArray();
            if (!names.Contains(_environment)) { _environment = k_AnyEnvironment; }
        }

        private void OnGUI()
        {
            var digest = DigestCache.Current;
            if (digest == null)
            {
                EditorGUILayout.HelpBox(DigestCache.MissingMessage, MessageType.Info);
                if (GUILayout.Button("Reload")) { ReloadAll(); }
                return;
            }

            DrawToolbar();
            DrawList();
            DrawFooter();
        }

        private void ReloadAll()
        {
            DigestCache.Reload();      // also clears the catalog
            SpawnRules.Reload();
            SpawnIcons.Clear();
            RebuildEnvironmentList();
        }

        private void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var index = Mathf.Max(0, System.Array.IndexOf(_environments, _environment));
                var picked = EditorGUILayout.Popup(index, _environments, EditorStyles.toolbarPopup, GUILayout.Width(130));
                _environment = _environments[picked];

                var sceneEnvironment = SpawnSceneContext.CurrentEnvironment();
                if (sceneEnvironment != null && sceneEnvironment != _environment)
                {
                    var jump = new GUIContent($"Room is {sceneEnvironment}",
                        $"The room open in the editor is {sceneEnvironment}, but the list is filtered to {_environment}. Click to match the room.");

                    if (GUILayout.Button(jump, EditorStyles.toolbarButton, GUILayout.Width(130)))
                    {
                        _environment = sceneEnvironment;
                    }
                }

                GUILayout.FlexibleSpace();

                if (GUILayout.Button("Reload", EditorStyles.toolbarButton, GUILayout.Width(55))) { ReloadAll(); }
            }

            _typeFilter = GUILayout.Toolbar(_typeFilter, k_TypeNames);

            if (EnvironmentUsesCorruption())
            {
                _phaseFilter = GUILayout.Toolbar(_phaseFilter, k_PhaseNames);
            }
            else
            {
                _phaseFilter = 0;
            }

            _search = EditorGUILayout.TextField("Search", _search);
        }

        private bool EnvironmentUsesCorruption()
        {
            if (_environment == k_AnyEnvironment) { return false; }

            var digest = DigestCache.Current;
            return digest != null && digest.UsesCorruption(_environment);
        }

        private IEnumerable<DigestPrefab> Filtered()
        {
            var results = SpawnCatalog.All().AsEnumerable();

            if (_environment != k_AnyEnvironment)
            {
                var mask = Environments.ToMask(_environment);
                results = results.Where(p => SpawnRules.OfferedInEnvironment(p, mask));
            }

            if (_typeFilter > 0)
            {
                var wanted = k_TypeValues[_typeFilter];
                results = results.Where(p => SpawnRules.OfferedOnSurface(p, wanted));
            }

            if (_phaseFilter > 0)
            {
                results = results.Where(p => SpawnRules.OfferedInPhase(p, k_PhaseValues[_phaseFilter]));
            }

            if (!string.IsNullOrEmpty(_search))
            {
                results = results.Where(p => p.name.IndexOf(_search, System.StringComparison.OrdinalIgnoreCase) >= 0);
            }

            return _environment == k_AnyEnvironment
                ? results.OrderByDescending(p => p.uses)
                : results.OrderByDescending(p => p.UsesIn(_environment)).ThenByDescending(p => p.uses);
        }

        private void DrawList()
        {
            var matches = Filtered().ToList();
            EditorGUILayout.LabelField($"{matches.Count} spawn prefabs", EditorStyles.miniLabel);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var prefab in matches) { DrawEntry(prefab); }
            EditorGUILayout.EndScrollView();
        }

        private void DrawEntry(DigestPrefab prefab)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            using (new EditorGUILayout.HorizontalScope())
            {
                var icons = GUILayoutUtility.GetRect(112f, 36f, GUILayout.Width(112f), GUILayout.Height(36f));
                SpawnIcons.DrawRow(icons, prefab.path);
                GUI.Label(icons, new GUIContent(string.Empty, SpawnIcons.Tooltip(prefab.path)));

                using (new EditorGUILayout.VerticalScope())
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField(prefab.name, EditorStyles.boldLabel);
                        GUILayout.FlexibleSpace();

                        var uses = _environment == k_AnyEnvironment ? prefab.uses : prefab.UsesIn(_environment);
                        EditorGUILayout.LabelField(SpawnCatalog.IsUnplaced(prefab) ? "new" : $"{uses}x",
                            EditorStyles.miniLabel, GUILayout.Width(45));
                    }

                    var environments = prefab.environments
                        .OrderByDescending(kv => kv.Value)
                        .Take(4)
                        .Select(kv => $"{kv.Key} {kv.Value}");

                    EditorGUILayout.LabelField(
                        (SpawnRules.RequiresSurface(prefab)
                            ? SpawnPlacement.Describe(SpawnRules.AllowedSurfacesOf(prefab))
                            : "anywhere") +
                        (SpawnCatalog.IsUnplaced(prefab)
                            ? "  ·  never placed - set its rules to have it checked"
                            : $"  ·  {prefab.roomsUsedIn} rooms  ·  {string.Join(", ", environments.ToArray())}"),
                        EditorStyles.miniLabel);

                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("Place", GUILayout.Width(60))) { Place(prefab); }
                        if (GUILayout.Button("Ping", GUILayout.Width(50)))
                        {
                            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefab.path);
                            if (asset) { EditorGUIUtility.PingObject(asset); }
                        }

                        GUILayout.FlexibleSpace();
                        EditorGUILayout.LabelField(
                            $"p={prefab.medianEffectiveProbability:0.##} via {prefab.commonContainer}",
                            EditorStyles.miniLabel, GUILayout.Width(160));
                    }
                }
            }
        }

        private void DrawFooter()
        {
            EditorGUILayout.HelpBox(
                "Place drops the prefab at the scene view centre, snapped to the half-unit grid, then pulls it " +
                "onto the nearest surface its rules allow. Parents under the selection when that is a " +
                "SpawnOneChild or SpawnChance container, extending its weight list.",
                MessageType.None);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Snap Selected To Surface")) { SnapSelection(); }
            }
        }

        private void Place(DigestPrefab entry)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(entry.path);
            if (asset == null)
            {
                Debug.LogError($"Spawn palette: prefab missing at {entry.path}");
                return;
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            Undo.RegisterCreatedObjectUndo(instance, $"Place {entry.name}");

            var parent = SpawnSceneContext.ChooseParent();
            if (parent != null)
            {
                Undo.SetTransformParent(instance.transform, parent, $"Place {entry.name}");
                SpawnSceneContext.ExtendContainerWeights(parent);
            }

            instance.transform.position = SpawnSnapping.SnapToGrid(SpawnSceneContext.SceneViewFocus());
            SpawnSnapping.SnapToSurface(instance.transform, SpawnRules.AllowedSurfacesOf(entry));

            Selection.activeGameObject = instance;
            EditorGUIUtility.PingObject(instance);
        }

        private void SnapSelection()
        {
            var digest = DigestCache.Current;
            if (digest == null) { return; }

            foreach (var transform in Selection.transforms)
            {
                var spawn = transform.GetComponentInParent<MonsterSpawnPoint>();
                if (spawn == null) { continue; }

                var root = PrefabUtility.GetNearestPrefabInstanceRoot(spawn.gameObject);
                var path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root ? root : spawn.gameObject);
                var entry = digest.Find(System.IO.Path.GetFileNameWithoutExtension(path));
                if (entry == null) { continue; }

                Undo.RecordObject(transform, "Snap Spawn To Surface");
                SpawnSnapping.SnapToSurface(transform, SpawnRules.AllowedSurfacesOf(entry));
            }
        }
    }

    public static class SpawnSnapping
    {
        public const int k_TerrainMask = SpawnProbe.TerrainMask;

        public static Vector3 SnapToGrid(Vector3 position)
        {
            return new Vector3(Mathf.Round(position.x * 2f) / 2f, Mathf.Round(position.y * 2f) / 2f, 0f);
        }

        /// <summary>
        /// Moves a spawn so its collider face rests on the nearest surface its rules allow, at its enemy's surface
        /// gap, and turns it to match: the Y flip for a wall's side, or the bottom-to-surface Z rotation for a
        /// sticky walker. Returns false, leaving the transform untouched, when nothing suitable is within reach.
        /// </summary>
        public static bool SnapToSurface(Transform transform, SurfaceAffinity allowed, float maxDistance = 8f)
        {
            if (allowed == SurfaceAffinity.None || allowed == SurfaceAffinity.Background) { return false; }

            var previousTriggers = Physics2D.queriesHitTriggers;
            var previousStart = Physics2D.queriesStartInColliders;
            Physics2D.queriesHitTriggers = false;
            Physics2D.queriesStartInColliders = false;

            try
            {
                var position = transform.position;
                var best = default(RaycastHit2D);
                var bestSurface = SurfaceAffinity.None;
                var bestWallOnLeft = false;

                if ((allowed & SurfaceAffinity.Floor) != 0)
                {
                    Consider(Physics2D.Raycast(position, Vector2.down, maxDistance, k_TerrainMask),
                        SurfaceAffinity.Floor, false, ref best, ref bestSurface, ref bestWallOnLeft);
                }

                if ((allowed & SurfaceAffinity.Ceiling) != 0)
                {
                    Consider(Physics2D.Raycast(position, Vector2.up, maxDistance, k_TerrainMask),
                        SurfaceAffinity.Ceiling, false, ref best, ref bestSurface, ref bestWallOnLeft);
                }

                if ((allowed & SurfaceAffinity.Wall) != 0)
                {
                    Consider(Physics2D.Raycast(position, Vector2.left, maxDistance, k_TerrainMask),
                        SurfaceAffinity.Wall, true, ref best, ref bestSurface, ref bestWallOnLeft);
                    Consider(Physics2D.Raycast(position, Vector2.right, maxDistance, k_TerrainMask),
                        SurfaceAffinity.Wall, false, ref best, ref bestSurface, ref bestWallOnLeft);
                }

                if (bestSurface == SurfaceAffinity.None) { return false; }

                var spawn = transform.GetComponent<MonsterSpawnPoint>();
                if (SpawnPlacement.AnchorsByBottom(spawn))
                {
                    var surface = bestSurface == SurfaceAffinity.Floor ? SurfaceContact.Floor
                        : bestSurface == SurfaceAffinity.Ceiling ? SurfaceContact.Ceiling
                        : bestWallOnLeft ? SurfaceContact.WallLeft : SurfaceContact.WallRight;
                    var euler = transform.eulerAngles;
                    var z = SpawnPlacement.AnchorRotationZ(euler, surface);
                    if (z.HasValue) { transform.eulerAngles = new Vector3(euler.x, euler.y, z.Value); }
                }
                else if (bestSurface == SurfaceAffinity.Wall)
                {
                    var euler = transform.eulerAngles;
                    transform.eulerAngles = new Vector3(euler.x, SpawnPlacement.WallRotationY(bestWallOnLeft), euler.z);
                }

                var face = spawn ? SpawnProbe.Rotate(SpawnProbe.ExtentsFor(spawn), transform.rotation) : default;
                if (!face.valid) { face = ColliderExtents.Point; }

                var gap = SpawnRules.SurfaceGapOf(spawn);

                transform.position = bestSurface == SurfaceAffinity.Floor ? new Vector3(position.x, best.point.y - face.bottom + gap, position.z)
                    : bestSurface == SurfaceAffinity.Ceiling ? new Vector3(position.x, best.point.y - face.top - gap, position.z)
                    : bestWallOnLeft ? new Vector3(best.point.x - face.left + gap, position.y, position.z)
                    : new Vector3(best.point.x - face.right - gap, position.y, position.z);

                return true;
            }
            finally
            {
                Physics2D.queriesHitTriggers = previousTriggers;
                Physics2D.queriesStartInColliders = previousStart;
            }
        }

        private static void Consider(RaycastHit2D hit, SurfaceAffinity surface, bool wallOnLeft,
            ref RaycastHit2D best, ref SurfaceAffinity bestSurface, ref bool bestWallOnLeft)
        {
            if (!hit.collider) { return; }
            if (bestSurface != SurfaceAffinity.None && hit.distance >= best.distance) { return; }

            best = hit;
            bestSurface = surface;
            bestWallOnLeft = wallOnLeft;
        }
    }

    public static class SpawnSceneContext
    {
        /// <summary>
        /// Visits every spawn point in geometry it can be judged in.
        ///
        /// With setGeometry, a spawn on a toggle's "exit absent" branch is visited with that toggle inverted.
        /// Expects the room in its all-exits configuration and leaves it there.
        ///
        /// Without it, the scene is not changed, and a spawn on a switched-off toggle branch goes to skipped
        /// instead of visit.
        /// </summary>
        public static void ForEachSpawn(Room room, ExitObjectToggle[] toggles, bool setGeometry,
            System.Action<MonsterSpawnPoint> visit, System.Action<MonsterSpawnPoint, ExitObjectToggle> skipped = null)
        {
            var deferred = new Dictionary<ExitObjectToggle, List<MonsterSpawnPoint>>();

            foreach (var spawn in room.GetComponentsInChildren<MonsterSpawnPoint>(true))
            {
                if (!setGeometry)
                {
                    var off = SwitchedOffBranch(spawn, toggles);
                    if (off == null) { visit(spawn); }
                    else { skipped?.Invoke(spawn, off); }
                    continue;
                }

                var owner = NotMatchOwner(spawn, toggles);
                if (owner == null) { visit(spawn); continue; }

                if (!deferred.TryGetValue(owner, out var pending)) { deferred[owner] = pending = new List<MonsterSpawnPoint>(); }
                pending.Add(spawn);
            }

            if (deferred.Count == 0) { return; }

            try
            {
                foreach (var pair in deferred)
                {
                    SpawnCorpusExporter.ApplyToggles(room, pair.Key);
                    Physics2D.SyncTransforms();
                    foreach (var spawn in pair.Value) { visit(spawn); }
                }
            }
            finally
            {
                SpawnCorpusExporter.ApplyToggles(room, null);
                Physics2D.SyncTransforms();
            }
        }

        /// <summary>The first toggle whose "exit absent" branch holds the spawn.</summary>
        public static ExitObjectToggle NotMatchOwner(MonsterSpawnPoint spawn, ExitObjectToggle[] toggles)
        {
            foreach (var toggle in toggles)
            {
                if (toggle.exitNotMatch && spawn.transform.IsChildOf(toggle.exitNotMatch.transform)) { return toggle; }
            }

            return null;
        }

        /// <summary>A toggle whose branch holding the spawn is switched off in the scene as it stands, if any.</summary>
        public static ExitObjectToggle SwitchedOffBranch(MonsterSpawnPoint spawn, ExitObjectToggle[] toggles)
        {
            foreach (var toggle in toggles)
            {
                if (toggle.exitNotMatch && !toggle.exitNotMatch.activeSelf && spawn.transform.IsChildOf(toggle.exitNotMatch.transform)) { return toggle; }
                if (toggle.exitMatch && !toggle.exitMatch.activeSelf && spawn.transform.IsChildOf(toggle.exitMatch.transform)) { return toggle; }
            }

            return null;
        }

        public static Room CurrentRoom()
        {
            var rooms = Object.FindObjectsByType<Room>(FindObjectsInactive.Include);
            return rooms.Length > 0 ? rooms[0] : null;
        }

        public static string CurrentEnvironment()
        {
            var room = CurrentRoom();
            return room ? room.roomInfo.environmentType.ToString() : null;
        }

        public static Vector3 SceneViewFocus()
        {
            var view = SceneView.lastActiveSceneView;
            return view != null ? view.pivot : Vector3.zero;
        }

        /// <summary>The selected transform when it is a spawn container or inside a room, otherwise the open room.</summary>
        public static Transform ChooseParent()
        {
            var selected = Selection.activeTransform;
            if (selected != null &&
                (selected.GetComponent<SpawnOneChild>() || selected.GetComponent<SpawnChance>()))
            {
                return selected;
            }

            if (selected != null && selected.GetComponentInParent<Room>()) { return selected; }

            var room = CurrentRoom();
            return room ? room.transform : null;
        }

        /// <summary>
        /// The chance this spawn point produces a monster, folding in every SpawnChance and SpawnOneChild above
        /// it. Exit toggles are not included.
        /// </summary>
        public static float EffectiveProbability(MonsterSpawnPoint spawn, Room room)
        {
            return EffectiveProbability(spawn, room ? room.transform : null);
        }

        /// <summary>
        /// The chance the spawn produces a monster, counting only the containers below stop. Stopping at a
        /// SpawnOneChild branch gives the chance given that branch was the one rolled.
        /// </summary>
        public static float EffectiveProbability(MonsterSpawnPoint spawn, Transform stop)
        {
            var probability = 1f - spawn.spawnNothingChance;

            for (var t = spawn.transform.parent; t != null && t != stop; t = t.parent)
            {
                var chance = t.GetComponent<SpawnChance>();
                if (chance) { probability *= chance.spawnChance; }

                var oneChild = t.GetComponent<SpawnOneChild>();
                if (oneChild == null) { continue; }

                var branch = spawn.transform;
                while (branch.parent != null && branch.parent != t) { branch = branch.parent; }
                if (branch.parent != t) { continue; }

                var weight = 1f;
                float sum = Mathf.Max(t.childCount, 1);
                if (oneChild.weights != null && oneChild.weights.Count == t.childCount)
                {
                    sum = Mathf.Max(oneChild.weights.Sum(), float.Epsilon);
                    weight = oneChild.weights[branch.GetSiblingIndex()];
                }

                probability *= (1f - oneChild.spawnNothingChance) * (weight / sum);
            }

            return probability;
        }

        /// <summary>Adds a weight for a new branch to the parent's SpawnOneChild, if it has one.</summary>
        public static void ExtendContainerWeights(Transform parent)
        {
            var oneChild = parent.GetComponent<SpawnOneChild>();
            if (oneChild == null) { return; }

            Undo.RecordObject(oneChild, "Extend SpawnOneChild Weights");
            if (oneChild.weights == null) { oneChild.weights = new List<float>(); }
            while (oneChild.weights.Count < parent.childCount) { oneChild.weights.Add(1f); }
            EditorUtility.SetDirty(oneChild);
        }
    }
}
