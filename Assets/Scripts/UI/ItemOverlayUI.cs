using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public class ItemOverlayUI : MonoBehaviour
{
    public GameObject overlay;
    public Image[] itemIcons;
    public Text health;
    public Text energy;
    public Text damage;
    public Text attack;
    public Text speed;
    public Text shotSpeed;
    public BonusBar[] bonusBars;    
    public Text collectionRate;
    public CanvasGroup minorItems;
    public RectTransform healthBar;
    public RectTransform energyBar;
    public CanvasGroup toast;
    public Text toastText;

    private static readonly List<ItemOverlayUI> _all = new();
    private IEnumerator _toastRoutine;
    private bool _expanded;
    /// <summary>Whose items and stats to show.</summary>
    public Player player;
    private Player _player;
    private PlayerItems _items;
    private PlayerStats _stats;
    private PlayerAttack _attack;
    private PlayerPowers _powers;
    private RectTransform _minorItemsRect;
    private float _defaultAlpha = 0.33f;
    private IEnumerator _statFlash;

    private void OnEnable()
    {
        overlay.gameObject.SetActive(false);
        _all.Add(this);
    }

    private void OnDisable()
    {
        _all.Remove(this);
    }

    /// <summary>Tells one player they got an item, on their screen only, without stopping play.</summary>
    public static void ShowToast(ItemInfo itemInfo, Player collector)
    {
        UISounds.instance.ItemCollect();
        var view = _all.Find(o => o.player == collector);
        if (!view) { return; }
        if (view._toastRoutine != null) { view.StopCoroutine(view._toastRoutine); }
        view._toastRoutine = view.Toast(itemInfo);
        view.StartCoroutine(view._toastRoutine);
    }

    private IEnumerator Toast(ItemInfo itemInfo)
    {
        const float fadeTime = 0.25f;
        toastText.text = "You Got " + itemInfo.fullName + "\n" + itemInfo.description;
        toast.gameObject.SetActive(true);
        toast.alpha = 1;
        yield return new WaitForSeconds(3);
        for (var timer = 0f; timer < fadeTime; timer += Time.deltaTime)
        {
            toast.alpha = 1 - timer / fadeTime;
            yield return null;
        }
        toast.gameObject.SetActive(false);
    }

    public IEnumerator Start()
    {
        while(!PlayerManager.instance)
        {
            yield return null;
        }

        _player = player;
        if (!_player)
        {
            Debug.LogError($"{name} has no player.");
            yield break;
        }

        _stats = _player.GetComponent<PlayerStats>();
        _attack = _player.GetComponent<PlayerAttack>();
        _powers = _player.GetComponent<PlayerPowers>();
        _items = _player.GetComponent<PlayerItems>();
        _stats.onSetStats += SetItems;
        _minorItemsRect = minorItems.GetComponent<RectTransform>();
        if (SaveGameManager.activeSlot != null) { minorItems.alpha = SaveGameManager.activeSlot.statsAlwaysVisible ? _defaultAlpha : 0; }
    }

    public void SetItems()
    {
        if (SaveGameManager.activeSlot != null && !_expanded) { minorItems.alpha = SaveGameManager.activeSlot.statsAlwaysVisible ? _defaultAlpha : 0; }

        if (_player)
        {
            var items = _items.itemsPossessed;
            for (var i = 0; i < itemIcons.Length; i++)
            {
                if (i < items.Count)
                {
                    itemIcons[i].sprite = ItemManager.items[items[i]].icon;
                    itemIcons[i].enabled = true;
                }
                else
                {
                    itemIcons[i].enabled = false;
                }
            }

            health.text = _stats.healthUps + " (" + _player.maxHealth.ToString("0") + ")";
            energy.text = _stats.energyUps + " (" + _player.maxEnergy.ToString("0") + ")";

            damage.text = _stats.damageUps + " (" + _attack.projectileStats.damage.ToString("0.0") + ")";
            damage.color = _stats.bonusDamage == 0 ? Color.white : _stats.bonusDamage > 0 ? Color.green : Color.red;

            if (_attack.attackDelay < 1)
            {
                attack.text = _stats.attackUps + " (" + _attack.attackDelay.ToString(".00") + ")";
            }
            else
            {
                attack.text = _stats.attackUps + " (" + _attack.attackDelay.ToString("0.0") + ")";
            }
            attack.color = _stats.bonusAttack == 0 ? Color.white : _stats.bonusAttack > 0 ? Color.green : Color.red;

            speed.text = _stats.speedUps + " (" + _player.maxSpeed.ToString("0.0") + ")";
            speed.color = _stats.bonusSpeed == 0 ? Color.white : _stats.bonusSpeed > 0 ? Color.green : Color.red;

            shotSpeed.text = _stats.shotSpeedUps + " (" + _attack.projectileStats.speed.ToString("0.0") + ")";
            shotSpeed.color = _stats.bonusShotSpeed == 0 ? Color.white : _stats.bonusShotSpeed > 0 ? Color.green : Color.red;

            if (SaveGameManager.activeGame == null) return;
            var collectRate = (int)(SaveGameManager.activeGame.collectRate * 100);
            collectionRate.text = collectRate + "%";
        }
        else
        {
            foreach (var bar in bonusBars) { bar.gameObject.SetActive(false); }
            foreach (var item in itemIcons) { item.enabled = false; }

            health.text = "0";
            energy.text = "0";
            damage.text = "0";
            attack.text = "0";
            speed.text = "0";
            shotSpeed.text = "0";
        }
    }

    public void Update()
    {
        var numeric = false;
        _defaultAlpha = 0.33f;

        if (SaveGameManager.activeSlot != null)
        {
            numeric = SaveGameManager.activeSlot.numericHealthAndEnergy;
            if(!SaveGameManager.activeSlot.statsAlwaysVisible) { _defaultAlpha = 0; }
        }

        if (numeric && healthBar)
        {
            _minorItemsRect.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Top, 36, 72);
        }
        else if (healthBar)
        {
            float barBottom;
            barBottom = healthBar.rect.yMin;
            if (energyBar && energyBar.rect.yMin < barBottom)
            {                
                barBottom = energyBar.rect.yMin;
            }
            _minorItemsRect.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Top, -(barBottom - 4), 72);
        }

        if (!_expanded && !PauseMenu.instance.visible && _player.controller.GetButtonDown("ExpandMap"))
        {
            SetItems();
            _expanded = true;
            overlay.gameObject.SetActive(true);
            minorItems.alpha = 1f;
        }

        if (_expanded && (_player.controller.GetButtonUp("ExpandMap") || PauseMenu.instance.visible))
        {
            _expanded = false;
            overlay.gameObject.SetActive(false);
            minorItems.alpha = _defaultAlpha;
        }

        foreach (var bar in bonusBars)
        {
            var barWasActive = bar.gameObject.activeInHierarchy;
            bar.gameObject.SetActive(false);
            bar.negBar.fillAmount = 0;
            bar.posBar.fillAmount = 0;

            var bonuses = _powers.tempStatMods.Where(t => t.statType == bar.statType);
            foreach (var bonus in bonuses)
            {
                bar.gameObject.SetActive(true);
                if (!barWasActive || bonus.timeLeft > 0.99)
                {
                    if (_statFlash != null) { StopCoroutine(_statFlash); }
                    _statFlash = StatsFlash();
                    StartCoroutine(_statFlash);
                }
                if (bonus.rank > 0) { bar.posBar.fillAmount = bonus.timeLeft; }
                else { bar.negBar.fillAmount = bonus.timeLeft; }
            }
        }
    }    

    private IEnumerator StatsFlash()
    {
        minorItems.alpha = 1;

        while(!_expanded && minorItems.alpha > _defaultAlpha)
        {
            minorItems.alpha -= Time.deltaTime;
            yield return null;
        }

        minorItems.alpha = _expanded && !PauseMenu.instance.visible ? 1 : _defaultAlpha;
        _statFlash = null;
    }

    private void OnDestroy()
    {
        if(_player)
        {
            _stats.onSetStats -= SetItems;
        }
    }
}
