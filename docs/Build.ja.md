# ビルドの仕様

[English](Build.md) | **日本語**

## ビルド時の処理

Runtime ShapeKey の選択はシーンのアバターに保存します。NDMF の Resolving でビルド用コピーから選択を読み取り、Transforming で MA による加工後のパスとアニメーションを確認します。生成した FX と Expression Parameters は NDMF が管理し、元のアセットは書き換えません。

SDK の前処理の最後にメニューとパラメーターの型を読み取り、アバターにマニフェストを組み込みます。NDMF の「Apply on Build」は有効にしてください。操作する PC に Unity や NDMF は不要です。

## Runtime Pose

アバターのルートに保存した設定を NDMF がビルド用コピーから読み取り、設定用のコンポーネントを外します。有効な場合は、既存の Action のレイヤーを引き継いだ専用コントローラーに、ポーズ用のレイヤーを追加します。Humanoid の Animator と、Action に通常の Animator Controller が必要です。ほかにもトラッキングを切り替える動作があれば、**Build & Test** で併用時の動作を確認してください。

`VRCQ/Pose/` 以下に、選んだ部位の分だけ Float を最大 99 個と、Bool 2 個、Int 1 個を追加します。選ばなかった部位はトラッキングを保ち、ポーズ用のレイヤーでは立った姿勢になります。指だけの場合は Gesture に追加するため、ほかの部位は普段の動きのままです。`VRCQ_C1_` で始まる数個のパラメーターに基準姿勢の関節位置、腕の回転軸、重心の補正値を記録します。すべて保存しないローカル設定で、パラメーター数の上限 8,192 個に含まれます。同期コストは 0 ビットです。計測値は OSCQuery から読み取れます。メッシュやテクスチャは含みません。

**Global** では、着用者の Animator がポーズを少数の同期用 Int に 0.25 秒ごとに分けて書き込み、何番目かを Bool で添えます。ほかのプレイヤーの Animator がそれを元の値に戻し、全体がそろってからポーズを表示します。指を 1 本ずつまとめて曲げる設定では、関節と開きを 12 個の値から復元するため、全身で同期する値は 71 個です。関節ごとの設定では 99 個です。サイズは最大 6 段階で、まとめて曲げる全身の場合は 15〜194 ビットです。アバター全体で 256 ビットを超える場合は、メッセージを表示してビルドを止めます。

VRChat は、ほかのプレイヤーの Animator が動いた後に標準の手の形を重ねます。指のマッスルを動かすだけでは見えません。そこで **Global** で指を動かす場合は、指の関節ごとに非表示のオブジェクトと VRC Rotation Constraint を追加し（それぞれ最大 30 個）、FX にもレイヤーを 1 つ追加します。Constraint が動くのは、ほかの人の画面にポーズが出ている間だけです。パフォーマンスランクの Constraint 数には含まれます。

**Local** のポーズは自分の画面でだけ有効です。送信を停止するか、通信が約 2.5 秒途切れるとトラッキングに戻ります。オプションをオフにして再ビルドすると受信設定を外せます。

## メニューのアイコン

最終メニューの各項目に設定したアイコンもアバターに組み込みます。元のアセットが静的 SVG なら、その図形を優先します。通常のテクスチャからは 64×64 の PNG を生成します。

VRCQ 用に別の SVG を指定する場合は、アイコンのアセットと同じ場所に `アセット名.vrcq.svg` を置きます。たとえば `Fear.png` には `Fear.vrcq.svg` を使います。パスや基本図形を使ってください。外部画像、スクリプト、スタイルシートやアニメーションを含む SVG は使えません。読み取れない場合は元のテクスチャを使います。

同じ画像は 1 枚にまとめます。マニフェストが 256 枠に収まらないときは、画像を段階的に軽量化します。それでも収まらない場合は元の画質に戻し、アバターの空き枠（最大 8,192 枠）を使います。このメニューは VRCQ 0.0.10 以前では読めません。空き枠も足りないときだけ一部の画像を省き、メニュー項目はすべて残します。画像も OSCQuery から読み取れるため、公開できる素材を使用してください。変更の反映には Windows 向けの再ビルドが必要です。

## ギミック制作者向け: VRCQ Manifest

Prefab に専用の OSC 操作を付けて配布する場合だけ使います。書き方は [VRCQ のマニフェスト仕様](https://github.com/geniro-art/VRCQ/blob/main/docs/Manifest.md) をご覧ください。

### 利用者が VRCQ for Unity を入れなくても使えるようにする

製品側で設定をアバターに組み込めば、利用者に VRCQ for Unity は不要です。このパッケージは制作者だけが使います。

1. `Lantern.prefab` の隣に `Lantern.vrcq.json` を書きます。
2. Project ウィンドウで JSON を右クリックし、**VRCQ → Create embeddable parameters** を選びます。VRChat の Expression Parameters アセット `Lantern.vrcq.asset` ができます。すべて非同期のため、同期ビットは消費しません。
3. 製品のビルド処理や導入処理で、アバターの Expression Parameters に追加します。名前は変えないでください。

```csharp
var profile = AssetDatabase.LoadAssetAtPath<VRCExpressionParameters>("Assets/Lantern/Lantern.vrcq.asset");
avatar.expressionParameters.parameters =
    avatar.expressionParameters.parameters.Concat(profile.parameters).ToArray();
```

利用者の元アセットではなく、ビルド用コピーと複製したパラメーターアセットに対して実行してください。1 体のアバターに複数の製品を組み込めます。VRCQ for Unity とも併用できます。

このパッケージが入っていれば、JSON を編集するとアセットも自動で更新されます。利用者には VRCQ 0.0.8 以降が必要です。
