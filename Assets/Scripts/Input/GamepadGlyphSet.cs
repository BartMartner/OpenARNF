using System;
using System.Collections.Generic;
using UnityEngine;

public enum GamepadFamily
{
    Xbox,
    PlayStation,
    Switch
}

/// <summary>
/// Button prompt sprites for one family of gamepads, keyed by control path relative to the device,
/// such as "buttonSouth", "dpad/up" or "leftStick/x".
/// </summary>
[CreateAssetMenu(menuName = "MegaBeast/Gamepad Glyph Set")]
public class GamepadGlyphSet : ScriptableObject
{
    private const string ResourcesFolder = "Glyphs";

    private static Dictionary<GamepadFamily, GamepadGlyphSet> _sets;

    [Serializable]
    public class Entry
    {
        public string control;
        public Sprite sprite;
    }

    public GamepadFamily family;
    public Entry[] entries;

    private Dictionary<string, Sprite> _lookup;

    public Sprite GetSprite(string control)
    {
        if (_lookup == null)
        {
            _lookup = new Dictionary<string, Sprite>();
            foreach (var entry in entries)
            {
                _lookup[entry.control] = entry.sprite;
            }
        }

        return _lookup.TryGetValue(control, out var sprite) ? sprite : null;
    }

    public static string GetFallbackName(string control)
    {
        switch (control)
        {
            case "leftStickPress": return "L3";
            case "rightStickPress": return "R3";
            default: return control;
        }
    }

    public static Sprite GetGlyph(GamepadFamily family, string control)
    {
        if (_sets == null)
        {
            _sets = new Dictionary<GamepadFamily, GamepadGlyphSet>();
            foreach (var set in Resources.LoadAll<GamepadGlyphSet>(ResourcesFolder))
            {
                _sets[set.family] = set;
            }
        }

        return _sets.TryGetValue(family, out var found) ? found.GetSprite(control) : null;
    }
}
