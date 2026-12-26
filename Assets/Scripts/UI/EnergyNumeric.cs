using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class EnergyNumeric : ValueBar
{
    public Text text;
    public Sprite noItem;
    public Image icon;
    public Player player;
    private PlayerWeaponWheel _weaponWheel;
    private PlayerItems _items;
    private PlayerRegen _regen;
    private bool _setup;

    public IEnumerator Start()
    {
        while (!player.started) { yield return null; }
        Setup();
    }

    private void Setup()
    {
        _setup = true;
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

    private void OnEnable()
    {
        if (player && player.started && !_setup) { Setup(); }
    }

    protected override void Update()
    {
        base.Update();

        if (player)
        {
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

            if (_weaponWheel.selected != null)
            {
                icon.color = _weaponWheel.selected.Usable() ? Color.white : Color.gray;
            }
        }
    }

    public void OnDestroy()
    {
        if (player != null)
        {
            _weaponWheel.onSelectedWeaponChanged -= RefreshBar;
            _items.onCollectItem -= RefreshBar;
            player.onRespawn -= RefreshBar;
        }
    }

    protected override float GetValue()
    {
        return player ? player.energy : 0;        
    }

    protected override float GetMaxValue()
    {
        return player ? player.maxEnergy : 0;
    }

    public override void MatchValues()
    {
        text.text = Mathf.CeilToInt(Mathf.Clamp(GetValue(), 0, GetMaxValue())) + "/" + _maxValue;
        bar.rectTransform.sizeDelta = new Vector2(24f * _value / _maxValue, 5);
    }

    protected void RefreshBar()
    {
        _value = GetValue();
        _maxValue = GetMaxValue();
        MatchValues();

        gameObject.SetActive(true);

        if (_weaponWheel.selected == null)
        {
            icon.sprite = noItem;            
            bar.color = new Color32(105, 101, 4, 255);
            gainFlash = new Color32(210, 203, 8, 255);
            lossFlash = gainFlash;
        }
        else
        {            
            icon.sprite = _weaponWheel.selected.icon;
            bar.color = _weaponWheel.selected.barColor * 0.5f;
            gainFlash = _weaponWheel.selected.barColor;
            lossFlash = _weaponWheel.selected.barColor;
        }
    }
}
