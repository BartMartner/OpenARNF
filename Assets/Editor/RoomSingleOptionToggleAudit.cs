using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Finds <see cref="VersatileTraversalToggle"/>s that carry geometry for only one ability, which is where a
/// room has the least to say about a door it could have said more about.
///
/// A single branch is not an error - <see cref="RoomExitToggleAudit"/> is what says whether the door's
/// limitations back it - so this is a worklist: each entry names the one ability drawn and what the exported
/// door supports, so the rest can be read as "could also carry X". Reads the same scrape as the exit toggle
/// audit, so it costs a couple of seconds over the whole corpus.
/// </summary>
public static class RoomSingleOptionToggleAudit
{
    public readonly struct SingleOption
    {
        public readonly string sceneName;
        public readonly Direction direction;
        public readonly Int2D localGridPosition;
        public readonly GatedAbility presents;

        /// <summary>The abilities the exported door supports or requires that the toggle has no branch for.</summary>
        public readonly GatedAbility couldAlsoCarry;

        public SingleOption(string sceneName, Direction direction, Int2D localGridPosition,
            GatedAbility presents, GatedAbility couldAlsoCarry)
        {
            this.sceneName = sceneName;
            this.direction = direction;
            this.localGridPosition = localGridPosition;
            this.presents = presents;
            this.couldAlsoCarry = couldAlsoCarry;
        }
    }

    /// <summary>Whether the toggle has geometry for exactly one ability.</summary>
    public static bool HasSingleOption(GatedAbility presents)
    {
        return GatedAbilities.inRollOrder.Count(ability => presents.HasFlag(ability)) == 1;
    }

    /// <summary>
    /// Every single-option toggle in the scenes read. <paramref name="doorsByScene"/> supplies the exported
    /// doors; a scene with no entry still reports its toggles, with nothing offered as extra.
    /// </summary>
    public static List<SingleOption> Find(IReadOnlyDictionary<string, RoomExitToggleAudit.SceneAuthoring> scenes,
        IReadOnlyDictionary<string, List<ExitLimitations>> doorsByScene)
    {
        var found = new List<SingleOption>();

        foreach (var scene in scenes.OrderBy(s => s.Key))
        {
            doorsByScene.TryGetValue(scene.Key, out var doors);

            foreach (var toggle in scene.Value.traversalToggles.Where(t => HasSingleOption(t.presents)))
            {
                var door = doors?.Find(e => e.direction == toggle.direction &&
                                            e.localGridPosition == toggle.localGridPosition);

                var extra = GatedAbility.None;
                foreach (var ability in GatedAbilities.inRollOrder)
                {
                    if (!toggle.presents.HasFlag(ability) && RoomExitToggleAudit.CanBeGatedOn(door, ability))
                    {
                        extra |= ability;
                    }
                }

                found.Add(new SingleOption(scene.Key, toggle.direction, toggle.localGridPosition,
                    toggle.presents, extra));
            }
        }

        return found;
    }

    [MenuItem("MegaBeast/Layout Generation/Find Single-Option Traversal Toggles")]
    public static void RunOverEveryRoom()
    {
        AssetDatabase.Refresh();

        var scenes = RoomSceneExitToggles.ReadAll(RoomSceneExitToggles.ScenesRoot);
        var doors = RoomCatalog.Load(null).Values
            .SelectMany(lists => lists.AllRoomInfos())
            .Where(room => room.sceneName != null)
            .GroupBy(room => room.sceneName)
            .ToDictionary(g => g.Key, g => g.First().possibleExits ?? new List<ExitLimitations>());

        var found = Find(scenes, doors);

        var report = new StringBuilder();
        report.AppendLine($"Single-option VersatileTraversalToggles: {found.Count} in " +
                          $"{found.Select(f => f.sceneName).Distinct().Count()} scenes " +
                          $"({found.Count(f => f.couldAlsoCarry != GatedAbility.None)} where the door allows more).");

        foreach (var group in found.GroupBy(f => f.sceneName))
        {
            report.AppendLine().AppendLine(group.Key);

            foreach (var item in group)
            {
                report.AppendLine($"    {item.direction} at {item.localGridPosition} - only {item.presents}" +
                                  (item.couldAlsoCarry == GatedAbility.None
                                      ? ""
                                      : $"; door also allows {item.couldAlsoCarry}"));
            }
        }

        Debug.Log(report.ToString());
    }
}
