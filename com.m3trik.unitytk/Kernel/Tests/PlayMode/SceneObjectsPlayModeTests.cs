using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace M3trik.Unitytk.Kernel.PlayModeTests
{
    /// <summary>In play mode what a component made for itself is there for the rest of its frame, then gone.</summary>
    public class SceneObjectsPlayModeTests
    {
        [UnityTest]
        public IEnumerator What_a_part_made_goes_at_the_frames_end()
        {
            var made = new GameObject("Made");
            SceneObjects.Destroy(made);
            Assert.That(made != null, "what reads it this frame still can");
            yield return null;
            Assert.That(made == null, "and it is gone the next");
        }
    }
}
