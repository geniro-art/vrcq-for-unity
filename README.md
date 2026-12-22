# VRCQ for Unity

[**VCC・ALCOM に追加 / Add to VCC or ALCOM**](https://geniro-art.github.io/vrcq-for-unity/)　·　[Releases](https://github.com/geniro-art/vrcq-for-unity/releases)　·　[MIT](LICENSE)

VRChat アバターのビルド時に Expression メニューの階層と操作を収集し、同じ PC の [VRCQ](https://github.com/geniro-art/VRCQ) に渡す Unity パッケージです。VRChat Inc. とは無関係の非公式ツールです。

## 導入

1. [追加ページ](https://geniro-art.github.io/vrcq-for-unity/) を開き、VCC または ALCOM にリポジトリを登録します。手動で登録する場合は次の URL を使用します。

   ```text
   https://geniro-art.github.io/vrcq-for-unity/index.json
   ```

2. アバタープロジェクトに **VRCQ for Unity** を追加します。旧 `.unitypackage` 版が入っている場合は重複を避けてください。ローカル VPM 版から移行するときは同じ ID のパッケージを更新してください。
3. Windows 向けに **Build & Test** またはアップロードを行います。コンポーネント追加や同期スイッチの操作は不要です。ビルド中は VRCQ を閉じていても構いません。
4. VRChat で **Options → OSC → Enabled** を有効にし、同じ Windows ユーザーで VRCQ を起動します。対象アバターを着ると **Expression操作** が表示されます。ビューアーに対応した本体が必要です。本パッケージの初回公開時点では、対応版のデスクトップアプリは開発中です。

対象は Windows、Unity 2022.3、VRChat SDK Avatars 3.10.5 以降です。Modular Avatar や VRCFury は任意です。

## 取得する内容

- サブメニューの順序、共有・循環参照、ボタン、トグル、各種パペット、パラメーターの型と値、軸ラベルを保存します。読み込めるアイコンは 64 × 64 のプレビューにします。
- 同じ Int に割り当てた複数の表情も、個別の選択肢として残ります。実際に操作できる項目は VRChat の OSCQuery に出る名前・型・書き込み権限に従います。
- SDK のアバター前処理で最も遅い優先度を使い、結合・リネーム後のビルド用コピーを読みます。同じ優先度で動く処理や、それ以降の変更は取得できない場合があります。
- Windows の Build & Test またはアップロードが成功した時点で、アバター ID ごとの設定を保存します。失敗したビルドでは前回の設定を保ちます。次回成功時にメニューが空なら、そのアバターのメニュー連携を解除します。

| 用途 | 保存先 |
| --- | --- |
| Expression メニュー | `%LOCALAPPDATA%\VRCQ\Expressions\<avatar-id>.json` |
| 任意のギミック設定 | `%LOCALAPPDATA%\VRCQ\Avatars\<avatar-id>.json` |

自動連携はアバターの元データを変更しません。設定はこの PC に保存され、パッケージが外部に送信することはありません。アバターのアップロードは VRChat SDK で通常どおり行います。書き出しに失敗したら Unity Console の `[VRCQ]` 警告を確認してください。

## Authors

手書きの OSC 操作を「ギミック操作」に表示する場合は、`Lantern.prefab` に `Lantern.vrcq.json` のような[同名ファイル](https://github.com/geniro-art/VRCQ/blob/main/docs/Manifest.md)を添えます。Prefab との接続を保ったままアバターの子に配置します。名前を変えるビルドツールを使う場合は最終的な OSC 名を指定します。

- **VRCQ Manifest** コンポーネントを作業用 Prefab に付け、**Add from avatar parameters…** で項目を選び、**Save controls beside prefab…** で書き出せます。配布前にコンポーネントを外すと、利用者のプロジェクトにスクリプト参照を残さずに済みます。
- アバター ID がある場合は **Geniro → VRCQ → Sync manual controls on selected avatar** で手書き設定だけを更新できます。処理後の Expression メニューを更新するには再ビルドします。
- **Geniro → VRCQ → Import animation on selected avatar** では、VRCQ の `animation_create` が生成したファイルから、選択したアバターにクリップを追加できます。自動同期とは独立した手動の操作です。

## English

Add [the VPM repository](https://geniro-art.github.io/vrcq-for-unity/) to VCC or ALCOM and install **VRCQ for Unity** in your avatar project. Use **Build & Test** or upload for Windows. Enable OSC in VRChat, open a version of VRCQ with the **Expressions** viewer, and equip that avatar on the same PC. No additional components or switches are needed.

The package reads the processed build copy at the end of SDK preprocessing. It stores the menu and optional prefab manifests locally after success. A later callback can still change the build. Only matching writable parameters can be controlled. For custom controls, ship a `.vrcq.json` file beside the same-name prefab.

VRCQ for Unity is an unofficial project independent of VRChat Inc.

## Development

- Run `python3 tests/check.py` with a .NET SDK installed. Add `--data <Unity Editor/Data> --project <avatar project>` to compile against local Unity and VRChat assemblies. The project is read-only for this test.
- To exercise actual preprocessing, use a disposable Windows project with this package, Modular Avatar and VRCFury. Let Unity finish initialization, including the VRCFury Temp Files package. Copy `tests/Editor` to `Assets/Editor`, then run Unity with `-batchmode -quit -projectPath <project> -executeMethod ExpressionProbe.Check`. The synthetic avatar is processed locally and the fixture is written under `Library/VRCQProbe`. The test performs no upload.
- Run `python3 tools/package.py` with Python 3.10+ to build the VPM archive and update `docs/index.json`. For each new version, bump the version and release URL in `package.json`, commit the listing, and attach the resulting ZIP to the corresponding release. Keep published archives unchanged.
