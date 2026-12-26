using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>
/// Rebinds the controls of one player's action asset.
/// </summary>
public class InputSystemRebinder
{
    private const float Timeout = 5f;
    private const string ClearedPath = "";

    private readonly InputActionAsset _actions;
    private readonly Dictionary<string, InputAction> _actionsByName;
    private readonly List<int> _slot = new();
    private InputActionRebindingExtensions.RebindingOperation _operation;
    private List<InputActionMap> _disabledMaps;

    public InputSystemRebinder(InputActionAsset actions, Dictionary<string, InputAction> actionsByName)
    {
        _actions = actions;
        _actionsByName = actionsByName;
    }

    public bool isRebinding => _operation != null;

    public bool TryGetPath(string control, InputDeviceKind device, out string path)
    {
        path = null;
        if (!_actionsByName.TryGetValue(RebindableControls.GetActionName(control), out var action)) { return false; }

        InputSystemBindingSlots.FindSlot(action, control, InputSystemBindingSlots.GetGroup(device), _slot);
        path = InputSystemBindingSlots.FirstPath(action, _slot);
        return path != null;
    }

    public string FindStickPath(string control)
    {
        if (!RebindableControls.TryGet(control, out var rebindable)) { return null; }

        var actionName = RebindableControls.GetStickAction(rebindable);
        if (actionName == null || !_actionsByName.TryGetValue(actionName, out var action)) { return null; }

        if (rebindable.stickAction == null)
        {
            return InputSystemBindingSlots.FindStickDirectionPath(action, rebindable.pole);
        }

        var index = InputSystemBindingSlots.FindStickBinding(action);
        if (index < 0) { return null; }

        var path = action.bindings[index].effectivePath;
        return path.Substring(0, path.LastIndexOf('/'));
    }

    public bool GetSticksSwapped(ControlCategory category)
    {
        foreach (var (first, second) in RebindableControls.GetStickPairs(category))
        {
            if (!TryGetStickBindings(first, second, out var a, out var ia, out var b, out var ib)) { continue; }

            return a.bindings[ia].effectivePath == b.bindings[ib].path && a.bindings[ia].path != b.bindings[ib].path;
        }

        return false;
    }

    public void SetSticksSwapped(ControlCategory category, bool swapped)
    {
        foreach (var (first, second) in RebindableControls.GetStickPairs(category))
        {
            if (!TryGetStickBindings(first, second, out var a, out var ia, out var b, out var ib)) { continue; }

            if (swapped)
            {
                var firstPath = a.bindings[ia].path;
                var secondPath = b.bindings[ib].path;
                a.ApplyBindingOverride(ia, secondPath);
                b.ApplyBindingOverride(ib, firstPath);
            }
            else
            {
                a.RemoveBindingOverride(ia);
                b.RemoveBindingOverride(ib);
            }
        }
    }

    private bool TryGetStickBindings(string firstName, string secondName, out InputAction first, out int firstIndex, out InputAction second, out int secondIndex)
    {
        firstIndex = secondIndex = -1;
        second = null;
        if (!_actionsByName.TryGetValue(firstName, out first) || !_actionsByName.TryGetValue(secondName, out second)) { return false; }

        firstIndex = InputSystemBindingSlots.FindStickBinding(first);
        secondIndex = InputSystemBindingSlots.FindStickBinding(second);
        return firstIndex >= 0 && secondIndex >= 0;
    }

    public void Begin(string control, InputDeviceKind device, Action<RebindResult> onComplete)
    {
        Cancel();

        if (!RebindableControls.TryGet(control, out var rebindable) ||
            !_actionsByName.TryGetValue(rebindable.action, out var action))
        {
            onComplete?.Invoke(new RebindResult { outcome = RebindOutcome.Cancelled, clearedControls = new List<string>() });
            return;
        }

        var group = InputSystemBindingSlots.GetGroup(device);
        InputSystemBindingSlots.FindSlot(action, control, group, _slot);
        if (_slot.Count == 0)
        {
            onComplete?.Invoke(new RebindResult { outcome = RebindOutcome.Cancelled, clearedControls = new List<string>() });
            return;
        }

        var bindingIndex = _slot[0];
        var prefix = InputSystemBindingSlots.GetPrefix(device);

        DisableMaps();

        var operation = action.PerformInteractiveRebinding(bindingIndex)
            .WithControlsHavingToMatchPath(prefix + "*")
            .WithExpectedControlType<ButtonControl>()
            .WithTimeout(Timeout)
            .WithMatchingEventsBeingSuppressed()
            .OnGeneratePath(pressed => prefix + pressed.path.Substring(pressed.device.path.Length + 1));

        if (device == InputDeviceKind.Gamepad)
        {
            operation.WithControlsExcluding("<Gamepad>/leftStick/*").WithControlsExcluding("<Gamepad>/rightStick/*");
        }
        else
        {
            operation.WithCancelingThrough("<Keyboard>/escape");
        }

        var cleared = new List<string>();
        operation.OnApplyBinding((_, path) => cleared = Bind(control, device, path).clearedControls);
        operation.OnComplete(_ => Finish(RebindOutcome.Bound, cleared, onComplete));
        operation.OnCancel(_ => Finish(RebindOutcome.Cancelled, new List<string>(), onComplete));
        _operation = operation;
        operation.Start();
    }

    /// <summary>
    /// Binds a control path to a control slot and clears every other control in the category that used the path.
    /// </summary>
    public RebindResult Bind(string control, InputDeviceKind device, string path)
    {
        var cleared = new List<string>();
        if (!RebindableControls.TryGet(control, out var rebindable) ||
            !_actionsByName.TryGetValue(rebindable.action, out var action))
        {
            return new RebindResult { outcome = RebindOutcome.Cancelled, clearedControls = cleared };
        }

        var group = InputSystemBindingSlots.GetGroup(device);
        InputSystemBindingSlots.FindSlot(action, control, group, _slot);
        if (_slot.Count == 0)
        {
            return new RebindResult { outcome = RebindOutcome.Cancelled, clearedControls = cleared };
        }

        var bindingIndex = _slot[0];
        action.ApplyBindingOverride(bindingIndex, path);
        for (var i = 1; i < _slot.Count; i++)
        {
            action.ApplyBindingOverride(_slot[i], ClearedPath);
        }

        foreach (var other in RebindableControls.GetControls(rebindable.category))
        {
            if (other == rebindable || !_actionsByName.TryGetValue(other.action, out var otherAction)) { continue; }

            InputSystemBindingSlots.FindSlot(otherAction, other.control, group, _slot);
            foreach (var index in _slot)
            {
                if (string.Equals(otherAction.bindings[index].effectivePath, path, StringComparison.OrdinalIgnoreCase))
                {
                    otherAction.ApplyBindingOverride(index, ClearedPath);
                    if (!cleared.Contains(other.control)) { cleared.Add(other.control); }
                }
            }
        }

        return new RebindResult { outcome = RebindOutcome.Bound, clearedControls = cleared };
    }

    public void Cancel()
    {
        _operation?.Cancel();
    }

    public void Clear(string control, InputDeviceKind device)
    {
        if (!RebindableControls.TryGet(control, out var rebindable) ||
            !_actionsByName.TryGetValue(rebindable.action, out var action)) { return; }

        InputSystemBindingSlots.FindSlot(action, control, InputSystemBindingSlots.GetGroup(device), _slot);
        foreach (var index in _slot) { action.ApplyBindingOverride(index, ClearedPath); }
    }

    public void ResetAll()
    {
        Cancel();
        _actions.RemoveAllBindingOverrides();
    }

    private void Finish(RebindOutcome outcome, List<string> cleared, Action<RebindResult> onComplete)
    {
        _operation?.Dispose();
        _operation = null;

        RestoreMaps();
        onComplete?.Invoke(new RebindResult { outcome = outcome, clearedControls = cleared });
    }

    private void DisableMaps()
    {
        _disabledMaps = new List<InputActionMap>();
        foreach (var map in _actions.actionMaps)
        {
            if (map.enabled)
            {
                _disabledMaps.Add(map);
                map.Disable();
            }
        }
    }

    private void RestoreMaps()
    {
        if (_disabledMaps == null) { return; }

        foreach (var map in _disabledMaps) { map.Enable(); }
        _disabledMaps = null;
    }
}
