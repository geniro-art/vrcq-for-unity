# Build details

**English** | [日本語](Build.ja.md)

## Build processing

Runtime ShapeKey selections are saved on the avatar in your scene. NDMF reads them from the build copy in its Resolving phase, then checks the paths and animations left by Modular Avatar in Transforming. NDMF manages the generated FX controller and Expression Parameters. Your original assets are never changed.

At the end of SDK preprocessing, the package reads the menu and parameter types and embeds a manifest in the avatar. Keep **Apply on Build** enabled in NDMF. The PC you use VRCQ on does not need Unity or NDMF.

Global keys either have a synced Float each (8 bits) or take turns, like Runtime Pose. Taking turns syncs only the Ints and Bools whose names start with `VRCQ_SK_Sync/` and moves on every 0.25 seconds.

## Runtime Object

Like Object Toggle in Modular Avatar, an FX layer animates the active state of each object. Every object adds an unsaved Bool whose name starts with `VRCQ_OB_L_` or `VRCQ_OB_G_`. The Local layer runs only for the wearer. Humanoid bones and their parents, `EditorOnly` objects and branches without components are not listed. Objects that an animation switches, or that share a name with a sibling, are protected. The build leaves out objects that are gone, or that another tool now animates, with a warning.

## Runtime Pose

The optional receiver uses an editor-only setting on the avatar root. NDMF reads and removes this setting from the build copy. With the option enabled, it preserves the existing Action controller layers and adds a local pose layer to a private controller. A Humanoid Animator and a standard Animator Controller in Action are required. Test any other actions that override tracking with **Build & Test**.

The receiver adds up to 99 floats, two bools and an int under `VRCQ/Pose/`, only for the parts you chose. Parts left out keep their tracking, and stand still in the pose layer. Fingers alone go to the Gesture layer, so everything else keeps its usual motion. A few extra `VRCQ_C1_` parameters carry the reference joint positions, arm axes and balance measurements. All these parameters are unsaved, count towards the 8,192 slot limit and cost zero network bits. The reference data is readable through OSCQuery and contains no mesh or textures.

With **Global**, the wearer's Animator also copies the pose into a few synced integers, a new step every 0.25 seconds, together with the step number in bools. The Animator of every other player copies them back and shows the pose once all steps have arrived. With one bend per finger, joints and spreads are rebuilt from 12 values, so the whole body has 71 synced values. With each joint it has 99. The panel lists up to six sizes, from 15 to 194 bits for the whole body with one bend per finger. **Automatic** picks the largest size that fits during the build, after Modular Avatar and with room for the Global choices of Runtime Object. If Runtime ShapeKey is automatic too, they share the space so that the slower of the two is as fast as possible. It cannot count what other tools add later. The build stops with a message if the avatar exceeds 256 bits.

VRChat puts its own hand pose on other players after their Animator has run, so finger muscles alone would not show. With **Global** and fingers, the build therefore adds a hidden object and a VRC Rotation Constraint for each finger joint, up to 30 of each, and a layer in FX. The constraints are on only while another player sees the pose. They count towards the constraint limit of the performance rank.

When Local and Global have different parts, the build adds separate layers for the wearer and for other players. The wearer sees the parts of both, and others see only those of Global. A side with only fingers uses Gesture, any other uses Action.

With **Local**, the layer starts only for the local player. It releases tracking when sending stops or after about 2.5 seconds without a heartbeat. Disable the option and rebuild to remove the receiver.

## Menu icons

The icon of each item in the final menu is embedded in the avatar. If the source asset is a static SVG, its shapes are used. Other textures become 64×64 PNG images.

To use a different SVG in VRCQ, place `<asset name>.vrcq.svg` next to the icon asset. For example, `Fear.png` uses `Fear.vrcq.svg`. Use paths and basic shapes only. SVGs with external images, scripts, style sheets or animation are not supported. If the SVG cannot be read, the original texture is used.

Identical images are stored once. Images are reduced step by step when the manifest does not fit in 256 parameter slots. If it still does not fit, the images return to full quality and use the free slots of the avatar (up to 8,192). VRCQ 0.0.10 and earlier cannot read such a menu. Some images are left out only when the free slots run out; every menu item is kept. Images can be read through OSCQuery, so use artwork you are free to make public. Rebuild for Windows to apply changes.

## For gimmick creators: VRCQ Manifest

You only need this to distribute a prefab with its own OSC controls. See the [VRCQ manifest format](https://github.com/geniro-art/VRCQ/blob/main/docs/Manifest.md) (Japanese).

### Ship controls that work without this package

Your users do not need VRCQ for Unity if your product adds the manifest to the avatar itself. Only you need this package.

1. Write `Lantern.vrcq.json` next to `Lantern.prefab`.
2. Right-click the JSON in the Project window and choose **VRCQ → Create embeddable parameters**. This saves `Lantern.vrcq.asset`, a VRChat Expression Parameters asset. All its parameters are local, so they use no synced bits.
3. In your build or install script, append them to the avatar's Expression Parameters. Do not rename them.

```csharp
var profile = AssetDatabase.LoadAssetAtPath<VRCExpressionParameters>("Assets/Lantern/Lantern.vrcq.asset");
avatar.expressionParameters.parameters =
    avatar.expressionParameters.parameters.Concat(profile.parameters).ToArray();
```

Run this on the build copy and your own copy of the parameters asset, not on the user's original. Several products can be embedded in one avatar, and they also work alongside VRCQ for Unity.

After you edit the JSON, the asset is updated automatically while this package is installed. Your users need VRCQ 0.0.8 or later.
