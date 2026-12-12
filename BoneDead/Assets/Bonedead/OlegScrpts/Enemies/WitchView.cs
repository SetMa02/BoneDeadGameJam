using UnityEngine;

namespace Bonedead
{
    /// Draws a witch on every instance from the server's WitchNetState: a billboard picture with a slow sway,
    /// purple flicker while aiming, hurt flash, silhouette until she notices the chimera, and on death a
    /// fall over and fade out. Nothing here decides anything.
    public class WitchView : MonoBehaviour
    {
        [SerializeField] WitchAI ai;
        [SerializeField] SpriteRenderer picture;

        WitchConfig config;
        float reveal = -1f;

        void Awake() => config = ai.Config;

        void LateUpdate()
        {
            if (!ai.IsSpawned) return;
            var state = ai.Net.Value;
            double now = ai.NetworkManager.ServerTime.Time;
            float age = (float)(now - state.StateStart);
            var body = SharedBody.Instance;
            Vector3 viewer = body != null ? body.Head.position : transform.position - transform.forward;

            float lean = state.State == WitchState.Death
                ? Mathf.Lerp(0f, 80f, age / 0.5f)
                : Mathf.Sin((float)now * config.SwayRate * Mathf.PI * 2f) * config.SwayAngle;
            picture.transform.SetPositionAndRotation(transform.position, ZombiePose.Billboard(transform.position, viewer, lean));

            reveal = ZombieView.Reveal(reveal, state.State == WitchState.Idle, Time.deltaTime, config.RevealTime);
            var shown = Color.Lerp(config.SilhouetteColor, Color.white, reveal);
            if (state.State == WitchState.Death)
                shown = new Color(1f, 1f, 1f, 1f - Mathf.Clamp01((age - config.FadeDelay) / Mathf.Max(0.01f, config.FadeDuration)));
            else if (now < state.HurtUntil) shown *= config.HurtTint;
            else if (state.State == WitchState.Aim) shown *= Color.Lerp(Color.white, config.AimTint, 0.5f + 0.5f * Mathf.Sin(age * 25f));
            picture.color = shown;
        }
    }
}
