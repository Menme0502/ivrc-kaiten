# IVRC_Kaiten

IVRC 予備実験用 VR アプリ。視界をY軸回転させて被験者反応を観察する。

## 環境
- Unity **6000.3.15f1**
- ターゲット: Quest 3 (Android / IL2CPP / ARM64)
- レンダリング: URP
- 入力: Generic XR Controller

## 概要
- 回転対象: **Player**（自分が回る）／ **World**（世界が回る）
- 回転モード: **Acceleration**（加速・減速）／ **ConstantSpeed**（即時定速）
- 角速度: 0〜1080 °/s、加速度: 0〜1080 °/s²
- ピボットは常に HMD の足元

## コントローラ操作 (Quest 3)
| 操作 | 入力 |
|---|---|
| 回転 | 左 or 右スティック左右 |
| 緊急停止 | 左/右 secondaryButton (B / Y) |
| 設定パネル開閉 | 左/右 primaryButton (A / X) |
| UIパネルを頭の前方2mに | 左/右 スティック押し込み |
| 座標リセット | 設定パネル内ボタン |

## ディレクトリ
```
Assets/IVRC_Kaiten/
├ Scripts/    RotationController, RotationSettingsUI, AudioSettingsUI, Stepper
├ Editor/     RotationSceneSetup (Tools > IVRC Kaiten > Rebuild UI Contents)
├ Input/      IVRC_Kaiten_Actions.inputactions
├ Fonts/      NotoSansJP-Regular SDF
├ Materials/  GlowOrb.mat
└ 750Hz.wav, jingle_25.mp3
```

## 注意
- ビルド済み APK は本リポジトリには含めず、GitHub Releases で配布する。
- `.claude/`, `Library/`, `Temp/`, `Recordings/` は除外。
