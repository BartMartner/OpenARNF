using System;
using UnityEngine;

public interface IInputBackend
{
    IPlayerInput GetPlayer(int index);
    IPlayerInput systemPlayer { get; }
    IKeyboardInput keyboard { get; }
    bool supportsKeyboard { get; }
    bool GetAnyButton();
    bool GetAnyButtonDown();
    void AssignPlayer1LastActiveController();
    void RestoreDefaultAssignments();
    bool ClaimPlayer2PressedController();
    void AssignSystemPlayerAllControllers();
    void LoadBindings();
    void SaveBindings();
}

public static class GameInput
{
    public static IInputBackend backend;

    public static event Action BindingsChanged;
    public static event Action DevicesChanged;

    public static IPlayerInput GetPlayer(int index) => backend.GetPlayer(index);
    public static IPlayerInput systemPlayer => backend.systemPlayer;
    public static IKeyboardInput keyboard => backend.keyboard;
    public static bool supportsKeyboard => backend.supportsKeyboard;
    public static bool GetKey(KeyCode key) => keyboard != null && keyboard.GetKey(key);
    public static bool GetKeyDown(KeyCode key) => keyboard != null && keyboard.GetKeyDown(key);
    public static bool GetAnyButton() => backend.GetAnyButton();
    public static bool GetAnyButtonDown() => backend.GetAnyButtonDown();
    public static void AssignPlayer1LastActiveController() => backend.AssignPlayer1LastActiveController();
    public static void RestoreDefaultAssignments() => backend.RestoreDefaultAssignments();
    public static bool ClaimPlayer2PressedController() => backend.ClaimPlayer2PressedController();
    public static void AssignSystemPlayerAllControllers() => backend.AssignSystemPlayerAllControllers();
    public static void LoadBindings() => backend?.LoadBindings();
    public static void SaveBindings() => backend.SaveBindings();

    public static void NotifyBindingsChanged() => BindingsChanged?.Invoke();
    public static void NotifyDevicesChanged() => DevicesChanged?.Invoke();
}
