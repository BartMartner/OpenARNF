using UnityEngine;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// The field-for-field mapping between <see cref="SaveGameData"/> and the player, and the onSave
/// subscription that copies the player into the save before each write. The orchestration around a
/// load (MatchItems, mirror mode, respawning the activated item and the nanobot swarm) stays in
/// Player.Start, where its ordering is visible.
/// </summary>
[RequireComponent(typeof(Player))]
[RequireComponent(typeof(PlayerItems))]
[RequireComponent(typeof(PlayerStats))]
[RequireComponent(typeof(PlayerWallet))]
[RequireComponent(typeof(PlayerFollowers))]
public class PlayerSaveSync : MonoBehaviour
{
    private Player _player;
    private PlayerItems _items;
    private PlayerStats _stats;
    private PlayerWallet _wallet;
    private PlayerFollowers _followerGroup;

    private void Awake()
    {
        _player = GetComponent<Player>();
        _items = GetComponent<PlayerItems>();
        _stats = GetComponent<PlayerStats>();
        _wallet = GetComponent<PlayerWallet>();
        _followerGroup = GetComponent<PlayerFollowers>();
    }

    private void OnDestroy() => StopSaving();

    public void StartSaving() => SaveGameManager.instance.onSave += Save;

    public void StopSaving()
    {
        if (SaveGameManager.instance) { SaveGameManager.instance.onSave -= Save; }
    }

    public int SavedNanobots(SaveGameData activeGame) => activeGame.PlayerData(_player.saveId).nanobots;

    /// <summary>
    /// Copies a saved game onto the player. Several PlayerActivatedItem subclasses override Initialize, so
    /// the equipped item is restored between the item lists and the stats.
    /// </summary>
    public void Load(SaveGameData activeGame)
    {
        var saved = activeGame.PlayerData(_player.saveId);

        _items.itemsApplied = new HashSet<MajorItem>(saved.itemsApplied);
        _items.itemsPossessed = saved.itemsPossessed.ToList();

        if (saved.activatedItem != 0)
        {
            _items.activatedItem = Instantiate(Resources.Load($"ActivatedItems/{saved.activatedItem}")) as PlayerActivatedItem;
            _items.activatedItem.Initialize(_player);
        }

        _stats.healthUps = activeGame.healthUpsCollected;
        _player.health = activeGame.playerHealth;

        _stats.energyUps = saved.energyUps;
        _stats.speedUps = saved.speedUps;
        _stats.attackUps = saved.attackUps;
        _stats.damageUps = saved.damageUps;
        _stats.shotSpeedUps = saved.shotSpeedUps;
        _player.energy = saved.energy;
        _wallet.grayScrap = saved.grayScrap;
        _wallet.redScrap = saved.redScrap;
        _wallet.greenScrap = saved.greenScrap;
        _wallet.blueScrap = saved.blueScrap;
    }

    private void Save()
    {
        var activeGame = SaveGameManager.activeGame;
        if (activeGame == null) return;

        var saved = activeGame.PlayerData(_player.saveId);
        if (_player.state == DamageableState.Alive) { saved.energy = _player.energy; }
        saved.activatedItem = _items.activatedItem ? _items.activatedItem.item : MajorItem.None;
        saved.energyUps = _stats.energyUps;
        saved.damageUps = _stats.damageUps;
        saved.attackUps = _stats.attackUps;
        saved.speedUps = _stats.speedUps;
        saved.shotSpeedUps = _stats.shotSpeedUps;
        saved.nanobots = _followerGroup.nanobots.Count;
        saved.grayScrap = _wallet.grayScrap;
        saved.redScrap = _wallet.redScrap;
        saved.greenScrap = _wallet.greenScrap;
        saved.blueScrap = _wallet.blueScrap;
        activeGame.SetPlayerData(_player.saveId, saved);

        if (_player.saveId != 0) { return; }

        if (_player.state == DamageableState.Alive) { activeGame.playerHealth = _player.health; }
        activeGame.healthUpsCollected = _stats.healthUps;
    }
}
