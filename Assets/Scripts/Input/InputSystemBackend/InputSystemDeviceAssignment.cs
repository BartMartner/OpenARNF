using System.Collections.Generic;
using System.Linq;
using UnityEngine.InputSystem;

/// <summary>
/// Decides which input devices each player owns. Player 0 starts with the keyboard, and gamepads are handed to
/// the first player without one.
/// </summary>
public class InputSystemDeviceAssignment
{
    private readonly InputSystemBackend _backend;
    private readonly InputSystemPlayerInput[] _players;
    private readonly InputSystemPlayerInput _systemPlayer;
    private readonly Dictionary<InputDevice, int> _previousOwner = new();

    public InputSystemDeviceAssignment(InputSystemBackend backend, InputSystemPlayerInput[] players, InputSystemPlayerInput systemPlayer)
    {
        _backend = backend;
        _players = players;
        _systemPlayer = systemPlayer;
    }

    public void AssignInitialDevices()
    {
        foreach (var keyboard in AllKeyboards()) { _players[0].AddDevice(keyboard); }

        foreach (var gamepad in Gamepad.all)
        {
            AutoAssignGamepad(gamepad);
        }

        AssignSystemPlayerAllDevices();
    }

    public void OnDeviceChange(InputDevice device, InputDeviceChange change)
    {
        if (device is not Gamepad && device is not Keyboard && device is not Mouse) { return; }

        switch (change)
        {
            case InputDeviceChange.Added:
            case InputDeviceChange.Reconnected:
                if (device is Gamepad) { AutoAssignGamepad(device); }
                else if (device is Keyboard) { AssignKeyboard(device); }
                break;
            case InputDeviceChange.Removed:
            case InputDeviceChange.Disconnected:
                RemoveDevice(device);
                break;
            default:
                return;
        }

        AssignSystemPlayerAllDevices();
        Notify();
    }

    public void AssignSystemPlayerAllDevices()
    {
        var devices = new List<InputDevice>();
        devices.AddRange(AllKeyboards());
        if (Mouse.current != null) { devices.Add(Mouse.current); }
        devices.AddRange(Gamepad.all);
        _systemPlayer.SetDevices(devices);
    }

    /// <summary>
    /// Gives player 1 (the second player) only the device that pressed a button this frame, provided player 0
    /// does not own it. Every other player is left without devices.
    /// </summary>
    public bool ClaimPlayer2PressedDevice()
    {
        foreach (var device in InputSystem.devices)
        {
            if (device is not Gamepad && device is not Keyboard) { continue; }
            if (_players[0].devices.Contains(device)) { continue; }
            if (!InputSystemBackend.AnyButton(device, true)) { continue; }

            for (var i = 1; i < _players.Length; i++) { _players[i].SetDevices(new InputDevice[0]); }
            _players[1].SetDevices(device is Keyboard ? AllKeyboards() : new List<InputDevice> { device });
            AssignSystemPlayerAllDevices();
            Notify();
            return true;
        }

        return false;
    }

    public void AssignPlayer1LastActiveDevice()
    {
        var last = _backend.GetLastUsedDevice(InputSystem.devices.Where(d => d is Keyboard || d is Gamepad || d is Mouse).ToList());
        if (last == null) { return; }
        var onKeyboard = last is Keyboard || last is Mouse;

#if ARCADE
        if (onKeyboard) { return; }

        foreach (var player in _players) { player.SetDevices(new InputDevice[0]); }
        _players[0].AddDevice(last);
        for (var i = 1; i < _players.Length; i++)
        {
            foreach (var gamepad in Gamepad.all)
            {
                var taken = false;
                for (var j = 0; j < i; j++)
                {
                    if (_players[j].devices.Contains(gamepad)) { taken = true; }
                }

                if (!taken)
                {
                    _players[i].AddDevice(gamepad);
                    break;
                }
            }
        }

        AssignSystemPlayerAllDevices();
        Notify();
        return;
#endif

        var keyboards = AllKeyboards();
        var first = onKeyboard ? keyboards : new List<InputDevice> { last };
        _players[0].SetDevices(first);

        var second = new List<InputDevice>();
        foreach (var gamepad in Gamepad.all)
        {
            if (gamepad != last) { second.Add(gamepad); }
        }

        if (!onKeyboard) { second.AddRange(keyboards); }
        _players[1].SetDevices(second);

        AssignSystemPlayerAllDevices();
        Notify();
    }

    public void RestoreDefaultAssignments()
    {
        foreach (var player in _players) { player.SetDevices(new InputDevice[0]); }

        for (var i = 0; i < _players.Length; i++)
        {
            foreach (var gamepad in Gamepad.all)
            {
                var taken = false;
                for (var j = 0; j < i; j++)
                {
                    if (_players[j].devices.Contains(gamepad)) { taken = true; }
                }

                if (!taken)
                {
                    _players[i].AddDevice(gamepad);
                    break;
                }
            }
        }

        AssignSystemPlayerAllDevices();
        Notify();
    }

    private void AutoAssignGamepad(InputDevice gamepad)
    {
        foreach (var player in _players)
        {
            if (player.devices.Contains(gamepad)) { return; }
        }

        if (_previousOwner.TryGetValue(gamepad, out var owner) && !_players[owner].HasGamepad())
        {
            _players[owner].AddDevice(gamepad);
            return;
        }

        foreach (var player in _players)
        {
            if (!player.HasGamepad())
            {
                player.AddDevice(gamepad);
                return;
            }
        }
    }

    private void AssignKeyboard(InputDevice keyboard)
    {
        foreach (var player in _players)
        {
            if (player.keyboard != null)
            {
                player.AddDevice(keyboard);
                return;
            }
        }

        _players[0].AddDevice(keyboard);
    }

    private static List<InputDevice> AllKeyboards()
    {
        var keyboards = new List<InputDevice>();
        foreach (var device in InputSystem.devices)
        {
            if (device is Keyboard) { keyboards.Add(device); }
        }

        return keyboards;
    }

    private void RemoveDevice(InputDevice device)
    {
        for (var i = 0; i < _players.Length; i++)
        {
            if (_players[i].devices.Contains(device))
            {
                _previousOwner[device] = i;
                _players[i].RemoveDevice(device);
            }
        }
    }

    private static void Notify()
    {
        GameInput.NotifyDevicesChanged();
        GameInput.NotifyBindingsChanged();
    }
}
