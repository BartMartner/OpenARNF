using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Opens or saves a map in <see cref="CustomMaps.Folder"/>: a list of the maps there and a name field. Clicking a
/// map puts its name in the field; the confirm button opens or saves under that name. Lives in the scene,
/// inactive until shown.
/// </summary>
public sealed class MapFileDialog : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _title;
    [SerializeField] private VirtualList _list;
    [SerializeField] private TMP_InputField _name;
    [SerializeField] private Button _confirm;
    [SerializeField] private TextMeshProUGUI _confirmLabel;
    [SerializeField] private Button _cancel;
    [SerializeField] private Color _rowColor = new(0.19f, 0.19f, 0.23f);
    [SerializeField] private Color _pickedRowColor = new(0.25f, 0.4f, 0.6f);

    private List<string> _maps = new();
    private bool _saving;
    private Action<string> _onConfirm;
    private bool _initialized;

    private void Init()
    {
        if (_initialized) return;
        _initialized = true;
        _list.Init(BindRow);
        _confirm.onClick.AddListener(Confirm);
        _cancel.onClick.AddListener(() => gameObject.SetActive(false));
        _name.onValueChanged.AddListener(_ => { _confirm.interactable = Valid(); _list.Rebind(); });
        _name.onSubmit.AddListener(_ => Confirm());
    }

    /// <summary>Asks for a map to open; <paramref name="onOpen"/> receives its path.</summary>
    public void ShowOpen(Action<string> onOpen) => Show(false, "", onOpen);

    /// <summary>Asks for a name to save under, starting from <paramref name="name"/>; <paramref name="onSave"/> receives the path.</summary>
    public void ShowSave(string name, Action<string> onSave) => Show(true, name, onSave);

    private void Show(bool saving, string name, Action<string> onConfirm)
    {
        Init();
        _saving = saving;
        _onConfirm = onConfirm;
        _title.text = saving ? "Save map" : "Open map";
        _confirmLabel.text = saving ? "Save" : "Open";
        _maps = CustomMaps.Paths().Select(CustomMaps.DisplayName).ToList();

        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        _name.SetTextWithoutNotify(name ?? "");
        _confirm.interactable = Valid();
        _list.SetCount(_maps.Count);
        _list.ScrollToTop();
        _name.ActivateInputField();
    }

    private string CleanName => string.Concat(_name.text.Trim().Split(Path.GetInvalidFileNameChars()));

    private bool Valid() => CleanName.Length > 0 && (_saving || _maps.Contains(CleanName, StringComparer.OrdinalIgnoreCase));

    private void Confirm()
    {
        if (!Valid()) return;
        gameObject.SetActive(false);
        Directory.CreateDirectory(CustomMaps.Folder);
        _onConfirm?.Invoke(Path.Combine(CustomMaps.Folder, CleanName + CustomMaps.Extension));
    }

    private void BindRow(GameObject go, int index)
    {
        var map = _maps[index];
        var picked = string.Equals(map, CleanName, StringComparison.OrdinalIgnoreCase);
        go.GetComponent<ChoiceRowView>().Bind(map, picked ? _pickedRowColor : _rowColor, () => _name.text = map);
    }
}
