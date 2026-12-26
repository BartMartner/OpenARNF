using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.SceneManagement;
using System.Linq;
using System;

public class LayoutManager : MonoBehaviour
{
    public static LayoutManager instance;

    public RoomLayout layout;
    public Int2D startingRoomPosition;
    public Vector3 playerStart;
    public Direction playerFacing;

    public event Action<Player> onTransitionComplete;
    public event Action<Room> onRoomUnloading;

    public AudioClip glitchTransition;

    private bool _globalTransition;
    private readonly HashSet<Player> _playersAtDoors = new();
    private readonly HashSet<Player> _playersInTransit = new();
    private readonly Dictionary<Player, Room> _roomsBeingLeft = new();
    private readonly Dictionary<Player, RoomAbstract> _roomsBeingEntered = new();

    private readonly List<Room> _registeredRooms = new();
    private readonly HashSet<RoomAbstract> _pendingLoads = new();
    private bool _newGame;
    private bool _noRooms = true;
    private int _loadCounter;

    private readonly List<Room> _loadedRooms = new();
    private readonly Dictionary<Player, Room> _playerRooms = new();

    public static Room RoomAt(Vector3 position) => instance ? instance.RoomContaining(position) : null;

    /// <summary>Whether <paramref name="position"/> lies in <paramref name="room"/> or in no loaded room.</summary>
    public static bool GoesWith(Room room, Vector3 position) => room.worldBounds.Contains2D(position) || !RoomAt(position);

    /// <summary>The first player found in <paramref name="room"/>, or any player outside a layout.</summary>
    public static Player Entrant(Room room)
    {
        if (!PlayerManager.instance) return null;
        if (!instance) return PlayerManager.instance.players.FirstOrDefault();
        if (!room || room.roomAbstract == null) return null;
        return PlayerManager.instance.players.FirstOrDefault(p => instance.RoomFor(p) == room);
    }

    /// <summary>Whether a transition has taken control from <paramref name="player"/>.</summary>
    public static bool Transitioning(Player player) =>
        instance && (instance._globalTransition || instance._playersInTransit.Contains(player));

    /// <summary>Whether a solo transition has <paramref name="player"/>, who cannot be hurt until it ends, while the world keeps running.</summary>
    public static bool HeldInSoloTransition(Player player) =>
        instance && instance._playersInTransit.Contains(player) && GameRules.current.playersTravelAlone;

    /// <summary>Whether the room holding <paramref name="position"/> is paused by a transition: every player tied to it is mid-transition.</summary>
    public static bool RoomPaused(Vector3 position) =>
        instance && (instance._globalTransition ||
                     (instance._playersInTransit.Count > 0 && !instance.HasSettledPlayer(instance.RoomContaining(position))));

    public static bool AnyTransitioning => instance && (instance._globalTransition || instance._playersInTransit.Count > 0);

    private bool HasSettledPlayer(Room room)
    {
        return room && PlayerManager.instance.players.Any(p => RoomFor(p) == room && !_playersInTransit.Contains(p));
    }

    private bool IsEntering(Player player, RoomAbstract room) => _roomsBeingEntered.TryGetValue(player, out var r) && r == room;

    private List<Player> PlayersEntering(RoomAbstract room) => _roomsBeingEntered.Where(e => e.Value == room).Select(e => e.Key).ToList();

    /// <summary>Holds off loading a room that <paramref name="leaders"/> are already on their way to loading.</summary>
    private IEnumerator WaitForLeadersToLoad(List<Player> leaders, RoomAbstract room)
    {
        while (!_loadedRooms.Exists(r => r && r.roomAbstract == room) && leaders.Any(l => IsEntering(l, room))) { yield return null; }
    }

    public void Awake()
    {
        if (instance)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;

        var activeGame = SaveGameManager.activeGame;
        if (activeGame != null)
        {
            layout = activeGame.layout;

            Debug.Log("Started game with seed: " + activeGame.seed);

            if (!activeGame.started)
            {
                var startingRoom = layout.GetRoomAtPositon(layout.startingPosition);

                switch (activeGame.layout.gameMode)
                {
                    case GameMode.ClassicBossRush:
                    case GameMode.BossRush:
                        activeGame.playerHealth = Constants.startingHealth;
                        break;
                    default:
                        _newGame = true;
                        break;
                }

                activeGame.started = true;
                activeGame.playerStart = startingRoom.worldPosition + startingRoom.assignedRoomInfo.playerStartOffset;
                playerFacing = startingRoom.assignedRoomInfo.playerStartFacing;
                activeGame.lastRoom = layout.startingPosition;
                SaveGameManager.instance.Save(false, true);
            }

            playerStart = activeGame.playerStart;
            startingRoomPosition = activeGame.lastRoom;
        }
        else
        {
            Debug.LogError("Error: SaveGameManager.instance.activeGame is null!");
        }
    }

    public IEnumerator Start()
    {
        var players = PlayerManager.instance.players;
        var saved = players.ToDictionary(p => p, p => SaveGameManager.activeGame?.PlayerData(p.saveId));
        bool InStartingRoom(Player p) => saved[p] == null || saved[p].lastRoom == startingRoomPosition;

        StartCoroutine(LoadRoomAtPosition(startingRoomPosition, !_newGame, players.Where(InStartingRoom).ToList()));
        foreach (var partner in players.Where(p => !InStartingRoom(p)))
        {
            StartCoroutine(LoadRoomAtPosition(saved[partner].lastRoom, false, new List<Player> { partner }));
        }

        foreach (var player in players)
        {
            player.transform.position = saved[player]?.playerStart ?? playerStart;

            if (playerFacing == Direction.Left)
            {
                player.StartCoroutine(player.ChangeFacing(Direction.Left));
            }

            player.enabled = false;

            //Start won't get called on Player, so we have to pull this out here.
            var spriteRenderer = player.GetComponent<SpriteRenderer>();
            if (spriteRenderer) { spriteRenderer.enabled = false; }
        }

        var cullingMasks = TransitionFade.all.ToDictionary(f => f, f => f.camera.cullingMask);
        foreach (var fade in cullingMasks.Keys) { fade.camera.cullingMask = 0; }

        if (_newGame)
        {
            var activeGame = SaveGameManager.activeGame;
            if (activeGame is { gameMode: GameMode.Normal })
            {
                foreach (var player in players) { player.SetFatigued(); }
            }

            var envType = layout.environmentOrder[0];

            if (envType == EnvironmentType.Surface)
            {
                MusicController.instance.SurfaceStart();
            }
            else if (envType == EnvironmentType.ForestSlums)
            {
                MusicController.instance.ForestSlumsStart();
            }
        }

        var cameraStart = Constants.LayoutToWorldPosition(Constants.WorldToLayoutPosition(playerStart));
        foreach (var camera in MainCamera.all)
        {
            camera.SetLimits(new Bounds(cameraStart, Constants.roomSize), false); // prevents the camera shooting back to centered on player after its snapped;
            camera.SnapCamera(cameraStart);
        }

        foreach (var partner in players.Where(p => !InStartingRoom(p)))
        {
            var partnerStart = Constants.LayoutToWorldPosition(Constants.WorldToLayoutPosition(saved[partner].playerStart));
            var camera = MainCamera.For(partner);
            camera.SetLimits(new Bounds(partnerStart, Constants.roomSize), false);
            camera.SnapCamera(partnerStart);
        }

        while (_noRooms || players.Any(p => !_playerRooms.ContainsKey(p)))
        {
            yield return null;
        }

        GC.Collect();

        foreach (var player in players)
        {
            player.enabled = true;
            var spriteRenderer = player.GetComponent<SpriteRenderer>();
            if (spriteRenderer) { spriteRenderer.enabled = true; }
        }

        while (cullingMasks.Keys.Any(f => f && f.enabled)) { yield return null; }

        foreach (var (fade, mask) in cullingMasks) { if (fade) { fade.camera.cullingMask = mask; } }

        if(_newGame)
        {
            var activeGame = SaveGameManager.activeGame;
            if (activeGame == null || activeGame.layout.startingWeapon == MajorItem.None) yield break;
            foreach (var wheel in FindObjectsByType<WeaponWheel>())
            {
                if (wheel.player) { wheel.ShowWheel(0, 2); }
            }
        }
    }

    public void OnDestroy()
    {
        if (instance == this) { instance = null; }
    }

    public bool AllShopsOutOfStock()
    {
        return !(layout.roomAbstracts.Any((r) => r.shopOfferings != null && r.shopOfferings.Count > 0 && r.shopOfferings.Any((i) => !PlayerManager.instance.itemsCollected.Contains(i))));
    }

    public int ShopsOutOfStock()
    {
        var shops = 0;
        foreach (var r in layout.roomAbstracts)
        {
            if(r.shopOfferings != null && r.shopOfferings.Count > 0 && !r.shopOfferings.Any((i) => !PlayerManager.instance.itemsCollected.Contains(i)))
            {
                shops++;
            }
        }

        return shops;
    }

    public void RegisterRoom(Room room) { _registeredRooms.Add(room); }

    /// <summary>Loads a new copy of <paramref name="roomAbstract"/>'s scene and hands back its Room once it has registered.</summary>
    private IEnumerator LoadRoomScene(RoomAbstract roomAbstract, Action<Room> loaded)
    {
        var scene = SceneManager.LoadScene(roomAbstract.assignedRoomInfo.sceneName, new LoadSceneParameters(LoadSceneMode.Additive));
        Room room;
        while (!(room = _registeredRooms.Find(r => r && r.gameObject.scene == scene))) { yield return null; }
        _registeredRooms.RemoveAll(r => !r || r == room);
        loaded(room);
    }

    /// <summary>Moves <paramref name="movers"/>, or every player when null, into <paramref name="room"/>.</summary>
    private void EnterRoom(Room room, List<Player> movers = null)
    {
        movers ??= PlayerManager.instance.players;
        _loadedRooms.RemoveAll(r => !r);
        if (!_loadedRooms.Contains(room)) { _loadedRooms.Add(room); }
        foreach (var player in movers) { _playerRooms[player] = room; }
    }

    /// <summary>The room <paramref name="player"/> is in, or null before any room has been entered.</summary>
    public Room RoomFor(Player player)
    {
        if (player && _playerRooms.TryGetValue(player, out var room) && room) { return room; }
        if (!player || _playerRooms.Count > 0) { Debug.LogError(player ? $"{player.name} is in no room." : "No player to find a room for."); }
        return null;
    }

    public EnvironmentType EnvironmentFor(Player player)
    {
        var room = RoomFor(player);
        return room ? room.roomInfo.environmentType : default;
    }

    /// <summary>The loaded room whose bounds hold <paramref name="position"/>, or null when none does.</summary>
    private Room RoomContaining(Vector3 position)
    {
        foreach (var room in _loadedRooms)
        {
            if (room && room.worldBounds.Contains2D(position)) { return room; }
        }

        return null;
    }

    private IEnumerator LoadRoomAtPosition(Int2D position, bool triggerMusic = true, List<Player> movers = null)
    {
        //TODO: assign scene names to RoomAbstracts;
        var roomAbstract = layout.GetRoomAtPositon(position);

        if(roomAbstract == null || !Application.CanStreamedLevelBeLoaded(roomAbstract.assignedRoomInfo.sceneName))
        {
            GlitchToEnvironmentStart(EnvironmentType.Glitch);
            yield break;
        }

        while (_pendingLoads.Contains(roomAbstract)) { yield return null; }

        var room = _loadedRooms.Find(r => r && r.roomAbstract == roomAbstract);
        if (room)
        {
            EnterRoom(room, movers);
        }
        else
        {
            _pendingLoads.Add(roomAbstract);
            yield return StartCoroutine(LoadRoomScene(roomAbstract, r => room = r));
            EnterRoom(room, movers);
            room.AssignAbstract(roomAbstract);
            _pendingLoads.Remove(roomAbstract);
        }

        if (triggerMusic)
        {
            MusicController.instance.SetMusicFromRoom(roomAbstract);
        }

        _noRooms = false;
    }

    public void StartTransition(RoomTransitionTrigger enteredTrigger, Player player)
    {
        if (_playersAtDoors.Contains(player)) return;

        var alone = GameRules.current.playersTravelAlone;
        if (_globalTransition || (!alone && _playersAtDoors.Count > 0))
        {
            if (!alone)
            {
                Debug.LogWarning(enteredTrigger.name + " tried to start a transition while already LayoutManager was already transitioning!");
            }
            return;
        }
        StartCoroutine(Transition(enteredTrigger, player));
    }

    /// <summary>Blocks new door transitions and waits for those under way, before a transition that moves every player.</summary>
    private IEnumerator BeginGlobalTransition()
    {
        _globalTransition = true;
        while (_playersAtDoors.Count > 0) { yield return null; }
    }

    public void RespawnInLastRoom()
    {
        StartCoroutine(LoadLastRoomAndRespawnThere());
    }

    public void RespawnAtLastSaveRoom()
    {
        if (SaveGameManager.activeGame != null)
        {
            var saveRoomPos = SaveGameManager.activeGame.activeSaveRoomPositions.Last();         
            StartCoroutine(LoadSaveRoomAndRespawnThere(saveRoomPos));
        }
    }

    public void GlitchToEnvironmentStart(EnvironmentType envType)
    {
        var room = layout.GetEnvironmentStart(envType);

        AudioManager.instance.PlayOneShot(glitchTransition);

        var activeGame = SaveGameManager.activeGame;
        if (activeGame != null && activeGame.activeSaveRoomPositions.Count > 0)
        {
            activeGame.destroyedSaveRoomPositions.AddRange(activeGame.activeSaveRoomPositions);
            activeGame.activeSaveRoomPositions.Clear();
        }

        StartCoroutine(TeleportToRoom(room.gridPosition, TransitionFadeType.Glitch));
    }

    public void TeleportToBeastGuts()
    {
        var room = layout.GetEnvironmentStart(EnvironmentType.BeastGuts);

        var activeGame = SaveGameManager.activeGame;
        if (activeGame != null && activeGame.activeSaveRoomPositions.Count > 0)
        {
            activeGame.destroyedSaveRoomPositions.AddRange(activeGame.activeSaveRoomPositions);
            activeGame.activeSaveRoomPositions.Clear();
        }

        StartCoroutine(TeleportToRoom(room.gridPosition, TransitionFadeType.BeastGuts));
    }
    
    public void TeleportToPosition(Int2D position, TransitionFadeType fadeType = TransitionFadeType.Normal)
    {
        StartCoroutine(TeleportToRoom(position, fadeType));
    }

    /// <summary>A teleporter trip, for <paramref name="player"/> alone when players travel alone.</summary>
    public void TeleportPlayer(Player player, Int2D position)
    {
        if (GameRules.current.playersTravelAlone) { StartCoroutine(TeleportOnePlayer(player, position)); }
        else { TeleportToPosition(position, TransitionFadeType.Teleporter); }
    }

    private IEnumerator TeleportOnePlayer(Player player, Int2D roomPos, Vector3? landing = null)
    {
        while (_globalTransition || _playersAtDoors.Contains(player)) { yield return null; }

        var previousRoom = RoomFor(player);
        var leadsMusic = player == PlayerManager.instance.player1;
        var targetAbstract = layout.GetRoomAtPositon(roomPos);
        var leaders = HasSettledPlayer(_loadedRooms.Find(r => r && r.roomAbstract == targetAbstract))
            ? new List<Player>() : PlayersEntering(targetAbstract);

        _playersAtDoors.Add(player);
        _roomsBeingLeft[player] = previousRoom;
        _roomsBeingEntered[player] = targetAbstract;
        _playersInTransit.Add(player);
        player.controller2D.enabled = false;
        player.enabled = false;

        const float fadeTime = 1;
        var fade = TransitionFade.For(player);
        var camera = MainCamera.For(player);
        fade.SetCullingMask(LayerMask.GetMask());
        camera.FadeGlitchIn(fadeTime, 0f, 0.1f, 0.1f, 0.25f, 0.45f);
        fade.FadeOut(fadeTime, Constants.blasterGreen);
        yield return new WaitForSeconds(fadeTime);

        yield return StartCoroutine(WaitForLeadersToLoad(leaders, targetAbstract));
        yield return StartCoroutine(LoadRoomAtPosition(roomPos, leadsMusic, new List<Player> { player }));

        if (RoomFor(player).roomAbstract != targetAbstract)
        {
            //the room could not be loaded and a glitch teleport has taken over
            _playersInTransit.Remove(player);
            _roomsBeingLeft.Remove(player);
            _roomsBeingEntered.Remove(player);
            _playersAtDoors.Remove(player);
            yield break;
        }

        SceneManager.SetActiveScene(SceneManager.GetSceneByName("Core"));

        var exitPoint = landing ?? targetAbstract.worldPosition + targetAbstract.assignedRoomInfo.playerStartOffset;
        player.transform.position = exitPoint;
        player.SetLastSafePosition();

        _roomsBeingLeft.Remove(player);
        yield return StartCoroutine(UnloadEmptyRooms());

        while (leaders.Any(l => IsEntering(l, targetAbstract))) { yield return null; }
        _roomsBeingEntered.Remove(player);

        camera.FadeGlitchOut(fadeTime);
        fade.FadeIn(fadeTime, Constants.blasterGreen, true);

        var game = SaveGameManager.activeGame;
        if (game != null)
        {
            game.SetPosition(player.saveId, roomPos, exitPoint);

            var roomEnv = targetAbstract.assignedRoomInfo.environmentType;
            if (game.allowAchievements && !SaveGameManager.activeSlot.environmentsDiscovered.Contains(roomEnv))
            {
                SaveGameManager.activeSlot.environmentsDiscovered.Add(roomEnv);
                AchievementManager.instance.EnvironmentDiscovered(roomEnv);
            }

            SaveGameManager.instance.Save();
        }

        player.enabled = true;
        player.Respawn();
        _playersInTransit.Remove(player);
        _playersAtDoors.Remove(player);
    }

    /// <summary>
    /// Moves any player standing in a room other than their own into it, then unloads every loaded room no
    /// player is in or leaving, by scene instance.
    /// </summary>
    private IEnumerator UnloadEmptyRooms()
    {
        var players = PlayerManager.instance.players;
        foreach (var p in players.Where(p => !_playersAtDoors.Contains(p)).ToList())
        {
            var inside = RoomContaining(p.transform.position);
            if (!inside || inside == RoomFor(p)) continue;
            Debug.LogError($"{p.name} was standing in {inside.name} but was in {RoomFor(p)?.name}.");
            EnterRoom(inside, new List<Player> { p });
        }

        var emptyRooms = _loadedRooms.Where(r => r && !_roomsBeingLeft.ContainsValue(r) &&
            !_roomsBeingEntered.ContainsValue(r.roomAbstract) && !players.Any(p => RoomFor(p) == r)).ToList();
        foreach (var room in emptyRooms) { yield return UnloadRoom(room); }
        if (emptyRooms.Count > 0) { ManageResources(); }
    }

    private AsyncOperation UnloadRoom(Room room)
    {
        onRoomUnloading?.Invoke(room);
        _loadedRooms.Remove(room);
        return SceneManager.UnloadSceneAsync(room.gameObject.scene);
    }

    private IEnumerator TeleportToRoom(Int2D roomPos, TransitionFadeType fadeType)
    {
        yield return StartCoroutine(BeginGlobalTransition());

        var players = PlayerManager.instance.players;
        var previousRooms = FindObjectsByType<Room>();

        var fadeTime = Constants.transitionFadeTime;
        foreach (var fade in TransitionFade.all) { fade.SetCullingMask(LayerMask.GetMask()); }

        switch(fadeType)
        {
            case TransitionFadeType.Glitch:
                fadeTime = 4;
                foreach (var camera in MainCamera.all) { camera.FadeGlitchIn(fadeTime, 1, 1, 1, 1, 1); }
                break;
            case TransitionFadeType.BeastGuts:
                fadeTime = 2;
                foreach (var fade in TransitionFade.all) { fade.FadeOut(fadeTime, Color.red); }
                break;
            case TransitionFadeType.Teleporter:
                fadeTime = 1;
                foreach (var camera in MainCamera.all) { camera.FadeGlitchIn(fadeTime, 0f,0.1f,0.1f,0.25f,0.45f); }
                foreach (var fade in TransitionFade.all) { fade.FadeOut(fadeTime, Constants.blasterGreen); }
                break;
            default:
                foreach (var fade in TransitionFade.all) { fade.FadeOut(fadeTime, Color.black); }
                break;
        }

        foreach (var player in players)
        {
            player.controller2D.enabled = false;
            player.enabled = false;
        }        

        yield return new WaitForSeconds(fadeTime);

        var roomAbstract = layout.GetRoomAtPositon(roomPos);
        Room room = null;
        yield return StartCoroutine(LoadRoomScene(roomAbstract, r => room = r));

        EnterRoom(room);
        room.AssignAbstract(roomAbstract);

        foreach (var player in players)
        {
            player.controller2D.enabled = false;
            player.enabled = false;
        }

        MusicController.instance.SetMusicFromRoom(roomAbstract);

        var exitPoint = roomAbstract.worldPosition + roomAbstract.assignedRoomInfo.playerStartOffset;
        var lastRoomPosition = roomAbstract.gridPosition;
        var roomEnv = roomAbstract.assignedRoomInfo.environmentType;

        var scene = SceneManager.GetSceneByName("Core");
        SceneManager.SetActiveScene(scene);

        foreach (var previousRoom in previousRooms) { yield return UnloadRoom(previousRoom); }
        ManageResources();

        switch (fadeType)
        {
            case TransitionFadeType.Glitch:
                foreach (var camera in MainCamera.all) { camera.FadeGlitchOut(fadeTime); }
                foreach (var fade in TransitionFade.all) { fade.ResetCullingMask(); }
                break;
            case TransitionFadeType.BeastGuts:
                foreach (var fade in TransitionFade.all) { fade.FadeIn(fadeTime, Color.red, true); }
                break;
            case TransitionFadeType.Teleporter:
                foreach (var camera in MainCamera.all) { camera.FadeGlitchOut(fadeTime); }
                foreach (var fade in TransitionFade.all) { fade.FadeIn(fadeTime, Constants.blasterGreen, true); }
                break;
            default:
                foreach (var fade in TransitionFade.all) { fade.FadeIn(Constants.transitionFadeTime, Color.black, true); }
                break;
        }

        var game = SaveGameManager.activeGame;
        if (game != null)
        {
            game.SetAllPositions(lastRoomPosition, exitPoint);

            if (game.allowAchievements)
            {
                var environmentsDiscovered = SaveGameManager.activeSlot.environmentsDiscovered;
                if (!environmentsDiscovered.Contains(roomEnv))
                {
                    environmentsDiscovered.Add(roomEnv);
                    AchievementManager.instance.EnvironmentDiscovered(roomEnv);
                }
            }

            SaveGameManager.instance.Save();
        }
        else
        {
            Debug.LogWarning("SaveGameManager.instance.activeGame is null. Progress not saved");
        }

        foreach (var player in players)
        {
            player.transform.position = exitPoint;
            player.SetLastSafePosition();
            player.enabled = true;
            player.Respawn();
        }

        _globalTransition = false;
    }

    private IEnumerator LoadSaveRoomAndRespawnThere(Int2D saveRoomPos)
    {
        yield return StartCoroutine(BeginGlobalTransition());

        var previousRooms = FindObjectsByType<Room>();
        var players = PlayerManager.instance.players;

        foreach (var player in players)
        {
            player.controller2D.enabled = false;
            player.enabled = false;
        }
        
        foreach (var fade in TransitionFade.all) { fade.FadeOut(Constants.transitionFadeTime); }
        yield return new WaitForSeconds(Constants.transitionFadeTime);

        var roomAbstract = layout.GetRoomAtPositon(saveRoomPos);
        Room room = null;
        yield return StartCoroutine(LoadRoomScene(roomAbstract, r => room = r));

        EnterRoom(room);
        room.AssignAbstract(roomAbstract);

        var save = room.GetComponentInChildren<SaveStation>();

        MusicController.instance.SetMusicFromRoom(roomAbstract);

        while (!save.ready)
        {
            yield return null;
        }

        var scene = SceneManager.GetSceneByName("Core");
        SceneManager.SetActiveScene(scene);

        foreach (var previousRoom in previousRooms) { yield return UnloadRoom(previousRoom); }
        ManageResources();

        var activeGame = SaveGameManager.activeGame;
        if (activeGame != null)
        {
            activeGame.activeSaveRoomPositions.Remove(saveRoomPos);
            activeGame.destroyedSaveRoomPositions.Add(saveRoomPos);
            activeGame.SetAllPositions(saveRoomPos, save.playerPosition.position);
            SaveGameManager.instance.Save(false, true);
        }

        foreach (var fade in TransitionFade.all) { fade.FadeIn(Constants.transitionFadeTime); }

        foreach (var player in players)
        {
            save.RespawnPlayer(player);
        }

        _globalTransition = false;
    }

    private IEnumerator LoadLastRoomAndRespawnThere()
    {
        if (SaveGameManager.activeGame == null) { yield break; }

        var players = PlayerManager.instance.players;

        yield return StartCoroutine(BeginGlobalTransition());

        var saveRoomPos = SaveGameManager.activeGame.lastRoom;

        var previousRooms = FindObjectsByType<Room>();

        foreach (var player in players)
        {
            player.controller2D.enabled = false;
            player.enabled = false;
        }

        foreach (var fade in TransitionFade.all) { fade.FadeOut(Constants.transitionFadeTime); }
        yield return new WaitForSeconds(Constants.transitionFadeTime);

        var roomAbstract = layout.GetRoomAtPositon(saveRoomPos);
        Room room = null;
        yield return StartCoroutine(LoadRoomScene(roomAbstract, r => room = r));

        EnterRoom(room);
        room.AssignAbstract(roomAbstract);

        MusicController.instance.SetMusicFromRoom(roomAbstract);

        
        yield return null;        

        var scene = SceneManager.GetSceneByName("Core");
        SceneManager.SetActiveScene(scene);

        foreach (var previousRoom in previousRooms) { yield return UnloadRoom(previousRoom); }
        ManageResources();

        foreach (var player in players)
        {
            player.transform.position = SaveGameManager.activeGame.playerStart;
            player.enabled = true;
            player.Respawn(false);
        }

        foreach (var fade in TransitionFade.all) { fade.FadeIn(Constants.transitionFadeTime); }

        _globalTransition = false;
    }

    private IEnumerator Transition(RoomTransitionTrigger enteredTrigger, Player player)
    {
        var rules = GameRules.current;
        var alone = rules.playersTravelAlone;
        var players = alone ? new List<Player> { player } : PlayerManager.instance.players.ToList();

        var previousRoom = RoomFor(player);
        var previousEnv = previousRoom.roomAbstract.assignedRoomInfo.environmentType;
        var previousEnvFx = previousRoom.roomAbstract.environmentalEffect;
        var leadsMusic = player == PlayerManager.instance.player1;

        //a room partners are still transitioning into is entered with them: fade out now, fade in when they do
        var targetAbstract = layout.GetRoomAtPositon(enteredTrigger.targetGridPosition);
        var targetRoom = _loadedRooms.Find(r => r && r.roomAbstract == targetAbstract);
        var firstIntoMegaBeast = alone && targetAbstract.assignedRoomInfo.roomType == RoomType.MegaBeast &&
                                 SaveGameManager.activeGame != null && !SaveGameManager.activeGame.roomsVisited.Contains(targetAbstract.roomID);
        var leaders = alone && !HasSettledPlayer(targetRoom) ? PlayersEntering(targetAbstract) : new List<Player>();
        //a room a partner is already playing in needs no load, so the player keeps falling or moving, with no input
        var quick = alone && targetRoom && leaders.Count == 0;

        _playersAtDoors.Add(player);
        _roomsBeingLeft[player] = previousRoom;
        _roomsBeingEntered[player] = targetAbstract;

        var fade = TransitionFade.For(player);
        //the trigger stays live so a partner following through it gets a transition of their own
        if (!alone) { enteredTrigger.trigger.enabled = false; }

        foreach (var p in players)
        {
            _playersInTransit.Add(p);
            //stopping a phase re-enables the player, so it comes before the hold below
            if (alone) { p.GetComponent<PlayerSpecialMoves>().StopIfActive<PlayerPhase>(); }
            if (quick)
            {
                p.controller = new IdlePlayerInput(p.controller);
            }
            else
            {
                p.controller2D.enabled = false;
                p.enabled = false;
            }
        }

        fade.FadeOut(Constants.transitionFadeTime);
        yield return new WaitForSeconds(Constants.transitionFadeTime);

        //the load holds the player still, and a partner left behind should not be watching that
        var hidden = alone && !quick ? HideBodies(players) : new List<Renderer>();

        yield return StartCoroutine(WaitForLeadersToLoad(leaders, targetAbstract));
        yield return StartCoroutine(LoadRoomAtPosition(enteredTrigger.targetGridPosition, leadsMusic, players));

        if (RoomFor(player) == previousRoom)
        {
            //the room could not be loaded and a glitch teleport has taken over
            foreach (var p in players)
            {
                if (quick) { p.controller = ((IdlePlayerInput)p.controller).held; }
                _playersInTransit.Remove(p);
            }
            ShowBodies(hidden);
            _roomsBeingLeft.Remove(player);
            _roomsBeingEntered.Remove(player);
            _playersAtDoors.Remove(player);
            yield break;
        }

        var scene = SceneManager.GetSceneByName("Core");
        SceneManager.SetActiveScene(scene);

        if (!quick) { yield return null; }

        var doorTriggers = FindObjectsByType<RoomTransitionTrigger>();
        var validTriggers = doorTriggers.Where(t => t.direction == enteredTrigger.direction.Opposite() && t.parentGridPosition == enteredTrigger.targetGridPosition).ToArray();
        if (!validTriggers.Any())
        {
            var message = "DoorTransitionTrigger " + enteredTrigger.name + " at " + enteredTrigger.transform.position + " could find no valid connected triggers";
            if(previousRoom) { message += " in room " + previousRoom.name + "."; }
            throw new Exception(message);
        }

        var connectedTrigger = validTriggers.First();

        connectedTrigger.StopAllCoroutines();
        if (!alone) { connectedTrigger.trigger.enabled = false; }

        if (connectedTrigger.door)
        {
            connectedTrigger.door.Open(true);
        }

        var exitPoint = connectedTrigger.exitPoint;

        if (enteredTrigger.direction.isHorizontal())
        {
            exitPoint.y = player.transform.position.y;
        }
        else
        {
            exitPoint.x = player.transform.position.x;
        }


        var camera = MainCamera.For(player);
        if (quick) { camera.tweenSpeedScale = 1.333f; }

        foreach (var p in players)
        {
            p.transform.position = exitPoint;
            p.SetLastSafePosition();
        }

        ShowBodies(hidden);

        if (firstIntoMegaBeast) { BringPartners(targetAbstract, exitPoint); }

        //a live player must not drop back through the door
        if (quick && connectedTrigger.door) { connectedTrigger.door.Close(); }

        //wait for camera bounds to be hit
        var frames = 0; ///FIX THIS! (ZOOMING BREAKS IT!!!)
        while (!camera.tweening && frames < 60) //trying to give this up to a second to catch the camera tweening
        {
            frames++;
            yield return null;
        }

        if (rules.worldPausesForOnePlayer) { Time.timeScale = 0; }

        //wait for camera bounds to finish
        while (camera.tweening)
        {
            yield return null;
        }
        camera.tweenSpeedScale = 1;

        while (leaders.Any(l => IsEntering(l, targetAbstract))) { yield return null; }
        _roomsBeingEntered.Remove(player);

        foreach (var p in players) { onTransitionComplete?.Invoke(p); }
        fade.FadeIn(Constants.transitionFadeTime);
        if (rules.worldPausesForOnePlayer) { Time.timeScale = 1; }

        var activeGame = SaveGameManager.activeGame;
        if (activeGame != null)
        {
            foreach (var p in players) { activeGame.SetPosition(p.saveId, enteredTrigger.targetGridPosition, exitPoint); }

            if (activeGame.allowAchievements)
            {
                var environment = targetAbstract.assignedRoomInfo.environmentType;
                var slot = SaveGameManager.activeSlot;
                if (!slot.environmentsDiscovered.Contains(environment))
                {
                    slot.environmentsDiscovered.Add(environment);
                    AchievementManager.instance.EnvironmentDiscovered(environment);
                }

                if(!slot.achievements.Contains(AchievementID.WallJump))
                {
                    player.GetComponent<PlayerItems>().UpdateTraversalCapabilities();
                    var current = player.traversalCapabilities;
                    if (CheckForWallJump(RoomFor(player), current, previousEnvFx, previousEnv))
                    {
                        PlayerManager.instance.allowWallJump = true;
                        AchievementManager.instance.TryEarnAchievement(AchievementID.WallJump, player);
                    }
                }
            }

            SaveGameManager.instance.Save();
        }
        else
        {
            Debug.LogWarning("SaveGameManager.instance.activeGame is null. Progress not saved");
        }

        if (!quick && connectedTrigger.door) { connectedTrigger.door.Close(); }

        //the door used may belong to a room other than the one left
        _roomsBeingLeft.Remove(player);
        yield return StartCoroutine(UnloadEmptyRooms());

        //the partner is still in the room left behind, so its door shuts
        if (enteredTrigger && enteredTrigger.door) { enteredTrigger.door.Close(); }

        foreach (var p in players)
        {
            if (alone && RoomContaining(p.transform.position) != RoomFor(p))
            {
                Debug.LogError($"{p.name} left the transition into {RoomFor(p).name} at {p.transform.position}; returning to {exitPoint}.");
                p.transform.position = exitPoint;
            }

            if (quick)
            {
                p.controller = ((IdlePlayerInput)p.controller).held;
            }
            else
            {
                p.enabled = true;
                p.controller2D.enabled = true;
            }
            _playersInTransit.Remove(p);
        }
        connectedTrigger.trigger.enabled = true;

        _playersAtDoors.Remove(player);
    }

    private static List<Renderer> HideBodies(List<Player> players)
    {
        var hidden = new List<Renderer>();
        foreach (var player in players)
        {
            hidden.AddRange(player.GetComponentsInChildren<Renderer>());
            foreach (var follower in player.GetComponent<PlayerFollowers>().followers)
            {
                if (follower && follower.mainRenderer) { hidden.Add(follower.mainRenderer); }
            }
        }

        hidden.RemoveAll(r => !r.enabled);
        foreach (var renderer in hidden) { renderer.enabled = false; }
        return hidden;
    }

    private static void ShowBodies(List<Renderer> hidden)
    {
        foreach (var renderer in hidden) { if (renderer) { renderer.enabled = true; } }
    }

    private void BringPartners(RoomAbstract room, Vector3 landing)
    {
        foreach (var partner in PlayerManager.instance.players.Where(p => !IsEntering(p, room)))
        {
            if (NPCDialogueManager.instance.InDialogue(partner)) { NPCDialogueManager.instance.HideDialogueScreen(true); }
            if (Automap.Of(partner) is { } map) { map.CancelGridSelect(); }
            StartCoroutine(TeleportOnePlayer(partner, room.gridPosition, landing));
        }
    }

    private bool CheckForWallJump(Room room, TraversalCapabilities current, EnvironmentalEffect previousEnvFX, EnvironmentType previousEnv)
    {
        if(room.roomAbstract.assignedRoomInfo.environmentType == EnvironmentType.Glitch) { return false; }

        if (room.roomAbstract.environmentalEffect.RequiresTraversalAbility() &&
            room.roomAbstract.environmentalEffect != previousEnvFX) { return false; }

        var expected = room.roomAbstract.ExpectedCapabilities(layout.traversalCapabilities);
        if (current.effectiveJumpHeight < (expected.effectiveJumpHeight - 0.2f) ||
            (!current.shotIgnoresTerrain && expected.shotIgnoresTerrain) ||
            (!current.canTraverseGroundedSmallGaps && expected.canTraverseGroundedSmallGaps) ||
            (!current.canPhaseThroughWalls && expected.canPhaseThroughWalls))
        {
            return true;
        }

        if (expected.damageTypes != 0)
        {
            var dTypes = expected.damageTypes.GetFlags();
            foreach (var d in dTypes)
            {
                if (d == DamageType.Generic) continue;
                if (!current.damageTypes.HasFlag(d)) return true;
            }
        }

        if (expected.environmentalResistance != EnvironmentalEffect.None &&
            !current.environmentalResistance.HasFlag(expected.environmentalResistance) &&
            (room.roomAbstract.assignedRoomInfo.environmentType != previousEnv ||
            room.roomAbstract.assignedRoomInfo.roomType == RoomType.BossRoom ||
            room.roomAbstract.assignedRoomInfo.roomType == RoomType.ItemRoom))
        {
            return true;
        }

        return false;
    }

    private void ManageResources()
    {
        _loadCounter++;
        if (_loadCounter >= 15)
        {
            _loadCounter = 0;
            Resources.UnloadUnusedAssets();
            Debug.Log("Unloading Unused Assets!");
        }
        else
        {
            GC.Collect();
        }
    }
}
