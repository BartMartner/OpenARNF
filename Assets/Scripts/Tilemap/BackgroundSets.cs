using System.Collections.Generic;
using CreativeSpore.SuperTilemapEditor;
using UnityEngine;

/// <summary>
/// Which tilesets are backgrounds, said once instead of guessed everywhere.
///
/// Until this existed the answer was `tileset.name.Contains("BG")`, written out three times - in the
/// background generator, in the reskin blueprint extractor, and at runtime in Room's environmental
/// effect swap. The guess happens to be exactly right today: eight tilesets contain "BG" and all eight
/// are backgrounds. It is the kind of right that stops being right the first time somebody names a set
/// without the suffix, and nothing would report the mistake - the layer would simply be treated as
/// terrain by one tool and as background by another.
///
/// Lives in Assembly-CSharp rather than the editor assembly so the runtime swap in Room can eventually
/// read it too. Note that would need the asset moved somewhere loadable at runtime.
/// </summary>
[CreateAssetMenu(fileName = "BackgroundSets", menuName = "MegaBeast/Background Sets")]
public class BackgroundSets : ScriptableObject
{
    [Tooltip("Every tileset that paints background rather than terrain.")]
    public List<Tileset> backgrounds = new();

    [Tooltip("Backgrounds whose tiles are never meant to carry a collider. TilemapColliderAudit uses " +
             "this to tell a layer that should not collide from one that simply has no colliding tile " +
             "painted on it yet.")]
    public List<Tileset> neverCollide = new();

    public bool IsBackground(Tileset tileset)
    {
        return tileset != null && backgrounds.Contains(tileset);
    }

    public bool ShouldNeverCollide(Tileset tileset)
    {
        return tileset != null && neverCollide.Contains(tileset);
    }

    /// <summary>
    /// The name test this asset replaces, kept as the fallback for when the asset is missing.
    ///
    /// A fallback rather than an error because every tool here would otherwise stop working the moment
    /// the asset were deleted or not yet made, and the guess is right for the sets that exist today.
    /// </summary>
    public static bool NameLooksLikeBackground(Tileset tileset)
    {
        return tileset != null &&
               tileset.name.IndexOf("BG", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
