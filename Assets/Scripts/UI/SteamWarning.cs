using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class SteamWarning : MonoBehaviour
{
    public Text text;

#if STEAM
    public IEnumerator Start ()
    {
        yield return new WaitForSeconds(2f);

        if(!SteamManager.Initialized)
        {
            text.enabled = true;
            text.text = "Warning! Steam API could not be initialized. Progress might be lost. Try restarting Steam.";
        }
        else
        {
            Destroy(gameObject);
        }
	}
#else
    public void Awake()
    {
        Destroy(gameObject);
    }
#endif
}
