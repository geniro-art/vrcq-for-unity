<div align="center">

<a href="https://vrcq.dev/#unity-install"><img src="docs/images/cover-ja.jpg" width="960" alt="VRCQ for Unity"></a>

# VRCQ for Unity

**アバターの Expression Menu を [VRCQ](https://github.com/geniro-art/VRCQ/blob/main/locales/jpn/README.md) につなぐ Unity パッケージ**

VRChat Inc. とは無関係な非公式ツールです。

[English](README.md) | **日本語**

</div>

## インストール

**[VCC・ALCOM に追加](https://geniro-art.github.io/vrcq-for-unity/)**（Unity 2022.3 / Avatars SDK 3.10.5 以上 / NDMF 1.15.3 以上）

リポジトリを登録し、アバタープロジェクトに **VRCQ for Unity** を追加します。NDMF が見つからない場合は [nadena.dev のリポジトリ](https://vpm.nadena.dev/vpm.json) も登録してください。あとは Windows 向けにいつもどおりビルドするだけです。

<details>
<summary>Unity の Package Manager から追加する</summary>

[Git](https://git-scm.com/)、Avatars SDK、NDMF を先に導入し、**＋ → Add package from git URL…** に次の URL を入力します。更新するときは、末尾の版を変えて追加し直します。

```text
https://github.com/geniro-art/vrcq-for-unity.git?path=/Packages/dev.vrcq.unity#v0.0.8
```

</details>

## できること

ビルドしたアバターの Expression Menu を、VRCQ からそのまま操作できます。

- メニューの階層とアイコンを、ビルド時にアバターへ組み込みます。
- コンポーネントの追加や設定は不要です。
- アップロード後は、別の PC の VRCQ からも操作できます。

アイコンの指定方法やビルド時の処理は [ビルドの仕様](docs/Build.ja.md) をご覧ください。

## 機能をオンにする

**Geniro → VRCQ** を開きます。**Overview** タブで、機能ごとの **Local**（自分だけ）と **Global**（全員）を切り替えます。**すべて** で、まとめてオン・オフもできます。次のビルドで自動的に反映されます。機能の名前をクリックすると、対象を選べます。

<img src="docs/images/overview-ja.png" alt="Overview" width="480">

## おまけ: Runtime ShapeKey

メニューにないシェイプキーも、VRCQ から操作できるようになります。初期状態はオフです。

**Geniro → VRCQ** を開き、**Runtime ShapeKey** タブで使うキーを選んで再ビルドします。**Local** は自分だけ、**Global** は他の人にも反映されます。両方で選んだキーは別々に動かせて、自分には Local、ほかの人には Global の値が見えます。

Global は **同期サイズ** で、使うビット数と反映の速さを選べます。40 キーなら、14 ビットで約 10 秒、51 ビットで約 2 秒です。**自動** は、空いている分に合わせます。

<img src="docs/images/shapekey-ja.png" alt="Runtime ShapeKey の選択画面" width="480">

## Runtime Object

服や小物などのオブジェクトを、VRCQ からオン・オフできます。初期状態はオフです。

**Geniro → VRCQ** の **Runtime Object** タブで、オブジェクトを選んで再ビルドします。**Local** は自分だけ、**Global** は他の人にも反映され、1 個につき 1 ビットを同期に使います。最初の状態は、シーンでの表示・非表示と同じです。VRCQ 0.0.19 以降では **アバター → Object** に、それより前では **Expression** に、アバターの階層に沿ったスイッチとして並びます。親をオフにすると、子も見えなくなります。既存のアニメーションが切り替えるオブジェクトは選べません。

<img src="docs/images/object-ja.png" alt="Runtime Object の選択画面" width="480">

**Expression Menu** タブでは、VRCQ に入れる操作をフォルダーごと、または1つずつ選べます。最初はすべて入ります。VRChat のメニューは変わりません。

## Runtime Pose

**Geniro → VRCQ** を開いて Humanoid アバターを選び、**Runtime Pose** タブで **Local**（自分だけ）か **Global**（全員）にチェックを入れます。初期状態は両方オフです。続けて、VRCQ で動かす部位を、Local と Global で別々に選びます。腕、手、脚、つま先は、「両方」をまとめて選ぶか、左と右を別々に選べます。手の下では、指ごとに **All** か、関節 **1**〜**3**（1 が根元）から動かすものを選べます。Global の **All** は指ごとに 1 つの曲げにまとめて送り、**1**〜**3** は関節を別々に送ります。一番上の **All** は、すべての指をまとめて選びます。左と右を別々に選ぶと、動かし方も手ごとに変えられます。Global の部位は自分にも見えます。Global は、全身で 15〜194 ビットを同期に使います。範囲を減らすと、更新が速くなります。更新の速さとほかのギミックの使用量に合わせて、**Global** の **同期サイズ** を選んでください。**自動** は、ほかで使っていないビットを使って、できるだけ速く更新します。シーンを保存し、Windows 向けに再ビルドしてください。追加のパッケージは不要です。

<img src="docs/images/pose-ja.png" alt="Runtime Pose の設定画面" width="480">

VRChat で OSC を有効にして対象のアバターに着替え、VRCQ 0.0.17 以降で **アバター → ポーズ** を開いて **VRChatに反映** をオンにします。送信中は手足や指のトラッキングを一時的に置き換えます。オフにすると元に戻せます。

Global では、指の動きもほかの人に見えます。0.0.6 でビルドしたアバターは、0.0.7 以降でビルドし直してください。
