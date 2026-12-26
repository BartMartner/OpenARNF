using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public class SplashScreenWait : MonoBehaviour
{
	// Use this for initialization
	IEnumerator Start ()
    {
        yield return new WaitForSeconds(0.5f);

		while(!SplashScreen.isFinished)
        {
            yield return null;
        }

        SceneManager.LoadScene("Backstory");
	}
}
