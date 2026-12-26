using UnityEngine;

[CreateAssetMenu(fileName = "NanoswarmGenerator", menuName = "Player Activated Items/Nanoswarm Generator", order = 1)]
public class NanoswarmGenerator : PlayerActivatedItem
{
    public AudioClip spawnSound;

    public override void ButtonDown()
    {
        base.ButtonDown();

        if (Usable())
        {
            _player.energy -= energyCost;
            _followerGroup.SpawnNanobot(_player.transform.position);

            if (spawnSound)
            {
                _animatorAudio.PlayOneShot(spawnSound);
            }
        }
    }
}
