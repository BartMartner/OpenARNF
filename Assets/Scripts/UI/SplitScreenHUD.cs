using UnityEngine;

/// <summary>
/// The true co-op HUD, laid out in quadrants. Each screen is a whole-screen area drawn at half scale over its
/// quadrant, so pieces laid out for the full screen fit a quadrant unchanged.
/// </summary>
public class SplitScreenHUD : MonoBehaviour
{
    public CoOpPlayerUI[] panels;
    public RectTransform[] screens;
    /// <summary>Where the HUD pieces every player shares go.</summary>
    public RectTransform shared;
    public ItemOverlayUI[] itemOverlays;
    public Automap[] maps;

    public void AssignPlayer(int index, Player player)
    {
        if (index < panels.Length) { panels[index].AssignPlayer(player); }
        if (index < itemOverlays.Length) { itemOverlays[index].player = player; }
        if (index < maps.Length) { maps[index].player = player; }
    }
}
