// The Animation Audio feature's runtime half (M3trik.Unitytk.AnimationAudio): the
// component that plays a model's sounds in time with its takes, and what places a
// delivery's cues on it. Its importer and actions are the feature's editor half (Editor/).
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using M3trik.Unitytk.Kernel;
using UnityEngine;
using UnityEngine.Audio;

[assembly: InternalsVisibleTo("M3trik.Unitytk.AnimationAudio.Editor")]
[assembly: InternalsVisibleTo("M3trik.Unitytk.AnimationAudio.Tests")]

namespace M3trik.Unitytk.AnimationAudio
{
    /// <summary>
    /// Plays a model's sounds in time with the clips it plays, whatever plays them (<see cref="TakePlayer"/>): each
    /// <see cref="AnimationCue"/> starts as its clip reaches it and stops at its stop. It sits on the model's root,
    /// where the import of a delivery puts it. Its own <see cref="AudioSource"/> plays nothing: it holds the settings
    /// (mixer group, volume, 3D) every sound plays with, each sound on a source of its own, so several overlap and each
    /// stops alone.
    /// </summary>
    /// <remarks>
    /// <para>A clip that jumps (a seek, a state begun part way in, a step back) stops its sounds, and as it plays on,
    /// each sound it is in the middle of comes in where it would have been by then: a narration seeked into is heard
    /// from there, never from its start. A clip scrubbed or reversed is silent, and so is one that runs through more than
    /// <see cref="Time.maximumDeltaTime"/> of itself every frame. One that stands (a paused game, a state
    /// at speed 0) holds its sounds; one that has ended lets each play on to its stop; one that plays no more stops its
    /// sounds. A sound plays at its own speed, whatever the clip's.</para>
    /// <para>Prior art: <c>AnimationEvent</c>s in the clips, this player's first form, retired: only Unity's own FBX
    /// importer lets its clips be given any, a seek into a cue fires it late from the sound's start, and a seek past its
    /// stop leaves it playing (measured). <see cref="AudioSource"/> is the playback, one per sound, since
    /// <see cref="AudioSource.PlayOneShot(AudioClip)"/> can neither start into a sound nor stop one of several. A
    /// Timeline audio track plays in time with a Timeline alone.</para>
    /// </remarks>
    [AddComponentMenu("Audio/Animation Audio Player")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))]
    public sealed class AnimationAudioPlayer : TakePlayer
    {
        // How late a sound may start and still be heard whole, from its own beginning, in seconds: a frame or a few.
        const double Late = 0.1;

        // How long a clip stands before its sounds are held, in seconds: longer than a fixed-rate Animator does between steps.
        const float Stands = 0.1f;

        [Tooltip("Scales the volume of every sound this player plays (the AudioSource's own volume times this).")]
        [Range(0f, 1f)]
        public float volume = 1f;

        [Tooltip("The cues the model was delivered with: written again by each import of it. Change one at its source, or add yours below.")]
        public List<AnimationCue> cues = new List<AnimationCue>();

        [Tooltip("The project's own cues, beside the delivered ones: kept through every import.")]
        public List<AnimationCue> added = new List<AnimationCue>();

        // One clip under way: how far it had played, whether its sounds are yet to come in (it has just begun, or jumped),
        // and when it last moved.
        sealed class Head
        {
            public AnimationClip clip;
            public AnimationCue[] cues;
            public double at;
            public int cycle;
            public bool landing, met, held;
            public float moved;
        }

        // One sound under way: its source, whose it is, and how far its clip has played when it stops (rounds counted;
        // infinite: at the sound's own end).
        struct Voice
        {
            public AudioSource source;
            public AudioResource sound;
            public Head head;
            public double stop;
        }

        readonly List<Voice> _voices = new List<Voice>();
        readonly List<AudioSource> _idle = new List<AudioSource>();
        readonly List<Head> _heads = new List<Head>();
        readonly Stack<Head> _spare = new Stack<Head>();
        ClipLookup<AnimationCue[]> _byClip;
        AudioSource _template;

        /// <summary>How many sounds are playing now.</summary>
        public int Playing => _voices.Count;

        /// <summary>Whether <paramref name="sound"/> is playing now, in any clip.</summary>
        /// <param name="sound">The sound, as a cue names it.</param>
        public bool IsPlaying(AudioResource sound)
        {
            for (int i = 0; i < _voices.Count; i++)
                if (_voices[i].sound == sound)
                    return true;
            return false;
        }

        /// <summary>Stop every sound this player plays; the next cue plays as ever.</summary>
        public void StopAll()
        {
            for (int i = _voices.Count - 1; i >= 0; i--)
                Release(i);
        }

        /// <inheritdoc/>
        public override void Follow(List<PlayingTake> playing)
        {
            for (int i = 0; i < _heads.Count; i++) _heads[i].met = false;
            for (int i = 0; i < playing.Count; i++)
            {
                AnimationCue[] of = CuesOf(playing[i].clip);
                if (of != null) Advance(HeadOf(playing[i], of), playing[i]);
            }
            for (int i = _heads.Count - 1; i >= 0; i--)
            {
                Head head = _heads[i];
                if (head.met) continue;
                Silence(head);  // its clip plays no more
                _heads.RemoveAt(i);
                _spare.Push(head);
            }
            for (int i = _voices.Count - 1; i >= 0; i--)
            {
                Voice voice = _voices[i];
                // It has ended: a source also says so while it, or every sound in the game, is held.
                if (voice.source == null || (!voice.head.held && !AudioListener.pause && !voice.source.isPlaying)) Release(i);
            }
        }

        /// <inheritdoc/>
        public override void Rest()
        {
            StopAll();
            _heads.Clear();
            if (Application.isPlaying) return;
            // A preview's: the model is left as it was.
            foreach (AudioSource source in _idle)
                if (source != null) DestroyImmediate(source);
            _idle.Clear();
        }

        /// <inheritdoc/>
        public override void Refresh()
        {
            _byClip = null;
            for (int i = 0; i < _heads.Count; i++) _heads[i].cues = CuesOf(_heads[i].clip) ?? Array.Empty<AnimationCue>();
        }

        /// <inheritdoc/>
        public override bool Plays(AnimationClip clip) => CuesOf(clip) != null;

        /// <inheritdoc/>
        public override void Changes(AnimationClip clip, List<TakeChange> into)
        {
            foreach (AnimationCue cue in CuesOf(clip) ?? Array.Empty<AnimationCue>())
                into.Add(new TakeChange { from = cue.time, until = cue.time });  // once started, it plays on past the clip's end
        }

        // The clip has come to `take`: the sounds it has passed the stop of go, and those it has reached start.
        void Advance(Head head, PlayingTake take)
        {
            head.met = true;
            double now = take.seconds, step = now - head.at;
            if (step < 0.0 || step > Time.maximumDeltaTime)
            {
                Silence(head);
                head.landing = true;
            }
            else if (step > 0.0)
            {
                Hold(head, false);
                for (int i = _voices.Count - 1; i >= 0; i--)
                    if (_voices[i].head == head && _voices[i].stop <= now)
                        Release(i);
                for (int cycle = head.landing ? take.cycle : head.cycle; cycle <= take.cycle; cycle++)
                    Reach(head, cycle * (double)take.clip.length, head.landing ? double.NegativeInfinity : head.at, now);
                head.landing = false;
            }
            else if (!take.ended && Time.realtimeSinceStartup - head.moved > Stands) Hold(head, true);
            if (take.ended) PlayOut(head, now);
            if (step != 0.0) head.moved = Time.realtimeSinceStartup;
            head.at = now;
            head.cycle = take.cycle;
        }

        // The clip stands at its end, or where its player ends it: what still sounds goes on to its stop by itself.
        void PlayOut(Head head, double now)
        {
            for (int i = 0; i < _voices.Count; i++)
            {
                Voice voice = _voices[i];
                if (voice.head != head || double.IsInfinity(voice.stop) || voice.source == null) continue;
                voice.source.SetScheduledEndTime(AudioSettings.dspTime + (voice.stop - now));
                voice.stop = double.PositiveInfinity;
                _voices[i] = voice;
            }
        }

        // Start each cue of the round that began at `round` met after `from`, and no later than `now`, and not over by then.
        void Reach(Head head, double round, double from, double now)
        {
            foreach (AnimationCue cue in head.cues)
            {
                double starts = round + cue.time;
                if (starts <= from || starts > now || round + cue.End <= now) continue;
                double late = now - starts;
                if (late < Late) late = 0.0;
                else if (!(cue.sound is AudioClip)) continue;  // it can only start from its beginning
                Play(head, cue, cue.offset + (float)late, cue.stop > cue.time ? round + cue.stop : double.PositiveInfinity);
            }
        }

        void Play(Head head, AnimationCue cue, float from, double stop)
        {
            AudioSource source = Acquire(), template = Template();
            source.resource = cue.sound;
            source.volume = (template != null ? template.volume : 1f) * volume;
            source.time = cue.sound is AudioClip ? from : 0f;
            source.Play();
            _voices.Add(new Voice { source = source, sound = cue.sound, head = head, stop = stop });
        }

        void Hold(Head head, bool hold)
        {
            if (head.held == hold) return;
            head.held = hold;
            for (int i = 0; i < _voices.Count; i++)
            {
                if (_voices[i].head != head || _voices[i].source == null) continue;
                if (hold) _voices[i].source.Pause();
                else _voices[i].source.UnPause();
            }
        }

        void Silence(Head head)
        {
            for (int i = _voices.Count - 1; i >= 0; i--)
                if (_voices[i].head == head)
                    Release(i);
            head.held = false;
        }

        // The head of the clip as the take plays it: of those on it, the one nearest in time (a clip may play twice at once,
        // in two layers or faded into itself), else one that has just begun.
        Head HeadOf(PlayingTake take, AnimationCue[] of)
        {
            Head nearest = null;
            foreach (Head head in _heads)
                if (!head.met && head.clip == take.clip
                    && (nearest == null || Math.Abs(head.at - take.seconds) < Math.Abs(nearest.at - take.seconds)))
                    nearest = head;
            if (nearest != null) return nearest;
            nearest = _spare.Count > 0 ? _spare.Pop() : new Head();
            nearest.clip = take.clip;
            nearest.cues = of;
            nearest.at = take.seconds;
            nearest.cycle = take.cycle;
            nearest.landing = true;
            nearest.held = false;
            nearest.moved = Time.realtimeSinceStartup;
            _heads.Add(nearest);
            return nearest;
        }

        AnimationCue[] CuesOf(AnimationClip clip)
        {
            if (_byClip == null)
            {
                _byClip = new ClipLookup<AnimationCue[]>();
                var lists = new Dictionary<AnimationClip, List<AnimationCue>>();
                foreach (List<AnimationCue> list in new[] { cues, added })
                    foreach (AnimationCue cue in list)
                    {
                        if (cue.clip == null || cue.sound == null) continue;
                        if (!lists.TryGetValue(cue.clip, out List<AnimationCue> of)) lists[cue.clip] = of = new List<AnimationCue>();
                        of.Add(cue);
                    }
                foreach (var pair in lists) _byClip.Keep(pair.Key, pair.Value.ToArray());
            }
            return _byClip.Of(clip);
        }

        /// <summary>The settings a new player's own AudioSource starts with: nothing on
        /// awake, and 3D, heard where the model is.</summary>
        internal static void Defaults(AudioSource source)
        {
            if (source == null) return;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
        }

        AudioSource Template()
        {
            if (_template == null) _template = GetComponent<AudioSource>();
            return _template;
        }

        // A source to play one sound, set as the player's own is (which plays
        // nothing itself, so its settings stay the user's): a free one, else a new one.
        AudioSource Acquire()
        {
            AudioSource source = null, template = Template();
            while (source == null && _idle.Count > 0)
            {
                source = _idle[_idle.Count - 1];
                _idle.RemoveAt(_idle.Count - 1);
            }
            if (source == null)
            {
                source = gameObject.AddComponent<AudioSource>();
                source.hideFlags = HideFlags.HideAndDontSave;
                source.playOnAwake = false;
            }
            if (template != null) Copy(template, source);
            return source;
        }

        void Release(int index)
        {
            AudioSource source = _voices[index].source;
            _voices.RemoveAt(index);
            if (source == null) return;
            source.Stop();
            _idle.Add(source);
        }

        // The settings that shape how a sound is heard, the player's own source's.
        static void Copy(AudioSource from, AudioSource to)
        {
            to.outputAudioMixerGroup = from.outputAudioMixerGroup;
            to.mute = from.mute;
            to.bypassEffects = from.bypassEffects;
            to.bypassListenerEffects = from.bypassListenerEffects;
            to.bypassReverbZones = from.bypassReverbZones;
            to.priority = from.priority;
            to.pitch = from.pitch;
            to.panStereo = from.panStereo;
            to.spatialBlend = from.spatialBlend;
            to.reverbZoneMix = from.reverbZoneMix;
            to.dopplerLevel = from.dopplerLevel;
            to.spread = from.spread;
            to.rolloffMode = from.rolloffMode;
            to.minDistance = from.minDistance;
            to.maxDistance = from.maxDistance;
            to.spatialize = from.spatialize;
            to.spatializePostEffects = from.spatializePostEffects;
            to.velocityUpdateMode = from.velocityUpdateMode;
            to.ignoreListenerPause = from.ignoreListenerPause;
            to.ignoreListenerVolume = from.ignoreListenerVolume;
            if (from.rolloffMode == AudioRolloffMode.Custom)
                to.SetCustomCurve(AudioSourceCurveType.CustomRolloff, from.GetCustomCurve(AudioSourceCurveType.CustomRolloff));
        }
    }
}
