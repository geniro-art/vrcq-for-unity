# Build details

**English** | [日本語](Build.ja.md)

## Build processing

Runtime ShapeKey selections are saved on the avatar in your scene. NDMF reads them from the build copy in its Resolving phase, then checks the paths and animations left by Modular Avatar in Transforming. NDMF manages the generated FX controller and Expression Parameters. Your original assets are never changed.

At the end of SDK preprocessing, the package reads the menu and parameter types and embeds a manifest in the avatar. Keep **Apply on Build** enabled in NDMF. The PC you use VRCQ on does not need Unity or NDMF.

## Menu icons

The icon of each item in the final menu is embedded in the avatar. If the source asset is a static SVG, its shapes are used. Other textures become 64×64 PNG images.

To use a different SVG in VRCQ, place `<asset name>.vrcq.svg` next to the icon asset. For example, `Fear.png` uses `Fear.vrcq.svg`. Use paths and basic shapes only. SVGs with external images, scripts, style sheets or animation are not supported. If the SVG cannot be read, the original texture is used.

Identical images are stored once. Images are reduced step by step only when the manifest does not fit in the free parameter slots (up to 256). If it still does not fit, every menu item is kept and some images are left out. Images can be read through OSCQuery, so use artwork you are free to make public. Rebuild for Windows to apply changes.

## For gimmick creators: VRCQ Manifest

You only need this to distribute a prefab with its own OSC controls. See the [VRCQ manifest format](https://github.com/geniro-art/VRCQ/blob/main/docs/Manifest.md) (Japanese).
