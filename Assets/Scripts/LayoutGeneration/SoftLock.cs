/// <summary>
/// A place the player can get into from which the run can no longer be finished.
///
/// The classic case is a one-way jump room: you need the jump to get from the bottom of the room to the
/// top, but nothing stops you dropping back down. Drop in without the jump and the room is a hole. That
/// is not an unreachable room - the player got there fine - so plain reachability says nothing about it.
///
/// This is about progress, not about returning. Being unable to walk back where you came from is ordinary
/// metroidvania structure; being unable to reach the next item you need is a ruined run.
/// </summary>
public sealed class SoftLock
{
    public RoomAbstract room;

    /// <summary>Which side of the room is the trap, where a traversal path splits it.</summary>
    public TraversalRegion region;

    /// <summary>
    /// The door the player came in by, or null if they were already there. Whether a door can be turned
    /// straight back out of is what decides a trap, so this is the first thing to look at.
    /// </summary>
    public ExitAbstract enteredVia;

    /// <summary>
    /// The capability index at which the player can first get in here without being able to progress.
    /// </summary>
    public int trappedFrom;

    /// <summary>
    /// The capability index at which progress becomes possible again, or -1 if it never does within the
    /// item order. A low <see cref="trappedFrom"/> with a high value here is the worst kind: reachable
    /// early, escapable only much later.
    /// </summary>
    public int escapableAt = -1;

    public override string ToString()
    {
        var escape = escapableAt < 0 ? "never" : $"index {escapableAt}";
        var door = enteredVia == null
            ? "start"
            : $"{enteredVia.direction} door at {enteredVia.localGridPosition}";

        return $"{room.assignedRoomInfo?.sceneName} at {room.gridPosition} ({region}) entered by {door} - " +
               $"enterable from index {trappedFrom}, escapable {escape}";
    }
}
