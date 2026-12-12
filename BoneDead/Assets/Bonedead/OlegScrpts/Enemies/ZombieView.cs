using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// Draws a zombie on every instance (host and clients alike) from the server's ZombieNetState:
    /// picture by state, mirror for the swing side, procedural windup/strike motion on the picture only
    /// (the physical root never moves for it), squash-and-stretch recoil when hit (no red flash), and death = black silhouette fading out behind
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
            picture.color = state.State == ZombieState.Death ? Fade(age) : shown;
            // Recoil instead of a red flash: squash at the blow, spring back (feet stay on the floor: pivot at the feet).
            float recoil = ZombiePose.Recoil((float)(now - (state.HurtUntil - config.HurtDuration)), config.HurtSquash);
            picture.transform.localScale = config.PictureScale * new Vector3(1f + recoil, 1f - recoil, 1f);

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
            return frames[(int)(Mathf.Max(0f, age) * rate) % frames.Length]; // age < 0 on a client right after a state change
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
        public void DetachParticles() => DetachAsh(deathParticles);

        void ConfigureParticles() => ConfigureAsh(deathParticles, config.ParticleLifetime, config.ParticleSize, config.ParticleColor,
            config.ParticleGlowColor, config.ParticleVelocity, config.ParticleSpread, new Vector3(0f, 0.95f, 0f), new Vector3(0.7f, 1.8f, 0.3f));

        public static void DetachAsh(ParticleSystem ash)
        {
            if (ash == null || !ash.isPlaying && ash.particleCount == 0) return;
            ash.transform.SetParent(null, true);
            ash.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            var main = ash.main;
            main.stopAction = ParticleSystemStopAction.Destroy;
        }

        /// Ash rising from the whole body (a box at `center`, `box` big), from config values so balancing needs no prefab.
        /// Starts silent: set the emission rate and Play on death. Shared by every enemy that dissolves.
        public static void ConfigureAsh(ParticleSystem ash, Vector2 lifetime, Vector2 size, Color dark, Color glow,
            Vector2 velocity, float spread, Vector3 center, Vector3 box)
        {
            if (ash == null) return;
            var main = ash.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime.x, lifetime.y);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.startSpeed = 0f;
            main.startColor = new ParticleSystem.MinMaxGradient(dark, glow);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 400;

            var emission = ash.emission;
            emission.rateOverTime = 0f;

            var shape = ash.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.position = center;
            shape.scale = box;

            var drift = ash.velocityOverLifetime;
            drift.enabled = true;
            drift.space = ParticleSystemSimulationSpace.World;
            drift.x = new ParticleSystem.MinMaxCurve(-spread, spread);
            drift.y = new ParticleSystem.MinMaxCurve(velocity.x, velocity.y);
            drift.z = new ParticleSystem.MinMaxCurve(-spread, spread);

            var sizeOverLife = ash.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.2f)));

            var color = ash.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            color.color = fade;
        }
    }
}
