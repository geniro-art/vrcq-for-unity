<div align="center">

# VRCQ for Unity

**アバターの Expression Menu を [VRCQ](https://github.com/geniro-art/VRCQ/blob/main/README.ja.md) につなぐ Unity パッケージ**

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
https://github.com/geniro-art/vrcq-for-unity.git?path=/Packages/dev.vrcq.unity#v0.0.6
```

</details>

## できること

ビルドしたアバターの Expression Menu を、VRCQ からそのまま操作できます。

- メニューの階層とアイコンを、ビルド時にアバターへ組み込みます。
- コンポーネントの追加や設定は不要です。
- アップロード後は、別の PC の VRCQ からも操作できます。

アイコンの指定方法やビルド時の処理は [ビルドの仕様](docs/Build.ja.md) をご覧ください。

## おまけ: Runtime ShapeKey

メニューにないシェイプキーも、VRCQ から操作できるようになります。初期状態はオフです。

**Geniro → VRCQ** を開き、**Runtime ShapeKey** で使うキーを選んで再ビルドします。**Local** は自分だけ、**Global** は他の人にも反映されます。

<img src="docs/images/shapekey-ja.png" alt="Runtime ShapeKey の選択画面" width="480">

## Runtime Pose

**Geniro → VRCQ** を開いて Humanoid アバターを選び、**Runtime Pose** の **見える相手** を **Local**（自分だけ）か **Global**（全員）にします。初期状態はオフです。続けて、VRCQ で動かす範囲を胴体・頭・腕・脚・つま先・指から選びます。Global は、全身で 15〜194 ビットを同期に使います。範囲を減らすと、更新が速くなります。更新の速さとほかのギミックの使用量に合わせて、**同期サイズ** を選んでください。シーンを保存し、Windows 向けに再ビルドしてください。追加のパッケージは不要です。

VRChat で OSC を有効にして対象のアバターに着替え、VRCQ 0.0.17 以降で **アバター → ポーズ** を開いて **VRChatに反映** をオンにします。送信中は手足や指のトラッキングを一時的に置き換えます。オフにすると元に戻せます。

Global でも、指の動きはほかの人に見えないことがあります。試したところ、VRChat はほかの人の画面に標準の手の形を表示しました。
