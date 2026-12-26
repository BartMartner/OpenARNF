using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A yes-or-no question over everything else, its confirm button widened to fit its label. Lives in the scene,
/// inactive until asked.
/// </summary>
public sealed class ConfirmDialog : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _question;
    [SerializeField] private Button _confirm;
    [SerializeField] private TextMeshProUGUI _confirmLabel;
    [SerializeField] private Button _cancel;
    [SerializeField] private float _minConfirmWidth = 120;

    private Action _onConfirm;

    private void Awake()
    {
        _confirm.onClick.AddListener(() =>
        {
            gameObject.SetActive(false);
            _onConfirm?.Invoke();
        });
        _cancel.onClick.AddListener(() => gameObject.SetActive(false));
    }

    public void Ask(string question, string confirmLabel, Action onConfirm)
    {
        _question.text = question;
        _confirmLabel.text = confirmLabel;
        var element = _confirm.GetComponent<LayoutElement>();
        if (element) element.preferredWidth = element.minWidth = Mathf.Max(_minConfirmWidth, _confirmLabel.GetPreferredValues(confirmLabel).x + 24);
        _onConfirm = onConfirm;
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
    }
}
