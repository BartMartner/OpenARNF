using System.Collections;
using System.Linq;
using UnityEngine;

public class Teleporter : ButtonTriggerBounds
{
    public Animator animator;
    private Player _player;

    protected override IEnumerator Start()
    {
        yield return base.Start();

        var room = GetComponentInParent<Room>();
        StartCoroutine(AwaitArrivals(room));

        if (PlayerManager.instance.players.Any(p => p.teleporting && InRoom(p, room)))
        {
            animator.Play("OpenIdle");
        }
        else if(SaveGameManager.activeGame != null)
        {
            var game = SaveGameManager.activeGame;
            var location = Constants.WorldToLayoutPosition(transform.position).Int2D();
            if (game.discoveredTeleporters.Contains(location))
            {
                animator.Play("ActiveIdle");
            }
            else
            {
                SaveGameManager.activeGame.discoveredTeleporters.Add(location);
                while (LayoutManager.RoomPaused(transform.position)) { yield return null; }
                yield return new WaitForSeconds(0.5f);
                animator.Play("Activate");

                if (AchievementManager.instance && game.gameMode == GameMode.Normal && game.discoveredTeleporters.Count >= 3)
                {
                    AchievementManager.instance.WaitTryEarnAchievement(1f, AchievementID.PersonalTeleporter);
                }
            }
        }
    }

    /// <summary>Plays out each teleport that lands a player in this room, which in co-op may already be loaded.</summary>
    private IEnumerator AwaitArrivals(Room room)
    {
        while (true)
        {
            Player arrival;
            while (!(arrival = PlayerManager.instance.players.FirstOrDefault(p =>
                       p.teleporting && p.enabled && !LayoutManager.Transitioning(p) && InRoom(p, room))))
            {
                yield return null;
            }

            arrival.enabled = false;
            animator.Play("OpenIdle");
            yield return new WaitForSeconds(1f);
            animator.Play("Close");
            yield return new WaitForSeconds(3/18f);
            yield return StartCoroutine(arrival.flasher.FadeColor(1f, Constants.blasterGreen, 1, false));
            arrival.enabled = true;
            arrival.teleporting = false;
        }
    }

    private static bool InRoom(Player player, Room room) => !LayoutManager.instance || LayoutManager.instance.RoomFor(player) == room;

    public override void OnSubmit()
    {
        if (SaveGameManager.instance && Automap.For(player) is { } map)
        {
            _player = player;
            UISounds.instance.Confirm();
            map.OpenGridSelect(SaveGameManager.activeGame.discoveredTeleporters, SelectSpace);
            FadeOut();
        }
        base.OnSubmit();
    }

    public void SelectSpace(Int2D gridSpace)
    {
        StartCoroutine(Teleport(gridSpace));
    }

    public IEnumerator Teleport(Int2D gridSpace)
    {
        animator.Play("Open");
        _player.ResetAnimatorAndCollision();
        _player.teleporting = true;
        _player.enabled = false;
        yield return new WaitForSeconds(1f);
        yield return StartCoroutine(_player.flasher.FadeColor(1, Constants.blasterGreen, 1, true));
        var room = GetComponentInParent<Room>();
        var traveller = _player;
        LayoutManager.instance.TeleportPlayer(traveller, gridSpace);

        while (traveller.teleporting && InRoom(traveller, room)) { yield return null; }
        if (!InRoom(traveller, room)) { animator.Play("Close"); }
    }
}
