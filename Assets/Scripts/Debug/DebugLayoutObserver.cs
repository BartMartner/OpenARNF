using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The observer LayoutDebug hands to the generator: remembers the path currently being built so the
/// step-through view can draw it, and echoes the generator's phase breadcrumbs to the console.
/// </summary>
public sealed class DebugLayoutObserver : ILayoutObserver
{
    /// <summary>The most recent path the generator computed, or null before it has computed one.</summary>
    public List<Int2D> path { get; private set; }

    /// <summary>When set, phase breadcrumbs and failed attempts are echoed to the console.</summary>
    public bool verbose = true;

    /// <summary>When set, a failed generation attempt halts the editor rather than silently retrying.</summary>
    public bool breakOnFailedAttempt;

    public void OnPathComputed(List<Int2D> path)
    {
        this.path = path;
    }

    public void OnPhase(string description)
    {
        if (verbose)
        {
            Debug.Log(description);
        }
    }

    public void OnAttemptFailed(string reason, int attempt)
    {
        if (verbose)
        {
            Debug.Log($"Layout attempt {attempt} failed ({reason}); starting over.");
        }

        if (breakOnFailedAttempt)
        {
            Debug.Break();
        }
    }

    /// <summary>
    /// Ignored. One of these fires for every room placed, so echoing them would bury the phase
    /// breadcrumbs this observer exists to show. RoomDemandReport is what reads them.
    /// </summary>
    public void OnRoomChosen(RoomDemandSpec spec) { }

    public void OnRoomUnavailable(MissingRoomSpec spec)
    {
        //AddRoomsToPath already logs the full brief; repeating it here would only double it up
        if (verbose)
        {
            Debug.Log($"No room available at {spec.cell}: {spec.GroupKey()}");
        }
    }
}
