using System.Collections.Generic;

/// <summary>
/// Watches layout generation as it runs. The generator reports what it is doing; deciding what that is
/// worth - drawing it, logging it, ignoring it - belongs to whoever asked for the layout.
///
/// This replaces the generator's old `path` field and `stepByStep` flag, which had it doing that deciding
/// itself. Note it does NOT replace the IEnumerable signatures: those are how generation hands control back
/// to Unity mid-run so the loading screen keeps drawing, and are load-bearing in the shipping game.
/// </summary>
public interface ILayoutObserver
{
    /// <summary>
    /// The path rooms are about to be laid along. Called each time one is computed, so a visualiser can
    /// draw the route the generator is currently working on.
    /// </summary>
    void OnPathComputed(List<Int2D> path);

    /// <summary>A named point in generation worth reporting, for step-through debugging.</summary>
    void OnPhase(string description);

    /// <summary>
    /// An attempt finished without producing a usable layout; the generator is about to start over.
    /// A debugger may want to halt here rather than watch the retry.
    /// </summary>
    /// <param name="reason">what the attempt gave up on, as recorded where it gave up</param>
    /// <param name="attempt">how many attempts have been spent on this layout so far</param>
    void OnAttemptFailed(string reason, int attempt);

    /// <summary>
    /// The catalogue had no room that could carry the path forward from a given cell. Reported as data
    /// rather than only logged so a tool can tally these across many runs and rank what is worth authoring
    /// - see MissingRoomReport.
    /// </summary>
    void OnRoomUnavailable(MissingRoomSpec spec);

    /// <summary>
    /// The catalogue supplied a room, and how deep the pool it came from was. The counterpart to
    /// <see cref="OnRoomUnavailable"/>: that one fires only where supply ran out, so on its own it cannot
    /// tell a demand nothing serves from one a single room serves - see RoomDemandReport.
    ///
    /// The spec holds the room it reports on, so it is only good while its layout is. A reader that keeps
    /// specs past the end of a layout is keeping the layout alive too.
    /// </summary>
    void OnRoomChosen(RoomDemandSpec spec);
}

/// <summary>
/// The default observer: generation reports into it and nothing happens. Lets the generator call the
/// observer unconditionally instead of null-checking at every site.
/// </summary>
public sealed class NullLayoutObserver : ILayoutObserver
{
    public static readonly NullLayoutObserver instance = new();

    public void OnPathComputed(List<Int2D> path) { }
    public void OnPhase(string description) { }
    public void OnAttemptFailed(string reason, int attempt) { }
    public void OnRoomUnavailable(MissingRoomSpec spec) { }
    public void OnRoomChosen(RoomDemandSpec spec) { }
}
