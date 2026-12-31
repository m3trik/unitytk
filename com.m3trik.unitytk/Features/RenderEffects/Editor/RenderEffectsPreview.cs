using System.Collections.Generic;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.RenderEffects
{
    /// <summary>
    /// The one keeper of what render effects show outside play mode, inspector or none. There Unity sends an effect no
    /// OnDisable, OnDestroy or LateUpdate, so each writer an <see cref="RenderEffect.Apply"/> leaves holding renderers (an
    /// inspector's edit, a script, an agent's code, a clip's preview) is held here: its values are on its renderers while
    /// a camera draws, and off them once it has drawn (the kernel's <see cref="FrameOverlay"/>), their materials as
    /// authored and nothing hidden. So nothing an effect shows can be saved, copied or undone. It is let go, and its twins
    /// freed, when the effect is removed (or its Add undone), disabled or deactivated, as the last inspector showing it
    /// (<see cref="Open"/>) closes, before scripts reload, as play mode starts and when a clip's preview stops.
    /// While the Animation window or a Timeline previews a clip (Animation mode), every live effect in the open scenes
    /// shows the values it samples. An effect in a prefab or model asset shows nothing at all (open the prefab, or place
    /// it in a scene).
    /// </summary>
    /// <remarks>
    /// It holds the effects by reference: a destroyed one is null to Unity, but its writer is a plain field still
    /// reachable, so its twins are freed all the same. The lists are the registries the C# rules allow: empty after every
    /// domain reload (each effect is let go first, and Unity opens its inspectors again after), holding an effect only
    /// while it shows and an inspector only while it is open.
    /// </remarks>
    [InitializeOnLoad]
    internal static class RenderEffectsPreview
    {
        static readonly FrameOverlay _overlay = new FrameOverlay(PutOn, TakeOff);
        static readonly List<RenderEffect> _held = new List<RenderEffect>();
        // The object each held effect was on: what it covered is looked at again through it once it goes.
        static readonly List<Transform> _on = new List<Transform>();
        // What an Apply shows with no inspector on it (a script's): no inspector's closing takes it off.
        static readonly HashSet<RenderEffect> _scripted = new HashSet<RenderEffect>();
        static bool _previewing, _worn;  // worn: on the renderers now

        static RenderEffectsPreview()
        {
            RenderEffect.editModeKeeper = Hold;
            EditorApplication.update += Update;  // Unity raises nothing as Animation mode starts or stops
            AssemblyReloadEvents.beforeAssemblyReload += ReleaseAll;
            EditorApplication.playModeStateChanged += OnPlayMode;
        }

        /// <summary>How many effects it holds writing now.</summary>
        internal static int Count => _held.Count;

        /// <summary>Whether <paramref name="effect"/>'s values show through a writer it holds (its own, or its root's).</summary>
        internal static bool Showing(RenderEffect effect)
        {
            if (effect == null) return false;
            foreach (RenderEffect writing in effect.Writers())
                if (_held.Contains(writing)) return true;
            return false;
        }

        /// <summary>
        /// Show <paramref name="effects"/> now, each a loaded scene's (an inspector's edit): none
        /// in play mode, where each plays itself, nor one in a prefab asset or Prefab Mode.
        /// </summary>
        internal static void Show(IEnumerable<Object> effects)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            bool changed = false;
            foreach (Object o in effects)
                if (o is RenderEffect effect && effect != null && OpenScenes.Holds(effect)) changed |= effect.Show();
            if (changed) SceneView.RepaintAll();
        }

        /// <summary>
        /// <paramref name="inspector"/> opened. It shows nothing yet (an edit does,
        /// <see cref="Show"/>); what its effects show stays while any inspector showing it is open.
        /// </summary>
        internal static void Open(UnityEditor.Editor inspector) => _overlay.Open(inspector);

        /// <summary><paramref name="inspector"/> closed: every effect no other open inspector shows, nor a script, is let go.</summary>
        internal static void Close(UnityEditor.Editor inspector)
        {
            _overlay.Close(inspector);
            HashSet<RenderEffect> inspected = Inspected();
            for (int i = _held.Count - 1; i >= 0; i--)
                if (!inspected.Contains(_held[i]) && !_scripted.Contains(_held[i])) Drop(i);
        }

        // Every effect an open inspector shows something through: its own, or the root that writes for it.
        static HashSet<RenderEffect> Inspected()
        {
            var writing = new HashSet<RenderEffect>();
            foreach (Object o in _overlay.Inspected)
                if (o is RenderEffect effect && effect != null) writing.UnionWith(effect.Writers());
            return writing;
        }

        /// <summary>Let go every effect it holds.</summary>
        internal static void ReleaseAll()
        {
            for (int i = _held.Count - 1; i >= 0; i--) Drop(i);
        }

        // RenderEffect.editModeKeeper: an Apply outside play mode left it writing. One in an asset (a
        // prefab's, a model's) is given back at once: a twin on an asset's renderer would be written into
        // the asset by its next save as a missing material.
        static void Hold(RenderEffect effect)
        {
            if (EditorUtility.IsPersistent(effect))
            {
                effect.Release();
                return;
            }
            effect.writer.Wear(_worn);
            Cover(effect.writer);
            if (_held.Contains(effect)) return;
            if (!Inspected().Contains(effect)) _scripted.Add(effect);
            _held.Add(effect);
            _on.Add(effect.transform);
            _overlay.Active = true;
        }

        // Each held effect's values as they are now, on its renderers for the camera about to draw them.
        static void PutOn()
        {
            _worn = true;
            foreach (RenderEffect effect in _held)
            {
                if (!effect.Live) continue;
                effect.WriteNow();  // which may let another's writer go: that one shows through this now
                if (effect.writer == null) continue;
                Cover(effect.writer);
                effect.writer.Wear(true);
            }
        }

        static void TakeOff()
        {
            _worn = false;
            foreach (RenderEffect effect in _held) effect.writer?.Wear(false);
        }

        static void Cover(EffectWriter writer)
        {
            for (int i = 0; i < writer.Renderers.Count; i++)
                if (writer.Hides(i) && writer.Renderers[i] != null) _overlay.Cover(writer.Renderers[i]);
        }

        // Its twins freed (a destroyed effect's too: its writer is a plain field), and every
        // effect in its hierarchy told to look again, as its OnDisable's Touch would.
        static void Drop(int i)
        {
            RenderEffect effect = _held[i];
            Transform on = _on[i];
            Forget(i);
            effect.Release();
            SceneView.RepaintAll();
            if (on == null) return;
            foreach (RenderEffect other in on.root.GetComponentsInChildren<RenderEffect>(true)) other.dirty = true;
        }

        static void Forget(int i)
        {
            _scripted.Remove(_held[i]);
            _held.RemoveAt(i);
            _on.RemoveAt(i);
            _overlay.Active = _held.Count > 0;
        }

        /// <summary>Each editor update: what no longer shows let go, and every effect shown while a clip is previewed.</summary>
        internal static void Update()
        {
            // Removed (or its Add undone), disabled or deactivated: let go. One whose writer a
            // root above it took over holds nothing: forgotten.
            for (int i = _held.Count - 1; i >= 0; i--)
            {
                RenderEffect effect = _held[i];
                if (!effect.Live) Drop(i);
                else if (effect.writer == null) Forget(i);
            }
            // A clip's preview (the Animation window's, a Timeline's): every live effect in the open
            // scenes shows the values it samples; all let go as it stops.
            bool previewing = AnimationMode.InAnimationMode() && !EditorApplication.isPlayingOrWillChangePlaymode;
            if (previewing) ShowAll();
            else if (_previewing) ReleaseAll();
            _previewing = previewing;
        }

        static void ShowAll()
        {
            bool changed = false;
            foreach (RenderEffect effect in Object.FindObjectsByType<RenderEffect>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (effect.Live && OpenScenes.Holds(effect)) changed |= effect.Show();
            if (changed) SceneView.RepaintAll();
        }

        static void OnPlayMode(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode) ReleaseAll();
        }
    }
}
