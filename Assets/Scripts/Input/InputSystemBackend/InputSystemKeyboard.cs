using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class InputSystemKeyboard : IKeyboardInput
{
    private static Dictionary<KeyCode, Key> _toKey;
    private static Dictionary<Key, KeyCode> _toKeyCode;

    private readonly Keyboard _keyboard;

    public InputSystemKeyboard(Keyboard keyboard)
    {
        _keyboard = keyboard;
        if (_toKey == null) { BuildKeyMaps(); }
    }

    public Keyboard keyboard => _keyboard;

    public bool GetKey(KeyCode key) => _toKey.TryGetValue(key, out var k) && _keyboard[k].isPressed;
    public bool GetKeyDown(KeyCode key) => _toKey.TryGetValue(key, out var k) && _keyboard[k].wasPressedThisFrame;

    public void GetKeysDown(List<KeyCode> keys)
    {
        keys.Clear();
        foreach (var control in _keyboard.allKeys)
        {
            if (control.wasPressedThisFrame && _toKeyCode.TryGetValue(control.keyCode, out var key))
            {
                keys.Add(key);
            }
        }
    }

    private static void BuildKeyMaps()
    {
        _toKey = new Dictionary<KeyCode, Key>();
        _toKeyCode = new Dictionary<Key, KeyCode>();
        foreach (KeyCode keyCode in Enum.GetValues(typeof(KeyCode)))
        {
            var name = keyCode.ToString();
            if (!TryGetKey(name, out var key)) { continue; }

            _toKey[keyCode] = key;
            if (keyCode != KeyCode.Plus) { _toKeyCode.TryAdd(key, keyCode); }
        }
    }

    private static bool TryGetKey(string keyCodeName, out Key key)
    {
        if (keyCodeName.StartsWith("Alpha")) { keyCodeName = "Digit" + keyCodeName.Substring(5); }
        else if (keyCodeName.StartsWith("Keypad")) { keyCodeName = "Numpad" + keyCodeName.Substring(6); }
        else if (keyCodeName == "Return") { keyCodeName = "Enter"; }
        else if (keyCodeName == "Plus") { keyCodeName = "Equals"; }

        return Enum.TryParse(keyCodeName, out key) && key != Key.None;
    }
}
