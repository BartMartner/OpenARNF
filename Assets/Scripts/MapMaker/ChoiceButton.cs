using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A button showing one option of a list; clicking it opens the shared <see cref="ChoicePopup"/> to pick another.
/// </summary>
[RequireComponent(typeof(Button))]
public sealed class ChoiceButton : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _label;

    public TextMeshProUGUI label => _label;

    private IList<string> _options = Array.Empty<string>();
    private int _index;
    private Action<int> _onPick;

    private void Awake()
    {
        GetComponent<Button>().onClick.AddListener(() => ChoicePopup.Show((RectTransform)transform, _options, _index, _onPick));
    }

    /// <summary>Shows <paramref name="index"/> of <paramref name="options"/>; a pick of another calls <paramref name="onPick"/>.</summary>
    public void Set(IList<string> options, int index, Action<int> onPick)
    {
        _options = options;
        _index = index;
        _onPick = onPick;
        _label.text = index >= 0 && index < options.Count ? options[index] : "-";
    }
}
