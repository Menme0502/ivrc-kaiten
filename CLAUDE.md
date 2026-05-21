# CLAUDE.md — IVRC_Kaiten プロジェクト指示書

## ルール（2026-05-09 ユーザー指示）
基本的に、全体像を全て把握してから実装を開始する。
理由は、手戻り発生時のコンテキスト消費量の方が大きい＆時間効率観点。
最初、手間であろうが時間がかかろうが、ユーザーは許容する。正確性の担保のためにも、既存コードやヒエラルキー構造を把握し、論理関係を保持すること。


## ★ 必読ルール — 作業前に必ず実行すること

このプロジェクトのコード書き始める前に、**姉妹プロジェクト Sexaroid-sitting の実装を確認する**と、問題解決に役立つ。

以下のジャンルに該当する実装をする時は、ファイル一覧を眺めるだけでなく**スクリプトの中身を Read すること**。

| 作業内容 | 参照する Sexaroid 側のパス |
|---|---|
| **入力管理 / コントローラ周り全般** | `Assets/Mine/Scripts/EventSystem/SexInputManager.cs`（モード切替・スティック・トリガー・ボタン全部） |
| **入力アクションファイル設計** | `Assets/Mine/ErogeActionMap.inputactions`（Sex/UI/Global の3 Map排他切替） |
| **UI ↔ ゲーム本体の通信** | `Assets/Mine/Scripts/EventSystem/SexEventHub.cs`（静的Action集合、疎結合） |
| **VR視点リセット** | `Assets/Mine/Scripts/EventSystem/Controll_anything/VRRecenterController.cs` |
| **VR内の設定UI / パネル / 表示ON/OFF** | `Assets/Mine/Scripts/UI/AdminPanel/AdminPanelController.cs`, `AdminPanelBase.cs`（CanvasGroup方式） |
| **設定UIの個別ページ実装** | `Assets/Mine/Scripts/UI/AdminPanel/Pages/Page_Parameters.cs` ほか Pages/ 配下 |
| **クイックメニュー / コントローラ系UI** | `Assets/Mine/Scripts/UI/QuickMenu/QuickMenuController.cs` |
| **TextMesh Pro / 日本語フォント** | `Assets/NotoSansJP-Regular SDF.asset`（GUID: 47341eaa94192ae44aa0e21d0eed960d） |
| **UIプレファブ** | `Assets/Mine/Scripts/UI/Prefab/`（TabButton, MotionButton 等） |
| **触覚 / Haptic** | `SexInputManager.TriggerHaptic()` 経由で `HapticImpulsePlayer.SendHapticImpulse()` |

すべて `D:/Contents/unity_project/Sexaroid-sitting/` 配下。


## このプロジェクトで踏んだ罠



### テンプレLocomotionが残る
- LocomotionProvider 系コンポーネントを `enabled=false` にしても、**同名アセットの ActionMap は別途 Disable() しないと残る**
- さらに `InputActionManager.actionAssets` リストから XRI Default を除外しないと、Manager側で再 Enable される
- **正解**:
  1. 型階層で LocomotionProvider 派生を全部 enabled=false（基底クラス `IsAssignableFrom` 判定）
  2. `InputActionManager.actionAssets` から XRI Default を Remove（リフレクション）
  3. `xriDefault.FindActionMap("XRI Left/Right Locomotion").Disable()` を毎フレーム強制
- Sexaroid流の根本解はそもそも **「自前ActionAssetだけを使い、XRI Default は InputActionManager に含めない」**（`ErogeActionMap.inputactions` がそれ）


## プロジェクト概要
- IVRC 予備実験用：視界をY軸回転させて被験者反応を見る
- ベースシーン: SampleScene
- ビルド: Quest 3 (Android, IL2CPP, ARM64)

## 関連ファイル
- `Assets/IVRC_Kaiten/Scripts/RotationController.cs` — 回転制御コア
- `Assets/IVRC_Kaiten/Scripts/RotationSettingsUI.cs` — UI制御 (CanvasGroup方式)
- `Assets/IVRC_Kaiten/Editor/RotationSceneSetup.cs` — シーン自動セットアップ
- `Assets/IVRC_Kaiten/Input/IVRC_Kaiten_Actions.inputactions` — 入力アクション
