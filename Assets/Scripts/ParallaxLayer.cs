using UnityEngine;

/// <summary>A background that <see cref="CameraParallax"/> places for each game camera.</summary>
public abstract class ParallaxLayer : MonoBehaviour
{
    private bool _started;
    private bool _hidden;
    private Vector3 _shownLocalPosition;

    protected Vector3 originalLocalPosition { get; private set; }
    public Room room { get; private set; }

    protected virtual void Start()
    {
        originalLocalPosition = transform.localPosition;
        room = GetComponentInParent<Room>();
        _started = true;
        CameraParallax.Add(this);
    }

    protected void OnEnable()
    {
        if (_started) { CameraParallax.Add(this); }
    }

    protected void OnDisable() => CameraParallax.Remove(this);

    public void Show(Vector3 cameraPosition)
    {
        if (_hidden)
        {
            transform.localPosition = _shownLocalPosition;
            _hidden = false;
        }
        Place(cameraPosition);
    }

    /// <summary>Moves the layer out of view, to be put back by the next <see cref="Show"/>.</summary>
    public void Hide(Vector3 hiddenPosition)
    {
        if (!_hidden)
        {
            _shownLocalPosition = transform.localPosition;
            _hidden = true;
        }
        transform.position = hiddenPosition;
    }

    protected abstract void Place(Vector3 cameraPosition);
}
