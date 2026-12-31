<div align="center">

<a href="https://vrcq.dev/en/#unity-install"><img src="docs/images/cover-en.jpg" width="960" alt="VRCQ for Unity"></a>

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
https://github.com/geniro-art/vrcq-for-unity.git?path=/Packages/dev.vrcq.unity#v0.0.8
```

</details>

## What it does

Use the Expression Menu of the avatar you built directly from VRCQ.

- The menu tree and its icons are embedded in the avatar at build time.
- No components to add and nothing to set up.
- After upload, it also works from VRCQ on any other PC.

See [Build details](docs/Build.md) for custom icons and build processing.

## Turn features on

Open **Geniro → VRCQ**. The **Overview** tab turns **Local** (only you) and **Global** (everyone) on and off for each feature, or for all of them at once. The next build applies it. Click a feature to choose what it covers.

<img src="docs/images/overview-en.png" alt="Overview" width="480">

## Extra: Runtime ShapeKey

Control shape keys that are not in the menu from VRCQ. Off by default.

Open **Geniro → VRCQ**, choose the keys on the **Runtime ShapeKey** tab and rebuild. **Local** is visible only to you, **Global** to everyone. A key in both lists has two separate values: you see Local, others see Global.

**Synced size** sets how many bits the Global keys use and how soon others see a change. For 40 keys, 14 bits take about 10 seconds and 51 bits about 2 seconds. **Automatic** uses what is free.

<img src="docs/images/shapekey-en.png" alt="Runtime ShapeKey window" width="480">

## Runtime Object

Turn clothes, props and other objects on and off from VRCQ. Off by default.

Choose the objects on the **Runtime Object** tab of **Geniro → VRCQ** and rebuild. **Local** is visible only to you, **Global** to everyone, for 1 synced bit per object. Each object starts as it is in the scene. VRCQ 0.0.19 and later lists them as switches under **Avatar → Object**, following the avatar's hierarchy. Earlier versions list them under **Expression**. Turning off a parent also hides its children. Objects that an existing animation switches cannot be chosen.

<img src="docs/images/object-en.png" alt="Runtime Object window" width="480">

On the **Expression Menu** tab you can leave folders or single controls out of VRCQ. Everything is included at first. The menu in VRChat does not change.

## Runtime Pose

Open **Geniro → VRCQ**, select a Humanoid avatar and tick **Local** (only you) or **Global** (everyone) on the **Runtime Pose** tab. Both are off by default. Then select the parts that VRCQ moves, separately for Local and Global. Select **Both** arms, hands, legs or toes together, or the left and right one by one. Below the hand, choose **All** or only some of the joints **1** to **3**, from the base, for each finger. Under Global, **All** shares one bend per finger and the joints are shared on their own. The **All** at the top selects every finger. Hands selected one by one can differ. You see the Global parts too. Global needs 15 to 194 synced bits for the whole body. Fewer parts update faster. Choose the **Synced size** under **Global** to balance update speed against your other gimmicks. **Automatic** uses the bits that everything else leaves free. Save the scene and rebuild for Windows. The option uses the existing package dependencies.

<img src="docs/images/pose-en.png" alt="Runtime Pose settings" width="480">

Enable OSC in VRChat, wear the avatar and turn on **Show in VRChat** under **Avatar → Pose** in VRCQ 0.0.17 or later. While sending, the pose temporarily takes over body and finger tracking. Turn it off to release them.

With Global, others see the fingers move too. For avatars built with 0.0.6, rebuild with 0.0.7 or later.
