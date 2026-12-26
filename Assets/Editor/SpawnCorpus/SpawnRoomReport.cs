using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace MegaBeast.Editor.SpawnCorpus
{
    public enum IssueKind
    {
        UnusualSurface,
        WallRotation,
        InSolid,
        UnusedInEnvironment,
        EntryTrigger,
        EntryHeading,
        AnchorOrientation,
        EntryOccupied,
    }

    public class SpawnIssue
    {
        public IssueKind kind;
        public GameObject target;
        public string prefabName;

        /// <summary>The monster at fault, when the issue is about one variant rather than the spawn point.</summary>
        public string monster;

        /// <summary>
        /// For a ponger heading at a door: a starting direction that reaches no door, if one exists, in the spawn's
        /// local space.
        /// </summary>
        public Vector3? suggestedStart;

        public string message;
    }

    /// <summary>
    /// The open room measured against the digest: its budget, its placement issues, and the spawns that could
    /// not be checked.
    /// </summary>
    public class RoomAnalysis
    {
        public Room room;
        public string environmentType = "?";
        public int spawnCount;
        public bool hasExitToggles;
        public List<SpawnIssue> issues = new();

        /// <summary>Spawns on a toggle branch that is switched off in the scene as it stands.</summary>
        public List<(MonsterSpawnPoint spawn, ExitObjectToggle toggle)> notChecked = new();

        /// <summary>Expected monsters with every exit present and the heavier corruption half, against this room's budget.</summary>
        public float budgetExpected;
        public DigestBudget budgetBaseline;
        public float budget;
        public float budgetLow;
        public float budgetHigh;

        public string BudgetVerdict
        {
            get
            {
                if (budgetBaseline == null) { return "no budget for this environment"; }
                if (budgetExpected < budgetLow) { return "under budget (below p10)"; }
                if (budgetExpected > budgetHigh) { return "over budget (above p90)"; }
                return "within budget";
            }
        }

        public static RoomAnalysis Build()
        {
            return Build(SpawnSceneContext.CurrentRoom());
        }

        /// <param name="setGeometry">See EntryThreatCheck.Inspect.</param>
        public static RoomAnalysis Build(Room room, bool setGeometry = false)
        {
            var analysis = new RoomAnalysis { room = room };
            if (analysis.room == null) { return analysis; }

            var digest = DigestCache.Current;
            analysis.environmentType = analysis.room.roomInfo.environmentType.ToString();
            analysis.budgetBaseline = digest?.FindBudget(analysis.environmentType);
            analysis.hasExitToggles = analysis.room.GetComponentsInChildren<ExitObjectToggle>(true).Length > 0;

            var previousTriggers = Physics2D.queriesHitTriggers;
            Physics2D.queriesHitTriggers = false;

            try
            {
                analysis.spawnCount = analysis.room.GetComponentsInChildren<MonsterSpawnPoint>(true).Length;

                var toggles = analysis.room.GetComponentsInChildren<ExitObjectToggle>(true);
                SpawnSceneContext.ForEachSpawn(analysis.room, toggles, setGeometry,
                    spawn => Inspect(spawn, analysis.room, analysis.issues, true),
                    (spawn, toggle) =>
                    {
                        analysis.notChecked.Add((spawn, toggle));
                        Inspect(spawn, analysis.room, analysis.issues, false);
                    });

                EntryThreatCheck.Inspect(analysis.room, analysis.issues, setGeometry);
            }
            finally
            {
                Physics2D.queriesHitTriggers = previousTriggers;
            }

            analysis.budgetExpected = SpawnBudget.ExpectedMonsters(analysis.room);
            if (analysis.budgetBaseline != null)
            {
                var cells = Mathf.Max(1, analysis.room.roomInfo.size.x * analysis.room.roomInfo.size.y);
                var scale = SpawnBudget.Budget(1f, cells, digest.budgetExponent);
                analysis.budget = analysis.budgetBaseline.n * scale;
                analysis.budgetLow = analysis.budgetBaseline.low * scale;
                analysis.budgetHigh = analysis.budgetBaseline.high * scale;
            }

            return analysis;
        }

        private static void InspectEnvironment(MonsterSpawnPoint spawn, Room room, DigestPrefab entry, List<SpawnIssue> issues)
        {
            var environment = Environments.ToMask(room.roomInfo.environmentType);
            if (SpawnRules.RequiresEnvironment(entry) &&
                (SpawnRules.AllowedEnvironmentsOf(entry) & environment) == EnvironmentMask.None)
            {
                issues.Add(new SpawnIssue
                {
                    kind = IssueKind.UnusedInEnvironment,
                    target = spawn.gameObject,
                    prefabName = entry.name,
                    message = SpawnRules.IsEnvironmentAuthored(entry)
                        ? $"is in {room.roomInfo.environmentType}, but the placement rules restrict {entry.name} to {Environments.Describe(SpawnRules.AllowedEnvironmentsOf(entry))}"
                        : $"is the first use of {entry.name} in {room.roomInfo.environmentType}; its other {entry.uses} placements are all in {Environments.Describe(SpawnRules.AllowedEnvironmentsOf(entry))}",
                });
            }
        }

        /// <summary>The placement checks for one spawn, in the geometry as it stands.</summary>
        public static void InspectPlacement(MonsterSpawnPoint spawn, Room room, List<SpawnIssue> issues)
        {
            Inspect(spawn, room, issues, true);
        }

        /// <param name="geometry">False to run only the environment check.</param>
        private static void Inspect(MonsterSpawnPoint spawn, Room room, List<SpawnIssue> issues, bool geometry)
        {
            var path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(spawn.gameObject);
            var entry = SpawnCatalog.Find(Path.GetFileNameWithoutExtension(path));
            if (entry == null) { return; }
            if (!SpawnRules.ShouldInspect(entry.uses, SpawnRules.HasAuthoredRule(entry))) { return; }

            InspectEnvironment(spawn, room, entry, issues);
            if (!geometry) { return; }

            var triggered = spawn as MonsterSpawnPointTriggered;
            var origin = triggered != null && triggered.spawnPoint ? triggered.spawnPoint : spawn.transform;
            var position = (Vector2)origin.position;

            var contact = SpawnProbe.Contact(position, SpawnProbe.ExtentsFor(spawn), origin.rotation, SpawnRules.SurfaceGapOf(spawn));
            var description = SpawnPlacement.Describe(contact);

            if (contact == SurfaceContact.InSolid)
            {
                if (!SpawnRules.AllowsInsideSolid(entry))
                {
                    issues.Add(new SpawnIssue
                    {
                        kind = IssueKind.InSolid,
                        target = spawn.gameObject,
                        prefabName = entry.name,
                        message = $"sits inside solid geometry, and {entry.name} is stopped by terrain",
                    });
                }

                return;
            }

            var allowed = SpawnRules.AllowedSurfacesOf(entry);

            if (SpawnRules.RequiresSurface(entry) && !SpawnPlacement.Satisfies(allowed, contact))
            {
                var authored = SpawnRules.IsSurfaceAuthored(entry);
                issues.Add(new SpawnIssue
                {
                    kind = IssueKind.UnusualSurface,
                    target = spawn.gameObject,
                    prefabName = entry.name,
                    message = authored
                        ? $"on {description}, but the placement rules restrict {entry.name} to {SpawnPlacement.Describe(allowed)}"
                        : $"on {description}, but {entry.name} is on {SpawnPlacement.Describe(allowed)} in {Mathf.RoundToInt(entry.surfaceCoverage * 100f)}% of its {entry.uses} placements",
                });
            }

            if (SpawnPlacement.AnchorsByBottom(spawn))
            {
                var surfaces = SurfaceContact.Floor | SurfaceContact.Ceiling | SurfaceContact.WallLeft | SurfaceContact.WallRight;
                var below = SpawnPlacement.SurfaceBelow(origin.rotation);
                if ((contact & surfaces) != 0 && (contact & below) == 0)
                {
                    issues.Add(new SpawnIssue
                    {
                        kind = IssueKind.AnchorOrientation,
                        target = spawn.gameObject,
                        prefabName = entry.name,
                        message =
                            $"touches {description} but its bottom faces {SpawnPlacement.Describe(below)}; sticky walkers anchor by their bottom",
                    });
                }

                return;
            }

            var touchesLeft = (contact & SurfaceContact.WallLeft) != 0;
            var touchesRight = (contact & SurfaceContact.WallRight) != 0;
            if ((allowed & SurfaceAffinity.Wall) != 0 && touchesLeft != touchesRight)
            {
                var expected = SpawnPlacement.WallRotationY(touchesLeft);
                var actual = Mathf.Repeat(origin.eulerAngles.y, 360f);
                if (Mathf.Abs(Mathf.DeltaAngle(actual, expected)) > 1f)
                {
                    issues.Add(new SpawnIssue
                    {
                        kind = IssueKind.WallRotation,
                        target = spawn.gameObject,
                        prefabName = entry.name,
                        message =
                            $"wall is on the {(touchesLeft ? "left" : "right")} so rotation Y should be {expected}, but it is {actual:0.#}",
                    });
                }
            }
        }
    }

    public class SpawnRoomReportWindow : EditorWindow
    {
        private RoomAnalysis _analysis;
        private Vector2 _scroll;
        private string _populateMessage;
        private Room _populateRoom;

        [MenuItem("MegaBeast/Monster Placement/Room Report")]
        public static void Open()
        {
            GetWindow<SpawnRoomReportWindow>("Room Report").minSize = new Vector2(360, 260);
        }

        private void OnEnable()
        {
            EditorApplication.hierarchyChanged += Invalidate;
            ObjectChangeEvents.changesPublished += OnChangesPublished;
            Invalidate();
        }

        private void OnDisable()
        {
            EditorApplication.hierarchyChanged -= Invalidate;
            ObjectChangeEvents.changesPublished -= OnChangesPublished;
        }

        private void OnChangesPublished(ref ObjectChangeEventStream stream)
        {
            Invalidate();
        }

        private void Invalidate()
        {
            _analysis = null;
            Repaint();
        }

        private void OnGUI()
        {
            if (!DigestCache.Available)
            {
                EditorGUILayout.HelpBox(DigestCache.MissingMessage, MessageType.Info);
                if (GUILayout.Button("Reload")) { DigestCache.Reload(); }
                return;
            }

            if (_analysis == null) { _analysis = RoomAnalysis.Build(); }

            if (_analysis.room == null)
            {
                EditorGUILayout.HelpBox("No Room in the open scene.", MessageType.Info);
                return;
            }

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label($"{_analysis.room.sceneName}  ·  {_analysis.environmentType}", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();

                var hud = SpawnBudgetHud.Enabled;
                var next = GUILayout.Toggle(hud, "Scene HUD", EditorStyles.toolbarButton, GUILayout.Width(80));
                if (next != hud) { SpawnBudgetHud.Enabled = next; SceneView.RepaintAll(); }

                if (GUILayout.Button(new GUIContent("Refresh", "Re-measure the room, including any monster colliders edited since"),
                        EditorStyles.toolbarButton, GUILayout.Width(60)))
                {
                    SpawnProbe.ClearCache();
                    Invalidate();
                }
            }

            DrawBudget();
            DrawNotChecked();
            DrawIssues();
        }

        private void DrawBudget()
        {
            var a = _analysis;
            EditorGUILayout.LabelField("Budget", EditorStyles.boldLabel);

            if (a.budgetBaseline == null)
            {
                EditorGUILayout.LabelField($"  No budget in the digest for {a.environmentType}. Rebuild the digest.");
                return;
            }

            EditorGUILayout.LabelField(
                $"  expected monsters {a.budgetExpected:0.0}  of  {a.budget:0.0}   (usual {a.budgetLow:0.0} - {a.budgetHigh:0.0})");
            EditorGUILayout.LabelField($"  this room: {a.BudgetVerdict}", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                $"  all exits present, heavier corruption half; {a.budgetBaseline.rooms} {a.environmentType} rooms", EditorStyles.miniLabel);

            {
                var refusal = AutoPlacement.Refusal(a.room);
                using (new EditorGUI.DisabledScope(refusal != null))
                {
                    if (GUILayout.Button(new GUIContent("Populate", refusal ?? "Add spawns up to the budget. Undo, then Populate again, to reroll.")))
                    {
                        _populateMessage = AutoPlacement.Populate(a.room, new System.Random().Next());
                        _populateRoom = a.room;
                        Invalidate();
                        GUIUtility.ExitGUI();
                    }
                }

                if (refusal != null) { EditorGUILayout.LabelField($"  {refusal}", EditorStyles.wordWrappedMiniLabel); }

                var lumpRefusal = AutoPlacement.LumpRefusal(a.room);
                using (new EditorGUI.DisabledScope(lumpRefusal != null))
                {
                    if (GUILayout.Button(new GUIContent("Populate Lumps",
                            lumpRefusal ?? "Add flesh lumps under TheFleshening up to the lumps per cell. Undo, then Populate Lumps again, to reroll.")))
                    {
                        _populateMessage = AutoPlacement.PopulateLumps(a.room, new System.Random().Next());
                        _populateRoom = a.room;
                        Invalidate();
                        GUIUtility.ExitGUI();
                    }
                }

                if (lumpRefusal != null) { EditorGUILayout.LabelField($"  {lumpRefusal}", EditorStyles.wordWrappedMiniLabel); }
            }

            if (!string.IsNullOrEmpty(_populateMessage) && _populateRoom == a.room)
            {
                EditorGUILayout.LabelField($"  {_populateMessage}", EditorStyles.wordWrappedMiniLabel);
            }

            if (a.hasExitToggles)
            {
                EditorGUILayout.HelpBox(
                    "This room has exit toggles. The budget counts it with every exit present, as the corpus was " +
                    "measured, whatever the scene is showing right now.",
                    MessageType.None);
            }

            EditorGUILayout.Space();
        }

        private void DrawNotChecked()
        {
            if (_analysis.notChecked.Count == 0) { return; }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField($"Not checked in this door setup - {_analysis.notChecked.Count}", EditorStyles.boldLabel);

            ExitObjectToggle flip = null;
            var flipToMatch = false;

            foreach (var (spawn, toggle) in _analysis.notChecked)
            {
                var needsDoor = toggle.exitMatch && spawn.transform.IsChildOf(toggle.exitMatch.transform);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(
                        $"  {spawn.name} only spawns {(needsDoor ? "with" : "without")} the {toggle.exitRequirements.direction} door ({toggle.name})",
                        EditorStyles.wordWrappedMiniLabel);

                    if (GUILayout.Button(new GUIContent("Toggle door",
                            $"Switch {toggle.name} to the branch this spawn lives on, so it can be checked"), GUILayout.Width(90)))
                    {
                        flip = toggle;
                        flipToMatch = needsDoor;
                    }

                    if (GUILayout.Button("Select", GUILayout.Width(60)))
                    {
                        Selection.activeGameObject = spawn.gameObject;
                        if (SceneView.lastActiveSceneView != null) { SceneView.lastActiveSceneView.FrameSelected(); }
                    }
                }
            }

            if (flip != null) { SetDoor(flip, flipToMatch); }
        }

        /// <summary>Switches the toggle to its exit or no-exit branch, with Undo.</summary>
        private void SetDoor(ExitObjectToggle toggle, bool hasExit)
        {
            var branches = new List<Object>();
            if (toggle.exitMatch) { branches.Add(toggle.exitMatch); }
            if (toggle.exitNotMatch) { branches.Add(toggle.exitNotMatch); }

            Undo.RecordObjects(branches.ToArray(), $"Toggle {toggle.exitRequirements.direction} Door");
            if (toggle.exitMatch) { toggle.exitMatch.SetActive(hasExit); }
            if (toggle.exitNotMatch) { toggle.exitNotMatch.SetActive(!hasExit); }

            Invalidate();
        }

        private void DrawIssues()
        {
            EditorGUILayout.Space();

            if (_analysis.issues.Count == 0)
            {
                EditorGUILayout.LabelField("Placement checks", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("  Nothing unusual against the corpus.");
                return;
            }

            EditorGUILayout.LabelField($"Placement checks - {_analysis.issues.Count} failed", EditorStyles.boldLabel);

            SpawnIssue aim = null;
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var issue in _analysis.issues)
            {
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.VerticalScope())
                    {
                        EditorGUILayout.LabelField(issue.target ? issue.target.name : "(missing)", EditorStyles.boldLabel);
                        EditorGUILayout.LabelField(ObjectNames.NicifyVariableName(issue.kind.ToString()) +
                                                   (string.IsNullOrEmpty(issue.monster) ? "" : $"  ·  monster: {issue.monster}"),
                            EditorStyles.miniBoldLabel);
                        EditorGUILayout.LabelField(issue.message, EditorStyles.wordWrappedMiniLabel);
                    }

                    using (new EditorGUILayout.VerticalScope(GUILayout.Width(80)))
                    {
                        if (GUILayout.Button("Select", GUILayout.Height(issue.suggestedStart.HasValue ? 20 : 32)))
                        {
                            Selection.activeGameObject = issue.target;
                            if (SceneView.lastActiveSceneView != null) { SceneView.lastActiveSceneView.FrameSelected(); }
                        }

                        if (issue.suggestedStart.HasValue &&
                            GUILayout.Button(new GUIContent("Aim away",
                                $"Set this spawn's starting direction to {issue.suggestedStart.Value}, which reaches no door")))
                        {
                            aim = issue;
                        }
                    }
                }
            }

            EditorGUILayout.EndScrollView();

            if (aim != null) { AimAway(aim); }
        }

        private void AimAway(SpawnIssue issue)
        {
            var spawn = issue.target ? issue.target.GetComponent<MonsterSpawnPoint>() : null;
            if (spawn == null || !issue.suggestedStart.HasValue) { return; }

            Undo.RecordObject(spawn, "Aim Spawn Away From Doors");
            EntryThreatCheck.ApplyStart(spawn, issue.suggestedStart.Value);

            PrefabUtility.RecordPrefabInstancePropertyModifications(spawn);
            Invalidate();
        }
    }

    /// <summary>The budget readout drawn over the scene view, toggled from the Room Report's toolbar.</summary>
    [InitializeOnLoad]
    public static class SpawnBudgetHud
    {
        private const string k_Pref = "SpawnCorpus.Hud";

        private static RoomAnalysis _cached;
        private static double _nextRefresh;

        static SpawnBudgetHud()
        {
            SceneView.duringSceneGui += OnSceneGui;
            EditorApplication.hierarchyChanged += () => _cached = null;
        }

        public static bool Enabled
        {
            get => EditorPrefs.GetBool(k_Pref, false);
            set => EditorPrefs.SetBool(k_Pref, value);
        }

        private static void OnSceneGui(SceneView view)
        {
            if (!Enabled || !DigestCache.Available) { return; }

            if (_cached == null || EditorApplication.timeSinceStartup > _nextRefresh)
            {
                _cached = RoomAnalysis.Build();
                _nextRefresh = EditorApplication.timeSinceStartup + 1.0;
            }

            if (_cached.room == null) { return; }

            Handles.BeginGUI();
            var rect = new Rect(10, 10, 260, _cached.issues.Count > 0 ? 74 : 56);
            GUILayout.BeginArea(rect, GUI.skin.box);

            GUILayout.Label($"{_cached.environmentType}  {_cached.spawnCount} spawns", EditorStyles.miniBoldLabel);

            if (_cached.budgetBaseline != null)
            {
                GUILayout.Label(
                    $"budget {_cached.budgetExpected:0.0} of {_cached.budget:0.0}  ·  {_cached.BudgetVerdict}", EditorStyles.miniLabel);
            }

            if (_cached.issues.Count > 0)
            {
                GUILayout.Label($"{_cached.issues.Count} placement checks failed", EditorStyles.miniLabel);
            }

            GUILayout.EndArea();
            Handles.EndGUI();
        }
    }
}
