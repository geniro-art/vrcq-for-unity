# VRCQ for Unity

[導入ガイド / Installation](https://geniro-art.github.io/vrcq-for-unity/) · [GitHub](https://github.com/geniro-art/vrcq-for-unity) · [MIT](LICENSE.txt)

Windows 向けビルドで、処理後の Expression メニューとプレハブの設定がアバターに組み込まれます。アップロード後は別の PC でも、VRChat の OSC を有効にしてそのアバターを着ると、対応版の VRCQ が OSCQuery からマニフェストを読み取ります。Build & Test の場合はテスト用のアバターを着てください。

ビルドには Avatars SDK 3.10.5 以上と [NDMF](https://vpm.nadena.dev/vpm.json) 1.15.3 以上が必要です。Modular Avatar は任意です。

メニューのアイコンは静的 SVG を優先し、通常のテクスチャは PNG として取り込みます。独自の SVG を使う場合は、たとえば `Fear.png` の隣に `Fear.vrcq.svg` を置いてから再ビルドします。重複画像は共有し、容量が足りない場合だけ画像を軽量化または一部省略します。

シェイプキーも操作する場合は、Unity の **Geniro → VRCQ** を開き、**Runtime ShapeKey** で Local または Global を選択し、再ビルドします。初期状態は両方オフです。選択はシーンに保存され、FX と Expression Parameters は NDMF がビルド用コピーに生成します。

**Geniro → VRCQ** で Humanoid アバターを選び、**Runtime Pose** の **見える相手** を **Local**（自分だけ）か **Global**（全員）にします。動かす範囲も部位ごとに選べます。Global では **同期サイズ** も選べます。初期状態はオフです。シーンを保存し、Windows 向けに再ビルドしてください。追加のパッケージは不要です。

Windows builds embed the processed Expressions Menu and prefab controls in the avatar. After upload, enable OSC and equip the avatar on any Windows PC with a compatible VRCQ. For Build & Test, select the test avatar.

Menu icons use static SVG when available and PNG otherwise. To specify a custom SVG, place `Fear.vrcq.svg` beside an icon such as `Fear.png` and rebuild. The exporter shares identical images and reduces or omits artwork only when space runs out.

Builds require Avatars SDK 3.10.5+ and NDMF 1.15.3+. Modular Avatar is optional. Runtime ShapeKey selections are saved in the scene. NDMF generates the FX controller and Expression Parameters on the build copy.

Open **Geniro → VRCQ**, select a Humanoid avatar, choose the parts to move under **Runtime Pose** and set **Visible to** to **Local** (only you) or **Global** (everyone, with a **Synced size** of your choice). It is off by default. Save the scene and rebuild for Windows. The option uses the existing package dependencies.

VRCQ for Unity は VRChat Inc. とは無関係の非公式ツールです。This unofficial tool is independent of VRChat Inc.
