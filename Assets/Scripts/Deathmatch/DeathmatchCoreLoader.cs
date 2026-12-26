using UnityEngine;
using UnityEngine.SceneManagement;

public class DeathmatchCoreLoader : MonoBehaviour
{
    public bool alwaysLoad;

    private void Awake()
    {
        var deathmatchManager = FindAnyObjectByType<DeathmatchManager>();

        if (alwaysLoad || !deathmatchManager)
        {
            SceneManager.LoadScene("DeathmatchCore", LoadSceneMode.Additive);
        }

        Destroy(gameObject);
    }
}
