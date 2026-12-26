using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public class BackstoryScrawl : MonoBehaviour
{
    private bool _ready;
    // Use this for initialization

    protected IPlayerInput _controller;

    public IEnumerator Start()
    {
        _controller = GameInput.systemPlayer;
        yield return new WaitForSeconds(0.25f);
        _ready = true;
    }

    // Update is called once per frame
    void Update()
    {
        if (_ready && _controller.GetAnyButtonDown())
        {
            UISounds.instance.Confirm();
            SceneManager.LoadScene("StartScreen");
        }
    }

    public void StartScreen()
    {
        SceneManager.LoadScene("StartScreen");
    }
}
