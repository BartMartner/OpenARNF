using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lays each true co-op player's screen out in a quadrant the way deathmatch does, keeping the game's aspect ratio.
/// </summary>
public class SplitScreen
{
    private readonly IReadOnlyList<Player> _players;
    private readonly SplitScreenHUD _hud;

    public SplitScreen(IReadOnlyList<Player> players, SplitScreenHUD hud)
    {
        _players = players;
        _hud = hud;
        for (var i = 0; i < players.Count; i++)
        {
            var camera = MainCamera.For(players[i]);
            var quadrant = camera ? camera.screenMesh.GetComponentInParent<QuadrantScreenPosition>(true) : null;
            if (!quadrant) continue;
            quadrant.playerId = i;
            quadrant.enabled = true;
        }

        var screenCamera = Object.FindAnyObjectByType<ScreenCamera>();
        if (screenCamera) { screenCamera.ShowQuadrants(); }
    }

    /// <summary>Moves a full-screen HUD piece, like the dialogue box, over <paramref name="player"/>'s quadrant.</summary>
    public void Present(Transform piece, Player player)
    {
        if (!_hud) return;
        var index = IndexOf(player);
        if (index >= 0) { piece.SetParent(_hud.screens[index], false); }
    }

    private int IndexOf(Player player)
    {
        for (var i = 0; i < _players.Count; i++)
        {
            if (_players[i] == player) return i;
        }
        return -1;
    }
}
