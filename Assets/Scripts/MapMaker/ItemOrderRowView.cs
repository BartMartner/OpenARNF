using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One slot of the item order: its index, the item, whether a room holds it when that is known, and move and
/// remove buttons. An item the slot cannot hold is shown in the invalid colour.
/// </summary>
public sealed class ItemOrderRowView : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _index;
    [SerializeField] private ChoiceButton _item;
    [SerializeField] private TextMeshProUGUI _placed;
    [SerializeField] private Button _up;
    [SerializeField] private Button _down;
    [SerializeField] private Button _remove;
    [SerializeField] private Color _placedColor = new(0.6f, 0.62f, 0.66f);
    [SerializeField] private Color _missingColor = new(1f, 0.47f, 0.4f);
    [SerializeField] private Color _invalidColor = new(1f, 0.47f, 0.4f);

    private Color? _itemColor;

    public void Bind(int index, int count, IList<string> items, int item, bool? placed, Action<int> pick, Action up,
        Action down, Action remove, bool invalid = false)
    {
        _index.text = index.ToString();
        _item.Set(items, item, pick);
        _itemColor ??= _item.label.color;
        _item.label.color = invalid ? _invalidColor : _itemColor.Value;
        _placed.gameObject.SetActive(placed.HasValue);
        _placed.text = placed == true ? "placed" : "none";
        _placed.color = placed == true ? _placedColor : _missingColor;

        _up.interactable = index > 0;
        _down.interactable = index < count - 1;
        Rewire(_up, up);
        Rewire(_down, down);
        Rewire(_remove, remove);
    }

    private static void Rewire(Button button, Action action)
    {
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(() => action());
    }
}
