# The Tasks kit

A task is one kind of scene a build sheet builds through the [Manifest](../tools/manifest.md): its rows read as what a
user does (take a tool, use it on a part, go to a viewpoint, answer a question on the placard), and the Tasks kit
(`Kits/Tasks/`) holds a builder for each word. The format, and each word's cells and settings, are pythontk's
[build sheets](https://github.com/m3trik/pythontk/blob/main/docs/reference/formats/build_sheets.md#words); this page is what each
word builds, what every builder shares, whose fix a problem is, and how the kit's parts combine.

![A built task played through by its autopilot, from the user's eyes](../images/unity_manifest_play.gif)
*A five-step task built from a sheet and its Maya delivery, played by the kit's autopilot through the user's eyes.*

## What each word builds

In brackets, the builders a word builds through, which are also what a sheet of sentences names.

| Word (builders) | Builds |
|:---|:---|
| `grab` (`take`, `hold`), `return`, `select`, `play` | `take`: the target made holdable and taken on selection; the step waits for it. How it sits in the hand is its `heldPosition` and `heldRotation` (zero: held by its middle, tip away). `hold`: the tool made holdable. `return`: the part sent back where it rests as its step ends. `select`: a selection that completes the step. `play`: a take after the one its `after` names, else as its step starts; the step waits for its end. |
| `use` (`use`) | A target requiring the row's tool, playing its take in the row's step. A tool the take does not move goes from the hand to a spot of its own on the part the take moves (`Work <tool>`), made on that part's pivot and axes (the rig's convention: a tool's pivot at its tip), rides it while the take plays, then comes back; the kit guesses nothing from shapes. A tool the take moves eases from the hand into the take's first pose, and back as it ends. A click plays it, unless the row holds it to play (`trigger=hold`, with `release=rewind` playing back as it is let go) or times the press (`hold`). |
| `use` with `trigger=near` (`place`) | A slot requiring what the hand holds, playing its take when selected or once the held part comes within reach. What the take moves into place stays there (`placedStays`). |
| `set` | The target's indicator switches to the row's `state` as its step starts, and stays. The states are the delivery's (off, green, blue, amber, red by default); a target whose emission was given by hand gets the same defaults from the build. `flash` flashes it (seconds per flash, lit at `flashIntensity` times the state's light). |
| `highlight` (`highlight`, `turn_on`) | A mark while the step runs, by `mark`: `full`, the part glowing (`highlightNeutral` draws it gray, so the glow reads as its own color); `ring`, a band round a small part (`size`: its least diameter, meters); `border`, an outline round a region. A target that is only the parts its step acts on is marked part by part, each mark going as its part is done. Color and pulse are the DCC tool's effect recipe, pulsing up to `highlightStrength` and down to `highlightFloor` by `style` (`pulse`, `auto`, `steady`) for `pulses` beats, then lit to its step's end. `turn_on` glows steady. |
| `show`, `hide` (`fade_in`, `fade_out`) | A fade as the step starts or ends. An object its step also returns goes back shown (`fadeReturned` fades it too). |
| `ghost` | The target see-through from its step's start to its span's end (its step, or `until`), at the effect recipe's level (0.25), so what is behind it shows. It is drawn after the opaque scene, writing no depth, on URP and Built-in alike. `edge` and `falloff` frame it at its rim; `inside=off` draws its nearest surface alone (a shader with no ghost variant fades evenly, and the build says so). A ghost the delivery keyed is left to it. |
| `point` (`arrow`) | An arrow at each target while the step runs (`Indicator <step>` under it), beside it in free space as seen from where the user then stands, riding it as it moves; flat, glowing the cue color (the DCC tool's highlight blue, #0054DD), turning to face the user. Targets closer than `arrowMerge` (0.15 m) share one. |
| `travel` (`teleport`) | A viewpoint the step brings the user to as it starts (`when=end`: as it ends): the row's node, else one the build places under `Viewpoints (<task>)` (`VIEW_<step>_<target>`), on the floor where what the row faces is seen, within reach of what the user acts on. The user stands on it facing its forward. |
| `travel`'s `ring` (`marker`) | A ring on the floor in the cue color at the next travel's viewpoint, from its step until its `ring` span ends. With `travelBySelect` (off by default), a travel whose ring shows is taken by selecting the ring. |
| no word (`advance`) | A step with no choice goes on by itself once its voice line (else its placard text) has had time to be heard (`wordsPerSecond`, at least `minimumDwell`), or once its sound has played (plus `voiceTail`). A step's sound plays as it starts; the copy of the line keyed into its take is left silent, so it plays once. |
| `button` (`pause`, `goto`, `exit`) | The step's choices: a `pause` holds the step as it finishes (`when=start`: at its start), a `goto` jumps (to the first step: the scene loaded again), an `exit` leaves the task. In a step that also asks for an action, its Next comes once that is done. |
| `button` in a question (`option`, `quiz`) | A button on the step's page; a wrong one is dimmed and says `reply`, and the user tries again (`wrong=retry`) or is shown the right one (`wrong=reveal`). `quiz`: a choice going to the next step that asks a question. |
| `answer` (`answer`, `number_pad`) | The page's key pad (`numberKeys`): each value keyed goes to its row's step, any other to the step of the row that takes any other. |
| `list`, `check` (`checklist`, `check`) | A list on the placard from its step until its `until`; a check ticks its item as its step's work is done (as the step starts, where it asks nothing). |
| `picture` (`display`) | The task's picture-in-picture, at a spot the kit places beside the page (`PIP_<step>`), the delivery's screen (`pipAnchorPattern`) or a corner of the view (`pipStyle`): the part the row names close up, cut away on the user's side, captioned with its Label, until a hide row or the next picture. Taken from the row's `where` camera, used as it stands, else from one the kit places under the part (`CAM_<step>_<target>`, its field of view `pipFieldOfView`). |

A word a sheet once wrote (`take`, `teleport`, `display`, `indicate`, `note`) is refused with the word it is now, and
`ptk.ManifestActions.migrate` converts a sheet once. A row that cannot be built as written says so on its row.

## What every builder shares

- **Holdable first.** Before any row is built, every row's tool and every take or hold row's targets are made
  holdable, so a take borrows all it moves. A target is selectable only while its step runs.
- **Cues** (a highlight, an arrow) at what the user acts on show while they can act on it: once what it needs is in
  hand, until it is done. So a step's keys are pointed out first, then its locks; nothing glows in the hand.
  `cueWhen` (`Ready`; `Step`: the whole step) sets it for the task, a row or an object, and each cue eases in and out
  over `cueEase` (0.2 s).
- **Placed spots** (viewpoints, arrows, pictures' cameras, tools' working spots) are found with the scene as it stands
  at their step, every take before it held at its end, and viewpoints first, so each arrow and picture is placed from
  where the user then stands. A spot a person moves is kept by every build; **Place Again** has the next one search
  anew. Where no spot does its job, the row says so.
- **Windows.** Each placard page comes up clear of the scene from where its step stands the user. The placard, the
  picture and the debug panel move when dragged (`movable`) and fold to their heading (`collapsible`).
- **The rig.** Where the scene has no rig of its own (nothing with a `Traveler`), `TaskKit.MakeRig` makes the user one
  on the main camera: a hand in view and the project's input (a pointer's clicks, a right-button drag that turns the
  eyes), starting on the first step's viewpoint. `TaskSettings.rig` is `Desktop` (the default) or `None`.
- **Debug tools** (`debugTools`, on by default; a release build leaves them out): a panel F1 hides and shows, with
  the step, Skip, Back, Restart and the autopilot, in the editor and a headset alike. A `DebugCommand` adds a scene's
  own.
- **Settings.** A task's choices are its `TaskSettings`, kept by its manifest and shown in the window's Settings: the
  rig and debug tools on cards of their own, the rest grouped (Placement, Look, Trigger, Effect, Picture, Pace,
  Names), and each behavior's own for every row, a row or one object. The defaults assume no one task.

## Whose fix it is

A build sets a task up from what the sheet and the delivery say, and guesses at nothing they do not. So what is off
in a built task is the **system's** (wrong for any task: the fix is in the package, with a test), a **build
setting's** (this task needs saying something the build cannot know: kept by every build, listed as *adjusted* and
put back by Revert), or the **content's** (the sheet's rows or the DCC scene: [out of the manifest's
scope](../tools/manifest.md#how-it-behaves)).

| What is off | Before a build | After a build |
|:---|:---|:---|
| A tool works across its part, or with its middle on it | Its rig in the DCC: its pivot at its tip, its axes the part's | Its `Holdable`'s Tip Position and Tip Rotation (every part it works on), or the `Work <tool>` object under one part |
| A part in hand reads badly | Its rig: held by its middle, its tip pointing away | Its `Holdable`'s Held Position and Held Rotation |
| A placed part stands off its place | Its fit, or its rig (its pivot and axes as its place's) | Its `Holdable` fields, or its `Work <part>` object |
| Where the user stands or starts | The row's `where`: a viewpoint in the delivery (on the first step's `travel` row for the start) | Its viewpoint (`VIEW_…`), moved and turned |
| What a picture shows, and from where | The row's `where`: a camera in the delivery | Its camera, or its card (`PIP_<step>`), by **Edit in Scene** on the picture's row |
| Where an arrow stands | The row's `where`: an arrow, or an empty object, in the delivery | `Indicator <step>` under the part, moved |
| When a cue shows, how a take is set off, how it plays | The row's settings, or the task's (`cueWhen`, `useTrigger`, `placedStays`, `speed`, `playFrom`, `playUntil`) | Its component in the Manifest window |

## How the parts combine

The kit composes; the building blocks are features, each its own assemblies, none naming another. A builder wires them
in the scene through UnityEvents (a target's `onSelected` calling the take its step switches on, a clip player's
`onFinished` signaling the steps), so the wiring is scene data a person sees in the inspector. The action that wires
lives in the receiving feature and takes the sender's event as Unity's own type (`StepsActions.SignalOn`).

| Block | Feature |
|:---|:---|
| What a user selects (`Target`) and holds (`Holdable`, `Hand`); takes played on demand (`ClipPlayer`) | `Interaction`, with its input doors: the uGUI door for a mouse or a touch, the XRI door for a headset's controllers |
| Steps in sequence (`Sequence`, `Step`), each completing on the signals it awaits | `Steps` |
| Highlights and fades (`Highlight`, `FadeTo`) | `RenderEffects` |
| Arrows (`Indicator`), with an arrow at the view's edge while the target is out of view | `Indicators` |
| Where a viewpoint, a camera or an arrow goes (`Placer`), and a person's move kept | `Placement`: pythontk's `SpotPlacement`, ported and held to its golden cases |
| Viewpoints (`TravelTo`) and the user's rig (`Traveler`) | `Viewpoints` |
| The placard (`Placard`, a page per step), its lists and the picture-in-picture (`PipView`) | `Panels` |
| Narration (`SoundCue`) | `AnimationAudio` |

## A sheet of sentences

An older sheet writes each action as a sentence. Beside pythontk's phrases, the kit's templates read these, each with
the builder it names; `sheet.convert` rewrites such a sheet in cells.

| Group | Phrases |
|:---|:---|
| Guidance | `<object> turns on` (turn_on) · `<object> turns amber` / `goes off` / `switches to green` (set) · `Highlighted <object> appears in place` (show) · `Arrow points at <object>` / `Arrows point at <objects>` (arrow) |
| Hand | `Selecting <object> places it in hand` (take) · `Return <object> to the table` (return) · `<object> returns to hand` (hold) |
| Animation | `Selecting <target> triggers <Name> Animation`, optionally `with <tool> in hand` (use) · `Trigger <Name> Animation` (play) · `Moving <held> close to <slot> triggers <Name> Animation` (place) · `Pressing and holding <target> plays <Name> Animation` (use, held to play) |
| Flow | `Auto Advance` (advance) · `Selecting '<Label>' triggers step advancement` (pause) · `... triggers step <ID>` (goto) · `... ends the task` (exit) · `Selecting <object> triggers step advancement` (select) |
| Movement | `User is teleported facing <object>` (teleport), `... to the front of <object>, facing <object>` (or `back`, `left`, `right`, `the other side of`), `... to <viewpoint>` · `The destination marker fades in` / `fades away` (marker) |
| Placard | `'YES' and 'NO' buttons appear on the placard` (buttons) · `A checklist appears on the placard: '<item>', '<item>'` (checklist) · `Checklist item '<item>' gets a check mark` (check) · `A number pad appears on the placard` (number_pad) · `Entering '<value>' triggers step <ID>` (answer) · `PiP screen shows <view>` / `fades away` (display) |
| Quiz | A step with an option written `* <option>` is a question, the starred option the right one (option) |

## The sample task

The package's **Tasks sample** (`Samples~/Tasks`) is a small cabinet task at life size: a sheet in the Interactive
format, held to the strict check with no errors or warnings, the delivery its steps play and the plan read from them.
No DCC makes it: its recipe (`m3trik/scripts/unity_samples/tasks.py`) writes the delivery with pythontk's `FbxWriter`
and the plan with the sheet reader. The kit's Edit Mode tests (`TaskSampleTests`) build its scene through the demo's
recipe and play it through as a user would, so the scene you play is the one the tests passed.

- **In a project with unitytk**: `Window > Package Manager > unitytk > Samples > Tasks > Import`, then
  `Tools > unitytk > Samples > Task Demo`, then Play.
- **With no project yet**: `python -m pythontk ops apply unity_project.build key=play tests=false` makes `Unitytk-play`
  beside the owned test project, every sample imported; open it from Unity Hub. It is yours: no test or agent runs an
  editor on it.

## From code

```csharp
// unity.csharp.exec, in the editor the tooling keeps: a plan built with no manifest
var plan = M3trik.Unitytk.Manifests.SheetPlan.Load("Assets/Tasks/cabinet.plan.json", out string why);
var scene = new M3trik.Unitytk.Manifests.ManifestScene(GameObject.Find("delivery"));
M3trik.Unitytk.Manifests.ManifestsActions.Build(plan, scene);
M3trik.Unitytk.Kits.Tasks.TaskKit.AddDebugTools(plan);
```

## Links

- [Manifest](../tools/manifest.md): the window that builds a task.
- [Build sheets](https://github.com/m3trik/pythontk/blob/main/docs/reference/formats/build_sheets.md): the format and its words.
- [A kit](../design/kit.md): adding a task behavior, `[TaskBehavior("<name>")] class X : IManifestBehavior`, with
  its traits on the attribute.
