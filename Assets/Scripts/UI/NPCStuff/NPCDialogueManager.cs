using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class NPCDialogueManager : MonoBehaviour
{
    public static NPCDialogueManager instance;
    public NPCDialogueScreen dialogueScreen;
    private Player _activePlayer;

    private bool _skipUdate;
    public bool skipUpdate => _skipUdate;

    private bool _dialogueActive;
    public bool dialogueActive => _dialogueActive;

    /// <summary>Whether <paramref name="player"/> is the one talking; in true co-op the other player keeps playing.</summary>
    public bool InDialogue(Player player) => _dialogueActive && player == _activePlayer;

    public void Awake()
    {
        if (instance)
        {
            Destroy(gameObject);
            return;
        }
        else
        {
            instance = this;
        }
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
        }
    }

    public void Update()
    {
        if (_skipUdate) return;

        if (dialogueActive && !dialogueScreen.busy)
        {
            if (dialogueScreen.dialogueQueue.Count > 0 && _activePlayer.controller.GetButtonDown("UISubmit"))
            {
                dialogueScreen.AdvanceQueue();
            }

            if (_activePlayer.controller.GetButtonDown("UICancel"))
            {
                HideDialogueScreen();
            }
        }
    }

    public void ShowShrineScreen(ShrineInfo info, Player player)
    {
        _dialogueActive = true;
        _activePlayer = player;
        player.ResetAnimatorAndCollision();
        PresentFor(player);
        dialogueScreen.ShowShrine(info, player);
        SetImageForControl.ShowFor(dialogueScreen.gameObject, player);
        StartCoroutine(PostInitializeDelay());
    }

    public void ShowShopScreen(ShopInfo info, Player player)
    {
        _dialogueActive = true;
        _activePlayer = player;
        player.ResetAnimatorAndCollision();
        PresentFor(player);
        dialogueScreen.ShowShop(info, player);
        SetImageForControl.ShowFor(dialogueScreen.gameObject, player);
        StartCoroutine(PostInitializeDelay());
    }

    public void ShowDialogueScreen(DialogueInfo info, Player player)
    {
        _dialogueActive = true;
        _activePlayer = player;
        player.ResetAnimatorAndCollision();
        PresentFor(player);
        dialogueScreen.ShowDialogue(info);
        SetImageForControl.ShowFor(dialogueScreen.gameObject, player);
        StartCoroutine(PostInitializeDelay());
    }

    private void PresentFor(Player player)
    {
        if (GameRules.current.splitScreen) { PlayerManager.instance.splitScreen.Present(dialogueScreen.transform, player); }
    }

    public void HideDialogueScreen(bool silent = false)
    {
        StartCoroutine(WaitFrameHide(silent));
    }

    //If we don't wait for on button up, the player acts based on the input. But if GetButtonUp is used in update, it could hide automatically if the talk to npc button is mapped to B.
    private IEnumerator WaitFrameHide(bool silent)
    {
        _skipUdate = true;
        while (_activePlayer.controller.GetButton("UICancel"))
        {
            yield return null;
        }

        if (!silent) UISounds.instance.Cancel();

        _dialogueActive = false;
        _skipUdate = false;
        dialogueScreen.Hide();
    }

    private IEnumerator PostInitializeDelay()
    {
        _skipUdate = true;
        yield return new WaitForSeconds(0.1f);
        _skipUdate = false;
    }
}

[Serializable]
public class DialogueInfo
{
    public string NPCName;
    [TextArea]    
    public string dialogue;
    public Sprite portrait;
    public GameObject dialoguePrefab;
}

[Serializable]
public class ShopInfo : DialogueInfo
{
    public Animator npcAnimator;
    public ShopType shopType;
    public Transform[] activatedItemSpots;
    public string purchasingDialogue = "As you wish.";
    public string anythingElseDialogue = "Anything else?";
    public string notEnoughDialogue = "You don't have what it takes.";
    public string emptyDialogue = "There's nothing more I can do for you.";
    public List<MajorItem> items;
    public bool hideItemIcons;
    public float grayPriceMod = 1f;
    public float redPriceMod = 1f;
    public float greenPriceMod = 1f;
    public float bluePriceMod = 1f;
}

