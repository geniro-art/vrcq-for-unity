# VRCQ for Unity

VRChat アバターの Expression Menu を [VRCQ](https://github.com/geniro-art/VRCQ) から操作するための Unity パッケージです。

アバタープロジェクトに一度追加するだけで、Windows 向けビルドでアバターにメニューが組み込まれます。アップロード後は別の PC でも、VRChat の OSC を有効にしてそのアバターを着ると、対応版の VRCQ がマニフェストを読み取ります。コンポーネントの追加や設定は不要です。

シェイプキーも操作する場合は、Unity の **Geniro → VRCQ → Runtime ShapeKey** で Local または Global を選択し、再ビルドします。初期状態は両方オフです。

## 追加方法

ビルドには Avatars SDK 3.10.5 以上と NDMF 1.15.3 以上が必要です。Modular Avatar（MA）は任意です。

- **VCC・ALCOM** — NDMF が見つからない場合は [nadena.dev のリポジトリ](https://vpm.nadena.dev/vpm.json) を登録します。[VRCQ のリポジトリを登録](https://geniro-art.github.io/vrcq-for-unity/)し、プロジェクトに **VRCQ for Unity** を追加します。
- **Unity** — Avatars SDK と NDMF を導入してから、Package Manager の **＋ → Add package from git URL…** に次の URL を入力します。

  ```text
  https://github.com/geniro-art/vrcq-for-unity.git?path=/Packages/dev.vrcq.unity
  ```

## ビルド時の処理

Runtime ShapeKey の選択はシーンのアバターに保存します。NDMF の Resolving でビルド用コピーから選択を読み取り、Transforming で MA による加工後のパスとアニメーションを確認します。生成した FX と Expression Parameters は NDMF が管理し、元のアセットは書き換えません。

SDK の前処理の最後にメニューとパラメーターの型を読み取り、アバターにマニフェストを組み込みます。NDMF の「Apply on Build」は有効にしてください。操作する PC に Unity や NDMF は不要です。

## メニューのアイコン

最終メニューの各項目に設定したアイコンもアバターに組み込みます。元のアセットが静的 SVG なら、その図形を優先します。通常のテクスチャからは 64×64 の PNG を生成します。

VRCQ 用に別の SVG を指定する場合は、アイコンのアセットと同じ場所に `アセット名.vrcq.svg` を置きます。たとえば `Fear.png` には `Fear.vrcq.svg` を使います。パスや基本図形を使ってください。外部画像、スクリプト、スタイルシートやアニメーションを含む SVG は使えません。読み取れない場合は元のテクスチャを使います。

同じ画像は 1 枚にまとめます。マニフェストが空き枠（最大 256 枠）に収まらないときだけ、画像を段階的に軽量化します。それでも収まらない場合はすべてのメニュー項目を残し、一部の画像を省きます。画像も OSCQuery から読み取れるため、公開できる素材を使用してください。変更の反映には Windows 向けの再ビルドが必要です。

使い方や動作環境は [VRCQ 本体](https://github.com/geniro-art/VRCQ) をご覧ください。

ライセンス: [MIT](LICENSE)

VRChat Inc. とは無関係の非公式ツールです。
