using UnityEngine;

public class MainUICanvas : MonoBehaviour
{
    public GameObject healthAndEnergyBars;
    public GameObject healthAndEnergyNumeric;
    public ItemOverlayUI itemOverlayUI;
    public RectTransform maps;
    public SplitScreenHUD splitScreenHUD;
    /// <summary>Hidden in split screen, where each player's panel has their own.</summary>
    public RectTransform[] singlePlayerOnly;
    /// <summary>Moved into the split screen HUD's shared quadrant.</summary>
    public RectTransform[] shared;

    private bool _splitScreen;

    public SplitScreenHUD UseSplitScreen()
    {
        _splitScreen = true;
        healthAndEnergyBars.SetActive(false);
        healthAndEnergyNumeric.SetActive(false);
        foreach (var piece in singlePlayerOnly) { piece.gameObject.SetActive(false); }

        var hud = Instantiate(splitScreenHUD, transform, false);
        hud.transform.SetAsFirstSibling();
        foreach (var piece in shared) { piece.SetParent(hud.shared, false); }
        return hud;
    }

    public void Awake()
    {
        OnPauseHide();
    }

    public void Start()
    {
        if (PauseMenu.instance)
        {
            PauseMenu.instance.onHide += OnPauseHide;
        }
    }

    public void OnPauseHide()
    {
        if (SaveGameManager.activeSlot != null)
        {
            var numeric = SaveGameManager.activeSlot.numericHealthAndEnergy;
            healthAndEnergyBars.SetActive(!numeric && !_splitScreen);
            healthAndEnergyNumeric.SetActive(numeric && !_splitScreen);
            if (itemOverlayUI) { itemOverlayUI.SetItems(); }
        }
    }

    private void OnDestroy()
    {
        if (PauseMenu.instance)
        {
            PauseMenu.instance.onHide -= OnPauseHide;
        }
    }
}
