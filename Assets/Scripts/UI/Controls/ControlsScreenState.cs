using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Lets a player view and rebind their keyboard and gamepad controls.
/// </summary>
public class ControlsScreenState : ScreenState
{
    private static readonly Color Unselected = new(0.6f, 0.6f, 0.6f, 1f);
    private const float SelectedScale = 1.2f;
    private const float ListenDelay = 0.1f;
    private const float InputBlockAfterRebind = 0.25f;
    private const int PlayerCount = 4;
    private const int ToggleCursor = 2;
    private const int FirstControlCursor = 3;

    private enum Row
    {
        PlayerTabs,
        CategoryTabs,
        SwapSticks,
        Control,
        RestoreDefaults,
        Back
    }

    public ScreenState previousState;
    public GameObject conventionWarning;
    public ControlsView viewPrefab;

    private ControlsView _view;
    private readonly List<ControlsRow> _rows = new();
    private ControlsRow _toggleRow;
    private int _playerIndex;
    private ControlCategory _category = ControlCategory.Default;
    private int _cursor;
    private int _column;
    private bool _listening;
    private float _inputBlockedUntil;

    private bool conventionMode => SaveGameManager.instance && SaveGameManager.instance.saveFileData != null && SaveGameManager.instance.saveFileData.conventionMode;
    private bool hasKeyboardColumn => GameInput.supportsKeyboard;
    private int rowCount => _rows.Count + FirstControlCursor + 2;

    public override void AppearFinished()
    {
        if (conventionMode)
        {
            conventionWarning.SetActive(true);
            return;
        }

        EnsureView();
        _view.gameObject.SetActive(true);
        _playerIndex = 0;
        _category = ControlCategory.Default;
        _cursor = 0;
        _column = 0;
        _listening = false;
        BuildRows();
        Refresh();
    }

    public override void ReadyUpdate()
    {
        base.ReadyUpdate();

        if (conventionMode)
        {
            if (_controller.GetButtonDown("UICancel")) { Close(); }
            return;
        }

        if (_listening || Time.unscaledTime < _inputBlockedUntil) { return; }

        if (_controller.GetButtonDown("UIDown")) { MoveCursor(1); }
        else if (_controller.GetButtonDown("UIUp")) { MoveCursor(-1); }
        else if (_controller.GetButtonDown("UIRight")) { MoveHorizontal(1); }
        else if (_controller.GetButtonDown("UILeft")) { MoveHorizontal(-1); }
        else if (_controller.GetButtonDown("UISubmit")) { Submit(); }
        else if (_controller.GetButtonDown("UICancel")) { Close(); }
    }

    public void Close()
    {
        if (conventionMode)
        {
            conventionWarning.SetActive(false);
        }
        else
        {
            GameInput.GetPlayer(_playerIndex)?.CancelRebind();
            GameInput.SaveBindings();
            if (SaveGameManager.instance) { SaveGameManager.instance.Save(false, true); }
            GameInput.NotifyBindingsChanged();
        }

        UISounds.instance.Cancel();
        GoToState(previousState);
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        if (_view && !conventionMode) { GameInput.GetPlayer(_playerIndex)?.CancelRebind(); }
        _listening = false;
    }

    private void EnsureView()
    {
        if (_view) { return; }

        _view = Instantiate(viewPrefab, transform);
        _view.gameObject.SetActive(false);

        for (var i = 0; i < _view.playerTabs.Length; i++)
        {
            var index = i;
            AddClick(_view.playerTabs[i], () => SelectPlayer(index));
        }

        for (var i = 0; i < _view.categoryTabs.Length; i++)
        {
            var category = (ControlCategory)i;
            AddClick(_view.categoryTabs[i], () => SelectCategory(category));
        }

        AddClick(_view.restoreDefaults, RestoreDefaults);
        AddClick(_view.back, Close);

        _view.keyboardColumnHeader.gameObject.SetActive(hasKeyboardColumn);
    }

    private static void AddClick(Text text, UnityEngine.Events.UnityAction action)
    {
        var button = text.GetComponent<Button>();
        if (button) { button.onClick.AddListener(action); }
    }

    private void BuildRows()
    {
        foreach (var row in _rows) { Destroy(row.gameObject); }
        _rows.Clear();
        if (_toggleRow) { Destroy(_toggleRow.gameObject); }

        _toggleRow = Instantiate(_view.rowPrefab, _view.content);
        _toggleRow.SetupToggle("Swap Sticks");
        AddClick(_toggleRow.value, ToggleSticks);

        foreach (var control in RebindableControls.GetControls(_category))
        {
            var row = Instantiate(_view.rowPrefab, _view.content);
            row.Setup(control, hasKeyboardColumn);
            var rowIndex = _rows.Count;
            AddSlotClick(row, rowIndex, InputDeviceKind.Keyboard);
            AddSlotClick(row, rowIndex, InputDeviceKind.Gamepad);
            _rows.Add(row);
        }

        LayoutRebuilder.ForceRebuildLayoutImmediate(_view.content);
        _view.content.anchoredPosition = Vector2.zero;
    }

    private void AddSlotClick(ControlsRow row, int rowIndex, InputDeviceKind device)
    {
        row.GetSlot(device).button.onClick.AddListener(() =>
        {
            if (_listening) { return; }

            _cursor = FirstControlCursor + rowIndex;
            _column = GetColumns(row).IndexOf(device);
            Submit();
        });
    }

    private List<InputDeviceKind> GetColumns(ControlsRow row)
    {
        var columns = new List<InputDeviceKind>();
        if (hasKeyboardColumn) { columns.Add(InputDeviceKind.Keyboard); }
        if (row.control.gamepadAssignable) { columns.Add(InputDeviceKind.Gamepad); }
        return columns;
    }

    private ControlsRow GetControlRow(int cursor) => _rows[cursor - FirstControlCursor];

    private Row GetRow(int cursor)
    {
        if (cursor == 0) { return Row.PlayerTabs; }
        if (cursor == 1) { return Row.CategoryTabs; }
        if (cursor == ToggleCursor) { return Row.SwapSticks; }
        if (cursor < FirstControlCursor + _rows.Count) { return Row.Control; }
        return cursor == FirstControlCursor + _rows.Count ? Row.RestoreDefaults : Row.Back;
    }

    private bool IsSelectable(int cursor)
    {
        return GetRow(cursor) != Row.Control || GetColumns(GetControlRow(cursor)).Count > 0;
    }

    private void MoveCursor(int direction)
    {
        do
        {
            _cursor = (_cursor + direction + rowCount) % rowCount;
        }
        while (!IsSelectable(_cursor));

        ClampColumn();
        UISounds.instance.OptionChange();
        RefreshSelection();
    }

    private void ClampColumn()
    {
        if (GetRow(_cursor) != Row.Control) { return; }

        _column = Mathf.Clamp(_column, 0, GetColumns(GetControlRow(_cursor)).Count - 1);
    }

    private void MoveHorizontal(int direction)
    {
        switch (GetRow(_cursor))
        {
            case Row.PlayerTabs:
                SelectPlayer((_playerIndex + direction + PlayerCount) % PlayerCount);
                break;
            case Row.CategoryTabs:
                var categoryCount = System.Enum.GetValues(typeof(ControlCategory)).Length;
                SelectCategory((ControlCategory)(((int)_category + direction + categoryCount) % categoryCount));
                break;
            case Row.SwapSticks:
                ToggleSticks();
                break;
            case Row.Control:
                var columns = GetColumns(GetControlRow(_cursor)).Count;
                var next = _column + direction;
                if (next >= 0 && next < columns)
                {
                    _column = next;
                    UISounds.instance.OptionChange();
                    RefreshSelection();
                }
                break;
        }
    }

    private void SelectPlayer(int index)
    {
        if (index == _playerIndex) { return; }

        GameInput.GetPlayer(_playerIndex)?.CancelRebind();
        _playerIndex = index;
        UISounds.instance.OptionChange();
        Refresh();
    }

    private void SelectCategory(ControlCategory category)
    {
        if (category == _category) { return; }

        _category = category;
        _cursor = Mathf.Min(_cursor, 1);
        _column = 0;
        UISounds.instance.OptionChange();
        BuildRows();
        Refresh();
    }

    private void Submit()
    {
        switch (GetRow(_cursor))
        {
            case Row.SwapSticks:
                ToggleSticks();
                break;
            case Row.Control:
                StartCoroutine(Listen());
                break;
            case Row.RestoreDefaults:
                RestoreDefaults();
                break;
            case Row.Back:
                Close();
                break;
        }
    }

    private void ToggleSticks()
    {
        UISounds.instance.Confirm();
        var player = GameInput.GetPlayer(_playerIndex);
        player.SetSticksSwapped(_category, !player.GetSticksSwapped(_category));
        Refresh();
    }

    private void RestoreDefaults()
    {
        UISounds.instance.Confirm();
        GameInput.GetPlayer(_playerIndex).ResetBindings();
        Refresh();
    }

    private IEnumerator Listen()
    {
        var row = GetControlRow(_cursor);
        var device = GetColumns(row)[_column];
        var slot = row.GetSlot(device);
        var player = GameInput.GetPlayer(_playerIndex);

        _listening = true;
        slot.SetListening(true);
        yield return new WaitForSecondsRealtime(ListenDelay);

        player.BeginRebind(row.control.control, device, result => OnRebindComplete(result, device));
    }

    private void OnRebindComplete(RebindResult result, InputDeviceKind device)
    {
        _listening = false;
        _inputBlockedUntil = Time.unscaledTime + InputBlockAfterRebind;
        if (!_view || !_view.gameObject.activeInHierarchy) { return; }

        Refresh();

        if (result.outcome != RebindOutcome.Bound) { return; }

        UISounds.instance.Confirm();
        foreach (var row in _rows)
        {
            if (result.clearedControls.Contains(row.control.control)) { row.GetSlot(device).StartFlash(); }
        }
    }

    private void Refresh()
    {
        _toggleRow.SetToggleValue(GameInput.GetPlayer(_playerIndex).GetSticksSwapped(_category));
        foreach (var row in _rows) { row.Refresh(_playerIndex); }
        RefreshSelection();
    }

    private void RefreshSelection()
    {
        for (var i = 0; i < _view.playerTabs.Length; i++)
        {
            var current = i == _playerIndex;
            var tab = _view.playerTabs[i];
            tab.color = current ? Color.white : Unselected;
            tab.transform.localScale = current && GetRow(_cursor) == Row.PlayerTabs ? Vector3.one * SelectedScale : Vector3.one;
        }

        for (var i = 0; i < _view.categoryTabs.Length; i++)
        {
            var current = i == (int)_category;
            var tab = _view.categoryTabs[i];
            tab.color = current ? Color.white : Unselected;
            tab.transform.localScale = current && GetRow(_cursor) == Row.CategoryTabs ? Vector3.one * SelectedScale : Vector3.one;
        }

        _toggleRow.SetSelected(GetRow(_cursor) == Row.SwapSticks);

        for (var i = 0; i < _rows.Count; i++)
        {
            var selected = _cursor == FirstControlCursor + i;
            var row = _rows[i];
            row.SetSelected(selected);
            if (selected)
            {
                var columns = GetColumns(row);
                if (columns.Count > 0) { row.GetSlot(columns[_column]).SetSelected(true); }
            }
        }

        SetButtonText(_view.restoreDefaults, GetRow(_cursor) == Row.RestoreDefaults);
        SetButtonText(_view.back, GetRow(_cursor) == Row.Back);
        ScrollToCursor();
    }

    private static void SetButtonText(Text text, bool selected)
    {
        text.color = selected ? Color.white : Unselected;
        text.transform.localScale = selected ? Vector3.one * SelectedScale : Vector3.one;
    }

    private void ScrollToCursor()
    {
        var row = GetRow(_cursor);
        var offset = _view.content.anchoredPosition;

        if (row == Row.PlayerTabs || row == Row.CategoryTabs)
        {
            offset.y = 0;
        }
        else if (row == Row.Control || row == Row.SwapSticks)
        {
            var rect = (RectTransform)(row == Row.SwapSticks ? _toggleRow.transform : GetControlRow(_cursor).transform);
            var top = -(rect.localPosition.y + rect.rect.yMax);
            var bottom = -(rect.localPosition.y + rect.rect.yMin);
            var viewportHeight = _view.viewport.rect.height;
            if (top < offset.y) { offset.y = top; }
            else if (bottom > offset.y + viewportHeight) { offset.y = bottom - viewportHeight; }
        }
        else
        {
            return;
        }

        _view.content.anchoredPosition = offset;
    }
}
