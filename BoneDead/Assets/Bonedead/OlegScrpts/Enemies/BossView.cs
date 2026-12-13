using System.Collections.Generic;
using UnityEngine;

namespace Bonedead
{
    /// Draws the boss on every instance from the server's state: the billboard picture (idle loop, casting
    /// frames with the glowing arm while an attack is shown on the floor, phase-2 look, squash on hits),
    /// the floor marks (cross outline + fill, circle rings + fill, both brighter as the strike nears),
    /// purple bursts and flames, and the ash it dissolves into. Nothing here decides anything.
    public class BossView : MonoBehaviour
    {
        [SerializeField] BossAI ai;
        [SerializeField] SpriteRenderer picture, arm, silhouette;
        [SerializeField] ParticleSystem deathParticles;
        [Tooltip("Unlit material for the floor marks; and the soft-dot material for the purple particles.")]
        [SerializeField] Material markMaterial, particleMaterial;

        class CircleMark { public LineRenderer Fill, Ring; }

        BossConfig config;
        LineRenderer[] crossFill;
        LineRenderer crossLine;
        readonly List<CircleMark> circleMarks = new List<CircleMark>();
        ParticleSystem magic;
        BossState lastState;
        double crossFlashUntil;
        float crossFlashAngle;
        bool deathPlayed;
        AudioSource voice;
        BossNetState heard;
        bool heardAny;
        double hurtVoiceAt = double.NegativeInfinity;

        void Awake()
        {
            config = ai.Config;
            ZombieView.ConfigureAsh(deathParticles, new Vector2(1f, 2f), new Vector2(0.06f, 0.18f), config.ParticleColor, config.ParticleGlowColor,
                new Vector2(0.3f, 1f), 0.6f, new Vector3(0f, 2f, 0f), new Vector3(5f, 3.5f, 1f));
            crossFill = new[] { Line("CrossFill A", 2, false), Line("CrossFill B", 2, false) };
            crossLine = Line("CrossLine", 12, true);
            magic = new GameObject("BossMagic").AddComponent<ParticleSystem>();
            magic.transform.SetParent(transform, false);
            magic.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = magic.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 3000;
            main.gravityModifier = -0.15f; // flames rise
            var emission = magic.emission;
            emission.enabled = false;
            magic.GetComponent<ParticleSystemRenderer>().sharedMaterial = particleMaterial;
            var fade = magic.colorOverLifetime;
            fade.enabled = true;
            fade.color = new ParticleSystem.MinMaxGradient(new Gradient
            {
                colorKeys = new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                alphaKeys = new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) },
            });
            magic.Play();
        }

        public void DetachParticles() => ZombieView.DetachAsh(deathParticles);

        void LateUpdate()
        {
            if (!ai.IsSpawned) return;
            var s = ai.Net.Value;
            double now = ai.NetworkManager.ServerTime.Time;
            float age = (float)(now - s.StateStart);
            DrawPicture(s, now, age);
            DrawCross(s, now, age);
            DrawCircles(now);
            Speak(s, now);
            lastState = s.State;
        }

        // Her lines, from what changed in the server's state since the last frame.
        void Speak(BossNetState s, double now)
        {
            var was = heard;
            bool first = !heardAny;
            heard = s;
            heardAny = true;
            if (first) return; // joined mid-fight: nothing to react to yet
            if (s.State == BossState.Death) { if (was.State != BossState.Death) Say(config.DeathVoice, "death"); return; }
            if (s.Phase > was.Phase && s.Phase >= 2) { Say(config.Phase2Voice, "phase 2"); return; }
            if (s.HurtUntil > was.HurtUntil && now >= hurtVoiceAt + config.HurtVoiceCooldown)
            {
                hurtVoiceAt = now;
                Say(config.HurtVoice, "hurt");
                return;
            }
            bool attack = s.State == BossState.Cross || s.State == BossState.Circles;
            if (attack && s.State != was.State) Say(Pick(config.AttackVoices), s.State.ToString());
            else if (was.State == BossState.Idle && s.State != BossState.Idle) Say(config.FightStartVoice, "fight start");
        }

        static AudioClip Pick(AudioClip[] clips) => clips != null && clips.Length > 0 ? clips[Random.Range(0, clips.Length)] : null;

        void Say(AudioClip clip, string why)
        {
            if (clip == null) return;
            if (voice == null)
            {
                voice = gameObject.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.spatialBlend = 1f;
                voice.rolloffMode = AudioRolloffMode.Logarithmic;
            }
            voice.minDistance = config.VoiceRange;
            voice.maxDistance = config.VoiceRange * 6f;
            voice.volume = config.VoiceVolume * GameSettings.EffectsVolume;
            voice.Stop();
            voice.clip = clip;
            voice.Play();
            Debug.Log($"[Bonedead] Boss says {clip.name} ({why})");
        }

        void DrawPicture(BossNetState s, double now, float age)
        {
            int phase = Mathf.Max(1, (int)s.Phase);
            bool casting = s.State == BossState.Cross || s.State == BossState.Circles;
            bool dead = s.State == BossState.Death;
            float hurtAge = (float)(now - (s.HurtUntil - config.HurtDuration));
            bool hurt = dead || hurtAge < config.HurtDuration;
            var frames = casting ? config.Attack(phase) : config.Idle(phase);
            if (hurt && config.Hurt(phase) != null) picture.sprite = config.Hurt(phase);
            else if (frames != null && frames.Length > 0)
                picture.sprite = frames[(int)((float)now * (casting ? config.AttackFrameRate : config.IdleFrameRate)) % frames.Length];
            arm.sprite = config.Arm(phase);
            arm.enabled = casting && !hurt && arm.sprite != null;
            float pulse = 0.5f + 0.5f * Mathf.Sin((float)now * 10f);
            arm.color = Color.Lerp(Color.white, config.ArmGlow, pulse);

            var body = SharedBody.Instance;
            Vector3 viewer = body != null ? body.Head.position : transform.position - transform.forward;
            float squash = ZombiePose.Recoil(hurtAge, config.HurtSquash);
            // Shake: a short jolt on a hit, a long dying tremble at death.
            float shake = dead ? config.DeathShake * (1f - Mathf.Clamp01(age / (config.FadeDelay + config.FadeDuration)))
                               : config.HurtShake * (1f - Mathf.Clamp01(hurtAge / config.HurtDuration));
            var sprite = picture.sprite;
            float size = config.PictureScale * (phase == 2 && config.Phase2HasArt ? config.Phase2PictureScale : 1f)
                       * (sprite != null ? sprite.pixelsPerUnit / config.PixelsPerMeter : 1f);
            Vector3 at = transform.position + Vector3.up * (sprite != null ? sprite.pivot.y / sprite.pixelsPerUnit * size * (1f - squash) : 0f);
            var facing = ZombiePose.Billboard(at, viewer, 0f);
            at += facing * new Vector3(Mathf.Sin((float)now * 63f), 0.4f * Mathf.Sin((float)now * 47f), 0f) * shake;
            picture.transform.SetPositionAndRotation(at, facing);
            picture.transform.localScale = size * new Vector3(1f + squash, 1f - squash, 1f);

            var tint = phase == 2 && !config.Phase2HasArt ? config.Phase2Tint : Color.white;
            silhouette.enabled = dead;
            if (dead)
            {
                if (!deathPlayed) PlayDeath(age);
                float dark = Mathf.Clamp01(age / Mathf.Max(0.01f, config.DeathDarkenTime));
                float alpha = 1f - Mathf.Clamp01((age - config.FadeDelay) / Mathf.Max(0.01f, config.FadeDuration));
                silhouette.sprite = config.DeathFrame(phase);
                if (silhouette.sprite == null) tint = Color.Lerp(tint, Color.black, dark); // no silhouette art: darken the picture
                silhouette.color = new Color(1f, 1f, 1f, dark * alpha);
                tint.a = alpha;
            }
            picture.color = tint;
            if (logFrames && sprite != null && sprite != logged)
            {
                logged = sprite;
                Debug.Log($"[Bonedead] Boss frame {sprite.name} ({s.State}, phase {phase}): world {picture.bounds.size.x:0.00} x {picture.bounds.size.y:0.00} m, feet at {picture.bounds.min.y - transform.position.y:0.00} m");
            }
        }

        static readonly bool logFrames = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-logFeel") >= 0;
        Sprite logged;

        // The cross: outline and fill while it is being cast (brighter as the strike nears), a flash and a burst when it lands.
        void DrawCross(BossNetState s, double now, float age)
        {
            if (lastState == BossState.Cross && s.State != BossState.Cross && s.State != BossState.Death)
            {
                crossFlashUntil = now + 0.45;
                crossFlashAngle = s.CrossAngle;
                Burst(s.CrossAngle);
            }
            bool warning = s.State == BossState.Cross;
            float flash = (float)((crossFlashUntil - now) / 0.45);
            bool shown = warning || flash > 0f;
            crossLine.enabled = warning;
            foreach (var f in crossFill) f.enabled = shown;
            if (!shown) return;
            float yaw = warning ? s.CrossAngle : crossFlashAngle;
            float progress = Mathf.Clamp01(age / config.CrossWarnTime);
            Vector3 centre = transform.position + Vector3.up * 0.04f;
            var fill = config.MarkFillColor;
            fill.a = warning ? fill.a * (0.25f + 0.75f * progress) * (0.85f + 0.15f * Mathf.Sin((float)now * 12f)) : Mathf.Clamp01(flash) * 0.9f;
            for (int i = 0; i < 2; i++)
            {
                Vector3 arm = Quaternion.Euler(0f, yaw + i * 90f, 0f) * Vector3.forward * config.CrossLength;
                crossFill[i].SetPosition(0, centre - arm);
                crossFill[i].SetPosition(1, centre + arm);
                crossFill[i].widthMultiplier = config.CrossWidth;
                crossFill[i].startColor = crossFill[i].endColor =
                    warning ? fill : Color.Lerp(config.FlameGlowColor, config.FlameColor, 1f - flash) * new Color(1f, 1f, 1f, fill.a);
            }
            if (!warning) return;
            float h = config.CrossWidth * 0.5f, l = config.CrossLength;
            var corners = new[] { new Vector3(h, 0, l), new Vector3(h, 0, h), new Vector3(l, 0, h), new Vector3(l, 0, -h), new Vector3(h, 0, -h), new Vector3(h, 0, -l),
                                  new Vector3(-h, 0, -l), new Vector3(-h, 0, -h), new Vector3(-l, 0, -h), new Vector3(-l, 0, h), new Vector3(-h, 0, h), new Vector3(-h, 0, l) };
            var turn = Quaternion.Euler(0f, yaw, 0f);
            for (int i = 0; i < corners.Length; i++) crossLine.SetPosition(i, centre + Vector3.up * 0.01f + turn * corners[i]);
            crossLine.startColor = crossLine.endColor = Color.Lerp(config.MarkLineColor, Color.white, progress * (0.5f + 0.5f * Mathf.Sin((float)now * 16f)));
        }

        void Burst(float yaw)
        {
            var turn = Quaternion.Euler(0f, yaw, 0f);
            for (int i = 0; i < 500; i++)
            {
                float along = Random.Range(-config.CrossLength, config.CrossLength), across = Random.Range(-0.5f, 0.5f) * config.CrossWidth;
                var local = i % 2 == 0 ? new Vector3(along, 0f, across) : new Vector3(across, 0f, along);
                Emit(transform.position + turn * local, new Vector3(0f, Random.Range(1.5f, 4f), 0f), Random.Range(0.5f, 1f), Random.Range(0.15f, 0.4f));
            }
        }

        // Circles: ring + fill while waiting (brighter towards the burst), then purple flames until they burn out.
        void DrawCircles(double now)
        {
            var circles = ai.Circles;
            while (circleMarks.Count < circles.Count)
                circleMarks.Add(new CircleMark { Fill = Line("CircleFill", 48, true), Ring = Line("CircleRing", 48, true) });
            for (int i = 0; i < circleMarks.Count; i++)
            {
                var mark = circleMarks[i];
                bool on = i < circles.Count;
                mark.Fill.enabled = mark.Ring.enabled = on;
                if (!on) continue;
                var c = circles[i];
                float t = (float)(now - c.Start), warn = config.CircleWarnTime, r = config.CircleRadius;
                Vector3 centre = c.At + Vector3.up * 0.05f;
                // The fill is a ring as wide as the radius, drawn at half the radius: a disc.
                mark.Fill.widthMultiplier = r;
                for (int k = 0; k < 48; k++)
                {
                    float a = k / 48f * Mathf.PI * 2f;
                    mark.Fill.SetPosition(k, centre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (r * 0.5f));
                }
                bool burning = t >= warn;
                var fill = config.MarkFillColor;
                fill.a *= burning ? 1.6f * (1f - Mathf.Clamp01((t - warn) / config.CircleBurnTime)) : 0.25f + 0.75f * Mathf.Clamp01(t / warn);
                mark.Fill.startColor = mark.Fill.endColor = burning ? new Color(config.FlameColor.r, config.FlameColor.g, config.FlameColor.b, Mathf.Clamp01(fill.a)) : fill;
                mark.Ring.enabled = !burning;
                if (!burning)
                {
                    for (int k = 0; k < 48; k++)
                    {
                        float a = k / 48f * Mathf.PI * 2f;
                        mark.Ring.SetPosition(k, centre + Vector3.up * 0.01f + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r);
                    }
                    mark.Ring.startColor = mark.Ring.endColor = Color.Lerp(config.MarkLineColor, Color.white, Mathf.Clamp01(t / warn) * (0.5f + 0.5f * Mathf.Sin((float)now * 16f)));
                    continue;
                }
                int count = Mathf.CeilToInt(Time.deltaTime * 260f * (t - warn < 0.15f ? 4f : 1f)); // a burst, then steady flames
                for (int k = 0; k < count; k++)
                {
                    var p = Random.insideUnitCircle * r;
                    Emit(c.At + new Vector3(p.x, 0.05f, p.y), new Vector3(0f, Random.Range(0.8f, 2.6f), 0f), Random.Range(0.4f, 0.9f), Random.Range(0.15f, 0.45f));
                }
            }
        }

        void Emit(Vector3 at, Vector3 velocity, float lifetime, float size)
        {
            magic.Emit(new ParticleSystem.EmitParams
            {
                position = at, velocity = velocity, startLifetime = lifetime, startSize = size,
                startColor = Color.Lerp(config.FlameColor, config.FlameGlowColor, Random.value * 0.6f),
                applyShapeToPosition = false,
            }, 1);
        }

        void PlayDeath(float age)
        {
            deathPlayed = true;
            if (age > config.DeathDuration) return; // joined late: it is already gone
            if (age < 0.3f)
                for (int i = 0; i < 400; i++) // the death cry: purple sparks bursting out of the body
                {
                    var dir = Random.onUnitSphere;
                    dir.y = Mathf.Abs(dir.y);
                    Emit(transform.position + Vector3.up * 2.2f + Random.insideUnitSphere * 1.5f, dir * Random.Range(2f, 7f),
                        Random.Range(0.5f, 1.3f), Random.Range(0.15f, 0.45f));
                }
            Invoke(nameof(StartAsh), Mathf.Max(0f, config.FadeDelay - age));
            Invoke(nameof(StopEmitting), Mathf.Max(0f, config.FadeDelay + config.FadeDuration - age));
        }

        void StartAsh()
        {
            if (deathParticles == null) return;
            var emission = deathParticles.emission;
            emission.rateOverTime = 500f;
            deathParticles.Play();
        }

        void StopEmitting()
        {
            if (deathParticles != null) deathParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        LineRenderer Line(string name, int points, bool loop)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // TransformZ alignment: the line lies flat on the floor
            line.alignment = LineAlignment.TransformZ;
            line.useWorldSpace = true;
            line.loop = loop;
            line.positionCount = points;
            line.widthMultiplier = config.MarkLineWidth;
            line.sharedMaterial = markMaterial;
            line.numCornerVertices = 2;
            line.enabled = false;
            return line;
        }
    }
}
