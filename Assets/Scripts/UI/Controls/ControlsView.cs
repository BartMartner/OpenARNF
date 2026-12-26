using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The layout of the controls screen. Holds the references the screen state drives.
/// </summary>
public class ControlsView : MonoBehaviour
{
    public Text[] playerTabs;
    public Text[] categoryTabs;
    public Text keyboardColumnHeader;
    public Text gamepadColumnHeader;
    public RectTransform viewport;
    public RectTransform content;
    public Text restoreDefaults;
    public Text back;
    public ControlsRow rowPrefab;
}
