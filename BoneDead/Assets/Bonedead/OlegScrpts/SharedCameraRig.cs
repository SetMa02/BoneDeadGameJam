using UnityEngine;

namespace Bonedead
{
    /// The one local camera. In a session it sits on the shared head (replicated position + yaw, smoothed
    /// only by NetworkTransform interpolation); mouse does not look. On top, local feel only (never sent):
    /// heavy-step sway and footfall drop from how far the head moved, plus trauma shake (GameFeel).
    [RequireComponent(typeof(Camera))]
    public class SharedCameraRig : MonoBehaviour
    {
        public static SharedCameraRig Instance { get; private set; }

        Camera cam;
        Vector3 menuPosition;
        Quaternion menuRotation;

        public float Trauma { get; private set; }
        /// Reference-pixel offset the hands picture follows (shake and footfall dip).
        public Vector2 HandsOffset { get; private set; }

        // Steps: distance walked since the last footfall drives lift and sway; the leg alternates.
        Vector3 lastHead;
        bool hasLastHead, wasStepping;
        float travelled, moving;
        float stepSide = 1f;
        float dropY, dropVelocity, nod, nodVelocity;
        // Heavy-weapon sway (degrees): yaw, roll, pitch, each a soft spring.
        Vector3 sway, swayVelocity;

        void Awake()
        {
            Instance = this;
            cam = GetComponent<Camera>();
            menuPosition = transform.position;
            menuRotation = transform.rotation;
        }

        public void AddTrauma(float amount) => Trauma = Mathf.Clamp01(Trauma + amount);

        /// Drags the view by about these degrees (x pitch, y yaw, z roll); it springs back with a little overshoot.
        public void Sway(Vector3 degrees)
        {
            var c = GameFeel.Config;
            swayVelocity += degrees * GameFeel.Impulse(1f, c.SwayStiffness);
        }

        void LateUpdate()
        {
            var body = SharedBody.Instance;
            if (body == null || !body.IsSpawned)
            {
                transform.SetPositionAndRotation(menuPosition, menuRotation);
                hasLastHead = false;
                Trauma = 0f;
                sway = swayVelocity = Vector3.zero;
                HandsOffset = Vector2.zero;
                return;
            }

            var c = GameFeel.Config;
            float dt = Time.deltaTime;
            Vector3 head = body.Head.position;
            float yaw = body.Head.eulerAngles.y;
            float stepFraction = Steps(body, head, dt, c);

            Trauma = Mathf.Max(0f, Trauma - c.TraumaDecay * dt);
            GameFeel.Spring(ref dropY, ref dropVelocity, c.KickStiffness, c.KickDamping, dt);
            GameFeel.Spring(ref nod, ref nodVelocity, c.KickStiffness, c.KickDamping, dt);
            GameFeel.Shake(Trauma, Time.time, c, out Vector3 shakeAngles, out Vector3 shakeOffset);
            GameFeel.Spring(ref sway.x, ref swayVelocity.x, c.SwayStiffness, c.SwayDamping, dt);
            GameFeel.Spring(ref sway.y, ref swayVelocity.y, c.SwayStiffness, c.SwayDamping, dt);
            GameFeel.Spring(ref sway.z, ref swayVelocity.z, c.SwayStiffness, c.SwayDamping, dt);
            shakeAngles += sway;

            float arc = Mathf.Sin(Mathf.PI * stepFraction) * moving;
            float lift = arc * c.StepLift;
            float roll = arc * c.StepRoll * stepSide;
            var rotation = Quaternion.Euler(nod + shakeAngles.x, yaw + shakeAngles.y, roll + shakeAngles.z);

            cam.fieldOfView = body.Config.CameraFOV;
            transform.SetPositionAndRotation(head + Vector3.up * (lift + dropY) + rotation * shakeOffset, rotation);
            HandsOffset = new Vector2(shakeAngles.y, -shakeAngles.x) / Mathf.Max(0.01f, c.MaxShakeAngle) * c.HandsShakePixels
                          + Vector2.up * ((dropY - lift) * c.HandsDropPixelsPerMeter);
        }

        // Returns how far into the current step the body is (0..1); fires footfalls.
        float Steps(SharedBody body, Vector3 head, float dt, FeelConfig c)
        {
            Vector3 moved = head - lastHead;
            moved.y = 0f;
            float distance = moved.magnitude;
            if (!hasLastHead || distance > 1f) distance = 0f; // first frame or a teleport
            lastHead = head;
            hasLastHead = true;

            bool stepping = body.Hud.Value.Stepping;
            float speed = distance / Mathf.Max(dt, 1e-4f);
            moving = Mathf.MoveTowards(moving, stepping || speed > 0.2f ? 1f : 0f, dt * 5f);
            float length = Mathf.Max(0.05f, body.Config.StepDistance);
            travelled += distance;
            if (travelled >= length) { travelled -= length; Footfall(head, c); }
            else if (wasStepping && !stepping && travelled > length * 0.35f) { travelled = 0f; Footfall(head, c); } // a short (blocked) step still lands
            if (moving <= 0f) travelled = 0f;
            wasStepping = stepping;
            return travelled / length;
        }

        void Footfall(Vector3 head, FeelConfig c)
        {
            dropVelocity -= GameFeel.Impulse(c.FootfallDrop, c.KickStiffness);
            nodVelocity += GameFeel.Impulse(c.FootfallPitch, c.KickStiffness);
            stepSide = -stepSide;
            GameFeel.Play(FeelCue.Footstep, head + Vector3.down * 1.5f);
        }
    }
}
