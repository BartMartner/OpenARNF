using UnityEngine;

/// <summary>A deathmatch background, moved to a layer every player's camera draws.</summary>
public class DeathmatchParallax : DualAxisParallax
{
    protected override void Start()
    {
        var layer = LayerMask.NameToLayer("Default");
        gameObject.layer = layer;
        foreach (Transform child in transform) { child.gameObject.layer = layer; }
        base.Start();
    }
}
