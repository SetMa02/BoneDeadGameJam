using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Bonedead.Tests
{
    /// The server motor on real colliders: falling, landing, stairs up and down, walls.
    public class BodyMotorTests
    {
        const float Dt = 1f / 60f;
        readonly List<GameObject> objects = new List<GameObject>();
        MovementConfig config;
        CharacterController controller;
        BodyMotor motor;

        [SetUp]
        public void SetUp()
        {
            config = ScriptableObject.CreateInstance<MovementConfig>();
            Slab(-5f, 5f, -5f, 20f, 0f); // floor, top at y = 0
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in objects) Object.DestroyImmediate(go);
            objects.Clear();
            Object.DestroyImmediate(config);
        }

        void Slab(float x1, float x2, float z1, float z2, float top, float thickness = 1f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.transform.position = new Vector3((x1 + x2) / 2f, top - thickness / 2f, (z1 + z2) / 2f);
            go.transform.localScale = new Vector3(x2 - x1, thickness, z2 - z1);
            objects.Add(go);
            Physics.SyncTransforms();
        }

        void Spawn(Vector3 feet)
        {
            var go = new GameObject("Body");
            go.transform.position = feet;
            controller = go.AddComponent<CharacterController>();
            controller.height = 1.8f; controller.radius = 0.35f; controller.center = new Vector3(0f, 0.9f, 0f);
            controller.skinWidth = 0.05f; controller.minMoveDistance = 0f;
            objects.Add(go);
            Physics.SyncTransforms();
            motor = new BodyMotor(controller, config);
        }

        float Y => controller.transform.position.y;

        void Settle(int frames = 60)
        {
            for (int i = 0; i < frames; i++) motor.Move(Vector3.zero, Dt);
        }

        [Test]
        public void FallsWithoutInputAndLandsOnTheFloor()
        {
            Spawn(new Vector3(0f, 3f, 0f));
            motor.Move(Vector3.zero, Dt);
            Assert.IsFalse(motor.Grounded);
            float lastY = Y;
            int frames = 0;
            while (!motor.Grounded && frames++ < 300)
            {
                motor.Move(Vector3.zero, Dt);
                Assert.LessOrEqual(Y, lastY + 1e-4f, "never rises while falling");
                Assert.GreaterOrEqual(motor.VerticalSpeed, -config.MaxFallSpeed - 1e-3f);
                lastY = Y;
            }
            Assert.IsTrue(motor.Grounded, "landed");
            Assert.AreEqual(0f, Y, 0.1f, "standing on the floor top");
            Settle();
            Assert.AreEqual(0f, Y, 0.1f, "stays there (no sinking, no bouncing)");
        }

        [Test]
        public void FallsWhenTheFloorDisappears()
        {
            Spawn(new Vector3(0f, 0.05f, 0f));
            Settle();
            Assert.IsTrue(motor.Grounded);
            foreach (var go in objects) if (go.GetComponent<BoxCollider>() != null) go.SetActive(false);
            Physics.SyncTransforms();
            for (int i = 0; i < 30; i++) motor.Move(Vector3.zero, Dt);
            Assert.IsFalse(motor.Grounded);
            Assert.Less(Y, -0.5f, "fell through the hole");
        }

        [Test]
        public void WalksUpAndDownStairsWithoutHopping()
        {
            // 4 steps of 0.15 m up, platform, 4 steps down (the same as the prototype corridor).
            for (int i = 0; i < 4; i++)
            {
                float top = 0.15f * (i + 1);
                Slab(-1.5f, 1.5f, 6f + 0.4f * i, 6.4f + 0.4f * i, top);
                Slab(-1.5f, 1.5f, 10.2f - 0.4f * i, 10.6f - 0.4f * i, top);
            }
            Slab(-1.5f, 1.5f, 7.6f, 9f, 0.6f);
            Spawn(new Vector3(0f, 0.05f, 4.5f));
            Settle();

            float speed = 0.55f / 0.32f, maxY = 0f, maxDrop = 0f, lastY = Y;
            int airborneFrames = 0;
            for (int i = 0; i < 600 && controller.transform.position.z < 12f; i++)
            {
                motor.Move(Vector3.forward * (speed * Dt), Dt);
                if (!motor.Grounded) airborneFrames++;
                maxY = Mathf.Max(maxY, Y);
                maxDrop = Mathf.Max(maxDrop, lastY - Y);
                lastY = Y;
            }
            Assert.GreaterOrEqual(controller.transform.position.z, 12f, "did not get stuck on a step");
            Assert.AreEqual(0.6f, maxY, 0.1f, "reached the platform, no launch above it");
            Assert.AreEqual(0, airborneFrames, "stays grounded on the way down (no hopping)");
            Assert.LessOrEqual(maxDrop, config.GroundSnapDistance, "no big jumps between frames");
            Assert.AreEqual(0f, Y, 0.1f, "back on the floor");
        }

        [Test]
        public void TooHighLedgeIsAWall()
        {
            Slab(-5f, 5f, 3f, 5f, 0.6f); // a 0.6 m ledge, above stepOffset
            Spawn(new Vector3(0f, 0.05f, 1f));
            Settle();
            float moved = 0f;
            for (int i = 0; i < 120; i++) moved = motor.Move(Vector3.forward * 0.03f, Dt);
            Assert.Less(controller.transform.position.z, 3f - 0.3f, "stopped by the ledge, not teleported up");
            Assert.Less(moved, 0.015f, "reports the block");
            Assert.AreEqual(0f, Y, 0.1f);
        }
    }
}
