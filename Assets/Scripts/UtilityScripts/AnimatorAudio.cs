using UnityEngine;

/// <summary>
/// Plays one-shot clips for whatever this object is, through its own AudioSource when it has one and
/// at a point in the world when it does not. Animation events name these methods directly, which is
/// why the fixed-volume variants exist - an animation event can only pass one argument.
/// </summary>
public class AnimatorAudio : MonoBehaviour
{
    public AudioSource audioSource;

    /// <summary>
    /// Where a sourceless clip is played from, for anything whose transform is not where it looks
    /// like it is.
    /// </summary>
    public Transform altPosition;

    public Vector3 position => altPosition ? altPosition.position : transform.position;

    private void Awake()
    {
        //searches children, because several bosses keep their AudioSource on a child of the root
        if (!audioSource) { audioSource = GetComponentInChildren<AudioSource>(); }
    }

    public void PlayOneShot(AudioClip audioClip) => PlayOneShotAtVolume(audioClip, 1);

    public void PlayOneShotHalfVolume(AudioClip audioClip) => PlayOneShotAtVolume(audioClip, 0.5f);

    public void PlayOneShotQuarterVolume(AudioClip audioClip) => PlayOneShotAtVolume(audioClip, 0.25f);

    public void PlayOneShotAtVolume(AudioClip audioClip, float volume)
    {
        if (!audioClip)
        {
            Debug.LogError(gameObject.name + " tried to play a null audioClip.");
            return;
        }

        if (audioSource)
        {
            audioSource.PlayOneShot(audioClip, volume);
        }
        else
        {
            AudioManager.instance.PlayClipAtPoint(audioClip, position, volume);
        }
    }
}
