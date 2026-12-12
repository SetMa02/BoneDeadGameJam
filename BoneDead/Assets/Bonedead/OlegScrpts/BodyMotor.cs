using UnityEngine;

namespace Bonedead
{
    /// The shared body's only position writer (server side): the step's horizontal move plus gravity,
    /// through one CharacterController.Move per frame. Stairs come from stepOffset, slopes from slopeLimit,
    /// walking down steps from a short ground snap. No fixed height anywhere.
    public sealed class BodyMotor
    {
        readonly CharacterController controller;
        readonly MovementConfig config;
        float verticalSpeed;
        bool touching;  // in contact with the ground this frame
        float airTime;  // seconds without contact

        /// Has footing: in contact, or lost it less than GroundedGraceTime ago (a stair lip is not a fall).
        public bool Grounded => touching || airTime < config.GroundedGraceTime;
        public float VerticalSpeed => verticalSpeed;

        public BodyMotor(CharacterController controller, MovementConfig config)
        {
            this.controller = controller;
            this.config = config;
            controller.stepOffset = config.StepOffset;
            controller.slopeLimit = config.SlopeLimit;
            airTime = config.GroundedGraceTime; // spawned in the air until the first contact
        }

        /// Moves by `horizontal` plus gravity; returns how far the body actually went horizontally.
        public float Move(Vector3 horizontal, float deltaTime)
        {
            verticalSpeed = touching
                ? -config.GroundStickSpeed
                : Mathf.Max(verticalSpeed - config.Gravity * deltaTime, -config.MaxFallSpeed);

            Vector3 before = controller.transform.position;
            var flags = controller.Move(horizontal + Vector3.up * (verticalSpeed * deltaTime));
            bool onGround = (flags & CollisionFlags.Below) != 0;
            // Just walked off a stair edge: stick to the step below instead of a short fall.
            if (!onGround && touching) onGround = TrySnapDown();
            touching = onGround;
            airTime = touching ? 0f : airTime + deltaTime;

            Vector3 moved = controller.transform.position - before;
            moved.y = 0f;
            return moved.magnitude;
        }

        bool TrySnapDown()
        {
            float radius = controller.radius * 0.9f; // a bit thinner: don't catch the wall the body leans on
            Vector3 bottom = controller.transform.TransformPoint(controller.center) + Vector3.down * (controller.height * 0.5f - controller.radius);
            // A cast never reports the collider it starts inside, so the body's own capsule is skipped.
            if (!Physics.SphereCast(bottom, radius, Vector3.down, out var hit, config.GroundSnapDistance + controller.skinWidth,
                    config.GroundLayers, QueryTriggerInteraction.Ignore)) return false;
            if (Vector3.Angle(hit.normal, Vector3.up) > controller.slopeLimit) return false;
            controller.Move(Vector3.down * (hit.distance + controller.skinWidth));
            return true;
        }
    }
}
