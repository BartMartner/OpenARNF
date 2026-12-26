using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Checks that the geometry a room swaps in at a gated door agrees with what the door says it can be
/// gated on.
///
/// A door that can be gated on one of the <see cref="GatedAbility"/> three is authored twice - once with
/// the obstacle and once without - and a <see cref="VersatileTraversalToggle"/> picks between them at
/// runtime off the generated <see cref="ExitAbstract"/>. Which branch can ever win is settled much
/// earlier: <see cref="TraversalLimitations.CanSatisfyRequirements"/> will not place the room at a gated
/// door unless that door's exported limitations support or require the ability. So the toggle and the
/// limitations have to say the same thing, and nothing makes them.
///
/// Both halves of the disagreement are silent. The room imports, exports, generates and plays either way;
/// a toggle the limitations do not back is art that is never shown, and a door the limitations offer with
/// no toggle behind it is a gate the generator places and the room renders as an open doorway.
///
/// The exits here are the exported <see cref="RoomInfo.possibleExits"/> rather than the scene's
/// <see cref="RoomTransitionTrigger"/>s, because those are what generation reads. A scene edited since
/// the last export shows up as <see cref="ExitToggleProblem.StaleExitObjectToggle"/>.
/// </summary>
public static class RoomExitToggleAudit
{
    public enum ExitToggleProblem
    {
        /// <summary>A traversal toggle keyed to a door the room does not have. It deletes itself on load.</summary>
        ToggleWithoutDoor,

        /// <summary>A toggle branch the door's limitations can never call for.</summary>
        BranchNeverReached,

        /// <summary>A door that can be gated on an ability nothing in the room swaps geometry for.</summary>
        DoorWithoutToggle,

        /// <summary>An ExitObjectToggle keyed to a door the room does not have, so it always takes exitNotMatch.</summary>
        ExitObjectToggleWithoutDoor,

        /// <summary>An ExitObjectToggle's copy of its door disagrees with what was exported.</summary>
        StaleExitObjectToggle,
    }

    public readonly struct Finding
    {
        public readonly string sceneName;
        public readonly ExitToggleProblem problem;
        public readonly Direction direction;
        public readonly Int2D localGridPosition;
        public readonly string note;

        public Finding(string sceneName, ExitToggleProblem problem, Direction direction,
            Int2D localGridPosition, string note)
        {
            this.sceneName = sceneName;
            this.problem = problem;
            this.direction = direction;
            this.localGridPosition = localGridPosition;
            this.note = note;
        }

        public override string ToString()
        {
            return $"{sceneName} {direction} at {localGridPosition} - {note}";
        }
    }

    /// <summary>
    /// One <see cref="VersatileTraversalToggle"/>, reduced to the door it stands at and the abilities it
    /// has geometry for.
    /// </summary>
    public sealed class TraversalToggle
    {
        public string component;
        public Direction direction;
        public Int2D localGridPosition;

        /// <summary>
        /// The abilities whose branch object is assigned. The toggle null-checks each branch, so an
        /// unassigned one is authoring, not a bug.
        /// </summary>
        public GatedAbility presents;
    }

    /// <summary>What this audit reads out of a room scene. See <see cref="RoomSceneExitToggles"/>.</summary>
    public sealed class SceneAuthoring
    {
        public readonly List<TraversalToggle> traversalToggles = new List<TraversalToggle>();

        /// <summary>
        /// Each <see cref="ExitObjectToggle.exitRequirements"/>: a copy of a door, taken when
        /// <see cref="RoomEditor"/> last exported, and used at runtime to decide whether the door exists.
        /// </summary>
        public readonly List<ExitLimitations> exitObjectToggles = new List<ExitLimitations>();

        public bool carriesToggles => traversalToggles.Count > 0 || exitObjectToggles.Count > 0;
    }

    // ---- the rules -----------------------------------------------------------------------------------

    /// <summary>
    /// Whether generation can ever hand this door a requirement for the ability. Mirrors the two clauses
    /// <see cref="TraversalLimitations.CanSatisfyRequirements"/> tests, which is what actually decides it.
    /// </summary>
    public static bool CanBeGatedOn(ExitLimitations exit, GatedAbility ability)
    {
        return exit?.toExit != null && (exit.toExit.Supports(ability) || exit.toExit.Requires(ability));
    }

    /// <summary>
    /// Whether the door needs a toggle for the ability - that is, whether the obstacle is conditional.
    /// A door that <em>requires</em> one always carries it, so that geometry is authored permanently and
    /// there is nothing to switch.
    /// </summary>
    public static bool ObstacleIsConditional(ExitLimitations exit, GatedAbility ability)
    {
        return exit?.toExit != null && exit.toExit.Supports(ability) && !exit.toExit.Requires(ability);
    }

    /// <summary>
    /// The first field where a cached door disagrees with the exported one, or null if they agree.
    /// Everything <see cref="RoomEditor"/> copies is compared, not just the gated abilities: the two are
    /// written from the same trigger in the same button press, so any difference at all means one of them
    /// is older than the other.
    /// </summary>
    public static string FirstDisagreement(ExitLimitations cached, ExitLimitations exported)
    {
        if (cached.unsafeEntry != exported.unsafeEntry) return "unsafeEntry";

        var a = cached.toExit;
        var b = exported.toExit;
        if (a == null || b == null) return a == b ? null : "toExit";

        if (a.supportedDamageTypes != b.supportedDamageTypes) return "supportedDamageTypes";
        if (!Mathf.Approximately(a.requiredJumpHeight, b.requiredJumpHeight)) return "requiredJumpHeight";
        if (a.requiresElevatedSmallGaps != b.requiresElevatedSmallGaps) return "requiresElevatedSmallGaps";
        if (a.phaseProof != b.phaseProof) return "phaseProof";

        foreach (var ability in GatedAbilities.inRollOrder)
        {
            if (a.Supports(ability) != b.Supports(ability)) return "supports" + ability;
            if (a.Requires(ability) != b.Requires(ability)) return ability.RequirementName();
        }

        return null;
    }

    public static List<Finding> Findings(RoomInfo room, SceneAuthoring authoring)
    {
        var findings = new List<Finding>();
        var exits = room.possibleExits ?? new List<ExitLimitations>();

        foreach (var toggle in authoring.traversalToggles)
        {
            var door = FindDoor(exits, toggle.direction, toggle.localGridPosition);

            if (door == null)
            {
                findings.Add(new Finding(room.sceneName, ExitToggleProblem.ToggleWithoutDoor,
                    toggle.direction, toggle.localGridPosition,
                    $"{toggle.component} stands at a door the room does not have, so it deletes itself on load"));
                continue;
            }

            foreach (var ability in GatedAbilities.inRollOrder)
            {
                if (!toggle.presents.HasFlag(ability) || CanBeGatedOn(door, ability)) continue;

                findings.Add(new Finding(room.sceneName, ExitToggleProblem.BranchNeverReached,
                    toggle.direction, toggle.localGridPosition,
                    $"{toggle.component} has geometry for {ability}, but the door neither supports nor " +
                    "requires it, so that branch is never shown"));
            }
        }

        foreach (var door in exits)
        {
            foreach (var ability in GatedAbilities.inRollOrder)
            {
                if (!ObstacleIsConditional(door, ability)) continue;
                if (PresentsAbility(authoring.traversalToggles, door, ability)) continue;

                findings.Add(new Finding(room.sceneName, ExitToggleProblem.DoorWithoutToggle,
                    door.direction, door.localGridPosition,
                    $"the door supports {ability} but no toggle swaps the obstacle in, so a gate placed " +
                    "here renders as an open doorway"));
            }
        }

        foreach (var cached in authoring.exitObjectToggles)
        {
            var door = FindDoor(exits, cached.direction, cached.localGridPosition);

            if (door == null)
            {
                findings.Add(new Finding(room.sceneName, ExitToggleProblem.ExitObjectToggleWithoutDoor,
                    cached.direction, cached.localGridPosition,
                    "an ExitObjectToggle is keyed to a door the room does not have, so it always takes " +
                    "exitNotMatch"));
                continue;
            }

            var field = FirstDisagreement(cached, door);
            if (field == null) continue;

            findings.Add(new Finding(room.sceneName, ExitToggleProblem.StaleExitObjectToggle,
                cached.direction, cached.localGridPosition,
                $"an ExitObjectToggle's copy of this door disagrees about {field} - the scene has been " +
                "edited since Find and Assign Data last ran"));
        }

        return findings;
    }

    /// <summary>
    /// The findings for every room whose scene was read.
    ///
    /// A room outside <paramref name="scenes"/> is skipped rather than treated as having no toggles:
    /// <see cref="ExitToggleProblem.DoorWithoutToggle"/> is the absence of one, so a room whose scene was
    /// never opened would report every gated door it has.
    /// </summary>
    public static List<Finding> AllFindings(IEnumerable<RoomInfo> rooms,
        IReadOnlyDictionary<string, SceneAuthoring> scenes)
    {
        return rooms
            .Where(room => scenes.ContainsKey(room.sceneName ?? ""))
            .SelectMany(room => Findings(room, scenes[room.sceneName]))
            .ToList();
    }

    [MenuItem("MegaBeast/Layout Generation/Audit Exit Toggles")]
    public static void RunOverEveryRoom() => Run(RoomSceneExitToggles.ScenesRoot);

    /// <summary>
    /// The same audit over one folder of the Project window. A full pass reads the whole scene corpus,
    /// which is over a gigabyte, so scoping it to what is being worked on is the difference between a
    /// check that gets run and one that does not.
    /// </summary>
    [MenuItem("MegaBeast/Layout Generation/Audit Exit Toggles in Selected Folder")]
    public static void RunOverSelectedFolder() => Run(SelectedFolder());

    [MenuItem("MegaBeast/Layout Generation/Audit Exit Toggles in Selected Folder", true)]
    private static bool AFolderIsSelected() => SelectedFolder() != null;

    /// <summary>The first folder selected in the Project window, or null if none is.</summary>
    private static string SelectedFolder()
    {
        return Selection.assetGUIDs
            .Select(AssetDatabase.GUIDToAssetPath)
            .FirstOrDefault(AssetDatabase.IsValidFolder);
    }

    public static void Run(string root)
    {
        /* Room data is read through Resources, and Save Room Info writes the file with File.WriteAllText
         * without telling the AssetDatabase. Until the import happens, Resources still hands back the text
         * from before the export and the audit reports findings the author has already fixed. */
        AssetDatabase.Refresh();

        var scenes = RoomSceneExitToggles.ReadAll(root);

        //only the rooms whose scenes were actually read - see AllFindings
        var rooms = RoomCatalog.Load(null).Values
            .SelectMany(lists => lists.AllRoomInfos())
            .Where(room => scenes.ContainsKey(room.sceneName ?? ""))
            .ToList();

        var findings = AllFindings(rooms, scenes);

        var report = new StringBuilder();
        report.AppendLine($"Exit toggle audit over {root}: {rooms.Count} rooms, " +
                          $"{scenes.Count(s => s.Value.carriesToggles)} of {scenes.Count} scenes carrying " +
                          $"toggles, {findings.Count} findings.");

        foreach (var group in findings.GroupBy(f => f.problem))
        {
            report.AppendLine().AppendLine($"--- {group.Key}: {group.Count()} ---");

            foreach (var finding in group)
            {
                report.AppendLine("    " + finding);
            }
        }

        AppendBlindSpots(report, rooms, scenes);

        Debug.Log(report.ToString());
    }

    /// <summary>
    /// What the audit could not look at, so a silent gap in coverage does not read as a clean bill.
    /// Scenes with no exported room data are the GreyBox templates, which never reach generation.
    /// </summary>
    private static void AppendBlindSpots(StringBuilder report, List<RoomInfo> rooms,
        Dictionary<string, SceneAuthoring> scenes)
    {
        var exported = new HashSet<string>(rooms.Select(room => room.sceneName ?? ""));
        var unexported = scenes.Where(scene => scene.Value.carriesToggles && !exported.Contains(scene.Key))
            .Select(scene => scene.Key).OrderBy(name => name).ToList();
        var unexpected = unexported.Where(name => !NeverExported(name)).ToList();
        var prefabs = RoomSceneExitToggles.PrefabsCarryingToggles();

        report.AppendLine().AppendLine(
            $"--- Scenes with toggles but no exported room data: {unexpected.Count} ---");
        report.AppendLine($"    ({unexported.Count - unexpected.Count} templates and greybox rooms, which " +
                          "RoomEditor never offers to export, are not counted)");

        foreach (var name in unexpected)
        {
            report.AppendLine("    " + name);
        }

        report.AppendLine().AppendLine($"--- Toggles inside prefabs, which the scene scrape cannot read: {prefabs.Count} ---");
        foreach (var path in prefabs)
        {
            report.AppendLine("    " + path);
        }
    }

    /// <summary>
    /// Scenes <see cref="RoomEditor"/> deliberately never writes room data for - it hides the export
    /// button for templates and for greybox rooms - so their absence from the catalogue is authoring.
    /// </summary>
    private static bool NeverExported(string sceneName)
    {
        return sceneName.Contains("Template") ||
               sceneName.StartsWith(EnvironmentType.GreyBox.ToString());
    }

    private static ExitLimitations FindDoor(List<ExitLimitations> exits, Direction direction, Int2D position)
    {
        return exits.Find(e => e.direction == direction && e.localGridPosition == position);
    }

    private static bool PresentsAbility(List<TraversalToggle> toggles, ExitLimitations door, GatedAbility ability)
    {
        return toggles.Any(t => t.direction == door.direction &&
                                t.localGridPosition == door.localGridPosition &&
                                t.presents.HasFlag(ability));
    }
}
