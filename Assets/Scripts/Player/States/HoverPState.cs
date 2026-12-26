using UnityEngine;

/// <summary>Hovering on the jet pack or hover boots while jump is held and the air's hover time lasts.</summary>
public class HoverPState : AirPState
{
    protected override bool bumpsHead => false;

    public override void OnEnter(Player player, PlayerState previous)
    {
        base.OnEnter(player, previous);
        rising = false;
        uncuttableTime = 0;
        player.hoverParticles.Play();
        player.hoverSound.Play();
    }

    public override void OnExit(PlayerState next)
    {
        TrackParticles();
        player.hoverParticles.Stop();
        player.hoverSound.Stop();
    }

    public override PlayerState Act()
    {
        if (!jumpAllowed) { return null; }

        ReadJump();
        if (hoverTimer > 0 && jumpHeld) { return null; }

        ClampShortHop(jumpHeld);
        return new AirPState();
    }

    public override void Update()
    {
        base.Update();
        if (!jumpAllowed) { return; }

        TrackParticles();
        var max = player.hoverMaxVelocity;
        velocity.y = Mathf.Clamp(velocity.y - player.gravity * 3 * Time.deltaTime, -max, max);
        hoverTimer -= Time.deltaTime;
    }

    private void TrackParticles()
    {
        var particles = player.hoverParticles.transform;
        var position = particles.localPosition;
        position.x = aiming.aim == -2 ? 0 : player.hoverParticleX;
        particles.localPosition = position;
    }
}
