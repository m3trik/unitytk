using M3trik.Unitytk.Indicators;
using M3trik.Unitytk.Panels;
using UnityEngine;
using UnityEngine.Serialization;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// A task's own choices the kit builds by (<see cref="Manifests.ManifestScene.Settings{T}()"/>): where
    /// the user stands, how the picture-in-picture comes up, how long a step that goes on by itself runs,
    /// what a wrong answer says, how large its arrows are, how a row's words read, what its objects are
    /// named, where its adjustments are kept and whether it gets its debug tools. A manifest keeps its own
    /// (<see cref="Manifests.Manifest.settings"/>, edited in the Manifest window), so two tasks in one
    /// project build differently; one with none builds by these defaults. A row's or one object's own
    /// values go over them (<see cref="Manifests.ManifestScene.Settings{T}(string, string, Manifests.SheetPlan.Shape.PlanAction)"/>),
    /// for the settings a behavior lists as its own; the rest are the task's alone, one for every row: where a spot is
    /// searched for (<see cref="standOff"/>, <see cref="viewAngle"/>), a step's pace (<see cref="wordsPerSecond"/>,
    /// <see cref="minimumDwell"/>, <see cref="voiceTail"/>), the picture's screen (<see cref="pipStyle"/>,
    /// <see cref="pipAnchorPattern"/>) and the key pad's keys (<see cref="numberKeys"/>).
    /// A setting the sheet's template names is named as the template names it (<see cref="color"/>, <see cref="style"/>,
    /// <see cref="size"/>, <see cref="fade"/>, <see cref="speed"/>, <see cref="hold"/>, <see cref="reply"/>: one name, one
    /// meaning in every behavior), and the fields are grouped by the primitive they belong to.
    /// </summary>
    [CreateAssetMenu(menuName = "unitytk/Tasks Settings", fileName = "Tasks Settings")]
    public sealed class TaskSettings : ScriptableObject
    {
        [Header("Placement: used only when a helper is first placed or placed again")]
        [Tooltip("How far the user stands from what a teleport row faces, in metres; a delivery's viewpoint is brought " +
                 "this near (0: onto it).")]
        [Min(0f)]
        public float standOff = 1.5f;

        [Tooltip("The user's view, top to bottom, in degrees: a placed spot stands back to see its part whole, up to 3 m " +
                 "(0: at the stand-off).")]
        [Range(0f, 120f)]
        public float viewAngle = 60f;

        [Tooltip("Where no viewpoint says where the user stands: how far in front of a part (its -Z side) arrows and " +
                 "pictures go, in metres.")]
        [Min(0f)]
        public float fallbackDistance = 2f;

        /// <summary>The <see cref="arrowMerge"/> of new settings: things a hand's width apart share an arrow.</summary>
        public const float DefaultArrowMerge = 0.15f;

        [Tooltip("Things one row points at that stand this close, in metres, share one arrow (two latches side by side). " +
                 "0: an arrow each.")]
        [Min(0f)]
        public float arrowMerge = DefaultArrowMerge;

        [Header("Look")]
        [Tooltip("Every cue's colour: a highlight's mark, an arrow and its edge cue, a teleport's ring (the sheet's color sets a " +
                 "row's). Default: the cue blue, every cue's own default too.")]
        [ColorUsage(false, true)]
        [FormerlySerializedAs("highlightColor")]
        public Color color = Indicator.DefaultColor;

        [Tooltip("How a highlight glows (the sheet's style), whatever its mark. Pulse (default): pulsing. Auto: pulsing where the " +
                 "user acts on the object, steady where they only look. Steady: a steady glow.")]
        [FormerlySerializedAs("highlightStyle")]
        public HighlightStyle style = HighlightStyle.Pulse;

        [Tooltip("How a highlight marks its object (the sheet's mark). Full: the object itself glows (in the delivery's deeper " +
                 "highlight blue while the colour is left at the cue blue: light on a surface reads paler than a line). Ring: a ring round it, " +
                 "for a small part a glow alone would not show (a nut, a button, a tool as it is introduced). Border: an outline " +
                 "along its edges, for a region pointed out (a control panel).")]
        public HighlightMark mark = HighlightMark.Full;

        [Tooltip("How strongly a full highlight glows on its object: the share of its colour added to its surfaces as light. " +
                 "A quarter tints a part and keeps its own look; added whole, a large part washes pale (a red door turned " +
                 "lavender). A ring and a border are drawn in the colour as it is.")]
        [Range(0f, 1f)]
        public float highlightStrength = 0.25f;

        [Tooltip("How long the arrows the kit makes are, tip to tail, in metres (the sheet's size: the scale of the parts they point at).")]
        [Min(0.01f)]
        [FormerlySerializedAs("arrowSize")]
        public float size = Indicator.DefaultSize;

        [Tooltip("Arrows have a thin dark outline just behind them, setting them off a bright or busy scene (their off-view cue " +
                 "alike). Off: the arrow alone.")]
        public bool arrowOutline = true;

        [Tooltip("How long a fade in or out takes, in seconds (the sheet's fade).")]
        [Min(0f)]
        [FormerlySerializedAs("fadeSeconds")]
        public float fade = RenderEffects.FadeTo.DefaultSeconds;

        [Tooltip("How see-through a ghosted part goes, 0 to 1: the opacity it holds while ghosted (the sheet's opacity; the effect recipe's ghost_opacity by default). Above 0, so it stays present.")]
        [Range(0.01f, 1f)]
        public float opacity = RenderEffects.FadeTo.GhostAlpha;

        [Tooltip("A ghosted part's rim opacity, 0 to 1, as its middle holds its opacity: its see-through graded, clear in " +
                 "the middle and framed at its edges (the sheet's edge). Below 0 (the default): as its middle, an even ghost.")]
        public float ghostEdge = -1f;

        [Tooltip("How far in from a ghosted part's rim its grade reaches: a share of the way to its middle (the sheet's falloff).")]
        [Range(0f, 1f)]
        public float ghostFalloff = RenderEffects.Fade.DefaultFalloff;

        [Tooltip("While ghosted, show a part's inside through its nearest surface (the sheet's inside); off: its nearest " +
                 "surface alone, so its inner skin and panels never show through.")]
        public bool ghostInside = true;

        [Tooltip("How many times a highlight pulses (the sheet's pulses), then it stays lit until its step ends: -1 (default) " +
                 "as long as it shows; 0 lit, steady. Counted from when it shows.")]
        [Min(-1f)]
        public int pulses = -1;

        /// <summary>The <see cref="highlightFloor"/> of new settings: a highlight that never fades between beats (its pulse is in its color: <see cref="highlightDesaturation"/>).</summary>
        public const float DefaultHighlightFloor = 1f;

        [Tooltip("The least a pulsing highlight shows between its pulse's beats, a share of its peak: 1 (default) never fades, " +
                 "its pulse a swing in its color alone (highlightDesaturation); lower fades it between beats as well, 0 to the " +
                 "part's own look, as the delivery's own pulse does.")]
        [Range(0f, 1f)]
        public float highlightFloor = DefaultHighlightFloor;

        /// <summary>The <see cref="highlightDesaturation"/> of new settings: a swing from the color to a clearly grayer one, still that color.</summary>
        public const float DefaultHighlightDesaturation = 0.65f;

        [Tooltip("How far a pulsing highlight's color goes gray between its pulse's beats: it swings from its color to a grayer " +
                 "one of the same hue and lightness and back, so it never fades (0.65 by default). 0 keeps its color: its " +
                 "pulse is then its floor's fade alone.")]
        [Range(0f, 1f)]
        public float highlightDesaturation = DefaultHighlightDesaturation;

        [Tooltip("A highlight's ring (round a small or mid-size part) has a thin dark line along its inner edge, setting it off a " +
                 "bright or busy scene, as an arrow's outline does. Off (default): a plain ring. A large part's outline has none.")]
        public bool highlightEdge;

        [Tooltip("A full highlight draws its part in a neutral gray while it glows, its own colours set aside, so the highlight's " +
                 "colour reads true on any surface (a red door glows blue, not pink); its own material comes back as the step " +
                 "ends. Off (default): the glow is added to the part's own colours.")]
        public bool highlightNeutral;

        [Tooltip("A ring highlight's least diameter, in metres (the sheet's size): 0 hugs the part; wider leaves a gap round a " +
                 "small part (a light a few millimetres across), so the ring is not read as part of it.")]
        [Min(0f)]
        public float ringSize;

        [Tooltip("A light a Set row turns on flashes, in seconds per flash: lit the first half, dark the second (the sheet's " +
                 "flash). 0: steady.")]
        [Min(0f)]
        public float flash;

        [Tooltip("How bright a flashing light is while lit, a multiple of its state's own light: a little brighter than a " +
                 "steady light, so a flash reads as one (1: as the state is).")]
        [Min(0f)]
        public float flashIntensity = RenderEffects.EmissionStateSwitch.DefaultFlashIntensity;

        [Tooltip("How long a cue takes to come and go, in seconds: an arrow grows in from its tip and shrinks back, a " +
                 "highlight's glow or mark fades in and out, a new page fades in. 0: at once (for a user who wants no motion).")]
        [Min(0f)]
        public float cueEase = Indicators.Indicator.DefaultEase;

        [Tooltip("When a cue at something the user acts on shows. Ready: once what it needs is in hand, until done (keys " +
                 "before locks). Step: all step.")]
        public CueWhen cueWhen = CueWhen.Ready;

        [Header("Trigger")]
        [Tooltip("How a Use row plays its take: a click, held to play (let go: it stops), or a timed press (held for " +
                 "Hold). The sheet's trigger sets a row's.")]
        public UseTrigger useTrigger = UseTrigger.Click;

        [Tooltip("With a timed press: how long the object is held pressed before its take plays, in seconds (the sheet's hold).")]
        [Min(0.1f)]
        [FormerlySerializedAs("pressSeconds")]
        public float hold = 1.5f;

        [Tooltip("A take played while held plays back to its start when let go, rather than stopping: the user holds until " +
                 "it is done.")]
        public bool releaseRewinds;

        [Tooltip("Where a Pause row holds its step: at its finish (its button once its actions are done) or its start (its " +
                 "button starts them).")]
        public PauseWhen pauseWhen = PauseWhen.Finish;

        [Tooltip("When a Teleport row brings the user to its viewpoint (the sheet's when): as its step starts, or as it ends " +
                 "(after its Next where the step has one, else once the step is done and heard).")]
        public TeleportWhen teleportWhen = TeleportWhen.Start;

        [Header("Effect")]
        [Tooltip("How fast a row's take plays: 1 as animated, 2 twice as fast (the sheet's speed). Set on its Clip Player " +
                 "entry, kept as the row's.")]
        [Min(0.01f)]
        [FormerlySerializedAs("playSpeed")]
        public float speed = 1f;

        [Tooltip("Seconds into a row's take it plays from (below 0: found from the take's motion). Set on its Clip Player " +
                 "entry, kept as the row's.")]
        public float playFrom = -1f;

        [Tooltip("Seconds into a row's take it plays to and holds (below 0: found from the take's motion). Set on its Clip " +
                 "Player entry, kept as the row's.")]
        public float playUntil = -1f;

        [Tooltip("A Place row's part stays where its take puts it: fitted. Off: it returns to the hand, as a tool does.")]
        public bool placedStays = true;

        [Tooltip("Fade out an object its step sends back to rest (the sheet's fade). Off: it goes back shown.")]
        public bool fadeReturned;

        [Tooltip("What a wrong answer does (the sheet's wrong). Retry: it is marked wrong and the user tries again. Reveal: " +
                 "the right answer is marked too, to be seen and selected.")]
        public WrongAnswer wrong = WrongAnswer.Retry;

        [Tooltip("What a wrong answer says (the sheet's reply; the page stays).")]
        [FormerlySerializedAs("wrongChoiceReply")]
        public string reply = "Try again.";

        [Tooltip("What selecting a part without its tool says: {0} is the tool's name as read (KEY_GRP: key). Empty: " +
                 "nothing.")]
        public string refusedReply = "Take the {0} first.";

        [Tooltip("Whether a Marker row puts the ring on the floor up or takes it away (its words say which).")]
        public Showing markerShow = Showing.Show;

        [Tooltip("Whether a Checklist row puts the list on the placard or takes it away (the sheet's until says where it goes).")]
        public Showing checklistShow = Showing.Show;

        [Tooltip("Which values keyed in an Answer row takes: its own, or any other (its words say which).")]
        public AnswerKind answerKind = AnswerKind.Value;

        [Header("Picture")]
        [Tooltip("Where a picture shows: beside the placard, on the delivery's screen (Anchored), or in a corner of the " +
                 "view.")]
        public PipStyle pipStyle = PipStyle.Beside;

        [Tooltip("Whether a PiP row puts the picture up or takes it away (its words say which).")]
        public Showing pipShow = Showing.Show;

        [Tooltip("The field of view of the kit's picture camera, in degrees (0: the picture view's). Set on that camera, " +
                 "kept as the row's.")]
        [Range(0f, 179f)]
        public float pipFieldOfView;

        [Tooltip("For Anchored pictures: the screen node's name, a regular expression (^UI_PIP). Empty: none.")]
        public string pipAnchorPattern = "";

        [Tooltip("Where a picture's caption comes from. Words: its row's Label, else what its words say it shows. Label: " +
                 "its Label alone.")]
        public CaptionFrom captionFrom = CaptionFrom.Words;

        [Tooltip("How a pip row's words name what it shows: a regular expression whose 'what' group is the caption ('shows " +
                 "the bolt': The bolt).")]
        public string captionPattern = @"(?:showing|shows|with)\s+(?<what>.+?)(?:\s+appears)?\.?$";

        [Header("Pace")]
        [Tooltip("How fast a step's voice line (else its placard) is read, in words a second: how long a step that goes on by itself runs.")]
        [Min(0.1f)]
        public float wordsPerSecond = 2.5f;

        [Tooltip("The least a step that goes on by itself runs, in seconds.")]
        [Min(0f)]
        public float minimumDwell = 2f;

        [Tooltip("How long a step with a sound runs past its end, in seconds.")]
        [Min(0f)]
        public float voiceTail = 0.3f;

        [Header("Pages")]
        [Tooltip("Which steps get a placard page. Needed: those with something to show (text, buttons, a key pad, a " +
                 "reply). Every Step: all of them.")]
        public PlacardPages pages = PlacardPages.Needed;

        [Tooltip("The keys of a number pad, one a character.")]
        public string numberKeys = "0123456789";

        [Tooltip("Each step's page comes up at a spot placed for it in the scene (PLACARD_<step> beside where the user " +
                 "stands), clear of what the step's takes move: moved in the scene with Edit in Scene, kept by the manifest. " +
                 "Off: in front of the eyes as they turn.")]
        public bool placardSpots = true;

        [Header("Rig")]
        [Tooltip("The user's rig where the scene has none. Desktop: the main camera, moved by viewpoints, turned by " +
                 "right-drag, a hand in view. None: the scene's.")]
        public TaskRig rig = TaskRig.Desktop;

        [Tooltip("How high a desktop rig's eyes stand over a viewpoint, in metres.")]
        [Min(0f)]
        public float eyeHeight = 1.6f;

        [Tooltip("Where a desktop rig's hand sits, from the eyes, in metres: what the user holds shows there. A build brings " +
                 "the hand it made there again.")]
        public Vector3 handInView = Interaction.Interactions.HandInView;

        [Tooltip("Where a taken object is held, from the hand, in metres along the hand's axes: moved to be seen better before " +
                 "it is used (a take's, for the row or one object; moved on its Holdable, kept as its own). Zero: by its middle.")]
        public Vector3 heldPosition;

        [Tooltip("How a taken object is turned in the hand (Euler angles in the hand's axes), after it is held with its tip away " +
                 "from the eyes: turned to show its other side (a take's, as Held Position). Zero: tip away, upright.")]
        public Vector3 heldRotation;

        [Tooltip("The farthest a desktop rig's near clip plane may be, in metres, so what the hand holds shows whole (0: " +
                 "left as it is).")]
        [Min(0f)]
        public float nearClip = Interaction.Interactions.HeldNearClip;

        [Tooltip("How far behind the task's first viewpoint a desktop rig just made starts, in metres, so its marker shows ahead " +
                 "on the floor, inside the view (nearer than about 3 m it lies under the view's lower edge).")]
        [Min(0f)]
        public float startBack = 3.5f;

        [Header("Names")]
        [Tooltip("The names of the objects the build makes in the scene's top level, and of a viewpoint it places.")]
        public TaskNames names = new TaskNames();

        [Tooltip("The delivery's authoring anchors, a regular expression (^UI_): their meshes are hidden as the task " +
                 "builds. Empty: none.")]
        public string anchorPattern = "";

        [Tooltip("Endings of a node's name a person leaves out, ignoring case (KEY_GRP is key).")]
        public string[] nameSuffixes = { "grp", "group", "geo" };

        [Tooltip("What splits a buttons row's names into buttons: punctuation, or a word standing alone ('YES and NO', 'A, " +
                 "B or C').")]
        public string[] labelSeparators = { ",", "&", "and", "or" };

        [Header("Debug")]
        [Tooltip("A debug panel beside the eyes (the step, Skip, Back, Restart, Autopilot) for trying the task in the " +
                 "editor, a development build or a headset; its key (F1) hides it and shows it again. A release build leaves " +
                 "it out by itself; off: none is made.")]
        public bool debugTools = true;
    }
}
