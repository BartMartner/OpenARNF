using System.Collections.Generic;

/// <summary>
/// One room the generator asked the catalogue for and got: what the pick had to satisfy, how many rooms
/// could have satisfied it, and which one won.
///
/// The mirror of <see cref="MissingRoomSpec"/>. That one is only built where supply ran out, so reading it
/// alone says which rooms are missing but never which are barely there - a shortfall answered by exactly
/// one room in the catalogue looks identical to one answered by two hundred. This is the other half:
/// every successful pick, with <see cref="candidates"/> as the depth behind it.
///
/// What it deliberately does NOT record is the doors the room ended up using. Only the entrance and the
/// exit are known at the pick; branches and shortcuts connect more doors later, and the full set is what
/// decides whether a cheaper room would have served. So the spec keeps a reference to
/// <see cref="room"/> and the reader takes the door count off it once the layout is finished - which means
/// a spec is only good for as long as its layout is. Fold them per layout; do not accumulate them across a
/// sweep.
/// </summary>
public sealed class RoomDemandSpec
{
    /// <summary>Which rule the pick ran under, and so what a room had to offer to be eligible at all.</summary>
    public enum Channel
    {
        /// <summary>
        /// Carrying a path forward. Needs an entrance door and an exit door and nothing else, so a room
        /// offering only those two doors is fully eligible - see FindPathExtensionCandidates.
        /// </summary>
        PathExtension,

        /// <summary>
        /// Starting a branch. <see cref="RoomInfo.SuitableBranchingRoom"/> demands
        /// <see cref="RoomInfo.HasAllPossibleExitsForSize"/> and no required exits, so a restricted room is
        /// not eligible here however well it fits. Counted separately because no amount of authoring
        /// restricted rooms answers this demand - only changing that rule would.
        /// </summary>
        BranchRoom,
    }

    public Channel channel;
    public EnvironmentType environment;

    /// <summary>The room that won the pick. Live only while its layout is.</summary>
    public RoomAbstract room;

    /// <summary>
    /// How many rooms could have served this pick, or <see cref="notMeasured"/>. The ranking number:
    /// demand met by three rooms is worth authoring for, the same demand met by two hundred is not, and
    /// the two are indistinguishable from the finished layout.
    /// </summary>
    public int candidates;

    /// <summary>
    /// Depth this channel does not measure, because measuring it would cost the shipping generator a pass
    /// over the catalogue per placement. Readers must skip these rather than treat them as zero - zero
    /// means a pick with no alternatives, which is the opposite of what this says.
    /// </summary>
    public const int notMeasured = -1;

    public bool CandidatesMeasured => candidates != notMeasured;

    /// <summary>The door the path came in through, and the one it left by. Null for a branch room, which is placed rather than threaded.</summary>
    public Direction entranceFacing;

    public Direction exitDirection;

    /// <summary>The job that wanted the room, in the same terms <see cref="MissingRoomSpec.calledBy"/> uses.</summary>
    public string calledBy;

    public string Caller => string.IsNullOrEmpty(calledBy) ? "an unnamed caller" : calledBy;

    /// <summary>True when the pick had to carry a gate, on the exit door or on a traversal path.</summary>
    public bool needsGate;

    /// <summary>Set when a traversal path carried the gate rather than the exit door.</summary>
    public bool gatedOnTraversalPath;

    public EnvironmentalEffect environmentalEffect;

    public RoomConfiguration Configuration() => RoomConfiguration.Of(room.assignedRoomInfo);

    /// <summary>
    /// The doors the room actually ended up using, as a configuration at its own size. This is the room
    /// that would have done: a 2x3 that used one left door and one right door was never asked for anything
    /// a 2x3 with only those two doors could not have given.
    ///
    /// Read after the layout is finished. Read earlier it says "one door", because only the entrance has
    /// been connected at the moment of the pick.
    /// </summary>
    public RoomConfiguration Used()
    {
        var up = new List<int>();
        var right = new List<int>();
        var down = new List<int>();
        var left = new List<int>();

        foreach (var exit in room.exits)
        {
            RoomConfiguration.Add(exit.direction, exit.localGridPosition, up, right, down, left);
        }

        return new RoomConfiguration(room.assignedRoomInfo.size, up, right, down, left);
    }
}
