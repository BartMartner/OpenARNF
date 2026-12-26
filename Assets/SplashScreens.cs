using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;

public class SplashScreens : MonoBehaviour
{
    public VideoPlayer videoPlayer;
    public Canvas canvas;
    public SwitchVideo switchVideo;
    private Animator _animator;
    private AudioSource _audioSource;
    private IPlayerInput _controller;

    private void Awake()
    {
        _animator = GetComponent<Animator>();
        _audioSource = GetComponent<AudioSource>();
    }

    private IEnumerator Start()
    {
        _controller = GameInput.systemPlayer;
        float t;
        
        yield return new WaitForSeconds(0.75f);
        videoPlayer.gameObject.SetActive(true);
        canvas.enabled = false;
        yield return new WaitForSeconds(1);
        while (videoPlayer.isPlaying && !_controller.GetButtonDown("UISubmit"))
        {
            yield return null;
        }
        videoPlayer.gameObject.SetActive(false);
        canvas.enabled = true;

        yield return null;
      
        _animator.Play("Controller");
        t = 0f;
        while (t < 4)
        {
          t += Time.unscaledDeltaTime;
          if (GameInput.GetAnyButtonDown()) { break; }
          yield return null;
        }
      
        yield return null;
        SceneManager.LoadScene("Backstory");
    }

    public void PlayOneShot(AudioClip audioClip)
    {
        _audioSource.PlayOneShot(audioClip);
    }
}
