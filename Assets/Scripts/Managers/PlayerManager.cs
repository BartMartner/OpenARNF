using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using System;

public class PlayerManager : MonoBehaviour
{
    public const int maxCoOpBots = 3;

    public static PlayerManager instance;

    /// <summary>
    /// Intended to simply track the items the players have collected. Includes activated items.
    /// Used for shops, achievements, and destroying collected items in rooms.
    /// </summary>
    public HashSet<MajorItem> itemsCollected = new();

    public CanvasGroup joinAlert;
    public Player playerPrefab;
    public GameObject viewPrefab;
    public Automap automapPrefab;
    public CoOpPlayer coOpOrbPrefab;
    public CoOpControlsHint[] controlsHint;
    private CoOpPlayer[] _coOpPlayers = new CoOpPlayer[maxCoOpBots];
    public CoOpPlayer[] coOpPlayers => _coOpPlayers;
    public Material orb3Material;
    public Material orb4Material;
    public Material player2Material;
    public Material player3Material;
    public Material player4Material;
    /// <summary>Player one: the lowest playerId, who decides what the rules leave to a single player.</summary>
    public Player player1 => _players.Count > 0 ? _players[0] : null;
    private IPlayerInput[] _controllers = new IPlayerInput[maxCoOpBots];
    private List<Player> _players = new();
    public List<Player> players => _players;
    public float coOpMod = 1f;
    public GameRules rules { get; private set; } = GameRules.standard;
    public SplitScreen splitScreen { get; private set; }
    private SplitScreenHUD _splitScreenHUD;
    public bool allowWallJump = false;

    private IEnumerator _alertRoutine;

    private void Awake()
    {
        if (instance)
        {
            Destroy(gameObject);
        }
        else
        {
            instance = this;
            foreach (var player in FindObjectsByType<Player>()) { AddPlayer(player); }

            var deathmatch = FindAnyObjectByType<DeathmatchManager>();
            rules = GameRules.For(SaveGameManager.activeGame?.gameMode, deathmatch);
            if (player1 && rules.fixedPlayers > 1) { SpawnPlayer2(); }

            if (player1 && !deathmatch) { CreateViews(); }
        }
    }

    /// <summary>Gives every player a view and a map built from the prefabs; the scene's own HUD belongs to player one.</summary>
    private void CreateViews()
    {
        var canvas = FindAnyObjectByType<MainUICanvas>(FindObjectsInactive.Include);
        _splitScreenHUD = rules.splitScreen && canvas ? canvas.UseSplitScreen() : null;
        //before the panels, which sit under the canvas and take their own players
        if (canvas) { AssignHUD(canvas, player1); }
        for (var i = 0; i < _players.Count; i++)
        {
            if (viewPrefab) { PlayerView.Create(viewPrefab, _players[i], i, transform); }
            if (_splitScreenHUD) { _splitScreenHUD.AssignPlayer(i, _players[i]); }
            else if (automapPrefab && canvas) { PlayerView.CreateMap(automapPrefab, _players[i], canvas.maps); }
        }
    }

    private static void AssignHUD(MainUICanvas canvas, Player player)
    {
        if (canvas.itemOverlayUI) { canvas.itemOverlayUI.player = player; }
        foreach (var wheel in canvas.GetComponentsInChildren<WeaponWheel>(true)) { wheel.player = player; }
        foreach (var tracker in canvas.GetComponentsInChildren<CurrencyTracker>(true))
        {
            if (!tracker.forShop) { tracker.player = player; }
        }
    }

    private void Start()
    {        
        for (var i = 0; i < maxCoOpBots; i++)
        {
            _controllers[i] = GameInput.GetPlayer(i+1);
        }

        GameInput.DevicesChanged += DespawnCoOpPlayersWithoutDevices;

        if (SaveGameManager.activeGame == null)
        {
            allowWallJump = true;
        }
        else
        {
            if (!DeathmatchManager.instance)
            {
                itemsCollected.AddRange(SaveGameManager.activeGame.itemsCollected.ToList());
            }

            allowWallJump = SaveGameManager.activeSlot.achievements.Contains(AchievementID.WallJump);
        }

        if (rules.splitScreen) { splitScreen = new SplitScreen(_players, _splitScreenHUD); }
    }

    // Update is called once per frame
    private void Update()
    {
        if (!DeathmatchManager.instance && Time.timeScale != 0)
        {
            var count = !rules.dropInCoOp ? 0 : Mathf.Min(_coOpPlayers.Length, _controllers.Length);
            for (var i = 0; i < count; i++)
            {
                if (_controllers[i].GetButtonDown("CoOpEnterGame"))
                {
                    if (_coOpPlayers[i] == null)
                    {
                        CoOpPlayerJoin(i);
                    }
                    else
                    {
                        if (controlsHint[i].gameObject.activeInHierarchy)
                        {
                            controlsHint[i].StopAllCoroutines();
                            controlsHint[i].gameObject.SetActive(false);
                        }

                        _coOpPlayers[i].Despawn(true);
                    }
                }
                else if (joinAlert && _controllers[i].GetAnyButton())
                {
                    if (!_coOpPlayers[i])
                    {
                        if (_alertRoutine != null) { StopCoroutine(_alertRoutine); }
                        _alertRoutine = ShowJoinAlert(_controllers[i].id);
                        StartCoroutine(_alertRoutine);
                    }
                }
            }

            if ((!AchievementScreen.instance || !AchievementScreen.instance.visible) &&
                (!PauseMenu.instance || !PauseMenu.instance.visible) &&
                (!NPCDialogueManager.instance || !NPCDialogueManager.instance.dialogueActive))
            {
                foreach (var player in _players)
                {
                    if (!player.enabled && player.paused) { player.GetComponent<PlayerWeaponWheel>().Tick(player.controller); }
                }
            }
        }
    }

    private void SpawnPlayer2()
    {
        var player = Instantiate(playerPrefab, player1.transform.parent);
        if (!player.transform.parent) { SceneManager.MoveGameObjectToScene(player.gameObject, player1.gameObject.scene); }
        var pool = new SharedHealth { health = player1.health, maxHealth = player1.maxHealth };
        player1.sharedHealth = pool;
        player.sharedHealth = pool;
        player.playerId = 1;
        AddPlayer(player);
        player.material = player2Material;
        player.transform.position = player1.transform.position;
    }

    public void CoOpPlayerJoin(int id)
    {
        _coOpPlayers[id] = Instantiate(coOpOrbPrefab, player1.transform.parent);
        var controller = _controllers[id];
        var coOpPlayer = _coOpPlayers[id];
        coOpPlayer.transform.parent = player1.transform.parent;
        coOpPlayer.Spawn(player1, controller);
        switch(id)
        {
            case 0:
                if (SaveGameManager.activeGame != null) { SaveGameManager.activeGame.player2Entered = true; }
                break;
            case 1:
                if (SaveGameManager.activeGame != null) { SaveGameManager.activeGame.player3Entered = true; }
                coOpPlayer.SetMaterial(orb3Material);
                break;
            case 2:
                if(SaveGameManager.activeGame != null) { SaveGameManager.activeGame.player4Entered = true; }
                coOpPlayer.SetMaterial(orb4Material);
                break;
        }
        SaveGameManager.instance.Save();

        controlsHint[id].Show(coOpPlayer.transform, controller.id);
        CalculateCoOpDamageMod();

        var controllerConflict = false;
        for (var i = 0; i < _coOpPlayers.Length; i++)
        {
            var p1 = _coOpPlayers[i];
            if(p1)
            {
                for (var j = i+1; j < _coOpPlayers.Length; j++)
                {
                    var p2 = _coOpPlayers[j];
                    if(p2 && p1.controller == p2.controller)
                    {
                        controllerConflict = true;
                    }
                }
            }
        }

        if(controllerConflict)
        {
            Debug.LogError("Whoops! 2 Co-op bots were assigned the same controller! Correcting!");
            for (var i = 0; i < _controllers.Length; i++)
            {
                _controllers[i] = GameInput.GetPlayer(i + 1);
                if(i < _coOpPlayers.Length && _coOpPlayers[i])
                {
                    _coOpPlayers[i].controller = _controllers[i];
                }
            }
        }
    }

    public IEnumerator ShowJoinAlert(int id)
    {
        var control = joinAlert.GetComponentInChildren<SetImageForControl>();
        control.playerID = id;
        control.SetImage();

        joinAlert.gameObject.SetActive(true);
        joinAlert.alpha = 1;

        yield return new WaitForSeconds(0.5f);

        var timer = 0.5f;
        while (timer > 0)
        {
            timer -= Time.unscaledDeltaTime;
            joinAlert.alpha = timer / 0.5f;
            yield return null;
        }

        joinAlert.gameObject.SetActive(false);
        _alertRoutine = null;
    }

    public Transform GetClosestInArc(Vector3 position, Vector3 direction, float distance, float angle)
    {
        var lowestDistance = distance;
        Transform closest = null;
        Transform player;

        var toCheck = new List<Transform>();
        foreach (var p in players)
        {
            if (p.targetable && p.state == DamageableState.Alive) toCheck.Add(p.transform);
        }

        for (var i = 0; i < _coOpPlayers.Length; i++)
        {
            var p = _coOpPlayers[i];
            if (p && p.targetable && p.state == DamageableState.Alive) { toCheck.Add(p.transform); }
        }

        for (var i = 0; i < toCheck.Count; i++)
        {
            player = toCheck[i];
            var pPosition = player.position;
            var pAngle = Mathf.Abs(Quaternion.FromToRotation(direction, (pPosition - position).normalized).eulerAngles.z);
            if (pAngle > 180)
            {
                pAngle = 360 - pAngle;
            }

            var pDistance = Vector3.Distance(pPosition, position);
            if (pDistance < lowestDistance && pAngle < angle * 0.5f)
            {
                lowestDistance = pDistance;
                closest = player;
            }
        }

        return closest;
    }

    public Transform GetClosestPlayerInRange(Transform origin, float range, bool inFrontOnly)
    {
        var bestDistance = float.PositiveInfinity;
        Transform closest = null;

        foreach (var p in players)
        {
            if (p.targetable && Vector3.Distance(p.transform.position, origin.position) <= range &&
            (!inFrontOnly || Mathf.Sign(p.transform.position.x - origin.position.x) == Mathf.Sign(origin.right.x)))
            {
                var d = Vector3.Distance(p.transform.position, origin.position);
                if (d < bestDistance)
                {
                    closest = p.transform;
                    bestDistance = d;
                }
            }
        }

        foreach (var p in _coOpPlayers)
        {
            if (!p) continue;

            if (!p.targetable && Vector3.Distance(p.transform.position, origin.position) <= range &&
            (!inFrontOnly || Mathf.Sign(p.transform.position.x - origin.position.x) == Mathf.Sign(origin.right.x)))
            {
                var d = Vector3.Distance(p.transform.position, origin.position);
                if (d < bestDistance)
                {
                    closest = p.transform;
                    bestDistance = d;
                }
            }
        }

        return closest;
    }

    public Player GetClosestPlayer(Vector3 point, bool targetableOnly = true)
    {
        Player closestPlayer = null;
        var bestDistance = float.PositiveInfinity;

        foreach (var player in _players)
        {
            if (player && (!targetableOnly || player.targetable))
            {
                var distance = Vector3.SqrMagnitude(player.transform.position - point);
                if (distance < bestDistance)
                {
                    closestPlayer = player;
                    bestDistance = Vector3.SqrMagnitude(player.transform.position - point);
                }
            }
        }

        return closestPlayer;
    }

    public Transform GetClosestPlayerTransform(Vector3 point, Func<Player, bool> validate = null)
    {
        Transform closestPlayer = null;
        var bestDistance = float.PositiveInfinity;

        foreach (var player in _players)
        {
            if(validate != null && !validate(player)) { continue; }

            if (player && player.targetable)
            {
                var distance = Vector3.SqrMagnitude(player.transform.position - point);
                if (distance < bestDistance)
                {
                    closestPlayer = player.transform;
                    bestDistance = Vector3.SqrMagnitude(player.transform.position - point);
                }
            }
        }

        for (var i = 0; i < _coOpPlayers.Length; i++)
        {
            if (_coOpPlayers[i] && _coOpPlayers[i].targetable)
            {
                var distance = Vector3.SqrMagnitude(_coOpPlayers[i].transform.position - point);
                if (distance < bestDistance)
                {
                    closestPlayer = _coOpPlayers[i].transform;
                    bestDistance = distance;
                }
            }
        }

        return closestPlayer;
    }

    public IDamageable GetClosestPlayerDamageable(Vector3 point)
    {
        var closest = GetClosestPlayerTransform(point);
        return closest ? closest.gameObject.GetComponent<IDamageable>() : null;
    }
    
    public static bool CanTarget(IDamageable target)
    {
        return target != null && !target.Equals(null) && target.targetable;
    }

    public void CalculateCoOpDamageMod()
    {
        var active = 0f;
        for (var i = 0; i < coOpPlayers.Length; i++)
        {
            var p = _coOpPlayers[i];
            if (p && p.state == DamageableState.Alive && p.gameObject.activeInHierarchy)
            {
                active++;
            }
        }

        if (active <= 1)
        {
            coOpMod = 1;
        }
        else if (active == 2)
        {
            coOpMod = 0.83f;
        }
        else
        {
            coOpMod = 0.66f;
        }
    }

    public bool IntersectsAnyPlayerBounds(Bounds bounds)
    {
        foreach (var p in _players)
        {
            if (bounds.Intersects(p.controller2D.collider2D.bounds))
            {
                return true;
            }
        }

        foreach (var p in _coOpPlayers)
        {
            if (p && bounds.Intersects(p.collider2D.bounds))
            {
                return true;
            }
        }

        return false;
    }

    public void PauseAllPlayers()
    {
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i]) { players[i].Pause(); }
        }

        for (var i = 0; i < _coOpPlayers.Length; i++)
        {
            if(_coOpPlayers[i]) { _coOpPlayers[i].Pause(); }
        }        
    }

    public void UnpauseAllPlayers()
    {        
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i]) { players[i].Unpause(); }
        }

        for (var i = 0; i < _coOpPlayers.Length; i++)
        {
            if (_coOpPlayers[i]) { _coOpPlayers[i].Unpause(); }
        }        
    }

    private void DespawnCoOpPlayersWithoutDevices()
    {
        if (DeathmatchManager.instance) { return; }

        for (var i = 0; i < _coOpPlayers.Length; i++)
        {
            if (!_coOpPlayers[i]) { continue; }

            var input = GameInput.GetPlayer(i + 1);
            if (input.gamepadCount == 0 && input.keyboard == null)
            {
                _coOpPlayers[i].Despawn(true);
            }
        }
    }

    private void OnDestroy()
    {
        GameInput.DevicesChanged -= DespawnCoOpPlayersWithoutDevices;
        if (instance == this) { instance = null; }
    }

    /// <summary>Players register themselves on Awake and are kept in playerId order.</summary>
    public void AddPlayer(Player player)
    {
        _players.Remove(player);
        var index = _players.FindLastIndex(p => p.playerId <= player.playerId) + 1;
        _players.Insert(index, player);
    }

    public void RemovePlayer(Player player)
    {
        _players.Remove(player);
    }

    public void ItemCollected(MajorItem item)
    {
        itemsCollected.Add(item);

        if (AchievementManager.instance)
        {
            switch (item)
            {
                case MajorItem.TheRedKey: //To Dare
                    AchievementManager.instance.WaitTryEarnAchievement(1, AchievementID.GlitchShell);
                    break;
                case MajorItem.TheBlueKey: //To Know
                    AchievementManager.instance.WaitTryEarnAchievement(1, AchievementID.GlitchMap);
                    break;
                case MajorItem.TheGreenKey: //To Want
                    AchievementManager.instance.WaitTryEarnAchievement(1, AchievementID.ModuleTransmogrifier);
                    break;
                case MajorItem.TheBlackKey: //To Be Silent
                    AchievementManager.instance.WaitTryEarnAchievement(1, AchievementID.TheThief);
                    break;
            }

            if (itemsCollected.ContainsAll(new MajorItem[] { MajorItem.TheRedKey, MajorItem.TheGreenKey, MajorItem.TheBlueKey, MajorItem.TheBlackKey }))
            {
                AchievementManager.instance.WaitTryEarnAchievement(1, AchievementID.TheGlitchedKey);
            }
        }

        var activeGame = SaveGameManager.activeGame;
        if (activeGame != null)
        {
            activeGame.itemsCollected = itemsCollected.ToList();
            SaveGameManager.activeSlot.itemsCollected.UnionWith(itemsCollected);
            SaveGameManager.instance.Save();
        }
    }
}
