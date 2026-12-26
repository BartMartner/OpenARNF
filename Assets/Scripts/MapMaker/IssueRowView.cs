using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>One validation issue: severity, room and message. Clicking it, when it names a room, selects that room.</summary>
public sealed class IssueRowView : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _label;
    [SerializeField] private Button _button;

    public void Bind(string text, Action onClick)
    {
        _label.text = text;
        _button.onClick.RemoveAllListeners();
        _button.interactable = onClick != null;
        if (onClick != null) _button.onClick.AddListener(() => onClick());
    }
}
