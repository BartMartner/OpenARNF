//#define ONEHITKILL

using UnityEngine;
using System.Collections;
using System;
using System.Collections.Generic;

[RequireComponent(typeof(PlayerMapTracker))]
[RequireComponent(typeof(PlayerStats))]
[RequireComponent(typeof(PlayerWallet))]
[RequireComponent(typeof(PlayerRegen))]
[RequireComponent(typeof(PlayerFollowers))]
[RequireComponent(typeof(PlayerLookCamera))]
[RequireComponent(typeof(PlayerSaveSync))]
[RequireComponent(typeof(PlayerAiming))]
[RequireComponent(typeof(PlayerAnimatorDriver))]
[RequireComponent(typeof(PlayerWeaponWheel))]
[RequireComponent(typeof(PlayerAttack))]
[RequireComponent(typeof(PlayerPowers))]
[RequireComponent(typeof(PlayerSpecialMoves))]
[RequireComponent(typeof(PlayerItems))]
public class Player : Damageable, IPausable, IHasTeam, IHasVelocity, IReactsToStatusEffect
{
    private static readonly int MorphingIn = Animator.StringToHash("MorphingIn");
    private static readonly int MorphingOut = Animator.StringToHash("MorphingOut");
    private static readonly int Palette = Shader.PropertyToID("_Palette");

    private Team _team = Team.Player;
    public Team team
    {
        get => _team;
        set
        {
            _team = value;
            _attack.SetProjectileTeam(value);
        }
    }

    /// <summary>When set, health and maxHealth read and write this pool instead of this player's own.</summary>
    public SharedHealth sharedHealth { get; set; }

    public override float health
    {
        get => sharedHealth != null ? sharedHealth.health : base.health;
        set { if (sharedHealth != null) { sharedHealth.health = value; } else { base.health = value; } }
    }

    public override float maxHealth
    {
        get => sharedHealth != null ? sharedHealth.maxHealth : base.maxHealth;
        set { if (sharedHealth != null) { sharedHealth.maxHealth = value; } else { base.maxHealth = value; } }
    }

    private bool _started;
    public bool started => _started;

    public Direction facing = Direction.Right;
    private bool _changingFacing;

    public float maxSpeed = 9.25f;
    private PlayerAnimatorDriver _animatorDriver;
    internal bool knockBack { get; private set; }
    public bool inAirFromKnockBack { get; private set; }
    public bool allowKnockback { get; set; } = true;
    private Texture2D _originalPalette;
    private Texture2D _palette;
    public Texture2D palette => _palette;

    [Header("Jumping")]
    public float maxJumpHeight = Constants.startingMaxJumpHeight;
    public float minJumpHeight = Constants.startingMinJumpHeight;
    public float timeToJumpApex = Constants.startingJumpTime;
    public float jumpTimeMod = 1;
    private float _gravity;
    public float gravity => _gravity;
    private float _maxJumpVelocity;
    public float maxJumpVeloctiy => _maxJumpVelocity;
    private float _minJumpVelocity;

    private IEnumerator _headCheck;

    public bool jumping => _state is AirPState { rising: true };
    public string jumpString => _confused ? "Attack" : "Jump";
    public AudioClip jumpSound;
    public AudioClip landingSound;
    public bool spinJumping => _state is SpinPState;
    public Action onSpinJumpStart;
    public Action onSpinJumpEnd;
    public int maxAirJumps;

    private bool mirrorMode { get; set; }
    public bool gravityFlipped { get; private set; }

    private PlayerAiming _aiming;
    private PlayerPowers _powers;
    protected PlayerAttack _attack;
    /// <summary>
    /// Used to limit turning
    /// </summary>
    public string attackString => _confused ? "Jump" : "Attack";

    public bool crouching => _state is CrouchPState;
    public bool justUncrouched => _state is StandPState { justUncrouched: true };
    private static readonly BodyShape k_SpiderShape = new(new Vector2(0, -1f), new Vector2(0.75f, 0.9f));
    private BodyShape _authoredShape;
    /// <summary>The collider the player stands and falls with, unless a state changes it.</summary>
    public BodyShape bodyShape => spiderForm ? k_SpiderShape : _authoredShape;

    protected PlayerItems _items;

    private PlayerState _state;

    [Header("SpecialMovement")]
    protected PlayerSpecialMoves _specialMoves;

    public bool fatigued => _state is FatiguePState;

    [Header("EnergyWeapons")]
    protected PlayerWeaponWheel _weaponWheel;

    [Header("Hovering")]
    public bool canHover;
    public ParticleSystem hoverParticles;
    public AudioSource hoverSound;
    private float _localHoverX;
    //How long the player can hold jump and still get the hover effect
    public float hoverMaxVelocity;
    public float hoverTime;
    private readonly Vector3 _jetPackHoverParticlePosition = new(-0.46f, 0, 0);
    private readonly Vector3 _hoverBootsHoverParticlePosition = new(0.0625f, -0.9375f, 0);

    [Header("Charging")]

    [Header("Conditions")]
    [Tooltip("uxInvincible is used to make the player temporarily invincible. It won't override invincibility granted by items or vice versa")]
    public bool uxInvincible;
    public bool paralyzed;
    public bool slowed;
    private bool _confused;
    public bool confused
    {
        get => _confused;
        set
        {
            var immune = environmentalResistances.HasFlag(EnvironmentalEffect.Confusion);
            if (value == _confused && (!immune || !_confused)) return;
            _confused = !immune && value;

            if (mainCamera) { mainCamera.SetGlitch(_confused); }
            if (MusicController.instance) { MusicController.instance.SetPitch(_confused ? 0.5f : 1f); }
        }
    }    

    [Header("Currency")] 
    private PlayerWallet _wallet;

    [Header("BaseStats")] 
    protected PlayerStats _stats;
    //Energy
    public float energy;
    public float maxEnergy;

    //Input
    private int _playerId;
    /// <summary>Whose save data is this player's: their own if players have their own, otherwise the save's only player.</summary>
    public int saveId => GameRules.current.playersHaveOwnSaveData ? _playerId : 0;

    /// <summary>Whether a menu has this player; in true co-op the other player keeps playing.</summary>
    public bool inMenu => (NPCDialogueManager.instance && NPCDialogueManager.instance.InDialogue(this)) ||
                          (Automap.Of(this) is { gridSelectMode: true });

    public int playerId
    {
        get => _playerId;
        set
        {
            _playerId = value;
            _controller = GameInput.GetPlayer(_playerId);
        }
    }

    private IPlayerInput _controller;
    public IPlayerInput controller
    {
        get => _controller;
        set => _controller = value;
    }

    [Header("Other")]
    public SpriteRenderer light;
    public Sprite light100;
    public Sprite light200;
    public Sprite light400;
    public float pickUpRangeBonus;
    public Action onRespawn;
    public Action onResetAnimatorAndCollision;

    public bool morphing { get; private set; }
    public bool spiderForm { get; private set; }
    public DropType forceDropType;


    [HideInInspector]
    public List<LatchOnPlayer> attachedLatchers = new();
    

    public override Vector3 position => spiderForm ? transform.position + (gravityFlipped ? Vector3.up : Vector3.down) : transform.position;

    public bool teleporting;

    [EnumFlags]
    public EnvironmentalEffect environmentalResistances;
    private BoxCollider2D _boxCollider2D;
    public BoxCollider2D boxCollider2D => _boxCollider2D;

    private PlayerMapTracker _mapTracker;
    //Maybe this should be on the camera? Co-op...

    private PlayerRegen _regen;

    private Material _defaultMaterial;
    public Material defaultMaterial => _defaultMaterial;
    private Material _material;
    public Material material
    {
        get => _material;
        set
        {
            _material = value;
            _originalPalette = _material.GetTexture(Palette) as Texture2D;
        }
    }

    [HideInInspector]
    public Controller2D controller2D;
    public bool grounded => controller2D.bottomEdge.touching;

    public Vector2 velocity { get => _state.velocity;
        set => _state.velocity = value;
    }
    
    internal float minJumpVelocity => _minJumpVelocity;
    internal bool justLanded => _state is GroundedPState { justLanded: true };
    internal float hoverParticleX => _localHoverX;
    
    public AudioSource loopingAudio;

    public GameObject playerDeathParticle;

    [HideInInspector]
    public Vector3 lastSafePosition;
    [HideInInspector]
    public bool lastSafeGravity;

    [Header("Followers")]
    protected PlayerFollowers _followerGroup;
    [Header("Camera")]
    public MainCamera mainCamera;

    private PlayerLookCamera _lookCamera;
    private PlayerSaveSync _saveSync;

    //stored so the -= in OnDestroy and SaveGameManager matches the += made in Start

    public TraversalCapabilities traversalCapabilities;

    private float _lastEnergy;
    
    public bool paused { get; private set; }

#if ARCADE
    public int extraLives
    {
        get
        {
            if (SaveGameManager.instance) { return SaveGameManager.instance.credits; }
            return 0;
        }

        set
        {
            if (SaveGameManager.instance) { SaveGameManager.instance.credits = value; }
        }
    }
#else
    public int extraLives { get; private set; }
#endif

    protected override void Awake()
    {
        base.Awake();

        if (PlayerManager.instance) { PlayerManager.instance.AddPlayer(this); }
        _controller = GameInput.GetPlayer(_playerId);
        //each of these resolves what it needs in its own Awake, so there is no order to get wrong
        _mapTracker = GetComponent<PlayerMapTracker>();
        _stats = GetComponent<PlayerStats>();
        _wallet = GetComponent<PlayerWallet>();
        _regen = GetComponent<PlayerRegen>();
        _followerGroup = GetComponent<PlayerFollowers>();
        _lookCamera = GetComponent<PlayerLookCamera>();
        _saveSync = GetComponent<PlayerSaveSync>();
        _aiming = GetComponent<PlayerAiming>();
        _specialMoves = GetComponent<PlayerSpecialMoves>();
        _powers = GetComponent<PlayerPowers>();
        _attack = GetComponent<PlayerAttack>();
        _animatorDriver = GetComponent<PlayerAnimatorDriver>();
        _weaponWheel = GetComponent<PlayerWeaponWheel>();
        _items = GetComponent<PlayerItems>();
        
        //selecting a weapon restarts the attack timer
        _weaponWheel.onSelectedWeaponChanged += () => _attack.ResetAttackTimer();
        controller2D = GetComponentInChildren<Controller2D>();
        _boxCollider2D = GetComponent<BoxCollider2D>();
        _authoredShape = new BodyShape(_boxCollider2D.offset, _boxCollider2D.size);
        _originalPalette = Resources.Load<Texture2D>("Palettes/Player/PlayerPalette");
        _palette = _originalPalette;
        SetState(new AirPState());
    }

    public void SetState(PlayerState next)
    {
        var previous = _state;
        previous?.Exit(next);
        _state = next;
        _state.OnEnter(this, previous);
    }

    /// <summary>Throws the player upward at <paramref name="velocityY"/>, to full height for up to <paramref name="uncuttableTime"/>.</summary>
    public void Launch(float velocityY, float uncuttableTime, bool resetAirJumps)
    {
        var takeoff = new Takeoff { velocityY = velocityY, uncuttableTime = uncuttableTime, airJumps = resetAirJumps ? 0 : null };
        SetState(spinJumping ? new SpinPState(takeoff) : new AirPState(takeoff));
    }

    protected override void Start()
    {
        base.Start();

        aegisTime = 0.92f;
        if (!mainCamera) { Debug.LogError(name + " has no camera."); }

        if (SaveGameManager.activeGame != null && !DeathmatchManager.instance)
        {
            var activeGame = SaveGameManager.activeGame;
            _saveSync.Load(activeGame);

            _saveSync.StartSaving();

            if (activeGame.gameMode == GameMode.MirrorWorld)
            {
                mirrorMode = true;
                gravityFlipped = mirrorMode;
                _items.CollectMajorItem(MajorItem.ViridianShell, false);
            }

            _items.MatchItems();

            for (var i = 0; i < _saveSync.SavedNanobots(activeGame); i++)
            {
                _followerGroup.SpawnNanobot(transform.position, true);
            }
        }
        else
        {
            _items.MatchItems();
            health = maxHealth;
            energy = maxEnergy;
        }

        _items.onCollectItem += OnCollectItem;

        if (mainRenderer && _material)
        {
            mainRenderer.material = material;
        }
        else
        {
            _material = mainRenderer.material;
        }

        _defaultMaterial = _material;
        _started = true;
    }

    private void OnCollectItem()
    {
        if (AchievementManager.instance &&
         SaveGameManager.activeGame != null &&
         SaveGameManager.activeGame.collectRate >= 1)
        {
            AchievementManager.instance.WaitTryEarnAchievement(1, AchievementID.ThoroughBot);
        }
    }

    public void CalculateJump()
    {
        var modTimeToJumpApex = timeToJumpApex * jumpTimeMod;

        //Makees it difficult to jump out of water with dive shell
        var room = LayoutManager.instance ? LayoutManager.instance.RoomFor(this) : null;
        if (room && room.roomAbstract != null &&
            room.roomAbstract.environmentalEffect.HasFlag(EnvironmentalEffect.Underwater) &&
            _items.itemsPossessed.Contains(MajorItem.DiveShell))
        {
            modTimeToJumpApex *= 1.333f;
        }

        (_gravity, _maxJumpVelocity, _minJumpVelocity) =
            ComputeJump(maxJumpHeight, minJumpHeight, modTimeToJumpApex, spiderForm, gravityFlipped);
    }

    /// <summary>
    /// Jump physics from the authored heights. Spider form scales both the height and the time to
    /// apex by the same factor, which is why it is not simply a slower jump.
    /// </summary>
    public static (float gravity, float maxJumpVelocity, float minJumpVelocity) ComputeJump(
        float maxJumpHeight, float minJumpHeight, float modTimeToJumpApex, bool spiderForm,
        bool gravityFlipped)
    {
        float gravity, maxJumpVelocity, minJumpVelocity;

        if (spiderForm)
        {
            var spiderJumpMod = 0.675f;
            gravity = -(maxJumpHeight * 2 * spiderJumpMod) / Mathf.Pow(modTimeToJumpApex * spiderJumpMod, 2);
            maxJumpVelocity = Mathf.Abs(gravity) * modTimeToJumpApex * spiderJumpMod;
            minJumpVelocity = Mathf.Sqrt(2 * Mathf.Abs(gravity) * (minJumpHeight * spiderJumpMod));
        }
        else
        {
            gravity = -(2 * maxJumpHeight) / Mathf.Pow(modTimeToJumpApex, 2);
            maxJumpVelocity = Mathf.Abs(gravity) * modTimeToJumpApex;
            minJumpVelocity = Mathf.Sqrt(2 * Mathf.Abs(gravity) * minJumpHeight);
        }

        if (gravityFlipped)
        {
            gravity *= -1;
            maxJumpVelocity *= -1;
            minJumpVelocity *= -1;
        }

        return (gravity, maxJumpVelocity, minJumpVelocity);
    }

    public float GetYAxis()
    {
        if(_weaponWheel.wheelToggle) { return 0; }
        var yAxis = controller.GetAxis("Vertical") * (gravityFlipped ? -1 : 1);
        if (mirrorMode) { yAxis *= -1; }
        return confused ? -yAxis : yAxis;
    }

    public float GetXAxis()
    {
        if (_weaponWheel.wheelToggle) { return 0; }
        var xAxis = controller.GetAxis("Horizontal");
        return confused ? -xAxis : xAxis;
    }

    protected override void UpdateAlive()
    {
        _powers.TickModFlash();

        if (energy < 0) { energy = 0; }

        if (_items.energyBoots)
        {
            if (!Mathf.Approximately(energy, _lastEnergy)) { _stats.CalculateMaxSpeed(); }
            _lastEnergy = energy;
        }

        if (_items.artificeMode)
        {
            health = maxHealth;
            if (_wallet.grayScrap <= 0 && !(invincible || uxInvincible)) { StartDeath(); }
        }
        else
        {
            base.UpdateAlive();
        }

        if (Time.timeScale == 0)
        {
            return;
        }

        if (paralyzed)
        {
            JustGravity();
            return;
        }
        
        if (_state.incapacitated)
        {
            _state.Update();
            return;
        }

        if (inMenu) { return; }

        for (var i = _regen.TickHealth(health, maxHealth); i > 0; i--)
        {
            GainHealth(1);
        }

        if (morphing)
        {
            JustGravity();
            return;
        }

        var next = _state.Input();
        if (next != null) { SetState(next); }
        next = _state.Act();
        if (next != null) { SetState(next); }

        _mapTracker.Tick();
        _state.Update();

        _animatorDriver.TickSpeed(AnimationState());
        _animatorDriver.TickParameters(AnimationState());

        for (var i = _regen.TickEnergy(energy, maxEnergy, _stats.energyRegenTimeMod); i > 0; i--)
        {
            GainEnergy(1);
        }

        var input = _state.input;
        _lookCamera.Tick(mainCamera, input.y, input.absY, _state.moving, grounded, _attack.attacking, gravityFlipped);
    }

    internal void TickCombat()
    {
        var input = _state.input;
        _aiming.Tick(input.x, input.y, _state.moving, grounded, input.lockPosition);
        _weaponWheel.Tick(_controller);
        _attack.Tick();
    }

    internal MovementInput ReadMovementInput()
    {
        var input = new MovementInput { lockPosition = _controller.GetButton("LockPosition") };

        _weaponWheel.wheelToggle = _controller.GetButton("WeaponWheel");
        if (!_weaponWheel.wheelToggle)
        {
            input.x = _controller.GetAxis("Horizontal");
            input.x = Mathf.Sin(input.x * Mathf.PI * 0.5f);
            input.y = _controller.GetAxis("Vertical");
        }

        if (gravityFlipped) { input.y = -input.y; }
        if (mirrorMode) { input.y = -input.y; }

        if (_confused)
        {
            input.x = -input.x;
            input.y = -input.y;
        }

        input.absX = Math.Abs(input.x);
        input.absY = Math.Abs(input.y);
        input.crouch = input.y < -0.1f && input.absY - input.absX > 0.1f;
        return input;
    }

    public void SetLastSafePosition()
    {
        if (lastSafePosition != transform.position)
        {
            lastSafePosition = transform.position;
            lastSafeGravity = gravityFlipped;
        }
    }

    internal void JustGravity()
    {
        var minVelocityY = Physics2D.gravity.y * 3;
        _state.velocity.x = 0;
        _state.velocity.y += _gravity * Time.deltaTime;
        _state.velocity.y = Mathf.Clamp(_state.velocity.y, minVelocityY, 100);

        controller2D.Move(_state.velocity * Time.deltaTime);
    }

    private PlayerAnimationState AnimationState() => new()
    {
        activeSpecialMove = _specialMoves.active,
        environmentalResistances = environmentalResistances,
        velocity = _state.velocity,
        facing = facing,
        moving = _state.moving,
        onGround = grounded,
        justLanded = justLanded,
        charging = _attack.charging,
        spiderForm = spiderForm,
        fatigued = fatigued,
        onWall = _state is SpinPState { onWall: true },
        attacking = _attack.attacking,
        slowed = slowed,
        inLiquid = inLiquid,
    };

    public void ResetAnimatorAndCollision()
    {
        ResetShape();
        _state.velocity = Vector2.zero;

        if (hoverParticles) { hoverParticles.Stop(); }
        if (hoverSound) { hoverSound.Stop(); }

        _animatorDriver.Reset(spiderForm);

        if (onResetAnimatorAndCollision != null)
        {
            onResetAnimatorAndCollision();
        }
    }

    //edges are tested after the player's own move; while disabled (Phase), the controller tests them itself
    private void OnEnable() => controller2D.autoTestEdges = false;
    private void OnDisable() => controller2D.autoTestEdges = true;

    private void OnDestroy()
    {
        if (PlayerManager.instance) { PlayerManager.instance.RemovePlayer(this); }
    }

    private void FixedUpdate()
    {
        if (state == DamageableState.Alive && Time.timeScale != 0 && !inMenu)
        {
            _state.FixedUpdate();
        }

        controller2D.TestEdges();
    }

    internal void UpdateFacing(float xAxis)
    {
        var canTurn = (!_specialMoves.active || _specialMoves.active.allowTurning) &&
            !_attack.justAttacked || (_weaponWheel.selected != null && _weaponWheel.selected.allowTurning);
        if (canTurn && !_changingFacing)
        {
            if (xAxis < -0.2f && transform.rotation != Constants.flippedFacing)
            {
                StartCoroutine(ChangeFacing(Direction.Left));
            }
            else if (xAxis > 0.2f && transform.rotation != Quaternion.identity)
            {
                StartCoroutine(ChangeFacing(Direction.Right));
            }
        }
    }

    internal void StartHeadCheck()
    {
        if (_headCheck != null) { return; }
        _headCheck = HeadCheck();
        StartCoroutine(_headCheck);
    }

    //wait 3 frames in case blocks above get destroyed
    //frame 1, reduced to 0 hit points
    //frame 2, die gets called and tilemap is told to update
    //frame 3, tilemap is updated
    private IEnumerator HeadCheck()
    {
        for (var i = 0; i < 3; i++)
        {
            yield return null;
        }
        if (controller2D.collisions.above) { _state.velocity.y = 0; }
        _headCheck = null;
    }

    /// <summary>
    /// Changes the collider. A box that grows keeps the feet planted on the ground, or else the head against a
    /// ceiling.
    /// </summary>
    public void SetShape(BodyShape shape)
    {
        var current = new BodyShape(_boxCollider2D.offset, _boxCollider2D.size);
        var grows = shape.size.y > current.size.y;
        var shift = 0f;
        if (grows && grounded) { shift = Mathf.Max(0, current.bottom - shape.bottom); }
        else if (grows && controller2D.collisions.above) { shift = current.top - shape.top; }

        _boxCollider2D.size = shape.size;
        _boxCollider2D.offset = shape.offset;
        if (shift != 0) { transform.position += (gravityFlipped ? Vector3.down : Vector3.up) * shift; }
        controller2D.UpdateRaycastOrigins();
    }

    /// <summary>Back to the body's own collider, standing or falling, unless the player is incapacitated.</summary>
    private void ResetShape()
    {
        if (!_state.incapacitated) { SetState(grounded ? new StandPState() : new AirPState()); }
        SetShape(bodyShape);
    }

    public bool CanStand(Vector2 offset)
    {
        var trueOffset = _authoredShape.offset + offset;
        if(gravityFlipped)
        {
            trueOffset.y *= -1;
        }

        var point = (Vector2)transform.position + trueOffset;
        var size = _authoredShape.size;
        size.x -= controller2D.skinWidth + float.Epsilon;
        size.y -= controller2D.skinWidth + float.Epsilon;

        var rect = new Rect(point - size *0.5f, size);
        Extensions.DrawSquare(rect, Color.yellow);

        var result = Physics2D.OverlapBoxAll(point, size, 0, controller2D.collisionMask);
        if (result.Length <= 0) return true;
        if (result.Length == 1 && result[0].transform.position.y < transform.position.y)
        {
            return result[0].GetComponent<MovingPlatform>();
        }

        return false;

    }

    public override void StartDeath()
    {
        _specialMoves.DeathStop();
        if (_weaponWheel.selected != null) { _weaponWheel.selected.ImmediateStop(); }
        base.StartDeath();
    }

    public override void EndDeath()
    {
        base.EndDeath();

        StopAllCoroutines();
        _headCheck = null;

        if (hoverParticles) { hoverParticles.Stop(); }
        if (hoverSound) { hoverSound.Stop(); }
        if (_attack.chargingSound) { _attack.chargingSound.Stop(); }
        if (_attack.chargingFX) { _attack.chargingFX.gameObject.SetActive(false); }

        animator.enabled = false;

        StartCoroutine(DeathRoutine());
    }

    protected virtual IEnumerator DeathRoutine()
    {
        Time.timeScale = 0.1f;
        var timer = 0f;
        var time = 1.5f;

        statusEffects.Clear();

        if (NPCDialogueManager.instance && NPCDialogueManager.instance.dialogueActive)
        {
            NPCDialogueManager.instance.HideDialogueScreen(true);
        }

        if (Automap.Of(this) is { } map) { map.CancelGridSelect(); }

        mainRenderer.enabled = true;

        mainRenderer.material.SetColor("_FlashColor", Constants.blasterGreen);

        var activeGame = SaveGameManager.activeGame;
        if (activeGame != null && activeGame.activeSaveRoomPositions.Count <= 0)
        {
            activeGame.playerDead = true;
            SaveGameManager.instance.Save(false, true);
        }

        while (timer < time)
        {
            var progress = (time - timer) / time;
            Time.timeScale = Mathf.Clamp(progress, 0.05f, 1f);
            timer += Time.unscaledDeltaTime;
            mainRenderer.material.SetFloat("_FlashAmount", progress);

            yield return null;
        }
        Time.timeScale = 1;

        DamageLatchers(10000, DamageType.Generic);

        mainRenderer.enabled = false;
        for (var i = 0; i < 3; i++)
        {
            var particleCount = 8f;
            var startingDistance = 0.25f;
            for (var j = 0; j < particleCount; j++)
            {
                var progress = (j / particleCount) * 360 * Mathf.Deg2Rad;
                var particle = Instantiate(playerDeathParticle);
                particle.transform.parent = transform;
                particle.transform.localPosition = new Vector3(Mathf.Sin(progress), Mathf.Cos(progress)) * startingDistance;
            }
            yield return new WaitForSeconds(0.33f);
        }

        yield return new WaitForSeconds(1);

        if (GameRules.current.sharedHealth && this != PlayerManager.instance.player1) { yield break; }

        var validSaveRoom = LayoutManager.instance && activeGame != null && activeGame.activeSaveRoomPositions.Count > 0;

#if ARCADE
        if(!validSaveRoom && extraLives <= 0 && ContinueScreen.instance)
        {
            if (SaveGameManager.instance.saveFileData.freePlay)
            {
                DeathScreen.instance.BackToStartScreen();
                yield break;
            }
            else
            {
                Debug.Log("Show Continue!");
                ContinueScreen.instance.Show(this);
                yield break;
            }
        }
#endif

        if (extraLives > 0)
        {
            UseExtraLife();
        }
        else if (SaveGameManager.instance)
        {
#if ONEHITKILL
            if(LayoutManager.instance)
            {
                LayoutManager.instance.RespawnInLastRoom();
            }
            else
#endif
            if (validSaveRoom)
            {
                LayoutManager.instance.RespawnAtLastSaveRoom();
            }
            else
            {
                _saveSync.StopSaving();
                var slot = SaveGameManager.activeSlot;
                
                if (slot != null && (activeGame == null || activeGame.allowAchievements))
                {
                    if (slot.currentStreak > 0) { slot.currentStreak = 0; }
                    if (slot.currentStreak > short.MinValue) { slot.currentStreak--; }
                    slot.totalDeaths++;

                    if (AchievementManager.instance.TryEarnAchievement(AchievementID.RevenantStation))
                    {
                        while (AchievementScreen.instance.visible) { yield return null; }
                    }
                }

                SaveGameManager.instance.Save();
                DeathScreen.instance.Show();
            }
        }
        else
        {
            DeathScreen.instance.Show();
        }
    }

    public void UseExtraLife()
    {
        extraLives = extraLives - 1;
        Respawn(false);
        var invincibleTime = 3f;
        StartCoroutine(AegisFlash(invincibleTime));
        StartCoroutine(Aegis(invincibleTime));
        SetLastSafePosition();
    }

    public virtual void Respawn(bool fatigue = true)
    {
        StopAllCoroutines();

        knockBack = false;
        inAirFromKnockBack = false;
        SetState(grounded ? new StandPState() : new AirPState());
        _attack.ResetState();
        _aegisActive = false;
        _flasher.ClearFlashing();
        morphing = false;        
        gravityFlipped = mirrorMode;
        spiderForm = false;

        inLiquid = false;
        confused = false;
        slowed = false;
        invincible = false;
        notTargetable = false;

        _changingFacing = false;
        facing = Direction.Right;
        transform.rotation = Quaternion.identity;

        mainRenderer.enabled = true;
        controller2D.enabled = true;
        animator.enabled = true;

        _headCheck = null;
        if (state != DamageableState.Alive)
        {
            if (_items.artificeMode)
            {
                health = maxHealth;
                if (_wallet.grayScrap < 3)
                {
                    _wallet.grayScrap = 3;
                }
            }
            else
            {
                health = maxHealth * 0.5f;
            }
            state = DamageableState.Alive;
            if (fatigue) { SetFatigued(); }
        }

        foreach (var effect in statusEffects.Values)
        {
            effect.Remove();
        }
        statusEffects.Clear();

        var lasers = GetComponentsInChildren<Laser>();
        foreach (var l in lasers) { l.ImmediateStop(); }

        if (_attack.chargingFX)
        {
            var r = _attack.chargingFX.GetComponent<SpriteRenderer>();
            if(r) r.enabled = true;
        }

        if(onRespawn != null)
        {
            onRespawn();
        }

        ResetLight();
        ResetAnimatorAndCollision();
        _specialMoves.ClearActive();
    }

    public virtual bool HurtKnocback(float damage, GameObject source = null, DamageType damageType = DamageType.Generic, bool ignoreAegis = false, bool knockBack = true)
    {
#if ONEHITKILL
        damage = 10000000;
#endif
        var result = base.Hurt(damage, source, damageType, ignoreAegis);

        if (result)
        {
            StartCoroutine(AegisFlash(aegisTime));
            //don't do knockBack or hurtBursts if ignoreAegis is true
            if (!ignoreAegis)
            {
                if (_specialMoves.active == null || _specialMoves.active.allowKnockback)
                {
                    Vector3 direction;
                    if (source)
                    {
                        direction = (Vector3.up + (source.transform.position.x > transform.position.x ? Vector3.left : Vector3.right)).normalized;
                    }
                    else
                    {
                        direction = (Vector3.up - transform.right).normalized;
                    }

                    if (knockBack && allowKnockback && (!LayoutManager.Transitioning(this)))
                    {
                        StartCoroutine(Knockback(direction));
                    }
                }

                _items.RunHitActions();
            }
        }

        return result;
    }

    public override bool Hurt(float damage, GameObject source = null, DamageType damageType = DamageType.Generic, bool ignoreAegis = false)
    {
        return !uxInvincible && !LayoutManager.HeldInSoloTransition(this) && HurtKnocback(damage, source, damageType, ignoreAegis, true);
    }

    public override void HandleDamage(float damageAmount)
    {
        if(_items.artificeMode)
        {
            var scrapDamage = (int)Mathf.Clamp(damageAmount, 0, 3);
            _wallet.grayScrap = Mathf.Clamp(_wallet.grayScrap - scrapDamage, 0, 99);
        }
        else
        {
            base.HandleDamage(damageAmount);
        }
    }

    public void GainEnergy(float amount)
    {
        _flasher.StartFlash(1, 0.2f, Constants.damageTypeColors[DamageType.Electric], 0.5f, false);

        energy += amount;
        energy = Mathf.Clamp(energy, 0, maxEnergy);
    }

    public void GainHealth(float amount)
    {
        if (state == DamageableState.Alive)
        {
            _flasher.StartFlash(1, 0.2f, Constants.blasterGreen, 0.5f, false);
            health += amount;
            if (health > maxHealth) { health = maxHealth; }
        }
    }

    private IEnumerator AegisFlash(float time)
    {
        if (_flasher.renderers == null) { yield break; }

        var timer = 0f;
        var flashTime = 0.05f;
        while (timer < time)
        {
            foreach (var renderer in _flasher.renderers)
            {
                renderer.enabled = false;
            }
            yield return new WaitForSeconds(flashTime);
            timer += flashTime;

            foreach (var renderer in _flasher.renderers)
            {
                renderer.enabled = true;
            }
            yield return new WaitForSeconds(flashTime);
            timer += flashTime;
        }

        foreach (var renderer in _flasher.renderers)
        {
            renderer.enabled = true;
        }
    }

    public virtual IEnumerator Knockback(Vector3 direction)
    {
        inAirFromKnockBack = true;
        knockBack = true;
        var timer = 0f;
        while (timer < 0.2f)
        {
            timer += Time.deltaTime;
            if (!LayoutManager.HeldInSoloTransition(this)) { controller2D.Move(direction * 14f * Time.deltaTime); }
            yield return null;
        }
        knockBack = false;

        while (!controller2D.bottomEdge.touching) { yield return null; }
        inAirFromKnockBack = false;
    }

    public IEnumerator ChangeFacing(Direction newFacing)
    {
        transform.rotation = newFacing == Direction.Right ? transform.rotation = Quaternion.identity : Constants.flippedFacing;

        if (gravityFlipped)
        {
            transform.rotation *= Quaternion.Euler(0, 180, 180);
        }

        if (crouching)
        {
            _changingFacing = true;
            yield return new WaitForSeconds(0.15f);
        }
        facing = newFacing;
        _changingFacing = false;
    }

    public void AddVulnerability(DamageType damageType)
    {
        vulnerabilities |= damageType;
    }

    public void RemoveVulnerability(DamageType damageType)
    {
        vulnerabilities &= ~damageType;
    }

    public void ResetLight()
    {
        var renderer = light.GetComponent<Renderer>();
        if (renderer)
        {
            renderer.enabled = true;
        }

        if(_items.itemsPossessed.Contains(MajorItem.BrightShell))
        {
            light.sprite = light400;
        }
        else if(_weaponWheel.selected is NecroluminantSpray)
        {
            light.sprite = light200;
        }
        else
        {
            light.sprite = light100;
        }

        light.color = new Color32(214, 255, 231, 255);
    }

    public void Pause()
    {
        paused = true;
        enabled = false;
        animator.speed = 0;

        foreach (var f in _followerGroup.followers)
        {
            var pausibles = f.gameObject.GetInterfaces<IPausable>();
            foreach (var p in pausibles)
            {
                p.Pause();
            }

            _specialMoves.Pause();
        }
    }

    public void Unpause()
    {
        paused = false;
        enabled = true;
        animator.speed = 1;

        foreach (var f in _followerGroup.followers)
        {
            var pausibles = f.gameObject.GetInterfaces<IPausable>();
            foreach (var p in pausibles)
            {
                p.Unpause();
            }

            _specialMoves.Unpause();
        }
    }

    public void DamageLatchers(float damage, DamageType damageType)
    {
        if (attachedLatchers.Count <= 0) return;

        foreach (var l in attachedLatchers)
        {
            if (l)
            {
                l.Hurt(damage, gameObject, damageType);
            }
        }
    }

    public void ToggleSpiderForm()
    {
        if (!spiderForm)
        {
            SetHoverParticlePosition(false);
            StartCoroutine(SpiderMorphIn());
        }
        else if(CanStand(-_authoredShape.offset))
        {
            if(_items.itemsPossessed.Contains(MajorItem.JetPack))
            {
                SetHoverParticlePosition(true);
            }
            StartCoroutine(SpiderMorphOut());
        }
    }

    /// <summary>
    /// The jet pack and the hover boots vent from different places. Spider form always uses the
    /// boots' position, whichever of the two the player is wearing.
    /// </summary>
    public void SetHoverParticlePosition(bool jetPack)
    {
        var particlePosition = jetPack ? _jetPackHoverParticlePosition : _hoverBootsHoverParticlePosition;
        hoverParticles.transform.localPosition = particlePosition;
        _localHoverX = particlePosition.x;
    }

    /// <summary>Null restores the palette the player was authored with.</summary>
    public void SetPalette(Texture2D palette)
    {
        _palette = palette ? palette : _originalPalette;
        mainRenderer.material.SetTexture(Palette, _palette);
    }

    private IEnumerator SpiderMorphIn()
    {
        spiderForm = true;
        morphing = true;
        controller2D.resistConveyorsAndIce = true;
        animator.SetLayerWeight(2, 1);
        animator.SetLayerWeight(1, 0);

        animator.SetBool(MorphingIn, true);
        yield return new WaitForSeconds(6f/16f);
        animator.SetBool(MorphingIn, false);        

        controller2D.resistConveyorsAndIce = _items.itemsPossessed.Contains(MajorItem.DeadlockBoots);
        ResetShape();
        morphing = false;
        CalculateJump();
        _stats.CalculateMaxSpeed();
    }

    private IEnumerator SpiderMorphOut()
    {   
        morphing = true;
        controller2D.resistConveyorsAndIce = true;
        animator.SetBool(MorphingOut, true);
        yield return new WaitForSeconds(6f/16f);
        animator.SetBool(MorphingOut, false);

        controller2D.resistConveyorsAndIce = _items.itemsPossessed.Contains(MajorItem.DeadlockBoots);
        animator.SetLayerWeight(1, facing == Direction.Left ? 1 : 0);
        animator.SetLayerWeight(2, 0);
        spiderForm = false;
        SetShape(bodyShape);
        var position = transform.position;
        position.y += gravityFlipped ? -2 : 2;
        transform.position = position;
        controller2D.Move(-transform.up * 2);
        if (!_state.incapacitated)
        {
            SetState(_state.input.crouch ? new CrouchPState(true) : grounded ? new StandPState() : new AirPState());
        }
        morphing = false;
        CalculateJump();
        _stats.CalculateMaxSpeed();
    }

    public void FlipGravity()
    {
        gravityFlipped = !gravityFlipped;
        StartCoroutine(ChangeFacing(facing));
        CalculateJump();
    }
    
    public void OnAddEffect(StatusEffect effect)
    {
        if (effect.type != StatusEffectsType.Fatigue) return;
        SetFatigued();
        if (_state is FatiguePState fatigue) { fatigue.Refresh(); }
    }

    public void SetFatigued()
    {
        if (!fatigued) { SetState(new FatiguePState()); }
    }

    protected void EndFatigue()
    {
        if (fatigued) { SetState(grounded ? new StandPState() : new AirPState()); }
    }
    
    public void OnRemoveEffect(StatusEffect effect) { }

    public void OnStackEffect(StatusEffect effect)
    {
        if (effect.type == StatusEffectsType.Fatigue && _state is FatiguePState fatigue) { fatigue.Refresh(); }
    }

    public override bool OnEnterLiquid(Water water) { inLiquid = true; return inLiquid; }
    public override void OnExitLiquid() { inLiquid = false; }

}

/// <summary>A collider box, in the player's local space.</summary>
public readonly struct BodyShape : IEquatable<BodyShape>
{
    public readonly Vector2 offset;
    public readonly Vector2 size;

    public BodyShape(Vector2 offset, Vector2 size)
    {
        this.offset = offset;
        this.size = size;
    }

    public float bottom => offset.y - size.y * 0.5f;
    public float top => offset.y + size.y * 0.5f;

    public bool Equals(BodyShape other) => offset == other.offset && size == other.size;
}

public struct AimingInfo
{
    public bool nearWall;
    public Vector3 direction;
    public Vector3 origin;

    public AimingInfo(Vector3 origin, Vector3 direction)
    {
        nearWall = false;
        this.origin = origin;
        this.direction = direction;
    }
}