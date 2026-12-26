using UnityEngine;
using System.Collections;
using UnityEngine.UI;

public class EnergyBar : ValueBar
{
    public Image icon;
    public Image bottom;
    public Sprite noItem;
    public Sprite item;
    public Player player;
    private PlayerWeaponWheel _weaponWheel;
    private PlayerItems _items;
    private PlayerRegen _regen;
    private bool _playerSetup;
    private bool _started;
    public bool started => _started;

    private Color _defaultColor = new Color32(210, 203, 8, 255);

    public IEnumerator Start()
    {
        yield return (StartCoroutine(SetupPlayer()));
        _started = true;
    }

    public IEnumerator SetupPlayer()
    {
        if (!player || _playerSetup) { yield break; }
        while (!player.started) { yield return null; }

        _playerSetup = true;
        _weaponWheel = player.GetComponent<PlayerWeaponWheel>();
        _weaponWheel.onSelectedWeaponChanged += RefreshBar;
        _items = player.GetComponent<PlayerItems>();
        _regen = player.GetComponent<PlayerRegen>();
        _items.onCollectItem += RefreshBar;
        player.onRespawn += RefreshBar;
        _value = GetValue();
        _maxValue = GetMaxValue();
        MatchValues();
        RefreshBar();
    }

    public void UnassignPlayer()
    {
        player = null;
        _items = null;
        _regen = null;
        _playerSetup = false;
    }

    protected override void Update()
    {
        base.Update();

        if (!player || !player.started) return;
        
        if (!_flashing)
        {
            if (_regen.bonusEnergyRegenRate > 0 || _regen.itemEnergyRegenRate > 0)
            {
                bar.material.SetColor("_FlashColor", gainFlash);
                bar.material.SetFloat("_FlashAmount", Mathf.PingPong(Time.time * 0.5f, 0.5f));
            }
            else
            {
                bar.material.SetFloat("_FlashAmount", 0);
            }
        }

        if (_weaponWheel?.selected != null)
        {
            icon.color = _weaponWheel.selected.Usable() ? Color.white : Color.gray;
        }
    }

    public void OnDestroy()
    {
        if (_weaponWheel)
        {
            _weaponWheel.onSelectedWeaponChanged -= RefreshBar;
        }

        if (player == null) return;
        if (_items) { _items.onCollectItem -= RefreshBar; }
        player.onRespawn -= RefreshBar;
    }

    protected override float GetValue()
    {
        return player ? player.energy : 0;
    }

    protected override float GetMaxValue()
    {
        return player ? player.maxEnergy : 0;
    }

    private void RefreshBar()
    {
        _value = GetValue();
        _maxValue = GetMaxValue();
        MatchValues();

        gameObject.SetActive(true);

        if (_weaponWheel?.selected == null)
        {
            icon.sprite = null;
            icon.color = Color.clear;
            bar.color = _defaultColor;
            gainFlash = _defaultColor;
            lossFlash = _defaultColor;
            bottom.sprite = noItem;
        }
        else
        {
            icon.color = Color.white;
            icon.sprite = _weaponWheel.selected.icon;
            bar.color = _weaponWheel.selected.barColor;
            gainFlash = _weaponWheel.selected.barColor;
            lossFlash = _weaponWheel.selected.barColor;
            bottom.sprite = item;
        }
    }
}
