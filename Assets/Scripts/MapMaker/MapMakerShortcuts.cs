using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// The map maker's keyboard shortcuts, as Input System actions it owns: enabled with the map maker and ignored
/// while a text field has focus.
/// </summary>
public sealed class MapMakerShortcuts : IDisposable
{
    private const float PanSpeed = 900;

    private readonly InputActionMap _map = new("MapMaker");
    public readonly InputAction undo;
    public readonly InputAction redo;
    public readonly InputAction save;
    public readonly InputAction delete;
    public readonly InputAction frame;
    public readonly InputAction cancel;
    public readonly InputAction zoomIn;
    public readonly InputAction zoomOut;
    private readonly InputAction _pan;

    public MapMakerShortcuts()
    {
        undo = _map.AddAction("Undo");
        undo.AddCompositeBinding("OneModifier").With("Modifier", "<Keyboard>/ctrl").With("Binding", "<Keyboard>/z");

        redo = _map.AddAction("Redo");
        redo.AddCompositeBinding("OneModifier").With("Modifier", "<Keyboard>/ctrl").With("Binding", "<Keyboard>/y");
        redo.AddCompositeBinding("TwoModifiers").With("Modifier1", "<Keyboard>/ctrl").With("Modifier2", "<Keyboard>/shift")
            .With("Binding", "<Keyboard>/z");

        save = _map.AddAction("Save");
        save.AddCompositeBinding("OneModifier").With("Modifier", "<Keyboard>/ctrl").With("Binding", "<Keyboard>/s");

        delete = _map.AddAction("Delete", binding: "<Keyboard>/delete");
        delete.AddBinding("<Keyboard>/backspace");
        frame = _map.AddAction("Frame", binding: "<Keyboard>/f");
        cancel = _map.AddAction("Cancel", binding: "<Keyboard>/escape");
        zoomIn = _map.AddAction("Zoom In", binding: "<Keyboard>/equals");
        zoomIn.AddBinding("<Keyboard>/numpadPlus");
        zoomOut = _map.AddAction("Zoom Out", binding: "<Keyboard>/minus");
        zoomOut.AddBinding("<Keyboard>/numpadMinus");

        _pan = _map.AddAction("Pan", InputActionType.Value);
        _pan.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
        _pan.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
            .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");

        _map.Enable();
    }

    /// <summary>True while a text field has the keyboard, when no shortcut should fire.</summary>
    public static bool typing
    {
        get
        {
            var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            return selected && selected.TryGetComponent<TMP_InputField>(out var field) && field.isFocused;
        }
    }

    public bool Pressed(InputAction action) => !typing && action.WasPerformedThisFrame();

    /// <summary>How far the map should move this frame for the pan keys, in canvas units; zero while typing or with Ctrl held.</summary>
    public Vector2 PanThisFrame()
    {
        if (typing || (Keyboard.current != null && Keyboard.current.ctrlKey.isPressed)) return Vector2.zero;
        return -_pan.ReadValue<Vector2>() * (PanSpeed * Time.unscaledDeltaTime);
    }

    public void Dispose()
    {
        _map.Disable();
        _map.Dispose();
    }
}
