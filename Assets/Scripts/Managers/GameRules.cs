/// <summary>
/// The decisions that differ by game mode. The standard rules are one screen and one world clock shared by
/// everyone, which covers single player, drop-in co-op orbs and deathmatch.
/// </summary>
public class GameRules
{
    public static readonly GameRules standard = new();
    public static readonly GameRules trueCoOp = new TrueCoOpRules();

    public static GameRules current => PlayerManager.instance ? PlayerManager.instance.rules : standard;

    public static GameRules For(GameMode? mode, bool deathmatch) =>
        mode == GameMode.TrueCoOp && !deathmatch ? trueCoOp : standard;

    /// <summary>Players who are in the game from the start, rather than dropping in.</summary>
    public virtual int fixedPlayers => 1;
    public virtual bool splitScreen => false;
    public virtual bool dropInCoOp => true;

    /// <summary>A door or teleporter takes only the player who used it, and the world keeps running for the rest.</summary>
    public virtual bool playersTravelAlone => false;

    /// <summary>One player's transition camera, boss intro or map teleporter select stops the game.</summary>
    public virtual bool worldPausesForOnePlayer => true;

    /// <summary>Music is player one's: rooms the others are in do not change it.</summary>
    public virtual bool musicFollowsPlayerOne => false;

    public virtual bool playersHaveOwnSaveData => false;

    /// <summary>Players die together, and player one alone decides what happens next.</summary>
    public virtual bool sharedHealth => false;

    public virtual bool sharesTraversalItems => false;

    /// <summary>Whichever player pressed pause owns the pause menu.</summary>
    public virtual bool pauseMenuFollowsPauser => false;

    /// <summary>Whether collecting <paramref name="item"/> stops the game for the item screen, rather than showing a toast.</summary>
    public virtual bool ShowsItemScreen(ItemInfo item) => true;
}

public class TrueCoOpRules : GameRules
{
    public override int fixedPlayers => Constants.trueCoOpPlayers;
    public override bool splitScreen => true;
    public override bool dropInCoOp => false;
    public override bool playersTravelAlone => true;
    public override bool worldPausesForOnePlayer => false;
    public override bool musicFollowsPlayerOne => true;
    public override bool playersHaveOwnSaveData => true;
    public override bool sharedHealth => true;
    public override bool sharesTraversalItems => true;
    public override bool pauseMenuFollowsPauser => true;
    public override bool ShowsItemScreen(ItemInfo item) => item is MajorItemInfo { isTraversalItem: true };
}
