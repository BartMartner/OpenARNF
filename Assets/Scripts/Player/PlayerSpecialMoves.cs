using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// The special movement abilities items grant - dash, slide, phase, dive kick and the rest - and
/// which one is currently running.
///
/// At most one runs at a time, and while it does it answers for what the player may still do:
/// allowAttack, allowJumping, allowMovement, allowTurning, allowGravity and the rest are read all
/// over the update loop. That permission set is why an active move behaves like a state.
/// </summary>
public class PlayerSpecialMoves : MonoBehaviour
{
    private readonly List<PlayerSpecialMovement> _moves = new();

    private PlayerSpecialMovement _active;

    /// <summary>The move currently running, or null. Everything reads its permission flags.</summary>
    public PlayerSpecialMovement active => _active;

    public int count => _moves.Count;

    public bool Has<T>() where T : PlayerSpecialMovement => _moves.Any(m => m is T);

    public T Find<T>() where T : PlayerSpecialMovement => _moves.OfType<T>().FirstOrDefault();

    public void Add(PlayerSpecialMovement move) => _moves.Add(move);

    /// <summary>
    /// Highest priority first. Called once after a batch of items rather than inside Add, because
    /// List.Sort is unstable and re-sorting per addition could reorder equal priorities.
    /// </summary>
    public void SortByPriority() => _moves.Sort((m1, m2) => -m1.priorty.CompareTo(m2.priorty));

    /// <summary>Ends this move if it happens to be the one running. Safe if it is not.</summary>
    public void StopIfActive<T>() where T : PlayerSpecialMovement
    {
        if (_active is not T) { return; }
        _active.DeathStop();
        _active = null;
    }

    /// <summary>
    /// Drops the move an item granted. Stops it first if it is running - harmless when StopIfActive
    /// has already been called.
    /// </summary>
    public void Remove<T>() where T : PlayerSpecialMovement
    {
        StopIfActive<T>();

        var move = Find<T>();
        if (!move) { return; }
        _moves.Remove(move);
        Destroy(move);
    }

    private void OnDestroy() => DestroyAll();

    /// <summary>
    /// Ends whatever is running and destroys every move. The moves are ScriptableObject instances,
    /// and several of them spawned GameObjects in Initialize that their OnDestroy cleans up.
    /// </summary>
    public void DestroyAll()
    {
        _active = null;
        foreach (var move in _moves) { Destroy(move); }
        _moves.Clear();
    }

    /// <summary>
    /// Retires a finished move and starts a new one if the button is pressed. Moves are offered the
    /// button in list order and the first that accepts wins, so collection order is priority order.
    /// </summary>
    public void Tick(IPlayerInput controller)
    {
        if (_active != null && _active.complete) { _active = null; }

        if (_active != null || _moves.Count <= 0 || !controller.GetButtonDown("SpecialMove")) return;
        
        foreach (var move in _moves)
        {
            if (!move.TryToActivate()) continue;
            _active = move;
            break;
        }
    }

    public void DeathStop()
    {
        if (_active != null) { _active.DeathStop(); }
    }

    public void Pause()
    {
        if (_active != null) { _active.OnPause(); }
    }

    public void Unpause()
    {
        if (_active != null) { _active.OnUnpause(); }
    }

    /// <summary>Drops the active move without stopping it, for a respawn that resets everything.</summary>
    public void ClearActive()
    {
        _active = null;
    }
}
