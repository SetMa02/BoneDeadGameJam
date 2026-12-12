using UnityEngine;

namespace Bonedead
{
    /// Draws a harpy on every instance from the server's HarpyNetState: a billboard picture with wing-flap
    /// stretch, shaking red screech, lean in the dive, hurt flash, silhouette until it notices the chimera,
    /// and on death a fall over and fade out. Nothing here decides anything.
    public class HarpyView : MonoBehaviour
    {
        [SerializeField] HarpyAI ai;
        [SerializeField] SpriteRenderer picture;

        HarpyConfig config;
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

            float flap = Mathf.Sin((float)now * config.FlapRate * Mathf.PI * 2f);
            float lean = 0f;
            Vector3 offset = Vector3.zero;
            switch (state.State)
            {
                case HarpyState.Windup: offset = Random.insideUnitSphere * config.WindupShake; flap *= 2f; break;
                case HarpyState.Dive: lean = config.DiveLean; flap = 0f; break;
                case HarpyState.Death: lean = Mathf.Lerp(0f, 80f, age / 0.5f); flap = 0f; break;
            }
            var billboard = ZombiePose.Billboard(transform.position, viewer, lean);
            picture.transform.SetPositionAndRotation(transform.position + offset, billboard);
            picture.transform.localScale = new Vector3(1f + flap * config.FlapAmount, 1f - flap * config.FlapAmount * 0.5f, 1f);

            reveal = ZombieView.Reveal(reveal, state.State == HarpyState.Idle, Time.deltaTime, config.RevealTime);
            var shown = Color.Lerp(config.SilhouetteColor, Color.white, reveal);
            bool hurt = now < state.HurtUntil && state.State != HarpyState.Death;
            if (state.State == HarpyState.Death)
                shown = new Color(1f, 1f, 1f, 1f - Mathf.Clamp01((age - config.FadeDelay) / Mathf.Max(0.01f, config.FadeDuration)));
            else if (hurt) shown *= config.HurtTint;
            else if (state.State == HarpyState.Windup && Mathf.Repeat(age * 8f, 1f) < 0.5f) shown *= config.WindupTint;
            picture.color = shown;
        }
    }
}
