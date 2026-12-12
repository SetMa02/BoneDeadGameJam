using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Bonedead.Tests
{
    public class CheckpointTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in made) Object.DestroyImmediate(go);
            made.Clear();
        }

        Checkpoint Make(Vector3 at, float yaw, Vector3 size)
        {
            var go = new GameObject("cp");
            made.Add(go);
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
            box.center = new Vector3(0f, size.y * 0.5f, 0f);
            return go.AddComponent<Checkpoint>();
        }

        [Test]
        public void OnlyANewCheckpointTakesOver()
        {
            Checkpoint a = Make(Vector3.zero, 0f, Vector3.one), b = Make(Vector3.right * 10f, 0f, Vector3.one), current = null;
            var visited = new HashSet<Checkpoint>();
            Assert.IsTrue(Checkpoint.Reach(ref current, visited, a));
            Assert.IsTrue(Checkpoint.Reach(ref current, visited, b));
            Assert.IsFalse(Checkpoint.Reach(ref current, visited, a), "going back into an old one changes nothing");
            Assert.AreSame(b, current);
            Assert.IsFalse(Checkpoint.Reach(ref current, visited, b), "standing in the current one changes nothing");
            Assert.AreSame(b, current);
        }

        [Test]
        public void ContainsFollowsSizeAndRotation()
        {
            var cp = Make(new Vector3(5f, 0f, 5f), 45f, new Vector3(8f, 3f, 1f)); // a long thin box across a corridor, turned 45°
            Assert.IsTrue(cp.Contains(new Vector3(5f, 1f, 5f)));
            Vector3 along = Quaternion.Euler(0f, 45f, 0f) * Vector3.right, across = Quaternion.Euler(0f, 45f, 0f) * Vector3.forward;
            Assert.IsTrue(cp.Contains(new Vector3(5f, 1f, 5f) + along * 3.5f), "inside along its length");
            Assert.IsFalse(cp.Contains(new Vector3(5f, 1f, 5f) + across * 1f), "outside across its thin side");
            Assert.IsFalse(cp.Contains(new Vector3(5f, 3.5f, 5f)), "above it");
        }
    }
}
