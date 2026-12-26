using System;
using UnityEngine;
using System.Linq;

/// <summary>
/// Derives the player's combat and economy stats from base values, collected upgrades, bonuses and
/// item multipliers. Owns only non-serialized state; the results are written back onto the components
/// the rest of the game reads them from - maxHealth, maxEnergy and maxSpeed onto <see cref="Player"/>,
/// attackDelay and projectileStats onto <see cref="PlayerAttack"/>.
/// </summary>
[RequireComponent(typeof(Player))]
public class PlayerStats : MonoBehaviour
{
    private Player _player;
    private PlayerAttack _attack;
    private PlayerItems _items;
    private PlayerWallet _wallet;
    private PlayerMapTracker _mapTracker;
    private Flasher _flasher;

    //The overlay refreshes once per frame rather than once per recalculation: a single shot runs four
    //of these, and CalculatePreAttack runs on every shot.
    private bool _dirty;
    public Action onSetStats;

    //Authored per prefab, because Deathmatch starts players with more.
    [SerializeField] private float _startingHealth = Constants.startingHealth;
    [SerializeField] private float _startingEnergy = Constants.startingEnergy;

    //The upgrade counters the formulas below run on. Minor item pickups, shrines and the debug menu
    //move them; the save game restores them. Not serialized, because a prefab always starts at zero.
    private int _healthUps;
    public int healthUps
    {
        get => _player && _player.sharedHealth != null ? _player.sharedHealth.healthUps : _healthUps;
        set { if (_player && _player.sharedHealth != null) { _player.sharedHealth.healthUps = value; } else { _healthUps = value; } }
    }
    public int energyUps { get; set; }
    public int damageUps { get; set; }
    public int attackUps { get; set; }
    public int speedUps { get; set; }
    public int shotSpeedUps { get; set; }

    /// <summary>maxSpeed as a multiple of the starting speed, for moves that scale off it.</summary>
    public float speedRatio { get; set; }

    //Health
    public float baseMaxHealth { get; set; }
    public float itemHealthMultiplier { get; set; } = 1;

    //Energy
    public float baseMaxEnergy { get; set; }
    public float itemEnergyMultiplier { get; set; } = 1;
    public float energyRegenTimeMod { get; set; } = 1f;

    //Damage
    public float baseDamage { get; set; } = 3.5f;
    public float baseExplosionDamage { get; set; }
    public float itemDamageMultiplier { get; set; } = 1;

    private float _bonusDamage;
    public float bonusDamage
    {
        get => _bonusDamage;
        set
        {
            _bonusDamage = value;
            CalculateDamage();
        }
    }

    private float _damageMultiplier = 1f;
    public float damageMultiplier => _damageMultiplier;

    //Attack
    public float baseAttackDelay { get; set; }

    private int _bonusAttack;
    public int bonusAttack
    {
        get => _bonusAttack;
        set
        {
            _bonusAttack = value;
            CalculateAttackDelay();
        }
    }

    public float chargeTime { get; private set; } = 1.75f;

    //Speed
    public float baseMaxSpeed { get; set; }

    private float _bonusSpeed;
    public float bonusSpeed
    {
        get => _bonusSpeed;
        set
        {
            _bonusSpeed = value;
            CalculateMaxSpeed();
        }
    }

    //Projectile Speed
    public float baseProjectileSpeed { get; set; } = 16;

    private float _shotSpeedModifier;
    public float shotSpeedModifier => _shotSpeedModifier;

    private float _bonusShotSpeed;
    public float bonusShotSpeed
    {
        get => _bonusShotSpeed;
        set
        {
            _bonusShotSpeed = value;
            CalculateShotSpeed();
        }
    }

    //Projectile Size
    public float baseProjectileSizeMod { get; set; } = 1;
    public float itemShotSizeMultiplier { get; set; } = 1;

    private float _bonusProjectileSizeMod;
    public float bonusShotSizeMod
    {
        get => _bonusProjectileSizeMod;
        set
        {
            _bonusProjectileSizeMod = value;
            CalculateShotSpeed(); //ShotSpeed, not ShotSize - looks wrong, but changing it changes the game
        }
    }

    public float blessingTimeMod { get; set; } = 1f;
    
    private void Awake()
    {
        _player = GetComponent<Player>();
        _attack = GetComponent<PlayerAttack>();
        _items = GetComponent<PlayerItems>();
        _wallet = GetComponent<PlayerWallet>();
        _mapTracker = GetComponent<PlayerMapTracker>();
        _flasher = GetComponent<Flasher>();
        ResetToDefaults();
    }

    /// <summary>Back to the values an item-less player has.</summary>
    public void ResetToDefaults()
    {
        baseDamage = Constants.startingDamage;
        baseMaxEnergy = _startingEnergy;
        baseMaxHealth = _startingHealth;
        if (SaveGameManager.activeGame != null) { baseMaxHealth *= StartingHealthMultiplier(SaveGameManager.activeGame.gameMode); }
        baseMaxSpeed = Constants.startingMaxSpeed;
        baseAttackDelay = Constants.startingAttackDelay;
        baseProjectileSpeed = Constants.startingProjectileSpeed;
        baseProjectileSizeMod = 1;
        energyRegenTimeMod = 1;
        itemHealthMultiplier = 1;
        itemEnergyMultiplier = 1;
        itemDamageMultiplier = 1;
        itemShotSizeMultiplier = 1;
        blessingTimeMod = 1;
    }

    public static float StartingHealthMultiplier(GameMode mode) =>
        mode == GameMode.TrueCoOp ? 1 + (Constants.trueCoOpPlayers - 1) * Constants.healthPerExtraPlayer : 1;

    public static float ComputeMaxHealth(float baseMaxHealth, int healthUps, float itemHealthMultiplier) =>
        Mathf.Clamp(baseMaxHealth + healthUps * Constants.healthTankAmount, 1, 999) * itemHealthMultiplier;

    public static float ComputeMaxEnergy(float baseMaxEnergy, int energyUps, float itemEnergyMultiplier) =>
        Mathf.Clamp(baseMaxEnergy + energyUps * Constants.energyModuleAmount, 1, 999) * itemEnergyMultiplier;

    public void CalculateMaxHealthAndEnergy()
    {
        _player.maxHealth = ComputeMaxHealth(baseMaxHealth, healthUps, itemHealthMultiplier);
        _player.maxEnergy = ComputeMaxEnergy(baseMaxEnergy, energyUps, itemEnergyMultiplier);
        _player.health = Mathf.Clamp(_player.health, 0, _player.maxHealth);
        _player.energy = Mathf.Clamp(_player.energy, 0, _player.maxEnergy);

        MarkDirty();

        if (_player.maxHealth >= 20) AchievementManager.instance.TryEarnAchievement(AchievementID.PowerShield);
    }

    public static float ComputeMaxSpeed(float baseMaxSpeed, int speedUps, bool spiderForm,
        bool empireHelm, float mapCompletion, bool artificeMode, int greenScrap, float bonusSpeed,
        bool energyBoots, float energy, float maxEnergy)
    {
        float maxSpeed;
        if (spiderForm)
        {
            maxSpeed = baseMaxSpeed * 1.25f + speedUps * Constants.speedModuleAmount;
        }
        else
        {
            maxSpeed = baseMaxSpeed + speedUps * Constants.speedModuleAmount;
        }

        if (empireHelm) { maxSpeed += Mathf.Lerp(0, 3, mapCompletion); }

        if (artificeMode)
        {
            maxSpeed += greenScrap * Constants.speedModuleAmount;
        }

        maxSpeed += bonusSpeed;

        if (energyBoots)
        {
            var delta = (energy / maxEnergy);
            var max = maxEnergy / 3f;
            maxSpeed += Mathf.Lerp(0, max, delta);
        }

        return Mathf.Clamp(maxSpeed, 1, 34);
    }

    public void CalculateMaxSpeed()
    {
        var maxSpeed = ComputeMaxSpeed(baseMaxSpeed, speedUps, _player.spiderForm,
            _items.empireHelm, _mapTracker.mapCompletion, _items.artificeMode,
            _wallet.greenScrap, _bonusSpeed,
            _items.energyBoots, _player.energy, _player.maxEnergy);

        _player.maxSpeed = maxSpeed;

        speedRatio = maxSpeed / Constants.startingMaxSpeed;

        if (maxSpeed >= 17) { AchievementManager.instance.TryEarnAchievement(AchievementID.BuzzsawShell); }

        MarkDirty();
    }

    public static float ComputeShotSpeed(float baseProjectileSpeed, float shotSpeedModifier,
        float bonusShotSpeed, bool empireHelm, float mapCompletion, bool healthBooster,
        bool artificeMode, int grayScrap, float health, float maxHealth)
    {
        var speed = Mathf.Clamp(baseProjectileSpeed + shotSpeedModifier + bonusShotSpeed, 0.05f, 99);

        if (empireHelm) { speed += Mathf.Lerp(0, 3, mapCompletion); }

        if (healthBooster)
        {
            float max, delta;
            if (artificeMode)
            {
                delta = (grayScrap / 99f);
                max = 8;
            }
            else
            {
                delta = (health / maxHealth);
                max = maxHealth / 4f;
            }
            speed += Mathf.Lerp(0, max, delta);
        }

        return speed;
    }

    public void CalculateShotSpeed()
    {
        _shotSpeedModifier = shotSpeedUps * 1.5f;

        var speed = ComputeShotSpeed(baseProjectileSpeed, _shotSpeedModifier, _bonusShotSpeed,
            _items.empireHelm, _mapTracker.mapCompletion, _items.healthBooster,
            _items.artificeMode, _wallet.grayScrap, _player.health, _player.maxHealth);

        _attack.projectileStats.speed = speed;

        if (_attack.projectileStats.speed >= 22 && AchievementManager.instance)
        {
            AchievementManager.instance.TryEarnAchievement(AchievementID.Phaserang);
        }

        MarkDirty();
    }

    public static float ComputeShotSize(float baseProjectileSizeMod, float bonusProjectileSizeMod,
        float itemShotSizeMultiplier, bool blackKey, float health, float maxHealth,
        bool scrapBooster, int grayScrap)
    {
        var sizeMod = baseProjectileSizeMod + bonusProjectileSizeMod;

        if (blackKey)
        {
            var healthDelta = 1 - (health / maxHealth);
            sizeMod += Mathf.Lerp(0, 2, healthDelta);
        }

        if (scrapBooster)
        {
            var scrapDelta = (grayScrap / 99f);
            sizeMod += Mathf.Lerp(0, 2, scrapDelta);
        }

        return 1 * sizeMod * itemShotSizeMultiplier;
    }

    public void CalculateShotSize()
    {
        _attack.projectileStats.size = ComputeShotSize(baseProjectileSizeMod, _bonusProjectileSizeMod,
            itemShotSizeMultiplier, _items.blackKey, _player.health, _player.maxHealth,
            _items.scrapBooster, _wallet.grayScrap);

        MarkDirty();
    }

    public static (float damage, float damageMultiplier) ComputeDamage(float baseDamage, int damageUps,
        float bonusDamage, float itemDamageMultiplier, bool artificeMode, int redScrap,
        bool empireHelm, float mapCompletion, bool blackKey, float health, float maxHealth,
        bool scrapBooster, int grayScrap)
    {
        var damage = baseDamage;
        float damageMultiplier;
        if (artificeMode)
        {
            damageMultiplier = Mathf.Clamp(1 + Constants.damageModuleMultiplier * (damageUps + redScrap), 0.1f, 99);
            damage += Constants.damageModuleBonus * (damageUps + redScrap);
        }
        else
        {
            damageMultiplier = Mathf.Clamp(1 + Constants.damageModuleMultiplier * damageUps, 0.1f, 99);
            damage += Constants.damageModuleBonus * damageUps;
        }

        damage += bonusDamage;

        if (empireHelm) { damage += Mathf.Lerp(0, 3, mapCompletion); }

        if (blackKey)
        {
            var healthDelta = 1 - (health/maxHealth);
            damageMultiplier += Mathf.Lerp(0,1, healthDelta);
            damage += Mathf.Lerp(0,8,healthDelta);
        }

        if (scrapBooster)
        {
            var scrapDelta = (grayScrap / 99f);
            damageMultiplier += Mathf.Lerp(0, 1, scrapDelta);
            damage += Mathf.Lerp(0, 8, scrapDelta);
        }

        return (Mathf.Clamp(damage * itemDamageMultiplier, 0.1f, 999), damageMultiplier);
    }

    public void CalculateDamage()
    {
        var (damage, multiplier) = ComputeDamage(baseDamage, damageUps, _bonusDamage,
            itemDamageMultiplier, _items.artificeMode, _wallet.redScrap,
            _items.empireHelm, _mapTracker.mapCompletion,
            _items.blackKey, _player.health, _player.maxHealth,
            _items.scrapBooster, _wallet.grayScrap);

        _damageMultiplier = multiplier;
        _attack.projectileStats.damage = damage;
        _attack.projectileStats.explosionDamage = baseExplosionDamage * _damageMultiplier;

        if(_attack.projectileStats.damage >= 8 && AchievementManager.instance)
        {
            if(_attack.projectileStats.damageType.HasFlag(DamageType.Explosive))
            {
                AchievementManager.instance.TryEarnAchievement(AchievementID.Kaboomerang);
            }
        }

        MarkDirty();
    }

    public static (float attackDelay, float chargeTime) ComputeAttackDelay(float baseAttackDelay,
        int playerAttackUps, int bonusAttack, bool artificeMode, int blueScrap,
        bool empireHelm, float mapCompletion, bool healthBooster, int grayScrap,
        float health, float maxHealth)
    {
        var attackDelay = baseAttackDelay;
        var chargeMod = 1f;
        var attackUps = artificeMode ? playerAttackUps + blueScrap : playerAttackUps;
        attackUps += bonusAttack;

        if (empireHelm) { attackUps += Mathf.RoundToInt(Mathf.Lerp(0, 3, mapCompletion)); }

        if (healthBooster)
        {
            float max, delta;
            if (artificeMode)
            {
                delta = (grayScrap / 99f);
                max = 8;
            }
            else
            {
                delta = (health / maxHealth);
                max = maxHealth / 4f;
            }
            attackUps += (int)Mathf.Lerp(0, max, delta);
        }

        //each up multiplies the delay by 0.88; a negative total divides by it the same number of times
        for (var i = 0; i < Mathf.Abs(attackUps); i++)
        {
            if (attackUps > 0)
            {
                attackDelay *= 0.88f;
                chargeMod *= 0.88f;
            }
            else
            {
                attackDelay /= 0.88f;
                chargeMod /= 0.88f;
            }
        }

        return (Mathf.Clamp(attackDelay, 0.05f, 10), 1.75f * chargeMod);
    }

    public void CalculateAttackDelay()
    {
        var (attackDelay, charge) = ComputeAttackDelay(baseAttackDelay, attackUps, _bonusAttack,
            _items.artificeMode, _wallet.blueScrap,
            _items.empireHelm, _mapTracker.mapCompletion,
            _items.healthBooster, _wallet.grayScrap, _player.health, _player.maxHealth);

        _attack.attackDelay = attackDelay;
        chargeTime = charge;

        if (_attack.attackDelay < 0.2 && AchievementManager.instance)
        {
            if (_attack.projectileStats.damageType.HasFlag(DamageType.Fire))
            {
                AchievementManager.instance.TryEarnAchievement(AchievementID.HellfireCannon);
            }
        }

        MarkDirty();
    }

    public void CalculateAll()
    {
        CalculateMaxHealthAndEnergy();
        CalculateAttackDelay();
        CalculateMaxSpeed();
        CalculateDamage();
        CalculateShotSpeed();
        CalculateShotSize();
    }

    public void ShuffleStats()
    {
        var healthPercent = _player.health / _player.maxHealth;
        var energyPercent = _player.energy / _player.maxEnergy;
        var allCollected = damageUps + attackUps + shotSpeedUps +
            healthUps + energyUps + speedUps;
        var unEventSplit = Constants.UnevenSplit(allCollected, 6, new MicrosoftRandom());
        damageUps = unEventSplit[0];
        attackUps = unEventSplit[1];
        shotSpeedUps = unEventSplit[2];
        healthUps = unEventSplit[3];
        energyUps = unEventSplit[4];
        speedUps = unEventSplit[5];

        _flasher.StartMultiColorFlash(0.2f, Constants.moduleColors.Values.ToArray(), 0.5f, true);

        CalculateMaxHealthAndEnergy();
        _player.health = _player.maxHealth * healthPercent;
        _player.energy = _player.maxEnergy * energyPercent;

        CalculateAll();
    }

    private void MarkDirty()
    {
        _dirty = true;
    }

    private void LateUpdate()
    {
        if (!_dirty) { return; }
        _dirty = false;
        onSetStats?.Invoke();
    }
}
