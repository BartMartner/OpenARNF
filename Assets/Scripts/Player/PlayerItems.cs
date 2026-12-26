using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Events;
using Random = UnityEngine.Random;

/// <summary>
/// Projects the player's major items onto the player. <see cref="MatchItems"/> rebuilds every
/// item-derived value from scratch on each call - <see cref="ResetAbilities"/> wipes the lot, then
/// each item reapplies its own contribution - so collecting and dropping are the same code path and
/// cannot drift apart.
///
/// The bookkeeping sets are what keep that idempotent: an item whose effect is one-shot (a scrap
/// payout, a map reveal) records itself in <see cref="itemsApplied"/>, and one that subscribes to an
/// event records itself in _listenersApplied so the rebuild does not stack duplicates.
/// </summary>
[RequireComponent(typeof(Player))]
[RequireComponent(typeof(PlayerStats))]
[RequireComponent(typeof(PlayerAttack))]
[RequireComponent(typeof(PlayerAiming))]
[RequireComponent(typeof(PlayerPowers))]
[RequireComponent(typeof(PlayerFollowers))]
[RequireComponent(typeof(PlayerWeaponWheel))]
[RequireComponent(typeof(PlayerSpecialMoves))]
[RequireComponent(typeof(PlayerMapTracker))]
[RequireComponent(typeof(PlayerWallet))]
[RequireComponent(typeof(PlayerSpriteMaker))]
[RequireComponent(typeof(Flasher))]
[RequireComponent(typeof(PlayerRegen))]
public class PlayerItems : MonoBehaviour
{
    private bool _blueKey;
    public bool blueKey => _blueKey;
    private bool _blackKey;
    public bool blackKey => _blackKey;
    private bool _scrapBooster;
    public bool scrapBooster => _scrapBooster;
    private bool _healthBooster;
    public bool healthBooster => _healthBooster;
    private bool _energyBoots;
    public bool energyBoots => _energyBoots;
    private bool _empireHelm;
    public bool empireHelm => _empireHelm;

    public bool artificeMode { get; private set; }

    /// <summary>Major items the player holds, not including the activated item.</summary>
    public List<MajorItem> itemsPossessed { get; set; } = new();
    public PlayerActivatedItem activatedItem { get; set; }

    /// <summary>Raised whenever the collection changes, for anything that displays it.</summary>
    public Action onCollectItem;

    private HashSet<MajorItem> _itemsApplied = new();
    public HashSet<MajorItem> itemsApplied { get => _itemsApplied; set => _itemsApplied = value; }
    private readonly HashSet<MajorItem> _listenersApplied = new();

    /// <summary>For items whose effect is a reaction to the player being hit.</summary>
    private readonly Dictionary<MajorItem, Action> _itemHitActions = new();
    private readonly List<SuitBurst> _hurtBursts = new();
    private readonly List<TriggerableEvent> _jumpEvents = new();

    private Player _player;
    private PlayerStats _stats;
    private PlayerAttack _attack;
    private PlayerAiming _aiming;
    private PlayerPowers _powers;
    private PlayerFollowers _followerGroup;
    private PlayerWeaponWheel _weaponWheel;
    private PlayerSpecialMoves _specialMoves;
    private PlayerMapTracker _mapTracker;
    private PlayerWallet _wallet;
    private PlayerSpriteMaker _playerSpriteMaker;
    private Flasher _flasher;
    private PlayerRegen _regen;

    private void Awake()
    {
        _player = GetComponent<Player>();
        _stats = GetComponent<PlayerStats>();
        _attack = GetComponent<PlayerAttack>();
        _aiming = GetComponent<PlayerAiming>();
        _powers = GetComponent<PlayerPowers>();
        _followerGroup = GetComponent<PlayerFollowers>();
        _weaponWheel = GetComponent<PlayerWeaponWheel>();
        _specialMoves = GetComponent<PlayerSpecialMoves>();
        _mapTracker = GetComponent<PlayerMapTracker>();
        _wallet = GetComponent<PlayerWallet>();
        _playerSpriteMaker = GetComponent<PlayerSpriteMaker>();
        _flasher = GetComponent<Flasher>();
        _regen = GetComponent<PlayerRegen>();
    }

    private void OnDestroy()
    {
        if (LayoutManager.instance) { LayoutManager.instance.onTransitionComplete -= OnTransitionComplete; }
        foreach (var e in _jumpEvents) { Destroy(e.gameObject); }
    }

    private void OnTransitionComplete(Player player)
    {
        if (player == _player) { _stats.ShuffleStats(); }
    }

    /// <summary>Drives the equipped activated item.</summary>
    public void Tick(IPlayerInput controller)
    {
        if (activatedItem == null) return;

        if (controller.GetButtonDown("ActivatedItem")) { activatedItem.ButtonDown(); }
        if (controller.GetButton("ActivatedItem")) { activatedItem.Button(); }
        if (controller.GetButtonUp("ActivatedItem")) { activatedItem.ButtonUp(); }
        activatedItem.Update();
    }

    public void RunHitActions()
    {
        if (_hurtBursts.Count > 0)
        {
            var pick = _hurtBursts[Random.Range(0, _hurtBursts.Count)];
            pick.StartBurst();
        }

        foreach (var kvp in _itemHitActions) { kvp.Value(); }
    }

    /// <summary>Fired on every jump, for items that react to one.</summary>
    public void RunJumpActions()
    {
        if(_jumpEvents.Count > 0)
        {
            foreach (var e in _jumpEvents)
            {
                e.StartEvent();
            }
        }
    }

    /// <summary>
    /// Adds the named suit burst if the player has not already got it. The prefab lives at
    /// ItemFX/<paramref name="burstName"/> and the spawned object keeps that name, which is what
    /// <see cref="RemoveHurtBurst"/> finds it by.
    /// </summary>
    private void AddHurtBurst(string burstName)
    {
        var burst = _hurtBursts.Find((b) => b.name == burstName);
        if (burst != null) { return; }

        burst = Instantiate(Resources.Load<SuitBurst>("ItemFX/" + burstName));
        burst.name = burstName;
        burst.player = _player;
        burst.transform.parent = transform;
        burst.transform.localScale = Vector3.one;
        burst.transform.localPosition = Vector3.zero;
        burst.gameObject.SetActive(false);
        _hurtBursts.Add(burst);
    }

    private void RemoveHurtBurst(string burstName)
    {
        var burst = _hurtBursts.Find((b) => b.name == burstName);
        if (burst == null) { return; }

        _hurtBursts.Remove(burst);
        Destroy(burst.gameObject);
    }

    /// <summary>
    /// Strips the player back to no items at all, as Deathmatch does between rounds. Items that
    /// subscribed to an event are removed properly first so nothing is left holding a handler. The
    /// caller still has to <see cref="MatchItems"/> once everything else it resets is gone.
    /// </summary>
    public void Clear()
    {
        foreach (var item in _listenersApplied.ToArray()) { RemoveItem(item, false, false); }

        itemsPossessed.Clear();
        _itemsApplied.Clear();

        Destroy(activatedItem);
        activatedItem = null;

        _itemHitActions.Clear();

        foreach (var burst in _hurtBursts)
        {
            Destroy(burst.gameObject);
        }
        _hurtBursts.Clear();

        foreach (var e in _jumpEvents)
        {
            Destroy(e.gameObject);
        }
        _jumpEvents.Clear();
    }

    public void MatchItems(bool force = false, SpriteMakerMode spriteMakerMode = SpriteMakerMode.Automatic)
    {
        var spriteMakerKey = _playerSpriteMaker.GetKey();
        var energyWeaponCount = _weaponWheel.energyWeapons.Count;

        if (itemsPossessed.Count > 0 || force)
        {
            ResetAbilities();

            var attackSoundsDirty = false;

            var projectileTypes = new HashSet<ProjectileType>();
            var environmentsToReveal = new HashSet<EnvironmentType>();
            var palettes = new List<Texture2D>();

            var itemInfos = new List<MajorItemInfo>();
            foreach (var value in itemsPossessed)
            {
                ItemManager.items.TryGetValue(value, out var itemInfo);

                if (itemInfo == null)
                {
                    Debug.LogWarning("Player possesses item not found in Constants.traversalItemInfos: " + value);
                    continue;
                }

                itemInfos.Add(itemInfo);
            }

            itemInfos = itemInfos.OrderBy((i) => i.decalOrder).ToList();

            _attack.projectileStats.childEffects.Clear();
            _attack.projectileStats.statusEffects.Clear();

            var followerIndex = 0;

            foreach (var itemInfo in itemInfos)
            {
                if (itemInfo.environmentalResistance != 0 &&
                    !_player.environmentalResistances.HasFlag(itemInfo.environmentalResistance))
                {
                    _player.environmentalResistances |= itemInfo.environmentalResistance;
                }

                var itemType = itemInfo.type.ToString();

                if (itemInfo.follower)
                {
                    _followerGroup.AddItemFollower(itemInfo, followerIndex);
                    followerIndex++;
                }

                if (itemInfo.paletteOverride)
                {
                    palettes.Add(Resources.Load<Texture2D>("Palettes/Player/PlayerPalette" + itemType));
                }

                if (itemInfo.armSprite)
                {
                    _playerSpriteMaker.BackArm = itemType;
                    _playerSpriteMaker.FrontArm = itemType;
                }

                if (itemInfo.torsoSprite)
                {
                    _playerSpriteMaker.Torso = itemType;
                }

                if (itemInfo.armDecal)
                {
                    _playerSpriteMaker.ArmDecals.Add(itemType);
                }

                if (itemInfo.headSprite)
                {
                    _playerSpriteMaker.Head = itemType;
                }

                if (itemInfo.legDecal)
                {
                    _playerSpriteMaker.LegDecals.Add(itemType);
                }

                if (itemInfo.legSprite)
                {
                    _playerSpriteMaker.Legs = itemType;
                }

                if (itemInfo.shoulderPadSprite)
                {
                    _playerSpriteMaker.ShoulderPad = itemType;
                }

                if (itemInfo.torsoDecal)
                {
                    _playerSpriteMaker.TorsoDecals.Add(itemType);
                }

                if (itemInfo.projectileType != ProjectileType.Generic)
                {
                    projectileTypes.Add(itemInfo.projectileType);
                }

                if (itemInfo.isEnergyWeapon)
                {
                    if (_weaponWheel.energyWeapons.All(e => e.item != itemInfo.type))
                    {
                        var newWeapon =
                            Instantiate(Resources.Load("EnergyWeapons/" + itemInfo.type)) as PlayerEnergyWeapon;
                        newWeapon.Initialize(_player);
                        _weaponWheel.energyWeapons.Add(newWeapon);
                    }
                }
                else if (itemInfo.ignoreTerrain && !itemInfo.follower)
                {
                    _attack.projectileStats.ignoreTerrain = true;
                }

                if (itemInfo.applyDamageTypeToProjectile && itemInfo.damageType != 0 &&
                    !_attack.projectileStats.damageType.HasFlag(itemInfo.damageType))
                {
                    _attack.projectileStats.damageType |= itemInfo.damageType;
                }

                if (itemInfo.bounce)
                {
                    _attack.projectileStats.bounce = true;
                }

                if (itemInfo.penetrativeShot)
                {
                    _attack.projectileStats.penetrative = true;
                }

                if (itemInfo.homing > _attack.projectileStats.homing)
                {
                    _attack.projectileStats.homing = itemInfo.homing;
                }

                if (itemInfo.homingRadius > _attack.projectileStats.homingRadius)
                {
                    _attack.projectileStats.homingRadius = itemInfo.homingRadius;
                }

                if (itemInfo.projectileChildEffect)
                {
                    _attack.projectileStats.childEffects.Add(itemInfo.projectileChildEffect);
                }

                if (itemInfo.homingArc > _attack.projectileStats.homingArc)
                {
                    _attack.projectileStats.homingArc = itemInfo.homingArc;
                }

                if (itemInfo.damageGainPerSecond != 0)
                {
                    _attack.projectileStats.damageGainPerSecond += itemInfo.damageGainPerSecond;
                }

                if (itemInfo.sizePerSecond != 0)
                {
                    _attack.projectileStats.sizePerSecond += itemInfo.sizePerSecond;
                }

                if (itemInfo.speedMod > 0)
                {
                    _stats.baseProjectileSpeed *= itemInfo.speedMod;
                }

                if (itemInfo.arcShots > 0)
                {
                    _attack.arcShots += itemInfo.arcShots;
                }

                if (itemInfo.fireArc > _attack.fireArc)
                {
                    _attack.fireArc = itemInfo.fireArc;
                }

                if (itemInfo.itemEnergyRegenRate > 0)
                {
                    _regen.itemEnergyRegenRate += itemInfo.itemEnergyRegenRate;
                }

                _followerGroup.MatchItems(itemInfo);
                if (itemInfo.blessingTimeMod > 0)
                {
                    _stats.blessingTimeMod *= itemInfo.blessingTimeMod;
                }

                if (itemInfo.allowHovering)
                {
                    _player.canHover = true;
                    if (itemInfo.hoverTime > _player.hoverTime)
                    {
                        _player.hoverTime = itemInfo.hoverTime;
                    }

                    if (itemInfo.hoverMaxVelocity > _player.hoverMaxVelocity)
                    {
                        _player.hoverMaxVelocity = itemInfo.hoverMaxVelocity;
                    }
                }

                if (itemInfo.projectileStatusEffects != null)
                {
                    for (var i = 0; i < itemInfo.projectileStatusEffects.Length; i++)
                    {
                        var itemEffect = itemInfo.projectileStatusEffects[i];
                        if (itemEffect != null)
                        {
                            var effect = _attack.projectileStats.statusEffects.Find(s => s.type == itemEffect.type);
                            if (effect == null)
                            {
                                effect = StatusEffect.CopyOf(itemEffect);
                                _attack.projectileStats.statusEffects.Add(effect);
                            }
                            else
                            {
                                effect.Stack(itemEffect);
                            }
                        }
                    }
                }

                _player.pickUpRangeBonus += itemInfo.pickUpRangeBonus;
                _regen.regenerationRate += itemInfo.regenerationRate;

                _stats.baseMaxHealth += itemInfo.baseHealthBonus;
                _stats.baseMaxEnergy += itemInfo.baseEnergyBonus;
                _stats.baseMaxSpeed += itemInfo.baseSpeedBonus;
                _stats.baseDamage += itemInfo.baseDamageBonus;
                _stats.baseProjectileSpeed += itemInfo.baseShotSpeedBonus;
                _stats.baseProjectileSizeMod += itemInfo.baseShotSizeBonus;

                if (itemInfo.energyMultiplier != 0)
                {
                    _stats.itemEnergyMultiplier *= itemInfo.energyMultiplier;
                }

                if (itemInfo.healthMultiplier != 0)
                {
                    _stats.itemHealthMultiplier *= itemInfo.healthMultiplier;
                }

                if (itemInfo.damageMultiplier != 0)
                {
                    _stats.itemDamageMultiplier *= itemInfo.damageMultiplier;
                }

                if (itemInfo.shotSizeMultiplier != 0)
                {
                    _stats.itemShotSizeMultiplier *= itemInfo.shotSizeMultiplier;
                }

                if (itemInfo.baseAttackMultiplier != 0)
                {
                    _stats.baseAttackDelay *= itemInfo.baseAttackMultiplier;
                }

                switch (itemInfo.type)
                {
                    case MajorItem.Arachnomorph:
                        if (!_specialMoves.Has<PlayerArachnomorph>())
                        {
                            var spider =
                                Instantiate(Resources.Load("SpecialMoves/Arachnomorph")) as PlayerSpecialMovement;
                            spider.Initialize(_player);
                            _specialMoves.Add(spider);
                        }

                        break;
                    case MajorItem.Slide:
                        if (!_specialMoves.Has<PlayerSlide>())
                        {
                            var slide = Instantiate(Resources.Load("SpecialMoves/Slide")) as PlayerSpecialMovement;
                            slide.Initialize(_player);
                            _specialMoves.Add(slide);
                        }

                        break;
                    case MajorItem.Dash:
                        if (!_specialMoves.Has<PlayerDash>())
                        {
                            var dash = Instantiate(Resources.Load("SpecialMoves/Dash")) as PlayerSpecialMovement;
                            dash.Initialize(_player);
                            _specialMoves.Add(dash);
                        }

                        break;
                    case MajorItem.PhaseShell:
                        if (!_specialMoves.Has<PlayerPhase>())
                        {
                            var phase = Instantiate(Resources.Load("SpecialMoves/Phase")) as PlayerSpecialMovement;
                            phase.Initialize(_player);
                            _specialMoves.Add(phase);
                        }

                        break;
                    case MajorItem.BuzzsawShell:
                        if (!_specialMoves.Has<PlayerBuzzsawShell>())
                        {
                            var hedgehogShell =
                                Instantiate(Resources.Load("SpecialMoves/BuzzsawShell")) as PlayerSpecialMovement;
                            hedgehogShell.Initialize(_player);
                            _specialMoves.Add(hedgehogShell);
                        }

                        break;
                    case MajorItem.DiveShell:
                        if (!_specialMoves.Has<PlayerDiveKick>())
                        {
                            var diveKick = Instantiate(Resources.Load("SpecialMoves/DiveKick")) as PlayerDiveKick;
                            diveKick.Initialize(_player);
                            _specialMoves.Add(diveKick);
                        }

                        break;
                    case MajorItem.ViridianShell:
                        if (!_specialMoves.Has<PlayerGravityFlip>())
                        {
                            var gravityFlip =
                                Instantiate(Resources.Load("SpecialMoves/GravityFlip")) as PlayerGravityFlip;
                            gravityFlip.Initialize(_player);
                            _specialMoves.Add(gravityFlip);
                        }

                        break;
                    case MajorItem.DoubleJump:
                        _player.maxAirJumps++;
                        break;
                    case MajorItem.Infinijump:
                        _player.maxAirJumps = 10000;
                        break;
                    case MajorItem.JetPack:
                    {
                        _player.SetHoverParticlePosition(!_player.spiderForm);

                        var p = _player.hoverParticles.main;
                        p.startLifetime = 2;
                    }
                        break;
                    case MajorItem.HoverBoots:
                        if (!itemsPossessed.Contains(MajorItem.JetPack))
                        {
                            _player.SetHoverParticlePosition(false);
                            var p = _player.hoverParticles.main;
                            p.startLifetime = 1;
                        }

                        break;
                    case MajorItem.DeadlockBoots:
                        _player.allowKnockback = false;
                        _player.controller2D.resistConveyorsAndIce = true;
                        break;
                    case MajorItem.PowerJump:
                        _player.maxJumpHeight = 12;
                        _player.timeToJumpApex = (12 / Constants.startingMaxJumpHeight) * Constants.startingJumpTime * 0.9f;
                        if (!_jumpEvents.Find((e) => e.name == "JumpBurst"))
                        {
                            var jumpBurst = new GameObject("JumpBurst").AddComponent<BaseEvent>();
                            jumpBurst.onEventStart = new UnityEvent();
                            jumpBurst.onEventStart.AddListener(_powers.PowerJump);
                            _jumpEvents.Add(jumpBurst);
                        }

                        break;
                    case MajorItem.FragmentShot:
                        _attack.projectileStats.fragment = true;
                        _attack.projectileStats.fragmentStats = new ProjectileFragmentStats()
                        {
                            sizeMod = 0.66f,
                            damageMod = 0.5f,
                            arc = 90,
                            amount = 2,
                            lifeSpan = 2,
                            recursion = 0,
                        };
                        break;
                    case MajorItem.ExplosiveBolt:
                        _attack.attackSound = Resources.Load<AudioClip>("Sounds/Projectiles/ExplosiveBoltShoot");
                        _attack.projectileStats.explosion = Explosion.E16x16;
                        _stats.baseExplosionDamage = 1.5f;
                        break;
                    case MajorItem.FireBolt:
                        _attack.attackSound = Resources.Load<AudioClip>("Sounds/Projectiles/FireBoltShoot");
                        attackSoundsDirty = true;
                        break;
                    case MajorItem.HeatShell:
                        AddHurtBurst("HeatBurst");

                        break;
                    case MajorItem.BrightShell:
                        if (_player.light)
                        {
                            _player.light.sprite = _player.light400;
                        }

                        AddHurtBurst("BrightBurst");

                        break;
                    case MajorItem.BurstPauldrons:
                        AddHurtBurst("BigEnergyBurst");

                        break;
                    case MajorItem.ToxinPauldrons:
                        if (!_itemHitActions.ContainsKey(MajorItem.ToxinPauldrons))
                        {
                            _itemHitActions.Add(MajorItem.ToxinPauldrons, _powers.ToxinPauldrons);
                        }

                        break;
                    case MajorItem.ElectroCharge:
                        _attack.canCharge = true;
                        _attack.chargeColor = Constants.electroYellow;
                        _attack.attackSound = Resources.Load<AudioClip>("Sounds/Projectiles/ElectroBoltShoot");
                        _attack.attackSoundX1p5 = Resources.Load<AudioClip>("Sounds/Projectiles/ElectroBoltShootX1p5");
                        _attack.attackSoundX2 = Resources.Load<AudioClip>("Sounds/Projectiles/ElectroBoltShootX2");
                        attackSoundsDirty = true;
                        break;
                    case MajorItem.CaveMap:
                        if (!_mapTracker.allRevealed && !_itemsApplied.Contains(MajorItem.CaveMap))
                        {
                            _itemsApplied.Add(MajorItem.CaveMap);
                            if (SaveGameManager.activeGame != null)
                            {
                                environmentsToReveal.Add(EnvironmentType.Cave);
                                environmentsToReveal.Add(EnvironmentType.CoolantSewers);
                            }
                        }

                        break;
                    case MajorItem.FactoryMap:
                        if (!_mapTracker.allRevealed && !_itemsApplied.Contains(MajorItem.FactoryMap))
                        {
                            _itemsApplied.Add(MajorItem.FactoryMap);
                            if (SaveGameManager.activeGame != null)
                            {
                                environmentsToReveal.Add(EnvironmentType.Factory);
                                environmentsToReveal.Add(EnvironmentType.CrystalMines);
                            }
                        }

                        break;
                    case MajorItem.BuriedCityMap:
                        if (!_mapTracker.allRevealed && !_itemsApplied.Contains(MajorItem.BuriedCityMap))
                        {
                            _itemsApplied.Add(MajorItem.BuriedCityMap);
                            if (SaveGameManager.activeGame != null)
                            {
                                environmentsToReveal.Add(EnvironmentType.BuriedCity);
                            }
                        }

                        break;
                    case MajorItem.BossMap:
                        if (!_mapTracker.allRevealed && !_itemsApplied.Contains(MajorItem.BossMap))
                        {
                            _itemsApplied.Add(MajorItem.BossMap);
                            _mapTracker.RevealBosses();
                        }

                        break;
                    case MajorItem.ArtifactMap:
                        if (!_mapTracker.allRevealed && !_itemsApplied.Contains(MajorItem.ArtifactMap))
                        {
                            _itemsApplied.Add(MajorItem.ArtifactMap);
                            _mapTracker.RevealArtifacts();
                        }
                        break;
                    case MajorItem.GlitchMap:
                        if (!_itemsApplied.Contains(MajorItem.GlitchMap) && SaveGameManager.activeGame != null)
                        {
                            _itemsApplied.Add(MajorItem.GlitchMap);
                            environmentsToReveal.Add(EnvironmentType.Glitch);

                            if (!_mapTracker.allRevealed)
                            {
                                var activeGame = SaveGameManager.activeGame;
                                var layout = activeGame.layout;
                                var automapSegmentStates = activeGame.automapSegmentStates;
                                foreach (var roomAbstract in layout.roomAbstracts)
                                {
                                    if (roomAbstract.assignedRoomInfo.environmentType == EnvironmentType.Glitch)
                                        continue;
                                    if (roomAbstract.assignedRoomInfo.environmentType == EnvironmentType.BeastGuts &&
                                        !SaveGameManager.beastGutsUnlocked) continue;

                                    if (Random.value > 0.75f || roomAbstract.assignedRoomInfo.environmentType ==
                                        EnvironmentType.Glitch)
                                    {
                                        activeGame.roomsDiscovered.Add(roomAbstract.roomID);

                                        for (var x = 0; x < roomAbstract.width; x++)
                                        {
                                            for (var y = 0; y < roomAbstract.height; y++)
                                            {
                                                var position = new Vector2(roomAbstract.gridPosition.x + x,
                                                    roomAbstract.gridPosition.y - y);
                                                var name = position.ToString();
                                                // Hidden spaces won't be shown by this
                                                if (!automapSegmentStates.ContainsKey(name))
                                                    automapSegmentStates[name] = AutomapSegmentState.Discovered;
                                            }
                                        }
                                    }

                                    _mapTracker.onGridPositionChanged();
                                }
                            }
                        }

                        break;
                    case MajorItem.MasterMap:
                        if (!_mapTracker.allRevealed && !_itemsApplied.Contains(MajorItem.MasterMap))
                        {
                            _itemsApplied.Add(MajorItem.MasterMap);
                            _mapTracker.allRevealed = true;
                            foreach (var e in Enum.GetValues(typeof(EnvironmentType)).Cast<EnvironmentType>())
                            {
                                if (e == EnvironmentType.Glitch || e == EnvironmentType.GreyBox)
                                {
                                    continue;
                                }

                                if (!SaveGameManager.beastGutsUnlocked && e == EnvironmentType.BeastGuts)
                                {
                                    continue;
                                }

                                environmentsToReveal.Add(e);
                            }
                        }

                        break;
                    case MajorItem.ArtificeHelm:
                        artificeMode = true;
                        if (_itemsApplied.Add(MajorItem.ArtificeHelm))
                        {
                            _player.health = _player.maxHealth;
                            _wallet.GainScrap(CurrencyType.Gray, 5);
                        }

                        break;
                    case MajorItem.ScrapCache:
                        if (_itemsApplied.Add(MajorItem.ScrapCache))
                        {
                            _wallet.GainScrap(CurrencyType.Gray, 50);
                        }

                        break;
                    case MajorItem.TheRedKey:
                        _player.maxAirJumps++;
                        break;
                    case MajorItem.TheBlueKey:
                        _blueKey = true;
                        break;
                    case MajorItem.TheBlackKey:
                        _blackKey = true;
                        break;
                    case MajorItem.ScrapBooster:
                        _scrapBooster = true;
                        break;
                    case MajorItem.HealthBooster:
                        _healthBooster = true;
                        break;
                    case MajorItem.EnergyBoots:
                        _energyBoots = true;
                        break;
                    case MajorItem.GlitchShell:
                        if (LayoutManager.instance && !_listenersApplied.Contains(MajorItem.GlitchShell))
                        {
                            LayoutManager.instance.onTransitionComplete += OnTransitionComplete;
                            _listenersApplied.Add(MajorItem.GlitchShell);
                        }

                        if (!_itemsApplied.Contains(MajorItem.GlitchShell))
                        {
                            _stats.healthUps++;
                            _stats.energyUps++;
                            _stats.attackUps++;
                            _stats.damageUps++;
                            _stats.speedUps++;
                            _stats.shotSpeedUps++;
                            _itemsApplied.Add(MajorItem.GlitchShell);
                        }

                        break;
                    case MajorItem.MegaHealth:
                        if (!_itemsApplied.Contains(MajorItem.MegaHealth))
                        {
                            _stats.CalculateMaxHealthAndEnergy();
                            _player.health = _player.maxHealth;
                            _itemsApplied.Add(MajorItem.MegaHealth);
                        }

                        break;
                    case MajorItem.MegaEnergy:
                        if (!_itemsApplied.Contains(MajorItem.MegaEnergy))
                        {
                            _stats.CalculateMaxHealthAndEnergy();
                            _player.energy = _player.maxEnergy;
                            _itemsApplied.Add(MajorItem.MegaEnergy);
                        }

                        break;
                    case MajorItem.CognitiveStabilizer:
                        _player.confused = false;
                        break;
                    case MajorItem.HazardShell:
                        if (!_player.immunities.HasFlag(DamageType.Hazard))
                        {
                            _player.immunities |= DamageType.Hazard;
                        }

                        break;
                    case MajorItem.CrystalShell:
                        var deflector = gameObject.GetComponent<ProjectileDeflector>();
                        if (!deflector)
                        {
                            deflector = gameObject.AddComponent<ProjectileDeflector>();
                        }

                        deflector.deflectSound = Resources.Load<AudioClip>("Sounds/DeflectImpact");
                        deflector.deflectDamage = 0;
                        deflector.deflectDamage |= DamageType.Cold;
                        deflector.deflectDamage |= DamageType.Electric;
                        deflector.deflectDamage |= DamageType.Explosive;
                        deflector.deflectDamage |= DamageType.Fire;
                        deflector.deflectDamage |= DamageType.Generic;
                        deflector.deflectDamage |= DamageType.Mechanical;
                        deflector.radialDeflection = true;
                        deflector.setTeam = _player.team;

                        _player.AddVulnerability(Constants.allDamageTypes);
                        break;
                    case MajorItem.HiveBolt:
                        _attack.AddOnKillEnemy(_powers.HiveBolt);
                        break;
                    case MajorItem.BoltHelm:
                        if (!_listenersApplied.Contains(MajorItem.BoltHelm))
                        {
                            _attack.onBolt += _powers.BoltHelm;
                            _listenersApplied.Add(MajorItem.BoltHelm);
                        }
                        break;
                    case MajorItem.HiveShell:
                        if (!_listenersApplied.Contains(MajorItem.HiveShell))
                        {
                            _player.onHurt.AddListener(_powers.HiveShell);
                            _listenersApplied.Add(MajorItem.HiveShell);
                        }

                        break;
                    case MajorItem.RotaryBolt:
                        _aiming.rotaryShot = true;
                        break;
                    case MajorItem.EmpireHelm:
                        _empireHelm = true;
                        break;
                }
            }

            if (environmentsToReveal.Count > 0)
            {
                _mapTracker.RevealEnvironments(environmentsToReveal);
            }

            _player.SetPalette(palettes.Count > 0 ? _playerSpriteMaker.AveragePalettesHSL(palettes) : null);

            //figure out projectileType
            {
                var pType = Constants.GetPlayerProjectileType(projectileTypes);

                if (pType != _attack.projectileStats.type)
                {
                    if (!DeathmatchManager.instance)
                    {
                        ProjectileManager.instance.ClearProjectiles(new ProjectileType[] { _attack.projectileStats.type });
                    }

                    _attack.projectileStats.type = pType;
                }
            }

            if (attackSoundsDirty)
            {
                _attack.attackSounds.Clear();
                if (_attack.attackSound)
                {
                    _attack.attackSounds[1] = _attack.attackSound;
                }

                if (_attack.attackSoundX1p5)
                {
                    _attack.attackSounds[1.5f] = _attack.attackSoundX1p5;
                }

                if (_attack.attackSoundX2)
                {
                    _attack.attackSounds[2] = _attack.attackSoundX2;
                }
            }

            //TODO: maybe add a bool to check, so this only happens if a new specialMove was added
            _specialMoves.SortByPriority();
        }

        if (AchievementManager.instance)
        {
            if (_followerGroup.assignedCount >= 4)
            {
                AchievementManager.instance.WaitTryEarnAchievement(1, AchievementID.OrbBot);
            }

            if (_weaponWheel.energyWeapons.Count >= 3)
            {
                AchievementManager.instance.WaitTryEarnAchievement(1, AchievementID.GunBot);
            }
        }

        _stats.CalculateAll();
        _player.CalculateJump();
        UpdateTraversalCapabilities();

        if (SaveGameManager.activeGame != null && SaveGameManager.activeGame.gameMode == GameMode.Spooky)
        {
            _playerSpriteMaker.Head = "Skeleton";
            spriteMakerMode = SpriteMakerMode.Force;
        }

        if (spriteMakerMode == SpriteMakerMode.Force ||
            (spriteMakerMode == SpriteMakerMode.Automatic &&
             (energyWeaponCount != _weaponWheel.energyWeapons.Count || spriteMakerKey != _playerSpriteMaker.GetKey())))
        {
            _playerSpriteMaker.MakeSprite();
        }
    }

    private void ResetAbilities()
    {
        _stats.ResetToDefaults();
        _attack.ResetToDefaults();
        _aiming.ResetToDefaults();
        _followerGroup.ResetAbilities();

        _player.maxAirJumps = 0;
        _player.canHover = false;
        _player.hoverTime = 0;
        _player.hoverMaxVelocity = 0;
        _player.allowKnockback = true;

        _playerSpriteMaker.ClearItems();
        _playerSpriteMaker.ClearDecals();

        artificeMode = false;
        _blackKey = false;
        _blueKey = false;
        _scrapBooster = false;
        _healthBooster = false;
        _energyBoots = false;

        _attack.ResetProjectileStats();

        _player.maxJumpHeight = Constants.startingMaxJumpHeight;
        _player.timeToJumpApex = Constants.startingJumpTime;

        _player.pickUpRangeBonus = 0;
        _regen.regenerationRate = 0;
        _regen.itemEnergyRegenRate = 0;
    }

    public void CollectMinorItem(MinorItemType itemType)
    {
        if (itemType == MinorItemType.GlitchModule)
        {
            var list = Constants.allStatModules.ToList();

            var minusOne = list[Random.Range(0, list.Count)];
            list.Remove(minusOne);
            ModifyMinorItemCollection(minusOne, -1, false, false);
            var boost1 = list[Random.Range(0, list.Count)];
            ModifyMinorItemCollection(boost1, 1, false, false);
            var boost2 = list[Random.Range(0, list.Count)];
            ModifyMinorItemCollection(boost2, 1, false, false);

            var colors = new[] { Constants.moduleColors[boost1], Constants.moduleColors[boost2] };
            _flasher.StartMultiColorFlash(0.5f, colors, 0.75f,true);

            if (onCollectItem != null)
            {
                onCollectItem();
            }
        }
        else
        {
            ModifyMinorItemCollection(itemType, 1, true);
        }

        SaveGameManager.instance.Save();
    }

    public void ModifyMinorItemCollection(MinorItemType itemType, int amount, bool callOnCollect, bool flash = true)
    {
        if (itemType == MinorItemType.GlitchScrap) { itemType = GlitchScrapPickUp.GetRandomScrap(); }

        var stat = false;
        var statType = PlayerStatType.Health;

        switch (itemType)
        {
            case MinorItemType.HealthTank:
                stat = true;
                statType = PlayerStatType.Health;
                _stats.healthUps += amount;
                _stats.CalculateMaxHealthAndEnergy();
                _player.health = _player.maxHealth;
                if (artificeMode)
                {
                    _wallet.GainScrap(CurrencyType.Gray, amount * 11);
                }
                break;
            case MinorItemType.EnergyModule:
                stat = true;
                statType = PlayerStatType.Energy;
                _stats.energyUps += amount;
                _stats.CalculateMaxHealthAndEnergy();
                if (amount > 0)
                {
                    _player.energy = _player.maxEnergy;
                }
                break;
            case MinorItemType.DamageModule:
                stat = true;
                statType = PlayerStatType.Damage;
                _stats.damageUps += amount;
                _stats.CalculateDamage();
                break;
            case MinorItemType.AttackModule:
                stat = true;
                statType = PlayerStatType.Attack;
                _stats.attackUps += amount;
                _stats.CalculateAttackDelay();
                break;
            case MinorItemType.SpeedModule:
                stat = true;
                statType = PlayerStatType.Speed;
                _stats.speedUps += amount;
                _stats.CalculateMaxSpeed();
                break;
            case MinorItemType.ShotSpeedModule:
                stat = true;
                statType = PlayerStatType.ShotSpeed;
                _stats.shotSpeedUps += amount;
                _stats.CalculateShotSpeed();
                break;
            case MinorItemType.RedScrap:
                _wallet.GainScrap(CurrencyType.Red, amount);
                if (artificeMode) _stats.CalculateDamage();
                break;
            case MinorItemType.BlueScrap:
                _wallet.GainScrap(CurrencyType.Blue, amount);
                if (artificeMode) _stats.CalculateAttackDelay();
                break;
            case MinorItemType.GreenScrap:
                _wallet.GainScrap(CurrencyType.Green, amount);
                if (artificeMode) _stats.CalculateMaxSpeed();
                break;
            default:
                Debug.LogError("Player Gained Unrecognized MinorItemType");
                break;
        }

        if (flash && Constants.moduleColors.TryGetValue(itemType, out var color))
        {
            _flasher.StartFlash(amount, 0.2f, color, 0.75f, true);
        }

        if (stat)
        {
            var buff = _powers.tempStatMods.FirstOrDefault(b => b.statType == statType && b.rank > 0);
            if (buff != null) { buff.SetToMaxDuration(); }
        }

        if (callOnCollect && onCollectItem != null) { onCollectItem(); }
    }

    public void CollectMajorItem(MajorItem itemType, bool matchItems = true)
    {
        if (ItemManager.items.TryGetValue(itemType, out var info))
        {
            PlayerManager.instance.ItemCollected(itemType);
            if (!itemsPossessed.Contains(itemType))
            {
                if (info.isActivatedItem)
                {
                    activatedItem = Instantiate(Resources.Load($"ActivatedItems/{info.type}")) as PlayerActivatedItem;
                    activatedItem.Initialize(_player);

                    if (SaveGameManager.activeGame != null)
                    {
                        SaveGameManager.activeGame.currentActivatedItem = info.type;
                    }
                }
                else
                {
                    itemsPossessed.Add(itemType);
                    if (matchItems) MatchItems();
                    if (info.isTraversalItem)
                    {
                        foreach (var partner in TraversalItemPartners()) { partner.AddSharedItem(itemType, matchItems); }
                    }
                }

                var activeGame = SaveGameManager.activeGame;
                if (activeGame != null)
                {
                    SaveItems(activeGame);
                    var position = activeGame.PlayerData(_player.saveId);
                    activeGame.SetPosition(_player.saveId, position.lastRoom, transform.position);

                    //activeGame.layout.itemOrder is null in BossRush
                    if (ItemManager.items[itemType].isTraversalItem && activeGame.layout != null && activeGame.layout.itemOrder != null)
                    {
                        var index = activeGame.layout.itemOrder.IndexOf(itemType);
                        if (index > 0)
                        {
                            while (activeGame.traversalItemCollectTimes.Count <= index)
                            {
                                activeGame.traversalItemCollectTimes.Add(0);
                            }
                            activeGame.traversalItemCollectTimes[index] = activeGame.playTime;
                        }
                    }

                    SaveGameManager.instance.Save();
                }

                onCollectItem?.Invoke();
            }
            else
            {
                Debug.LogWarning($"Trying to collect {itemType} and player already has the maximum amount!");
            }
        }
        else
        {
            Debug.LogWarning($"Trying to collect {itemType} and no item info exists for it!");
        }
    }

    /// <summary>The other players' items when traversal items are shared, who get each one as well. Empty otherwise.</summary>
    private IEnumerable<PlayerItems> TraversalItemPartners()
    {
        var manager = PlayerManager.instance;
        if (!manager || !manager.rules.sharesTraversalItems) yield break;

        foreach (var player in manager.players)
        {
            if (player && player != _player) { yield return player.GetComponent<PlayerItems>(); }
        }
    }

    private void AddSharedItem(MajorItem itemType, bool matchItems)
    {
        if (itemsPossessed.Contains(itemType)) return;

        itemsPossessed.Add(itemType);
        if (matchItems) MatchItems();
        if (SaveGameManager.activeGame != null) { SaveItems(SaveGameManager.activeGame); }
    }

    private void SaveItems(SaveGameData activeGame)
    {
        var saved = activeGame.PlayerData(_player.saveId);
        saved.itemsPossessed = itemsPossessed.ToList();
        saved.itemsApplied = new HashSet<MajorItem>(itemsApplied);
        activeGame.SetPlayerData(_player.saveId, saved);
    }

    public bool RerollNontraversalArtifact()
    {
        //implement artifact reroll
        var nonTraversal = itemsPossessed.Where((i) => !ItemManager.items[i].isTraversalItem).ToList();

        if(nonTraversal.Count == 0)
        {
            return false;
        }

        var itemToReroll = nonTraversal[Random.Range(0, nonTraversal.Count)];
        var possibleItems = ItemManager.items.Values.Where((i) => !nonTraversal.Contains(i.type) && i.nontraversalPool).ToList();

        if (LayoutManager.instance && LayoutManager.instance.layout != null)
        {
            var layout = LayoutManager.instance.layout;
            possibleItems.RemoveAll((i) => layout.allNonTraversalItemsAdded.Contains(i.type));
        }

        if (possibleItems.Count <= 0) return true;
        
        var newItem = possibleItems[Random.Range(0, possibleItems.Count)];
        RemoveItem(itemToReroll, false);
        CollectMajorItem(newItem.type);
        Debug.Log($"Rerolled {itemToReroll} into {newItem}");

        return true;
    }

    public ActivatedItemPickUp DropEquippedActiveItem(Vector3 position, Room parentRoom, bool setJustSpawned = true)
    {
        if (!activatedItem) return null;
        
        var roomID = parentRoom && parentRoom.roomAbstract != null ? parentRoom.roomAbstract.roomID : string.Empty;
        var activeGame = SaveGameManager.activeGame;

        if (activeGame == null)
            return activatedItem.Unequip(position, parentRoom ? parentRoom.transform : transform.parent,
                setJustSpawned);
        var looseItemData = new LooseItemData()
        {
            roomID = parentRoom.roomAbstract != null ? parentRoom.roomAbstract.roomID : string.Empty,
            position = position,
            item = activatedItem.item,
        };

        if (activeGame.looseItems.TryGetValue(roomID, out var looseItems))
        {
            looseItems.Add(looseItemData);
        }
        else
        {
            looseItems = new List<LooseItemData>() { looseItemData };
        }
        activeGame.looseItems[roomID] = looseItems;
        SaveGameManager.instance.Save();

        return activatedItem.Unequip(position, parentRoom ? parentRoom.transform : transform.parent, setJustSpawned);

    }

    public int GetPlayerCapabilitiesIndex()
    {
        var layout = LayoutManager.instance ? LayoutManager.instance.layout : null;
        var index = 0;
        if (layout == null) return index;
        
        foreach (var t in layout.itemOrder)
        {
            if(itemsPossessed.Contains(t))
            {
                index++;
            }
            else
            {
                break;
            }
        }
        return index;
    }

    public void RemoveItem(MajorItem item, bool matchItems = true, bool updateTraversal = true)
    {
        if (!itemsPossessed.Contains(item)) return;
        Debug.Log("Removing Item: " + item);

        itemsPossessed.Remove(item);
        var itemInfo = ItemManager.items[item];

        _player.immunities = 0;
        _player.vulnerabilities = 0;

        if (itemInfo.follower)
        {
            var follower = _followerGroup.Find(itemInfo.type);
            if (follower)
            {
                _followerGroup.Remove(follower);
                Destroy(follower.gameObject);
                _followerGroup.ReorderFollowers();
            }
        }

        if (itemInfo.isEnergyWeapon)
        {
            var weapon = _weaponWheel.energyWeapons.Find(e => e.item == itemInfo.type);
            if (weapon)
            {
                _weaponWheel.energyWeapons.Remove(weapon);
                if (_weaponWheel.selected == weapon)
                {
                    _weaponWheel.selectedIndex = 0;
                    _weaponWheel.ClearSelection();
                }
                else if (_weaponWheel.selected)
                {
                    _weaponWheel.selectedIndex = _weaponWheel.energyWeapons.IndexOf(_weaponWheel.selected);
                }

                Destroy(weapon);
            }
        }

        _itemHitActions.Remove(item);
        _itemsApplied.Remove(item);

        switch (itemInfo.type)
        {
            case MajorItem.Arachnomorph:
            {
                _specialMoves.StopIfActive<PlayerArachnomorph>();
                if (_player.spiderForm)
                {
                    _player.ToggleSpiderForm();
                }
                _specialMoves.Remove<PlayerArachnomorph>();
            }
                break;
            case MajorItem.Slide:
            {
                _specialMoves.Remove<PlayerSlide>();
            }
                break;
            case MajorItem.Dash:
            {
                _specialMoves.Remove<PlayerDash>();
            }
                break;
            case MajorItem.PhaseShell:
            {
                _specialMoves.Remove<PlayerPhase>();
            }
                break;
            case MajorItem.DiveShell:
            {
                _specialMoves.Remove<PlayerDiveKick>();
            }
                break;
            case MajorItem.ViridianShell:
            {
                _specialMoves.StopIfActive<PlayerGravityFlip>();
                if (_player.gravityFlipped)
                {
                    _player.FlipGravity();
                }
                _specialMoves.Remove<PlayerGravityFlip>();
            }
                break;
            case MajorItem.PowerJump:
                var burst = _jumpEvents.Find((e) => e.name == "JumpBurst");
                if (burst != null)
                {
                    _jumpEvents.Remove(burst);
                    Destroy(burst.gameObject);
                }

                break;
            case MajorItem.FragmentShot:
                _attack.projectileStats.fragment = true;
                _attack.projectileStats.fragmentStats = new ProjectileFragmentStats()
                {
                    sizeMod = 0.66f,
                    damageMod = 0.5f,
                    arc = 90,
                    amount = 2,
                    lifeSpan = 2,
                    recursion = 0,
                };

                break;
            case MajorItem.ExplosiveBolt:
                _attack.attackSound = Resources.Load<AudioClip>("Sounds/Projectiles/ExplosiveBoltShoot");
                _attack.projectileStats.explosion = Explosion.E16x16;
                _stats.baseExplosionDamage = 1.5f;
                break;
            case MajorItem.FireBolt:
                _attack.attackSound = Resources.Load<AudioClip>("Sounds/Projectiles/FireBoltShoot");
                break;
            case MajorItem.HeatShell:
                RemoveHurtBurst("HeatBurst");
                break;
            case MajorItem.BrightShell:
                RemoveHurtBurst("BrightBurst");
                break;
            case MajorItem.BurstPauldrons:
                RemoveHurtBurst("BigEnergyBurst");
                break;
            case MajorItem.ElectroCharge:
                _attack.canCharge = false;
                _attack.chargeColor = Constants.blasterGreen;
                break;
            case MajorItem.ArtificeHelm:
                artificeMode = false;
                break;
            case MajorItem.TheBlueKey:
                _blueKey = false;
                break;
            case MajorItem.TheBlackKey:
                _blackKey = false;
                break;
            case MajorItem.ScrapBooster:
                _scrapBooster = false;
                break;
            case MajorItem.HealthBooster:
                _healthBooster = false;
                break;
            case MajorItem.EnergyBoots:
                _energyBoots = false;
                break;
            case MajorItem.DeadlockBoots:
                _player.allowKnockback = true;
                _player.controller2D.resistConveyorsAndIce = false;
                break;
            case MajorItem.GlitchShell:
                if (LayoutManager.instance)
                {
                    LayoutManager.instance.onTransitionComplete -= OnTransitionComplete;
                    _listenersApplied.Remove(MajorItem.GlitchShell);
                }

                _stats.healthUps--;
                _stats.energyUps--;
                _stats.attackUps--;
                _stats.damageUps--;
                _stats.speedUps--;
                _stats.shotSpeedUps--;
                break;
            case MajorItem.HazardShell:
                _player.immunities &= ~DamageType.Hazard;
                break;
            case MajorItem.CrystalShell:
                var deflector = GetComponent<ProjectileDeflector>();
                Destroy(deflector);
                _player.RemoveVulnerability(Constants.allDamageTypes);
                break;
            case MajorItem.HiveBolt:
                _attack.RemoveOnKillEnemy(_powers.HiveBolt);
                break;
            case MajorItem.BoltHelm:
                _attack.onBolt -= _powers.BoltHelm;
                _listenersApplied.Remove(MajorItem.BoltHelm);
                break;
            case MajorItem.HiveShell:
                _player.onHurt.RemoveListener(_powers.HiveShell);
                _listenersApplied.Remove(MajorItem.HiveShell);
                break;
            case MajorItem.RotaryBolt:
                _aiming.rotaryShot = false;
                break;
            case MajorItem.EmpireHelm:
                _empireHelm = true;
                break;
        }

        onCollectItem?.Invoke();
        if (matchItems)
        {
            MatchItems(true);
        }
        else if (updateTraversal)
        {
            UpdateTraversalCapabilities();
        }
    }

    public TraversalCapabilities UpdateTraversalCapabilities()
    {
        var capabilities = new TraversalCapabilities
        {
            baseJumpHeight = _player.maxJumpHeight,
            jumps = 1 + _player.maxAirJumps,
            hoverJumpHeight = _player.hoverMaxVelocity * _player.hoverTime,
            waterJumpMod = Constants.startingWaterJumpMod
        };

        var count = itemsPossessed.Count;
        for (var i = 0; i < count; i++)
        {
            var itemInfo = ItemManager.items[itemsPossessed[i]];
            if (!itemInfo.isTraversalItem) continue;
            if (itemInfo.damageType != 0)
            {
                capabilities.damageTypes |= itemInfo.damageType;
            }

            if (itemInfo.environmentalResistance != 0)
            {
                capabilities.environmentalResistance |= itemInfo.environmentalResistance;
            }

            if (itemInfo.ignoreTerrain)
            {
                capabilities.shotIgnoresTerrain = true;
            }

            switch (itemInfo.type)
            {
                case MajorItem.UpDog:
                    var jumpHeightMod = 13 - Constants.startingMaxJumpHeight;
                    capabilities.baseJumpHeight += jumpHeightMod;
                    break;
                case MajorItem.DiveShell:
                    capabilities.waterJumpMod = 1f;
                    break;
                case MajorItem.Arachnomorph:
                    capabilities.canTraverseElevatedSmallGaps = true;
                    capabilities.canTraverseGroundedSmallGaps = true;
                    break;
                case MajorItem.BuzzsawShell:
                case MajorItem.Slide:
                    capabilities.canTraverseGroundedSmallGaps = true;
                    break;
                case MajorItem.PhaseShell:
                    capabilities.canPhaseThroughWalls = true;
                    break;
                case MajorItem.ViridianShell:
                    capabilities.canReverseGravity = true;
                    break;
            }
        }

        _player.traversalCapabilities = capabilities;
        return capabilities;
    }
}
