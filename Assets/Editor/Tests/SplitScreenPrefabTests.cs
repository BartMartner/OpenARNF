using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>The split-screen HUD and player view are wired in their prefabs, so nothing checks them but this.</summary>
public class SplitScreenPrefabTests
{
    [Test]
    public void HUDHasAnOverlayAndAMapWithItsOwnHintForEachPlayer()
    {
        var hud = AssetDatabase.LoadAssetAtPath<SplitScreenHUD>("Assets/Prefabs/UI/SplitScreenHUD.prefab");
        Assert.That(hud, Is.Not.Null);
        Assert.That(hud.panels, Has.Length.EqualTo(2).And.All.Not.Null);
        Assert.That(hud.itemOverlays, Has.Length.EqualTo(2).And.All.Not.Null);
        Assert.That(hud.maps, Has.Length.EqualTo(2).And.All.Not.Null);

        for (var i = 0; i < 2; i++)
        {
            Assert.That(hud.itemOverlays[i].healthBar, Is.Null, $"overlay {i}");
            Assert.That(hud.itemOverlays[i].transform.IsChildOf(hud.screens[i]), $"overlay {i} is not on screen {i}");

            var hint = hud.maps[i].confirmCancelHint;
            Assert.That(hint, Is.Not.Null, $"map {i} has no hint");
            Assert.That(hint.transform.parent, Is.EqualTo(hud.maps[i].transform.parent), $"map {i}'s hint is not beside it");
            Assert.That(hint.gameObject.activeSelf, Is.False, $"map {i}'s hint starts shown");
        }
        Assert.That(hud.maps[0].confirmCancelHint, Is.Not.EqualTo(hud.maps[1].confirmCancelHint));
    }

    [Test]
    public void PlayerViewScreenAndFadeShareAnIdleQuadrant()
    {
        var view = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/PlayerView.prefab");
        var quadrant = view.GetComponentInChildren<QuadrantScreenPosition>(true);
        Assert.That(quadrant, Is.Not.Null);
        Assert.That(quadrant.enabled, Is.False, "single player would be moved into a quadrant");

        var camera = view.GetComponentInChildren<MainCamera>(true);
        var fade = view.GetComponentInChildren<TransitionFade>(true);
        Assert.That(camera.screenMesh.transform.IsChildOf(quadrant.transform));
        Assert.That(fade.transitionFadeScreen.transform.IsChildOf(quadrant.transform));
    }
}
