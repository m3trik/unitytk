# Articulated rigs

A prop delivered with an `articulation` record (a desk lamp, a magnifier arm:
rigid parts on hinge, swivel, ball and slide joints) imports ready to pose
and grab, in Unity's own terms:

- **`ArticulatedJoint`**, on each part: its parent joint (a reference), its
  rest pose in that joint's frame, its **anchor** -- the point and axes it
  turns about and slides along, in the rest frame (the part's own pivot by
  default) -- its ordered channels (`Rotate X/Y/Z`, `Slide X/Y/Z`) with their
  limits and weights, and the values themselves (`rx` ... `tz`: degrees, and
  for a slide the rig's units), plain fields the Animation window keys.
  `changed` fires as a value moves.
- **`ArticulatedRig`**, on the rig's root: its joints, parents first, and the
  parts a hand grabs, by reference. Every frame it poses each part from the
  **joint chain** -- its parent joint's pose, then its rest, anchor and
  channels -- never from its scene parent, so a flat model (every part a
  child of the root) chains as a nested one does. Each root joint's chain
  poses and grabs in its own **space**, the node its part hangs under
  (`SpaceOf`): roots under different nodes need no node they share, and one
  node may hold several rigs.

The values are Unity's: a turn reads as Unity's rotate tool gives it about
that axis, and an imported rig's values are the record's with `ry`, `rz` and `tx`
negated -- Unity's FBX import mirrors X, and so does every rest and anchor
the importer fills. Lengths are in **the rig's units**: each space's own,
meters for an unscaled space. The record states meters as the file holds each
joint's parent frame, and Unity's FBX import lands them so, with a space's own
scale above the rig -- under a root that carries a scale of 100, `tx = 0.5`
slides 50 m in the world. Nothing is measured.

**Animation and posing.** An imported rig follows its animation
(`followAnimation`): the delivery's clips move the parts, and each frame the
rig reads the values off them, so the values and their events track the
clip. A rig made in Unity poses its parts from its values, so a clip keying
the values plays it. Either way a pose -- a grab, `ApplyState`, a value a
script sets over a playing clip -- holds, written after the Animator every
frame, until `ReturnToAnimation()` (or, with `resumeOnAnimatorChange`, until
the Animator's state or time moves after a release).

**Grab API** (input-agnostic, world space):

```csharp
var rig = model.GetComponentInChildren<ArticulatedRig>();
rig.BeginGrab(hitTransform, hitPoint, handRotation); // or BeginGrab(hitTransform, hitPoint)
rig.UpdateGrab(newPoint, newHandRotation);           // each frame while held
rig.EndGrab();                                       // the released pose holds...
rig.ReturnToAnimation();                             // ...until the animation takes over again
```

A grab starts from the pose on screen, solves only the channels between the
root and the held link, never leaves a limit, and holds its pose over the
animation. `grabRotation` picks how a link on a **ball** joint turns: `Hand`
follows the hand's rotation (XR), `Keep` holds the rotation it was taken with
(a mouse), `Free` leaves it to the solver; hinges and slides follow the held
point. `GetState` / `ReadState` / `ApplyState` read and write every value at
once (slot order: joint by joint, each in its channel order).

**In the editor.** A joint's inspector draws Scene handles for its anchor (a
position and a rotation handle) and its limits (an arc from min to max for
each turn, a span for each slide, each with its value); while a rig's or a
joint's inspector is open every camera draws the parts its values move off
their rest as they are posed, a skin they carry with them. The parts
themselves stay where the scene holds them, and so do their handles, outline
and gizmo: nothing of the pose is saved, copied, undone or built, and the
values stay. A click in the Scene view finds a part where it is drawn, or,
where nothing is drawn, where the scene holds it; a selection dragged as a
rectangle finds it where the scene holds it. Two things
that follow a posed part are drawn where the scene holds them until Play: a
world-space Canvas on it, and an object a constraint ties to it (Unity moves
both between frames). A part the person moves (the Move tool, an undo) is drawn where
they put it until a value above it moves again, and *Capture Rest From Transform* (a button on the joint's inspector, and the
menu) makes where it stands its rest, so play poses it there. A rig that
follows its animation is left to the Animation window and Timeline.
**Tools ▸ unitytk ▸
Articulated Rig** makes one in Unity: *Create Rig* on the root, *Add Hinge /
Slide / Ball Joint* on the selected parts (each hanging from the joint above
it, turning about its own pivot), *Set Limits From Pose* (each value away
from rest becomes its side's limit; it asks first where it narrows one),
*Widen Limits To Pose*, *Capture Rest From Transform* and *Make XR Grabbable*,
each the action of the same name on `ArticulatedRigActions` (`AddJoint` for the
three joints, `SetLimitsFromPose(widen: true)` for the widening, `CaptureRest` for
the capture), which a script calls too.

- **Mouse**: add `ArticulatedRigPointerGrab` anywhere (the camera, say): press
  on a part, drag in the camera-facing plane through the grab point, scroll to
  push / pull along the view ray. It reads the Input System's mouse where that
  is the active input handler, else the legacy Input Manager. A touch or a
  custom pointer registers its own (`ArticulatedRigPointerGrab.UsePointer`, an
  `IPointerInput`).
- **XR**: with the XR Interaction Toolkit 3.3.1 or later installed, *Make XR Grabbable*
  (`ArticulatedRigActions.MakeXRGrabbable`) puts an `ArticulatedRigXRSetup` on
  the rig's root: every grab part becomes an `ArticulatedRigXRGrab` (an
  `XRBaseInteractable`, not a grab interactable: the part never moves
  itself) that hands select / update / exit to the rig at the interactor's
  attach pose. A project without XRI carries none of it, and the action says
  so.

**Try it** on the [ArticulatedRig sample](samples.md#samples): a desk lamp whose
take plays and whose every part the mouse grabs.

**Physics.** Unity's `ArticulationBody` simulates jointed bodies under
forces; a rig posed by a hand and its clips is not one.

## Links

- [The package's README](../README.md): what it is, and every page of its manual.
