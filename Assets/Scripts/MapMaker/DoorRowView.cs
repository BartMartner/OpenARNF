using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One door of the selected room: where it is, Connect when it is open, otherwise Gate and disconnect buttons and
/// what its gate demands, with the gate editor open beneath when the door is selected.
/// </summary>
public sealed class DoorRowView : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _label;
    [SerializeField] private Button _connect;
    [SerializeField] private Button _gate;
    [SerializeField] private Button _disconnect;
    [SerializeField] private TextMeshProUGUI _describe;
    [SerializeField] private GateEditorView _gateEditor;

    public void Bind(string label, bool joined, bool selected, string describe, Action connect, Action gate,
        Action disconnect)
    {
        _label.text = label;
        _label.fontStyle = selected ? FontStyles.Bold : FontStyles.Normal;

        _connect.gameObject.SetActive(!joined);
        _gate.gameObject.SetActive(joined);
        _disconnect.gameObject.SetActive(joined);
        _describe.gameObject.SetActive(joined);
        _describe.text = describe;

        Rewire(_connect, connect);
        Rewire(_gate, gate);
        Rewire(_disconnect, disconnect);
        _gateEditor.gameObject.SetActive(false);
    }

    /// <summary>Opens the gate editor beneath the door.</summary>
    public GateEditorView OpenGateEditor()
    {
        _gateEditor.gameObject.SetActive(true);
        return _gateEditor;
    }

    private static void Rewire(Button button, Action action)
    {
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(() => action());
    }
}
