using UnityEngine;

public class CleanModeSprite : MonoBehaviour
{
    public Sprite cleanSprite;
	
	public void Awake ()
    {
#if !CLEAN
        if (SaveGameManager.activeSlot != null && SaveGameManager.activeSlot.blood == false)
#endif
        {
            var renderer = GetComponent<SpriteRenderer>();
            if (renderer)
            {
                renderer.sprite = cleanSprite;
            }
        }
	}
}
