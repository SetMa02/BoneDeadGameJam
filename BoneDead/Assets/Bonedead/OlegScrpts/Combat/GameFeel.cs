using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// Local reaction to a feel cue on this PC: camera trauma, sparks on the hands, sound. Server events
    /// arrive through FeelNetwork (both players feel them); local ones (footsteps, swings, combo keys)
    /// are played straight here. "-logFeel" logs every cue.
    public static class GameFeel
    {
        static FeelConfig config;
        public static FeelConfig Config
        {
            get => config != null ? config : config = ScriptableObject.CreateInstance<FeelConfig>();
            set => config = value;
        }

        /// Every cue played on this PC (for future SFX/VFX listeners).
        public static event System.Action<FeelCue, Vector3, Side, float> Played;

        static readonly bool log = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-logFeel") >= 0;

        public static void Play(FeelCue cue, Vector3 position, Side side = Side.None, float strength = 1f)
        {
            var c = Config;
            var rig = SharedCameraRig.Instance;
            var hands = HandsOverlay.Instance;
            switch (cue)
            {
                case FeelCue.SwordHit:
                    rig?.AddTrauma(c.SwordHitTrauma * Mathf.Lerp(0.6f, 1f, strength));
                    hands?.Sparks(side, true, c.SwordSparkCount, c.SwordSparkColor);
                    break;
                case FeelCue.SwordSwing:
                    rig?.Sway(SwordSway(side, c.SwingYaw, c.SwingRoll) * Mathf.Lerp(0.6f, 1.2f, strength));
                    break;
                case FeelCue.ShieldBlock:
                    rig?.AddTrauma(c.ShieldBlockTrauma);
                    rig?.Sway(new Vector3(-c.BlockPitch, 0f, (side == Side.Left ? -1f : 1f) * c.BlockRoll));
                    hands?.Sparks(side, false, c.ShieldSparkCount, c.ShieldSparkColor);
                    break;
                case FeelCue.PlayerHurt:
                    rig?.AddTrauma(c.PlayerHurtTrauma * Mathf.Clamp(strength / 15f, 0.5f, 1.5f));
                    hands?.ClawMarks();
                    break;
                case FeelCue.MagicWound:
                    rig?.AddTrauma(c.PlayerHurtTrauma * Mathf.Clamp(strength / 15f, 0.5f, 1.5f));
                    hands?.MagicWound(position);
                    break;
                case FeelCue.BarrierHit: rig?.AddTrauma(c.BarrierHitTrauma); break;
                case FeelCue.Footstep: rig?.AddTrauma(c.FootstepTrauma); break;
                case FeelCue.FireballBurst:
                    if (rig != null) rig.AddTrauma(c.FireballBurstTrauma * Mathf.Clamp01(1f - Vector3.Distance(rig.transform.position, position) / c.FireballShakeRange));
                    break;
            }
            string sound = PlaySound(c, cue == FeelCue.MagicWound ? FeelCue.PlayerHurt : cue, position); // hurt sounds until it has its own
            Played?.Invoke(cue, position, side, strength);
            if (log) Debug.Log($"[Bonedead] Feel {cue} {side} x{strength:0.##} trauma {(rig != null ? rig.Trauma : 0f):0.00} sound {sound ?? "-"}");
        }

        // Returns the clip played (null: this cue has none).
        // One voice per cue (CutPrevious): a new sound of the same cue stops the old one instead of piling up.
        static readonly System.Collections.Generic.Dictionary<FeelCue, AudioSource> voices = new System.Collections.Generic.Dictionary<FeelCue, AudioSource>();
        static Transform voiceRoot;

        static string PlaySound(FeelConfig c, FeelCue cue, Vector3 position)
        {
            foreach (var entry in c.Sounds)
            {
                if (entry.Cue != cue || entry.Clips == null || entry.Clips.Length == 0) continue;
                var clip = entry.Clips[Random.Range(0, entry.Clips.Length)];
                if (clip == null) return null;
                var listener = Object.FindAnyObjectByType<AudioListener>();
                bool cut = false;
                AudioSource source;
                if (entry.CutPrevious)
                {
                    source = Voice(cue);
                    cut = source.isPlaying;
                    source.Stop();
                }
                else
                {
                    source = new GameObject($"Sfx {cue}").AddComponent<AudioSource>();
                    Object.Destroy(source.gameObject, clip.length / Mathf.Max(0.1f, 1f - entry.PitchJitter) + 0.1f);
                }
                source.transform.position = entry.AtListener && listener != null ? listener.transform.position : position;
                source.clip = clip;
                source.volume = entry.Volume * GameSettings.EffectsVolume;
                source.pitch = 1f + Random.Range(-entry.PitchJitter, entry.PitchJitter);
                source.spatialBlend = entry.AtListener ? 0f : 1f;
                source.Play();
                return cut ? $"{clip.name} (cut the previous)" : clip.name;
            }
            return null;
        }

        static AudioSource Voice(FeelCue cue)
        {
            if (voices.TryGetValue(cue, out var source) && source != null) return source;
            if (voiceRoot == null)
            {
                voiceRoot = new GameObject("Sfx voices").transform;
                Object.DontDestroyOnLoad(voiceRoot.gameObject);
            }
            source = new GameObject($"Sfx {cue}").AddComponent<AudioSource>();
            source.transform.SetParent(voiceRoot, false);
            source.playOnAwake = false;
            voices[cue] = source;
            return source;
        }

        /// The view pulled by a sword swing of that hand: a left-hand strike sweeps right, a right-hand one left.
        /// Negative yaw/roll for the windup's pull the other way.
        public static Vector3 SwordSway(Side side, float yaw, float roll)
        {
            float toward = side == Side.Right ? -1f : 1f;
            return new Vector3(0f, yaw * toward, -roll * toward);
        }

        /// The windup before a sword strike: the view leans back toward the raised sword.
        public static void SwordWindup(Side side)
        {
            var c = Config;
            SharedCameraRig.Instance?.Sway(SwordSway(side, -c.WindupYaw, -c.WindupYaw * 0.6f));
        }

        /// Camera shake for this much trauma at this time: smooth noise, strength = trauma squared.
        public static void Shake(float trauma, float time, FeelConfig c, out Vector3 angles, out Vector3 offset)
        {
            float s = Mathf.Clamp01(trauma);
            s *= s;
            float t = time * c.ShakeFrequency;
            angles = new Vector3(Noise(t, 0f), Noise(t, 10f), Noise(t, 20f) * 0.5f) * (c.MaxShakeAngle * s);
            offset = new Vector3(Noise(t, 30f), Noise(t, 40f), 0f) * (c.MaxShakeOffset * s);
        }

        static float Noise(float t, float seed) => Mathf.PerlinNoise(t, seed) * 2f - 1f;

        /// One step of a damped spring pulling x back to 0.
        public static void Spring(ref float x, ref float velocity, float stiffness, float damping, float dt)
        {
            velocity += (-stiffness * x - damping * velocity) * dt;
            x += velocity * dt;
        }

        /// Velocity kick that makes a critically damped spring of this stiffness peak at about `amount`.
        public static float Impulse(float amount, float stiffness) => amount * 2.718f * Mathf.Sqrt(stiffness);
    }
}
