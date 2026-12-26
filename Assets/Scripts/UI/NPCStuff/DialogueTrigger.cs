public class DialogueTrigger : ButtonTriggerBounds
{
    public DialogueInfo dialogueInfo;

    public override void OnSubmit()
    {
        UISounds.instance.Confirm();
        NPCDialogueManager.instance.ShowDialogueScreen(dialogueInfo, player);
        base.OnSubmit();
    }
}
