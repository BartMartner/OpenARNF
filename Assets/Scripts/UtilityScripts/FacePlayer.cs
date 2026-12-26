using UnityEngine;

public class FacePlayer : BaseMovementBehaviour
{
    public bool invert;

    public void Update()
    {
        var player = PlayerManager.instance ? PlayerManager.instance.GetClosestPlayer(transform.position, false) : null;
        if (!player) return;
        var playerDeltaX = player.transform.position.x - transform.position.x;
        if (invert)
        {
            transform.rotation = playerDeltaX > 0 ? Constants.flippedFacing : Quaternion.identity;
        }
        else
        {
            transform.rotation = playerDeltaX > 0 ? Quaternion.identity : Constants.flippedFacing;
        }
    }
}
