using UnityEngine;

namespace Bonedead
{
    /// Where the zombie picture is and how it is posed, shared by the drawing (ZombieView) and the server's
    /// hit check (ZombieAI): the palm the blow starts from is the palm the players see.
    /// The picture is a billboard turned (yaw only) toward the shared head, standing on its feet pivot.
    public static class ZombiePose
    {
        /// Rotation of the picture: faces the viewer, then leans in its own plane by `lean` degrees.
        /// Hit recoil, `sinceHit` seconds after the blow: squashed at once, stretched back past rest at ~0.2 s,
        /// settled by ~0.7 s. Positive = wider and shorter. Zero before the hit and once it has settled.
        public static float Recoil(float sinceHit, float amount) =>
            sinceHit < 0f || sinceHit > 0.7f ? 0f : amount * Mathf.Cos(sinceHit * 14f) * Mathf.Exp(-5f * sinceHit);

        public static Quaternion Billboard(Vector3 feet, Vector3 viewer, float lean)
        {
            Vector3 away = feet - viewer;
            away.y = 0f;
            if (away.sqrMagnitude < 1e-6f) away = Vector3.forward;
            return Quaternion.LookRotation(away) * Quaternion.AngleAxis(lean, Vector3.forward);
        }

        /// Procedural motion on top of the picture: lean (deg), offset in the picture plane (x right, y up, z toward the viewer is negative).
        public static void Motion(ZombieConfig c, ZombieState state, float age, bool flipped, out float lean, out Vector3 offset)
        {
            float side = flipped ? -1f : 1f;
            lean = 0f;
            offset = Vector3.zero;
            if (state == ZombieState.Windup)
            {
                float p = Mathf.Clamp01(age / c.WindupDuration);
                lean = c.WindupLean * p * side;
                offset = new Vector3(-c.WindupShift.x * p * side, c.WindupShift.y * p, 0f);
            }
            else if (state == ZombieState.Attack)
            {
                // Starts exactly where the windup ended (the hit moment), then snaps through.
                float q = Mathf.Clamp01(age / c.AttackDuration);
                float ease = 1f - (1f - q) * (1f - q);
                lean = Mathf.Lerp(c.WindupLean, -c.WindupLean * 0.5f, ease) * side;
                offset = new Vector3(Mathf.Lerp(-c.WindupShift.x, 0f, ease) * side, Mathf.Lerp(c.WindupShift.y, 0f, ease), -c.StrikeLunge * Mathf.Sin(Mathf.PI * q));
            }
            else if (state == ZombieState.Hurt)
            {
                lean = -4f * side * Mathf.Sin(Mathf.PI * Mathf.Clamp01(age / Mathf.Max(0.01f, c.HurtDuration)));
            }
        }

        /// World position of a point of the picture given in normalized picture coordinates (origin bottom-left).
        public static Vector3 PointOnPicture(Vector3 feet, Quaternion billboard, Vector3 offset, Sprite sprite, Vector2 normalized, bool flipped)
        {
            Vector2 size = sprite.rect.size / sprite.pixelsPerUnit;
            Vector2 pivot = sprite.pivot / sprite.rect.size;
            float x = (normalized.x - pivot.x) * size.x * (flipped ? -1f : 1f);
            float y = (normalized.y - pivot.y) * size.y;
            Quaternion yaw = Quaternion.Euler(0f, billboard.eulerAngles.y, 0f);
            return feet + yaw * offset + billboard * new Vector3(x, y, 0f);
        }

        /// The attacking palm as the players see it at this moment of the swing.
        public static Vector3 Palm(ZombieConfig c, Vector3 feet, Vector3 viewer, AttackHeight height, bool flipped, ZombieState state, float age)
        {
            Motion(c, state, age, flipped, out float lean, out Vector3 offset);
            return PointOnPicture(feet, Billboard(feet, viewer, lean), offset, c.AttackSprite(height), c.Palm(height), flipped);
        }
    }
}
