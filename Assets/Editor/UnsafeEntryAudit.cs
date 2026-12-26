using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Looks for doors that should probably carry <see cref="ExitLimitations.unsafeEntry"/> and do not.
///
/// The flag is authored, so nothing here decides anything - generation reads the flag and only the flag.
/// This is the second pair of eyes: room data is edited by hand across 673 rooms, and a missed flag is
/// invisible until a seed drops a player somewhere they cannot climb out of.
///
/// It looks for suspicion, not truth, and deliberately reports very little.
/// </summary>
public static class UnsafeEntryAudit
{
    /// <summary>
    /// Whether entering by this door drops the player away from it. Coming in through the ceiling, or
    /// through a side door above the floor, both leave the doorway out of reach behind you; a door at floor
    /// level leaves the player standing in it.
    /// </summary>
    public static bool IsDropIn(ExitLimitations exit)
    {
        return exit.direction == Direction.Up || exit.localGridPosition.y > 0;
    }

    /// <summary>
    /// What climbing back up to this door costs from inside its own room. This is the number that decides
    /// the question.
    /// </summary>
    public static float ClimbBackCost(ExitLimitations exit)
    {
        return exit.toExit?.requiredJumpHeight ?? 0f;
    }

    /// <summary>
    /// Whether a door looks like a trap: the player falls away from it on entry, and cannot jump back up
    /// with what they start the run holding.
    ///
    /// Both halves are needed. A floor-level door can demand any jump at all and still be safe, because
    /// that cost is for reaching it from inside the room - a player entering through it is already there.
    /// </summary>
    public static bool LooksUnsafe(ExitLimitations exit)
    {
        return IsDropIn(exit) && ClimbBackCost(exit) > Constants.startingMaxJumpHeight;
    }

    /// <summary>
    /// Whether every other door in the room asks for the same jump as this one.
    ///
    /// A cost every exit shares is describing an obstacle in the middle of the room rather than a height
    /// the player fell from - the reciprocal jump rooms are a gate between the two doors, opened by a
    /// pressure plate that costs the jump to reach from either side, so both doors quote it and neither
    /// is a drop. A real drop-in trap is the other shape: the door you came in through is dear and the
    /// others are cheap, because there the cost is the climb back up to it.
    ///
    /// A room with nothing but the one door is excluded - "every exit agrees" is vacuous there, and a
    /// lone drop-in door is the worst trap of the lot.
    /// </summary>
    public static bool CostIsSharedByEveryExit(RoomInfo room, ExitLimitations exit)
    {
        var exits = room?.possibleExits;
        if (exits == null || exits.Count < 2) return false;

        foreach (var other in exits)
        {
            if (other == exit) continue;
            if (!Mathf.Approximately(ClimbBackCost(other), ClimbBackCost(exit))) return false;
        }

        return true;
    }

    /// <summary>
    /// The room's name with its environment prefix and trailing number removed, so the same room built for
    /// several environments groups together: Cave1x2VeryHighLeft02 and Factory1x2VeryHighLeft03 both give
    /// "1x2VeryHighLeft".
    /// </summary>
    public static string FamilyOf(RoomInfo roomInfo)
    {
        var name = roomInfo.sceneName ?? "";
        var environment = roomInfo.environmentType.ToString();

        if (name.StartsWith(environment)) name = name.Substring(environment.Length);

        return name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
    }

    public readonly struct Finding
    {
        public readonly RoomInfo room;
        public readonly ExitLimitations exit;
        public readonly string note;

        public Finding(RoomInfo room, ExitLimitations exit, string note)
        {
            this.room = room;
            this.exit = exit;
            this.note = note;
        }

        public override string ToString()
        {
            return $"{room.sceneName} {exit.direction} at {exit.localGridPosition} - {note}";
        }
    }

    /// <summary>
    /// Doors <see cref="LooksUnsafe"/> calls a trap that carry no flag. The strongest single signal, and
    /// the one that should stay empty.
    /// </summary>
    public static List<Finding> UnflaggedSuspects(IEnumerable<RoomInfo> rooms)
    {
        var findings = new List<Finding>();

        foreach (var room in rooms)
        {
            foreach (var exit in room.possibleExits ?? new List<ExitLimitations>())
            {
                if (exit.unsafeEntry || !LooksUnsafe(exit)) continue;
                if (CostIsSharedByEveryExit(room, exit)) continue;

                findings.Add(new Finding(room, exit,
                    $"entered from above and costs {ClimbBackCost(exit)} to climb back, " +
                    $"but the run starts with {Constants.startingMaxJumpHeight}"));
            }
        }

        return findings;
    }

    /// <summary>
    /// Doors where the same room built for a different environment disagrees about the flag.
    ///
    /// This is the check that earns its keep. The environment variants of a room are near-identical in
    /// layout, so a door treated one way in one of them and the other way everywhere else is usually an
    /// edit that did not get repeated - and it catches traps made of terrain rather than of a jump
    /// requirement, which <see cref="LooksUnsafe"/> cannot see at all.
    ///
    /// Only the minority is reported, in whichever direction it runs. A lone room flagging a door its
    /// siblings leave alone is exactly as suspicious as a lone room leaving one alone that its siblings
    /// flag, and guessing that the flagged side is the correct one gets it backwards about as often as not.
    /// </summary>
    public static List<Finding> SiblingDisagreements(IEnumerable<RoomInfo> rooms)
    {
        var findings = new List<Finding>();

        foreach (var family in rooms.GroupBy(FamilyOf))
        {
            //a door is identified across the family by where it sits and which way it faces
            var byDoor = new Dictionary<Int2DDirection, List<(RoomInfo room, ExitLimitations exit)>>();

            foreach (var room in family)
            {
                foreach (var exit in room.possibleExits ?? new List<ExitLimitations>())
                {
                    if (!byDoor.TryGetValue(exit.posDir, out var list))
                    {
                        byDoor[exit.posDir] = list = new List<(RoomInfo, ExitLimitations)>();
                    }

                    list.Add((room, exit));
                }
            }

            foreach (var pair in byDoor)
            {
                var siblings = pair.Value;

                /* Two rooms disagreeing is a coin toss - there is no majority to appeal to - so three is
                 * the minimum, and an even split says nothing either. */
                if (siblings.Count < 3) continue;

                var flagged = siblings.Where(s => s.exit.unsafeEntry).ToList();
                var unflagged = siblings.Where(s => !s.exit.unsafeEntry).ToList();

                if (flagged.Count == 0 || unflagged.Count == 0) continue;
                if (flagged.Count == unflagged.Count) continue;

                var flaggedIsOdd = flagged.Count < unflagged.Count;
                var odd = flaggedIsOdd ? flagged : unflagged;
                var rest = flaggedIsOdd ? unflagged : flagged;

                var note = flaggedIsOdd
                    ? $"alone in flagging this door - the other {rest.Count} leave it alone"
                    : $"alone in not flagging this door - the other {rest.Count} flag it";

                note += $" ({string.Join(", ", rest.Select(s => s.room.sceneName))})";

                foreach (var outlier in odd)
                {
                    findings.Add(new Finding(outlier.room, outlier.exit, note));
                }
            }
        }

        return findings;
    }

    [MenuItem("MegaBeast/Layout Generation/Audit Unsafe Entry Flags")]
    public static void Run()
    {
        var rooms = RoomCatalog.Load(null).Values
            .SelectMany(lists => lists.AllRoomInfos())
            .ToList();

        var report = new StringBuilder();
        report.AppendLine($"Unsafe entry audit over {rooms.Count} rooms, " +
                          $"{rooms.Sum(r => r.possibleExits?.Count ?? 0)} doors " +
                          $"({rooms.Sum(r => r.possibleExits?.Count(e => e.unsafeEntry) ?? 0)} flagged).");

        Append(report, "Unflagged, but looks like a trap", UnflaggedSuspects(rooms));
        Append(report, "Odd one out among its environment variants", SiblingDisagreements(rooms));
        AppendCoverage(report);

        Debug.Log(report.ToString());
    }

    private static void Append(StringBuilder report, string heading, List<Finding> findings)
    {
        report.AppendLine().AppendLine($"--- {heading}: {findings.Count} ---");

        foreach (var finding in findings)
        {
            report.AppendLine("    " + finding);
        }
    }

    /// <summary>
    /// How much of the room data has actually been through the editor since the flag existed.
    ///
    /// Read off the raw json rather than the deserialised RoomInfo on purpose: a bool that was never
    /// written and a bool written as false both arrive as false, and the difference matters. A room with no
    /// unsEnt key anywhere has not been looked at, so its doors are safe by default rather than by
    /// judgement.
    /// </summary>
    private static void AppendCoverage(StringBuilder report)
    {
        var files = Resources.LoadAll<TextAsset>("RoomData");
        var untouched = files.Where(f => !f.text.Contains("unsEnt")).ToList();

        report.AppendLine().AppendLine(
            $"--- Never re-exported since the flag existed: {untouched.Count} / {files.Length} ---");
        report.AppendLine("    (their doors are safe by default, not by judgement)");

        foreach (var file in untouched.Take(15))
        {
            report.AppendLine("    " + file.name);
        }

        if (untouched.Count > 15) report.AppendLine($"    ... and {untouched.Count - 15} more");
    }
}
