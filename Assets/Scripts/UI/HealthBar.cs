using UnityEngine;

public class HealthBar : ValueBar
{
    public Player player;
    private Damageable _damageable;
    private PlayerItems _items;
    private PlayerRegen _regen;
    private bool _playerSetup;
    private bool _started;
    public bool started => _started;

    public void Start()
    {
        SetupPlayer();
        _started = true;
    }

    public bool SetupPlayer()
    {
        if (!_playerSetup && player)
        {             
            _playerSetup = true;
            _items = player.GetComponent<PlayerItems>();
            _regen = player.GetComponent<PlayerRegen>();
            _items.onCollectItem += OnCollectItem;
            _damageable = player;
            _value = GetValue();
            _maxValue = GetMaxValue();
            MatchValues();
            return true;
        }

        return false;
    }

    public void UnassignPlayer()
    {
        player = null;
        _items = null;
        _regen = null;
        _playerSetup = false;
    }

    public void OnCollectItem()
    {
        gameObject.SetActive(!_items.artificeMode);
    }

    protected override void Update()
    {
        if (_items.artificeMode)
        {
            gameObject.SetActive(false);
        }

        base.Update();

        if (!_flashing)
        {
            if (player.health <= 3)
            {
                bar.material.SetColor("_FlashColor", Constants.damageFlashColor);
                bar.material.SetFloat("_FlashAmount", Mathf.PingPong(Time.time, 0.5f));
            }
            else if (_regen.bonusRegenerationRate > 0 || _regen.regenerationRate > 0)
            {
                bar.material.SetColor("_FlashColor", Constants.blasterGreen);
                bar.material.SetFloat("_FlashAmount", Mathf.PingPong(Time.time * 0.5f, 0.5f));
            }
            else
            {
                bar.material.SetFloat("_FlashAmount", 0);
            }
        }
    }

    protected override float GetValue()
    {
        if (_damageable)
        {
            return _damageable.health;
        }
        else
        {
            return 0;
        }
    }

    protected override float GetMaxValue()
    {
        if (_damageable)
        {
            return _damageable.maxHealth;
        }
        else
        {
            return 0;
        }
    }

    private void OnDestroy()
    {
        if (player && _items)
        {
            _items.onCollectItem -= OnCollectItem;
        }
    }
}
