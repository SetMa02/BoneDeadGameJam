using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// Draws a zombie on every instance (host and clients alike) from the server's ZombieNetState:
    /// picture by state, mirror for the swing side, procedural windup/strike motion on the picture only
    /// (the physical root never moves for it), hurt flash, and death = black silhouette fading out behind
    /// locally played ash particles. Nothing here decides anything.
    public class ZombieView : MonoBehaviour
    {
        [SerializeField] ZombieAI ai;
        [SerializeField] SpriteRenderer picture;
        [SerializeField] ParticleSystem deathParticles;

        ZombieConfig config;
        bool deathPlayed;
        float reveal = -1f; // 0 = silhouette, 1 = fully visible; <0 until the first frame

        void Awake()
        {
            config = ai.Config;
            ConfigureParticles();
        }

        void LateUpdate()
        {
            if (!ai.IsSpawned) return;
            var state = ai.Net.Value;
            double now = ai.NetworkManager.ServerTime.Time;
            float age = (float)(now - state.StateStart);
            var body = SharedBody.Instance;
            Vector3 viewer = body != null ? body.Head.position : transform.position - transform.forward;

            ZombiePose.Motion(config, state.State, age, state.Flipped, out float lean, out Vector3 offset);
            var billboard = ZombiePose.Billboard(transform.position, viewer, lean);
            picture.transform.SetPositionAndRotation(
                transform.position + Quaternion.Euler(0f, billboard.eulerAngles.y, 0f) * offset, billboard);

            bool hurt = now < state.HurtUntil && state.State != ZombieState.Death;
            picture.sprite = PictureFor(state, age, hurt);
            picture.flipX = state.Flipped && (state.State == ZombieState.Windup || state.State == ZombieState.Attack);
            reveal = Reveal(reveal, state.State, Time.deltaTime, config.RevealTime);
            var shown = Color.Lerp(config.SilhouetteColor, Color.white, reveal);
            picture.color = state.State == ZombieState.Death ? Fade(age) : hurt ? config.HurtTint * shown : shown;

            if (state.State == ZombieState.Death && !deathPlayed) PlayDeath(age);
        }

        /// Silhouette while Idle (has not noticed the chimera), fully visible from aggro on; eases over `time`.
        /// A negative `current` (just spawned / joined) snaps straight to the state's look.
        public static float Reveal(float current, ZombieState state, float dt, float time) =>
            Reveal(current, state == ZombieState.Idle, dt, time);

        public static float Reveal(float current, bool silhouette, float dt, float time)
        {
            float target = silhouette ? 0f : 1f;
            if (current < 0f || time <= 0f) return target;
            return Mathf.MoveTowards(current, target, dt / time);
        }

        Sprite PictureFor(ZombieNetState state, float age, bool hurt)
        {
            switch (state.State)
            {
                case ZombieState.Death: return config.Death;
                case ZombieState.Windup:
                case ZombieState.Attack: return config.AttackSprite(state.Height);
            }
            if (hurt || state.State == ZombieState.Hurt) return config.Hurt;
            var frames = config.IdleFrames;
            if (frames.Length == 0) return picture.sprite;
            float rate = state.State == ZombieState.Chase ? config.WalkFrameRate : config.IdleFrameRate;
            return frames[(int)(age * rate) % frames.Length];
        }

        Color Fade(float age)
        {
            float a = 1f - Mathf.Clamp01((age - config.FadeDelay) / Mathf.Max(0.01f, config.FadeDuration));
            return new Color(1f, 1f, 1f, a);
        }

        // Late joiners (or a late state update) start the effect part-way, matching the server's death time.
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

        /// Called before the network object is destroyed: particles still in the air finish on their own, then remove themselves.
        public void DetachParticles()
        {
            if (deathParticles == null || !deathParticles.isPlaying && deathParticles.particleCount == 0) return;
            deathParticles.transform.SetParent(null, true);
            deathParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            var main = deathParticles.main;
            main.stopAction = ParticleSystemStopAction.Destroy;
        }

        // Ash rising from the whole body, from the config (so balancing does not need the prefab).
        void ConfigureParticles()
        {
            if (deathParticles == null) return;
            var main = deathParticles.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(config.ParticleLifetime.x, config.ParticleLifetime.y);
            main.startSize = new ParticleSystem.MinMaxCurve(config.ParticleSize.x, config.ParticleSize.y);
            main.startSpeed = 0f;
            main.startColor = new ParticleSystem.MinMaxGradient(config.ParticleColor, config.ParticleGlowColor);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 400;

            var emission = deathParticles.emission;
            emission.rateOverTime = 0f;

            var shape = deathParticles.shape; // the whole body, not a point at the feet
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.position = new Vector3(0f, 0.95f, 0f);
            shape.scale = new Vector3(0.7f, 1.8f, 0.3f);

            var velocity = deathParticles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-config.ParticleSpread, config.ParticleSpread);
            velocity.y = new ParticleSystem.MinMaxCurve(config.ParticleVelocity.x, config.ParticleVelocity.y);
            velocity.z = new ParticleSystem.MinMaxCurve(-config.ParticleSpread, config.ParticleSpread);

            var size = deathParticles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.2f)));

            var color = deathParticles.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            color.color = fade;
        }
    }
}
