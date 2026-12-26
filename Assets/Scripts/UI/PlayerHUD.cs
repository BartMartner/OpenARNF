using UnityEngine;

/// <summary>A player's own HUD panel in split screen, shared by deathmatch and true co-op.</summary>
public class PlayerHUD : MonoBehaviour
{
    public HealthBar healthBar;
    public EnergyBar energyBar;
    public WeaponWheel weaponWheel;
    public ActivatedItemUI activatedItemUI;

    public virtual void AssignPlayer(Player player)
    {
        healthBar.player = player;
        healthBar.gameObject.SetActive(true);
        if (healthBar.started) { healthBar.SetupPlayer(); }

        energyBar.player = player;
        energyBar.gameObject.SetActive(true);
        if (energyBar.started) { StartCoroutine(energyBar.SetupPlayer()); }

        weaponWheel.player = player;
        weaponWheel.gameObject.SetActive(true);

        activatedItemUI.player = player;
        activatedItemUI.gameObject.SetActive(true);
    }

    public virtual void DropPlayer()
    {
        healthBar.UnassignPlayer();
        healthBar.gameObject.SetActive(false);
        energyBar.UnassignPlayer();
        energyBar.gameObject.SetActive(false);
        weaponWheel.player = null;
        weaponWheel.gameObject.SetActive(false);
        activatedItemUI.player = null;
        activatedItemUI.gameObject.SetActive(false);
    }
}
