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
https://github.com/geniro-art/vrcq-for-unity.git?path=/Packages/dev.vrcq.unity#v0.0.5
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

Choose the keys in **Geniro → VRCQ → Runtime ShapeKey** and rebuild. **Local** is visible only to you, **Global** to everyone.

<img src="docs/images/shapekey-en.png" alt="Runtime ShapeKey window" width="480">

## Runtime Pose

Open **Geniro → VRCQ → Runtime Pose**, select a Humanoid avatar and enable **Runtime Pose • Local only**. It is off by default. Save the scene and rebuild for Windows. The option uses the existing package dependencies.

Enable OSC in VRChat, wear the avatar and open **Avatar → Pose → Send to VRChat → Body and fingers (local)** in a compatible VRCQ. While sending, the pose temporarily takes over body and finger tracking on your PC. Select **Stop sending** to release it.
