using NUnit.Framework;
using UnityEngine;

namespace Bonedead.Tests
{
    public class TutorialTests
    {
        [Test]
        public void ShowsOncePerSessionAndClosesOnlyAfterTheDelay()
        {
            var go = new GameObject("tutorial");
            var session = new GameObject("session");
            var trigger = go.AddComponent<TutorialTrigger>();
            trigger.Picture = Texture2D.whiteTexture;

            Assert.IsTrue(trigger.Show(session, 10f));
            Assert.IsFalse(trigger.Close(11f), "too early");
            Assert.IsTrue(trigger.Close(12f));
            Assert.IsNull(TutorialTrigger.Current);
            Assert.IsFalse(trigger.Show(session, 20f), "already seen");

            Object.DestroyImmediate(go);
            Object.DestroyImmediate(session);
        }
    }
}
