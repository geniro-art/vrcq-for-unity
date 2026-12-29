<div align="center">

# VRCQ for Unity

**The Unity package that connects your avatar's Expression Menu to [VRCQ](https://github.com/geniro-art/VRCQ).**

Unofficial tool. Not affiliated with or endorsed by VRChat Inc.

**English** | [日本語](README.ja.md)

</div>

## Install

**[Add to VCC / ALCOM](https://geniro-art.github.io/vrcq-for-unity/)** (Unity 2022.3 / Avatars SDK 3.10.5+ / NDMF 1.15.3+)

Register the repository and add **VRCQ for Unity** to your avatar project. If NDMF is not found, also register the [nadena.dev repository](https://vpm.nadena.dev/vpm.json). Then build for Windows as usual.

<details>
<summary>Add from the Unity Package Manager</summary>

Install [Git](https://git-scm.com/), the Avatars SDK and NDMF first. Choose **+ → Add package from git URL…** and enter the URL below. To update, change the version at the end and add it again.

```text
https://github.com/geniro-art/vrcq-for-unity.git?path=/Packages/dev.vrcq.unity#v0.0.6
```

</details>

## What it does

Use the Expression Menu of the avatar you built directly from VRCQ.

- The menu tree and its icons are embedded in the avatar at build time.
- No components to add and nothing to set up.
- After upload, it also works from VRCQ on any other PC.

See [Build details](docs/Build.md) for custom icons and build processing.

## Extra: Runtime ShapeKey

Control shape keys that are not in the menu from VRCQ. Off by default.

Open **Geniro → VRCQ**, choose the keys under **Runtime ShapeKey** and rebuild. **Local** is visible only to you, **Global** to everyone.

<img src="docs/images/shapekey-en.png" alt="Runtime ShapeKey window" width="480">

## Runtime Pose

Open **Geniro → VRCQ**, select a Humanoid avatar and set **Visible to** under **Runtime Pose** to **Local** (only you) or **Global** (everyone). It is off by default. Then choose what VRCQ moves: the body, head, arms, legs, toes and fingers. Global needs 15 to 194 synced bits for the whole body. Fewer parts update faster. Choose the **Synced size** to balance update speed against your other gimmicks. Save the scene and rebuild for Windows. The option uses the existing package dependencies.

Enable OSC in VRChat, wear the avatar and turn on **Show in VRChat** under **Avatar → Pose** in VRCQ 0.0.17 or later. While sending, the pose temporarily takes over body and finger tracking. Turn it off to release them.

Other players may not see the fingers move. In our test, VRChat showed them its default hand whatever the avatar sent.
