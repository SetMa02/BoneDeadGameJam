using UnityEngine;

namespace Bonedead
{
    /// Draws a harpy on every instance from the server's HarpyNetState: a billboard picture, its frames from the
    /// team's Animator (idle flapping, attack, hurt, death) when there is one, plus squash and stretch on top -
    /// wing-flap stretch, shaking screech, lean in the dive, a wobbling squash while stunned, hurt flash,
    /// silhouette until it notices the chimera, and on death it dissolves where it was into ash, like a zombie.
    /// Nothing here decides anything.
    public class HarpyView : MonoBehaviour
    {
        [SerializeField] HarpyAI ai;
        [SerializeField] SpriteRenderer picture;
        [Tooltip("Optional: plays the config's animation states on the picture.")]
        [SerializeField] Animator animator;
        [Tooltip("Ash it dissolves into on death, like a zombie (placed at the hit point).")]
        [SerializeField] ParticleSystem deathParticles;

        HarpyConfig config;
        float reveal = -1f;
        string playing;
        bool deathPlayed;

        void Awake()
        {
            config = ai.Config;
            ZombieView.ConfigureAsh(deathParticles, config.ParticleLifetime, config.ParticleSize, config.ParticleColor,
                config.ParticleGlowColor, config.ParticleVelocity, config.ParticleSpread, Vector3.zero, new Vector3(1.3f, 1.7f, 0.3f));
        }

        public void DetachParticles() => ZombieView.DetachAsh(deathParticles);

        // Late joiners start the ash part-way, matching the server's death time; it stops as the picture is gone.
        void PlayDeath(float age)
        {
            deathPlayed = true;
            if (deathParticles == null || age > config.DeathDuration) return;
            var emission = deathParticles.emission;
            emission.rateOverTime = config.ParticleEmissionRate;
            deathParticles.Play();
            Invoke(nameof(StopEmitting), Mathf.Max(0f, config.FadeDelay + config.FadeDuration - age));
        }

        void StopEmitting()
        {
            if (deathParticles != null) deathParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        void LateUpdate()
        {
            if (!ai.IsSpawned) return;
            var state = ai.Net.Value;
            double now = ai.NetworkManager.ServerTime.Time;
            float age = (float)(now - state.StateStart);
            var body = SharedBody.Instance;
            Vector3 viewer = body != null ? body.Head.position : transform.position - transform.forward;
            bool animated = animator != null && animator.runtimeAnimatorController != null;
            if (animated) Play(state.State);

            float flap = Mathf.Sin((float)now * config.FlapRate * Mathf.PI * 2f);
            float lean = 0f, squash = 0f;
            Vector3 offset = Vector3.zero;
            switch (state.State)
            {
                case HarpyState.Windup: offset = Random.insideUnitSphere * config.WindupShake; flap *= 2f; break;
                case HarpyState.Dive: lean = config.DiveLean; flap = 0f; break;
                case HarpyState.Stunned:
                    flap = 0f;
                    squash = 0.12f * Mathf.Abs(Mathf.Sin(age * 9f)) * Mathf.Exp(-age); // dazed wobble, settling
                    lean = Mathf.Sin(age * 6f) * 8f;
                    break;
                case HarpyState.Death: flap = 0f; if (!deathPlayed) PlayDeath(age); break;
            }
            // Animated frames have a centre pivot: centred on the hit point. The single picture stands on the root.
            Vector3 at = (animated ? ai.HitPoint : transform.position) + offset;
            picture.transform.SetPositionAndRotation(at, ZombiePose.Billboard(at, viewer, lean));
            float size = animated && picture.sprite != null ? picture.sprite.pixelsPerUnit / config.PixelsPerMeter : 1f;
            picture.transform.localScale = size * new Vector3(1f + flap * config.FlapAmount + squash, 1f - flap * config.FlapAmount * 0.5f - squash, 1f);

            reveal = ZombieView.Reveal(reveal, state.State == HarpyState.Idle, Time.deltaTime, config.RevealTime);
            var shown = Color.Lerp(config.SilhouetteColor, Color.white, reveal);
            bool hurt = now < state.HurtUntil && state.State != HarpyState.Death;
            if (state.State == HarpyState.Death) // the Death frame as a dark silhouette fading out behind the ash
                shown = new Color(config.SilhouetteColor.r, config.SilhouetteColor.g, config.SilhouetteColor.b,
                    1f - Mathf.Clamp01((age - config.FadeDelay) / Mathf.Max(0.01f, config.FadeDuration)));
            else if (hurt) shown *= config.HurtTint;
            else if (state.State == HarpyState.Windup && Mathf.Repeat(age * 8f, 1f) < 0.5f) shown *= config.WindupTint;
            picture.color = shown;
            if (logSize && picture.sprite != null && picture.sprite != loggedSprite) // test aid: every frame change
            {
                loggedSprite = picture.sprite;
                Debug.Log($"[Bonedead] Harpy frame {picture.sprite?.name} ({state.State}): ppu {picture.sprite?.pixelsPerUnit:0}, scale {size:0.###}, world {picture.bounds.size.x:0.00} x {picture.bounds.size.y:0.00} m");
            }
        }

        static readonly bool logSize = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-logFeel") >= 0;
        Sprite loggedSprite;

        // Screech and dive: attack frames. Hurt and stunned: hurt frame. Otherwise the idle flapping loop.
        void Play(HarpyState state)
        {
            string clip = state switch
            {
                HarpyState.Windup or HarpyState.Dive => config.AttackAnimation,
                HarpyState.Hurt or HarpyState.Stunned => config.HurtAnimation,
                HarpyState.Death => config.DeathAnimation,
                _ => config.IdleAnimation,
            };
            // The controller's Attack and Hurt fall back to idle after one short clip: held here for the whole
            // dive / stun / death instead (re-entered whenever the controller has moved on).
            var current = animator.GetCurrentAnimatorStateInfo(0);
            if (clip == playing && current.IsName(clip) && !animator.IsInTransition(0)) return;
            animator.Play(clip, 0, clip == playing ? current.normalizedTime % 1f : 0f);
            animator.Update(0f); // the new frame now, before it is scaled below
            playing = clip;
        }
    }
}
