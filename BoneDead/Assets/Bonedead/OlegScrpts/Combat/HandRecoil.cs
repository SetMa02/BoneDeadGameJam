using System;
using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// A blocked blow knocking a hand away: where it was pushed, when, and which shield took it
    /// (its ItemBehaviourConfig has the timings). Belongs to the hand, so swapping the item keeps it.
    /// Every instance computes the same offset and control loss from this state and the server time.
    public struct HandRecoilState : INetworkSerializable, IEquatable<HandRecoilState>
    {
        public Vector2 Push;      // full offset in pose units
        public double StartTime;  // server time of the blow
        public ushort ShieldDef;  // item definition id of the blocking shield

        public bool IsSet => ShieldDef != 0;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Push);
            serializer.SerializeValue(ref StartTime);
            serializer.SerializeValue(ref ShieldDef);
        }

        public bool Equals(HandRecoilState o) => Push == o.Push && StartTime == o.StartTime && ShieldDef == o.ShieldDef;
    }

    public static class HandRecoil
    {
        /// Pose offset now: snaps out over RecoilDuration, then fades back along RecoveryCurve.
        public static Vector2 Offset(HandRecoilState state, ItemBehaviourConfig shield, double now)
        {
            if (!state.IsSet || shield == null) return Vector2.zero;
            float t = (float)(now - state.StartTime);
            if (t < 0f) return Vector2.zero;
            if (t < shield.RecoilDuration) return state.Push * EaseOut(t / shield.RecoilDuration);
            float recovered = Progress(t - shield.RecoilDuration, shield);
            return state.Push * (1f - recovered);
        }

        /// Mouse control share now (1 = normal): drops to MinimumControlMultiplier at the blow and comes back.
        public static float Control(HandRecoilState state, ItemBehaviourConfig shield, double now)
        {
            if (!state.IsSet || shield == null) return 1f;
            float t = (float)(now - state.StartTime);
            if (t < 0f) return 1f;
            float recovered = t < shield.RecoilDuration ? 0f : Progress(t - shield.RecoilDuration, shield);
            return Mathf.Lerp(shield.MinimumControlMultiplier, 1f, recovered);
        }

        /// Push away from where the blow came from. `from` is the attacker in view space: x right, y up.
        public static Vector2 PushFor(Vector2 from, ItemBehaviourConfig shield)
        {
            Vector2 away = -from;
            if (away.sqrMagnitude < 1e-6f) away = Vector2.down;
            away.Normalize();
            return Vector2.Scale(away, shield.RecoilDirection) * shield.RecoilStrength;
        }

        static float Progress(float t, ItemBehaviourConfig shield) =>
            shield.RecoilRecoveryTime <= 0f ? 1f : Mathf.Clamp01(shield.RecoveryCurve.Evaluate(Mathf.Clamp01(t / shield.RecoilRecoveryTime)));

        static float EaseOut(float x) => 1f - (1f - x) * (1f - x);
    }

    /// Shield as a blocking area in the world: the shield picture's place on screen turned into a cone
    /// around the view from the head. A blow is blocked when its line into the head passes through that cone.
    public static class ShieldGuard
    {
        /// `viewport` (0..1, origin bottom-left) and `radius` (share of the screen height) describe the picture.
        public static bool Blocks(Vector3 head, Quaternion view, Vector3 attackFrom, Vector2 viewport, float radius, float fovY, float aspect)
        {
            Vector3 incoming = attackFrom - head;
            if (incoming.sqrMagnitude < 1e-6f) return false;
            float tan = Mathf.Tan(fovY * 0.5f * Mathf.Deg2Rad);
            var local = new Vector3((viewport.x * 2f - 1f) * tan * aspect, (viewport.y * 2f - 1f) * tan, 1f);
            Vector3 shieldDir = view * local.normalized;
            float coneAngle = Mathf.Atan(radius * 2f * tan) * Mathf.Rad2Deg;
            return Vector3.Angle(incoming, shieldDir) <= coneAngle;
        }

        /// Where something is relative to the view: x right, y up (for the recoil direction).
        public static Vector2 ViewOffset(Vector3 head, Quaternion view, Vector3 point)
        {
            Vector3 local = Quaternion.Inverse(view) * (point - head);
            return new Vector2(local.x, local.y);
        }
    }

    /// The chimera's shared HP with a magic shield on top. Pure: the network component calls it.
    public static class HealthPool
    {
        /// Magic soaks first; what is left goes to HP. Returns the part taken by magic.
        public static float Apply(float damage, ref float health, ref float magic)
        {
            if (damage <= 0f) return 0f;
            float absorbed = Mathf.Min(magic, damage);
            magic -= absorbed;
            health = Mathf.Max(0f, health - (damage - absorbed));
            return absorbed;
        }
    }
}
