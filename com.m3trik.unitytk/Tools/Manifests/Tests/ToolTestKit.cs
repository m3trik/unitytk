using System;
using System.Collections.Generic;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Manifests;
using UnityEngine;

namespace M3trik.Unitytk.Tools.Manifests.Tests
{
    /// <summary>
    /// A second test-only kit, beside the feature's own (<c>TestKit</c>): its behaviors are this assembly's, and
    /// around their rows it makes one top-level object named by its own data in the plan (its extension,
    /// <c>tool_test</c>: <c>holder</c>), which no other kit reads.
    /// </summary>
    [ManifestSharedPart("holder", typeof(Transform), Switch = nameof(ToolTestSettings.holder), Settings = new[] { nameof(ToolTestSettings.holder) },
                        About = "The object the kit's parts are held under.")]
    public sealed class ToolTestKit : IManifestKit, IManifestAdjust
    {
        /// <summary>Its name in a plan's extensions.</summary>
        public const string Extension = "tool_test";

        /// <summary>The child of a row's target a person may move (<see cref="Spots"/>).</summary>
        public const string SpotName = "Spot";

        /// <inheritdoc/>
        /// <remarks>A row's target's child named <see cref="SpotName"/>, where it has one.</remarks>
        public IReadOnlyList<ManifestSpot> Spots(ManifestScene scene, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.PlanAction action)
        {
            Transform target = action.targets != null && action.targets.Count > 0 ? scene.Node(action.targets[0]) : null;
            Transform spot = target == null ? null : target.Find(SpotName);
            return spot == null ? new ManifestSpot[0] : new[] { new ManifestSpot(spot, $"{target.name}'s spot", new[] { step.id }) };
        }

        /// <inheritdoc/>
        /// <remarks>Its target raised by the seconds into a two-second take (<see cref="TestPose"/>), where it has a spot.</remarks>
        public IManifestPose Pose(ManifestScene scene, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.PlanAction action)
            => Spots(scene, step, action).Count == 0 ? null : new TestPose(scene.Node(action.targets[0]));

        /// <summary>A pose a test reads: its part raised by the seconds into a two-second take, put back as it ends.</summary>
        public sealed class TestPose : IManifestPose
        {
            /// <summary>How many are held now.</summary>
            public static int Held;

            readonly Transform _part;
            readonly Vector3 _rest;
            bool _held = true;

            /// <summary>A pose of <paramref name="part"/>.</summary>
            /// <param name="part">What it raises.</param>
            public TestPose(Transform part)
            {
                _part = part;
                _rest = part.localPosition;
                Held++;
            }

            /// <inheritdoc/>
            public float Length => 2f;

            /// <inheritdoc/>
            public void At(float seconds) => _part.localPosition = _rest + Vector3.up * seconds;

            /// <inheritdoc/>
            public void Follow()
            {
            }

            /// <inheritdoc/>
            public void Dispose()
            {
                if (!_held) return;
                _held = false;
                _part.localPosition = _rest;
                Held--;
            }
        }

        /// <summary>The holder's name where its extension names none.</summary>
        public const string Holder = "Tool Test Holder";

        /// <inheritdoc/>
        public Type Settings => typeof(ToolTestSettings);

        /// <summary>The holder <paramref name="scene"/>'s plan names (its <see cref="Extension"/>'s <c>holder</c>), else <see cref="Holder"/>.</summary>
        /// <param name="scene">The delivery the plan is built into.</param>
        public static string HolderOf(ManifestScene scene)
            => scene.Plan.Extension(Extension) is IDictionary<string, object> own && own.TryGetValue("holder", out object name) && name is string text
                ? text : Holder;

        /// <inheritdoc/>
        public void Begin(ManifestScene scene, OpContext ctx)
        {
            if (!scene.Settings<ToolTestSettings>().holder) return;  // its settings ask for none
            string name = HolderOf(scene);
            GameObject holder = SceneRoots.Find(name);
            if (holder == null && !ctx.Planned("create", name) && (ctx == null || ctx.ShouldCreate(name, "hold the kit's parts")))
            {
                holder = new GameObject(name);
                ctx.Created(holder);
            }
            scene.Hold(holder == null ? null : holder.transform);  // its own component: what its part on the Task line holds
        }

        /// <inheritdoc/>
        public void End(ManifestScene scene, OpContext ctx)
        {
        }

        /// <inheritdoc/>
        public void Keep(Manifest manifest, ManifestScene scene, OpContext ctx)
        {
        }

        /// <inheritdoc/>
        public void Forget(Manifest manifest, OpContext ctx)
        {
        }

        /// <inheritdoc/>
        public System.Collections.Generic.IEnumerable<ManifestAdjustment> Kept(Manifest manifest, ManifestScene scene) => new ManifestAdjustment[0];

        /// <inheritdoc/>
        public int Revert(Manifest manifest, ManifestScene scene, UnityEngine.Component part, OpContext ctx) => 0;

        public int PlaceAgain(Manifest manifest, ManifestScene scene, UnityEngine.Component part, OpContext ctx) => 0;

        /// <inheritdoc/>
        public int Accept(Manifest manifest, ManifestScene scene, UnityEngine.Component part, OpContext ctx) => 0;
    }
}
