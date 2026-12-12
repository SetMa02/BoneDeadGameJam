using UnityEngine;

namespace Bonedead
{
    /// Draws a witch on every instance from the server's WitchNetState: a billboard picture with a slow sway,
    /// its frames from the team's Animator (idle, attack while aiming, damaged, shield, death), recoil when a
    /// fireball hits (no red flash), silhouette until she notices the chimera, and on death she dissolves
    /// where she stands into ash, like a zombie. Nothing here decides anything.
    public class WitchView : MonoBehaviour
    {
        [SerializeField] WitchAI ai;
        [SerializeField] SpriteRenderer picture;
        [Tooltip("Optional: plays the config's animation states on the picture.")]
        [SerializeField] Animator animator;
        [Tooltip("Ash she dissolves into on death.")]
        [SerializeField] ParticleSystem deathParticles;

        WitchConfig config;
        float reveal = -1f;
        string playing;
        bool deathPlayed;

        void Awake()
        {
            config = ai.Config;
            float height = 1920f / config.PixelsPerMeter * config.PictureScale; // the frames' canvas
            ZombieView.ConfigureAsh(deathParticles, config.ParticleLifetime, config.ParticleSize, config.ParticleColor,
                config.ParticleGlowColor, config.ParticleVelocity, config.ParticleSpread,
                new Vector3(0f, height * 0.45f, 0f), new Vector3(0.9f, height * 0.85f, 0.3f));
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
            bool hurt = now < state.HurtUntil;
            if (animator != null && animator.runtimeAnimatorController != null) Play(state.State, hurt);

            float lean = Mathf.Sin((float)now * config.SwayRate * Mathf.PI * 2f) * config.SwayAngle;
            float squash = ZombiePose.Recoil((float)(now - (state.HurtUntil - config.HurtDuration)), config.HurtSquash);
            if (state.State == WitchState.Death && !deathPlayed) PlayDeath(age);

            // Feet on the floor whatever the frame's pivot; the size comes from the frame's pixels per unit.
            var sprite = picture.sprite;
            float size = config.PictureScale * (sprite != null ? sprite.pixelsPerUnit / config.PixelsPerMeter : 1f);
            Vector3 at = transform.position + Vector3.up * (sprite != null ? sprite.pivot.y / sprite.pixelsPerUnit * size * (1f - squash) : 0f);
            picture.transform.SetPositionAndRotation(at, ZombiePose.Billboard(at, viewer, lean));
            picture.transform.localScale = size * new Vector3(1f + squash, 1f - squash, 1f);

            reveal = ZombieView.Reveal(reveal, state.State == WitchState.Idle, Time.deltaTime, config.RevealTime);
            var shown = Color.Lerp(config.SilhouetteColor, Color.white, reveal);
            if (state.State == WitchState.Death) // the death frame fading out behind the ash
                shown.a = 1f - Mathf.Clamp01((age - config.FadeDelay) / Mathf.Max(0.01f, config.FadeDuration));
            picture.color = shown;
            if (logFrames && sprite != null && sprite != loggedSprite) // test aid: every frame change
            {
                loggedSprite = sprite;
                Debug.Log($"[Bonedead] Witch frame {sprite.name} ({state.State}{(hurt ? ", hurt" : "")}): world {picture.bounds.size.x:0.00} x {picture.bounds.size.y:0.00} m, feet at {picture.bounds.min.y - transform.position.y:0.00} m");
            }
        }

        static readonly bool logFrames = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-logFeel") >= 0;
        Sprite loggedSprite;

        // Aiming: attack frame. Fireball hit: damaged. Sword: shield. Otherwise the idle loop.
        void Play(WitchState state, bool hurt)
        {
            string clip = state switch
            {
                WitchState.Death => config.DeathAnimation,
                WitchState.Shield => config.ShieldAnimation,
                _ when hurt || state == WitchState.Hurt => config.HurtAnimation,
                WitchState.Aim => config.AttackAnimation,
                _ => config.IdleAnimation,
            };
            if (clip == playing) return; // the controller has no transitions: a state stays until told otherwise
            animator.Play(clip, 0, 0f);
            animator.Update(0f); // the new frame now, before it is placed and scaled below
            playing = clip;
        }
    }
}
