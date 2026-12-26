using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class BeastGutsPortal : MonoBehaviour
{
    public Collider2D trigger;
    private SpriteRenderer _renderer;
    private float _offsetY;
    private bool _triggered;
    private readonly HashSet<Player> _playersInside = new();
    private void Awake()
    {
        _renderer = GetComponent<SpriteRenderer>();
    }

    public void Show()
    {
        gameObject.SetActive(true);
    }

    private void Update()
    {
        _offsetY += Time.deltaTime * 0.05f;
        _offsetY = _offsetY % 1;
        _renderer.material.SetFloat("_OffsetY", -_offsetY);
    }

    private void OnTriggerStay2D(Collider2D collision)
    {
        if (_triggered) { return; }

        var player = collision.GetComponent<Player>();
        if (!player) { return; }

        _playersInside.Add(player);
        if (_playersInside.IsSupersetOf(PlayerManager.instance.players))
        {
            _triggered = true;
            trigger.enabled = false;
            StartCoroutine(TransitionSequence());
        }
    }

    private void OnTriggerExit2D(Collider2D collision)
    {
        var player = collision.GetComponent<Player>();
        if (player) { _playersInside.Remove(player); }
    }

    private IEnumerator TransitionSequence()
    {
        var players = PlayerManager.instance.players;
        var timer = 0f;
        foreach (var player in players)
        {
            player.enabled = false;
            player.GetComponent<PlayerAnimatorDriver>().SetInAir();
        }

        while (timer < 2)
        {
            FloatUp(players);
            timer += Time.deltaTime;
            yield return null;
        }

        if (LayoutManager.instance)
        {
            UISounds.instance.BeastGutsFade();
            LayoutManager.instance.TeleportToBeastGuts();
        }

        timer = 0f;
        while (timer < 10)
        {
            FloatUp(players);
            timer += Time.deltaTime;
            yield return null;
        }
    }

    private void FloatUp(List<Player> players)
    {
        foreach (var player in players)
        {
            var position = player.transform.position;
            position += Vector3.up * Time.deltaTime * 2f;
            position.x = Mathf.MoveTowards(position.x, transform.position.x, 3 * Time.deltaTime);
            player.transform.position = position;
        }
    }
}
