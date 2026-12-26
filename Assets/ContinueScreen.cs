using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class ContinueScreen : MonoBehaviour
{
    public static ContinueScreen instance;
    public Text continueText;
    public Text coinsText;
    public bool visible => _visible;
    private bool _visible;
    public float timer = 9;
    private Player _player;

    public void Awake()
    {
#if !ARCADE
        Destroy(gameObject);
        return;
#else
        instance = this;
        gameObject.SetActive(false);
#endif
    }

    public void Show(Player player)
    {
        _player = player;
        _visible = true;
        Time.timeScale = 0;
        gameObject.SetActive(true);
        timer = 9;
    }

    public void Hide()
    {
        _visible = true;
        Time.timeScale = 1;
        gameObject.SetActive(false);
        timer = 9;
    }

    private void Update()
    {
        if (_visible)
        {
            if (_player)
            {
                coinsText.text = "Coins: " + _player.extraLives;
            }
            else
            {
                coinsText.text = "Coins: Error";
            }

            timer -= Time.unscaledDeltaTime;
            if (timer < 0) { BackToStartScreen(); }
            else { continueText.text = "Continue? " + Mathf.RoundToInt(timer); }
        }
    }

    public void Continue()
    {
        if (_player && _player.extraLives > 0)
        {
            Hide();
            _player.UseExtraLife();
        }
        else
        {
            UISounds.instance.UIFail();
        }
    }

    public void BackToStartScreen()
    {
        _visible = false;
        Time.timeScale = 1;
        SaveGameManager.instance.ClearActiveGame();
        SceneManager.LoadScene("StartScreen");
    }

    public void OnDestroy()
    {
        if (instance = this)
        {
            instance = null;
        }
    }
}
