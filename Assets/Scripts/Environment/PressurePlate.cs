using UnityEngine;
using UnityEngine.Events;

public class PressurePlate : MonoBehaviour
{
    public UnityEvent onPressure;
    public SimpleAnimation usedAnimation;
    public AudioClip useSound;
    
    private SimpleAnimator _simpleAnimator;
    private AudioSource _audioSource;
    private bool _used;
    
    public void Start()
    {
        _audioSource = GetComponent<AudioSource>();
        _simpleAnimator = GetComponent<SimpleAnimator>();
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        if (_used) { return; }
        var player = other.GetComponent<Player>();
        if(!player  || !player.grounded) { return; }
        
        onPressure?.Invoke();
        _audioSource.PlayOneShot(useSound);
        SetUsed();
    }

    public void SetUsed()
    {
        _used = true;
        _simpleAnimator.simpleAnimation = usedAnimation;
        _simpleAnimator.Reset();
    }
}
