using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>One option in the <see cref="ChoicePopup"/>.</summary>
public sealed class ChoiceRowView : MonoBehaviour
{
    [SerializeField] private Image _background;
    [SerializeField] private TextMeshProUGUI _label;
    [SerializeField] private Button _button;

    public void Bind(string text, Color color, Action onClick)
    {
        _label.text = text;
        _background.color = color;
        _button.onClick.RemoveAllListeners();
        _button.onClick.AddListener(() => onClick());
    }
}
