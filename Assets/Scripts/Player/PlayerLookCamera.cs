using UnityEngine;

/// <summary>
/// Holding up or down while standing still pans the camera. The camera reference stays on
/// <see cref="Player"/> - it is used for far more than looking, and the Core scene overrides it on the
/// prefab instance - so this only owns the timer that decides when the pan kicks in.
/// </summary>
public class PlayerLookCamera : MonoBehaviour
{
    private float _lookTimer;

    public void Tick(MainCamera mainCamera, float yAxis, float absYAxis, bool moving,
        bool grounded, bool attacking, bool gravityFlipped)
    {
        var activeSlot = SaveGameManager.activeSlot;

        if (activeSlot == null || activeSlot.lookControls)
        {
            var lookAxis = gravityFlipped ? -yAxis : yAxis;

            if (absYAxis > 0.75f && grounded && !moving && !attacking)
            {
                if (lookAxis > 0)
                {
                    if (_lookTimer < 0) _lookTimer = 0;
                    _lookTimer += Time.deltaTime;
                }
                else if (lookAxis < 0)
                {
                    if (_lookTimer > 0) _lookTimer = 0;
                    _lookTimer -= Time.deltaTime;
                }
            }
            else
            {
                _lookTimer = 0;
            }

            if (_lookTimer > 1.25f || _lookTimer < -1.25f)
            {
                mainCamera.yLookMod = Mathf.MoveTowards(mainCamera.yLookMod, Mathf.Sign(_lookTimer) * 2.25f, Time.deltaTime * 7f);
            }
            else if (mainCamera.yLookMod != 0)
            {
                mainCamera.yLookMod = Mathf.MoveTowards(mainCamera.yLookMod, 0, Time.deltaTime * 7f);
            }
        }
        else if (mainCamera.yLookMod != 0)
        {
            mainCamera.yLookMod = Mathf.MoveTowards(mainCamera.yLookMod, 0, Time.deltaTime * 5f);
        }
    }
}
