using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace IVRC_Kaiten.Editor
{
    /// <summary>
    /// UIの「中身」だけを冪等に再構築するエディタユーティリティ。
    ///
    /// 触る範囲（許可）:
    ///   - XR Origin/UI/Spatial Panel Manipulator UI Examples/RotationSettingsPanel/.../Content の子要素
    ///   - RotationController GameObject に付くコンポーネントとその参照配線
    ///   - UI に付ける CanvasGroup（無ければ追加のみ）
    ///   - UI 配下の TMP_Text の font を日本語に置換
    ///
    /// 触らない範囲（禁止）:
    ///   - UI の Transform（位置・回転・スケール・親）
    ///   - Spatial Panel Manipulator UI Examples の Transform / プレファブ
    ///   - RotationSettingsPanel の Transform / プレファブ
    ///   - WorldRoot / Environment / Locomotion / Static フラグ 等の周辺シーン構造
    ///
    /// 前提:
    ///   - XR Origin 直下に "UI" GameObject が手動配置されていること
    ///   - その配下に "Spatial Panel Manipulator UI Examples" → "RotationSettingsPanel" の階層が存在すること
    ///   - RotationSettingsPanel 配下に "Content" 子があること
    ///   いずれか欠けたらエラーログを出して中断（自動生成しない）。
    /// </summary>
    public static class RotationSceneSetup
    {
        private const string ControllerName = "RotationController";
        private const string UIRootName = "UI";
        private const string ManipulatorName = "Spatial Panel Manipulator UI Examples";
        private const string SettingsPanelName = "RotationSettingsPanel";
        private const string AudioSettingsPanelName = "AudioSettingsPanel";
        private const string ContentName = "Content";

        private const string InputActionsAssetPath =
            "Assets/IVRC_Kaiten/Input/IVRC_Kaiten_Actions.inputactions";
        private const string XRIDefaultInputActionsPath =
            "Assets/Samples/XR Interaction Toolkit/3.4.1/Starter Assets/XRI Default Input Actions.inputactions";
        private const string JapaneseFontAssetPath =
            "Assets/IVRC_Kaiten/Fonts/NotoSansJP-Regular SDF.asset";
        private const string GlowMaterialPath =
            "Assets/IVRC_Kaiten/Materials/GlowOrb.mat";

        private const string ListItemButtonPrefabPath =
            "Assets/VRTemplateAssets/Prefabs/UI/List Item Button.prefab";
        private const string ListItemSliderPrefabPath =
            "Assets/VRTemplateAssets/Prefabs/UI/List Item Slider.prefab";
        private const string ListItemTogglePrefabPath =
            "Assets/VRTemplateAssets/Prefabs/UI/List Item Toggle.prefab";

        private static TMP_FontAsset _japaneseFontCache;
        private static TMP_FontAsset JapaneseFont
        {
            get
            {
                if (_japaneseFontCache == null)
                {
                    _japaneseFontCache = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(JapaneseFontAssetPath);
                    if (_japaneseFontCache == null)
                        Debug.LogWarning($"[IVRC_Kaiten] 日本語フォントが見つからない: {JapaneseFontAssetPath}");
                }
                return _japaneseFontCache;
            }
        }

        [MenuItem("Tools/IVRC Kaiten/Rebuild UI Contents")]
        public static void RebuildUIContents()
        {
            // 1. 既存階層を取得（無ければエラーで中断、自動生成しない）
            GameObject xrOrigin = FindXROrigin();
            if (xrOrigin == null)
            {
                Debug.LogError("[IVRC_Kaiten] XR Origin がシーンに無い。中断。");
                return;
            }

            Transform uiT = xrOrigin.transform.Find(UIRootName);
            if (uiT == null)
            {
                Debug.LogError($"[IVRC_Kaiten] '{xrOrigin.name}/{UIRootName}' が無い。XR Origin直下に手動で 'UI' GameObject を配置してから再実行。");
                return;
            }

            Transform manipT = FindChildRecursive(uiT, ManipulatorName);
            if (manipT == null)
            {
                Debug.LogError($"[IVRC_Kaiten] 'UI' 配下に '{ManipulatorName}' が無い。中断。");
                return;
            }

            Transform panelT = FindChildRecursive(manipT, SettingsPanelName);
            if (panelT == null)
            {
                Debug.LogError($"[IVRC_Kaiten] '{ManipulatorName}' 配下に '{SettingsPanelName}' が無い。中断。");
                return;
            }

            Transform contentT = FindChildRecursive(panelT, ContentName);
            if (contentT == null)
            {
                Debug.LogError($"[IVRC_Kaiten] '{SettingsPanelName}' 配下に '{ContentName}' が無い。中断。");
                return;
            }

            // 2. RotationController GameObject を ensure（既存があれば再利用、位置・親は変更しない）
            Transform headTransform = TryFindHead(xrOrigin);
            RotationController controller = EnsureRotationController(xrOrigin, headTransform);

            // 3. Content の子要素を全削除
            for (int i = contentT.childCount - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(contentT.GetChild(i).gameObject);
            }

            // 4. UI 中身を生成
            //    順序: 回転対象 → モード → 加速グループ → 一定速グループ(隠) → 表示設定ヘッダ → 4トグル → 音/光グループ
            //    （ユーザー指定の可視順を尊重しつつ、AccelerationGroup/ConstantSpeedGroup wrapper は
            //      モード切替時に SetActive で出し入れする必要があるため維持）

            // ① 座標リセットボタン（最上段、フル幅）
            Button resetPosBtn = CreateFullWidthButton(contentT, "座標リセット");
            // ② 回転対象
            (Button targetBtn, TMP_Text targetLabel) = CreateLabeledButtonRow(
                contentT, "回転対象", "プレイヤー");
            // ③ モード
            (Button modeBtn, TMP_Text modeLabel) = CreateLabeledButtonRow(
                contentT, "モード", "加速");

            // ③④ 加速モードグループ（加速度 + 最大速度）
            GameObject accelGroup = CreateSectionContainer(contentT, "AccelerationGroup");
            CreateSectionHeader(accelGroup.transform, "加速度 (°/s²)");
            StepperRefs accelRefs = InstantiateStepperSlider(accelGroup.transform, controller.Acceleration);
            CreateSectionHeader(accelGroup.transform, "最大速度 (°/s)");
            StepperRefs maxSpeedRefs = InstantiateStepperSlider(accelGroup.transform, controller.MaxSpeed);

            // 一定速モードグループ（初期は非表示、モードトグルで切替）
            GameObject constGroup = CreateSectionContainer(contentT, "ConstantSpeedGroup");
            CreateSectionHeader(constGroup.transform, "一定角速度 (°/s)");
            StepperRefs constRefs = InstantiateStepperSlider(constGroup.transform, controller.ConstantSpeed);
            constGroup.SetActive(false);

            // 表示設定ヘッダー
            CreateSectionHeader(contentT, "表示設定");

            // ⑤〜⑧ トグル群（背景・ライト・グリッド・音声）
            GameObject baseGo = GameObject.Find("Base");
            GameObject lightGo = GameObject.Find("Light");
            GameObject gridGo = GameObject.Find("Grid");
            GameObject audioGo = GameObject.Find("Audio");

            Toggle baseToggle = InstantiateBackgroundToggle(
                contentT, "背景表示", baseGo != null && baseGo.activeSelf);
            Toggle lightToggle = InstantiateBackgroundToggle(
                contentT, "ライト表示", lightGo != null && lightGo.activeSelf);
            Toggle gridToggle = InstantiateBackgroundToggle(
                contentT, "グリッド表示", gridGo != null && gridGo.activeSelf);
            Toggle audioToggle = InstantiateBackgroundToggle(
                contentT, "音声", audioGo != null && audioGo.activeSelf);

            // ⑨ 光量グループ（範囲は RotationSettingsUI.OnEnable で再設定される）
            // 音量スライダーは廃止（本体音量で対応）
            GameObject avGroup = CreateSectionContainer(contentT, "AudioVisualGroup");
            CreateSectionHeader(avGroup.transform, "光量");
            StepperRefs glowRefs = InstantiateStepperSlider(avGroup.transform, 0f);

            // 5. CanvasGroup を UI に ensure（既存なら何もしない）
            CanvasGroup canvasGroup = uiT.GetComponent<CanvasGroup>();
            if (canvasGroup == null) canvasGroup = uiT.gameObject.AddComponent<CanvasGroup>();

            // 6. UI 配下の TMP を日本語フォントに置換
            ApplyJapaneseFontRecursive(uiT.gameObject);

            // 7. RotationSettingsUI を controller に ensure し、全参照を配線
            Material glowMat = AssetDatabase.LoadAssetAtPath<Material>(GlowMaterialPath);
            InputActionAsset inputAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsAssetPath);

            RotationSettingsUI uiScript = controller.gameObject.GetComponent<RotationSettingsUI>();
            if (uiScript == null) uiScript = controller.gameObject.AddComponent<RotationSettingsUI>();

            SerializedObject so = new SerializedObject(uiScript);
            so.FindProperty("controller").objectReferenceValue = controller;
            so.FindProperty("panelRoot").objectReferenceValue = uiT.gameObject;
            so.FindProperty("panelCanvasGroup").objectReferenceValue = canvasGroup;

            so.FindProperty("resetPositionButton").objectReferenceValue = resetPosBtn;
            GameObject playerBaseGo = GameObject.Find("PlayerBaseTransform");
            so.FindProperty("playerBaseTransform").objectReferenceValue =
                playerBaseGo != null ? playerBaseGo.transform : null;
            if (playerBaseGo == null)
                Debug.LogWarning("[IVRC_Kaiten] 'PlayerBaseTransform' GameObjectが見つからない。座標リセットボタンは無効になる。");

            so.FindProperty("targetToggleButton").objectReferenceValue = targetBtn;
            so.FindProperty("targetLabel").objectReferenceValue = targetLabel;
            so.FindProperty("modeToggleButton").objectReferenceValue = modeBtn;
            so.FindProperty("modeLabel").objectReferenceValue = modeLabel;

            so.FindProperty("accelerationSlider").objectReferenceValue = accelRefs.slider;
            so.FindProperty("maxSpeedSlider").objectReferenceValue = maxSpeedRefs.slider;
            so.FindProperty("constantSpeedSlider").objectReferenceValue = constRefs.slider;

            so.FindProperty("accelDecButton").objectReferenceValue = accelRefs.decButton;
            so.FindProperty("accelIncButton").objectReferenceValue = accelRefs.incButton;
            so.FindProperty("maxSpeedDecButton").objectReferenceValue = maxSpeedRefs.decButton;
            so.FindProperty("maxSpeedIncButton").objectReferenceValue = maxSpeedRefs.incButton;
            so.FindProperty("constSpeedDecButton").objectReferenceValue = constRefs.decButton;
            so.FindProperty("constSpeedIncButton").objectReferenceValue = constRefs.incButton;

            so.FindProperty("accelValueText").objectReferenceValue = accelRefs.valueText;
            so.FindProperty("maxSpeedValueText").objectReferenceValue = maxSpeedRefs.valueText;
            so.FindProperty("constSpeedValueText").objectReferenceValue = constRefs.valueText;

            so.FindProperty("accelerationGroupRoot").objectReferenceValue = accelGroup;
            so.FindProperty("constantSpeedGroupRoot").objectReferenceValue = constGroup;

            so.FindProperty("glowMaterial").objectReferenceValue = glowMat;
            so.FindProperty("glowIntensitySlider").objectReferenceValue = glowRefs.slider;
            so.FindProperty("glowValueText").objectReferenceValue = glowRefs.valueText;

            so.FindProperty("baseRoot").objectReferenceValue = baseGo;
            so.FindProperty("lightRoot").objectReferenceValue = lightGo;
            so.FindProperty("gridRoot").objectReferenceValue = gridGo;
            so.FindProperty("audioRoot").objectReferenceValue = audioGo;
            so.FindProperty("baseToggle").objectReferenceValue = baseToggle;
            so.FindProperty("lightToggle").objectReferenceValue = lightToggle;
            so.FindProperty("gridToggle").objectReferenceValue = gridToggle;
            so.FindProperty("audioToggle").objectReferenceValue = audioToggle;

            so.FindProperty("togglePanelAsset").objectReferenceValue = inputAsset;
            so.ApplyModifiedPropertiesWithoutUndo();

            // 8. 音声サイドパネル（あれば中身を生成、無ければスキップ）
            RebuildAudioSettingsPanelIfPresent(manipT, controller, playerBaseGo, audioGo);

            EditorSceneMarkDirty();
            Selection.activeGameObject = contentT.gameObject;
            Debug.Log("[IVRC_Kaiten] UI Contents 再構築完了.");
        }

        /// <summary>音声サイドパネル (AudioSettingsPanel) が存在すれば中身を生成・配線する。
        /// 無ければ何もしない（任意機能）。ユーザーは手動で RotationSettingsPanel を複製して
        /// "AudioSettingsPanel" にリネーム＋右にずらして配置する想定。</summary>
        private static void RebuildAudioSettingsPanelIfPresent(
            Transform manipT, RotationController controller,
            GameObject playerBaseGo, GameObject audioGo)
        {
            Transform audioPanelT = FindChildRecursive(manipT, AudioSettingsPanelName);
            if (audioPanelT == null)
            {
                Debug.Log($"[IVRC_Kaiten] '{AudioSettingsPanelName}' なし → 音声サイドパネルはスキップ。手動で配置して再実行すれば生成される。");
                return;
            }
            Transform audioContentT = FindChildRecursive(audioPanelT, ContentName);
            if (audioContentT == null)
            {
                Debug.LogError($"[IVRC_Kaiten] '{AudioSettingsPanelName}' 配下に '{ContentName}' が無い。中断。");
                return;
            }

            // Content の中身を全削除
            for (int i = audioContentT.childCount - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(audioContentT.GetChild(i).gameObject);
            }

            // 中身生成: 3 つの Stepper スライダー
            CreateSectionHeader(audioContentT, "音源距離 (m)");
            StepperRefs distRefs = InstantiateStepperSlider(audioContentT, 0f);
            // ラベルと内部命名の対応 (再々入れ替え後):
            //   earVolumeSlider (内部) ← "耳側音量 (横)" (UI)  → dot=0 (横方向) の時の音量
            //   frontBackVolumeSlider (内部) ← "前後音量" (UI)  → dot=1 (前後方向) の時の音量
            // 元の数学定義に戻した。前回ラベル入れ替えは余計だった (位置バグの間に知覚が混乱しただけ)。
            CreateSectionHeader(audioContentT, "耳側音量 (横)");
            StepperRefs earRefs = InstantiateStepperSlider(audioContentT, 0f);
            CreateSectionHeader(audioContentT, "前後音量");
            StepperRefs fbRefs = InstantiateStepperSlider(audioContentT, 0f);
            CreateSectionHeader(audioContentT, "音の高さ");
            StepperRefs pitchRefs = InstantiateStepperSlider(audioContentT, 0f);
            CreateSectionHeader(audioContentT, "立体音響 (2D⇔3D)");
            StepperRefs spatialRefs = InstantiateStepperSlider(audioContentT, 0f);

            ApplyJapaneseFontRecursive(audioPanelT.gameObject);

            // AudioSettingsUI を controller GameObject に ensure
            AudioSettingsUI audioUI = controller.gameObject.GetComponent<AudioSettingsUI>();
            if (audioUI == null) audioUI = controller.gameObject.AddComponent<AudioSettingsUI>();

            // Audio コンテナ解決: 非アクティブでも見つかるよう WorldRoot 配下を Transform.Find で辿る
            Transform audioContainerT = null;
            GameObject worldRootGo = GameObject.Find("WorldRoot");
            if (worldRootGo != null) audioContainerT = worldRootGo.transform.Find("Audio");
            if (audioContainerT == null && audioGo != null) audioContainerT = audioGo.transform;
            if (audioContainerT == null)
                Debug.LogWarning("[IVRC_Kaiten] 'WorldRoot/Audio' (または 'Audio') が見つからない。音源位置制御は無効。");

            // AudioSource: コンテナ直下に無くても子から拾う (inactive 含む)
            AudioSource audioSrc = audioContainerT != null
                ? audioContainerT.GetComponentInChildren<AudioSource>(true)
                : null;
            if (audioSrc == null)
                Debug.LogWarning("[IVRC_Kaiten] Audio コンテナ配下に AudioSource が見つからない。音量制御は無効。");

            // 視覚マーカー: Audio 配下から "Capsule" 名で探す → なければ MeshRenderer 持ちの最初の子
            Transform visualMarker = null;
            if (audioContainerT != null)
            {
                Transform[] all = audioContainerT.GetComponentsInChildren<Transform>(true);
                foreach (Transform t in all)
                {
                    if (t.name == "Capsule") { visualMarker = t; break; }
                }
                if (visualMarker == null)
                {
                    MeshRenderer mr = audioContainerT.GetComponentInChildren<MeshRenderer>(true);
                    if (mr != null) visualMarker = mr.transform;
                }
            }
            if (visualMarker == null)
                Debug.Log("[IVRC_Kaiten] 視覚マーカー (Capsule/MeshRenderer) が見つからない。視覚同期はスキップ。");

            SerializedObject so = new SerializedObject(audioUI);
            so.FindProperty("controller").objectReferenceValue = controller;
            so.FindProperty("playerBaseTransform").objectReferenceValue =
                playerBaseGo != null ? playerBaseGo.transform : null;
            so.FindProperty("audioSource").objectReferenceValue = audioSrc;
            so.FindProperty("visualMarkerTransform").objectReferenceValue = visualMarker;

            so.FindProperty("distanceSlider").objectReferenceValue = distRefs.slider;
            so.FindProperty("distanceValueText").objectReferenceValue = distRefs.valueText;
            so.FindProperty("distanceDecButton").objectReferenceValue = distRefs.decButton;
            so.FindProperty("distanceIncButton").objectReferenceValue = distRefs.incButton;

            so.FindProperty("earVolumeSlider").objectReferenceValue = earRefs.slider;
            so.FindProperty("earVolumeValueText").objectReferenceValue = earRefs.valueText;
            so.FindProperty("earDecButton").objectReferenceValue = earRefs.decButton;
            so.FindProperty("earIncButton").objectReferenceValue = earRefs.incButton;

            so.FindProperty("frontBackVolumeSlider").objectReferenceValue = fbRefs.slider;
            so.FindProperty("frontBackVolumeValueText").objectReferenceValue = fbRefs.valueText;
            so.FindProperty("frontBackDecButton").objectReferenceValue = fbRefs.decButton;
            so.FindProperty("frontBackIncButton").objectReferenceValue = fbRefs.incButton;

            so.FindProperty("pitchSlider").objectReferenceValue = pitchRefs.slider;
            so.FindProperty("pitchValueText").objectReferenceValue = pitchRefs.valueText;
            so.FindProperty("pitchDecButton").objectReferenceValue = pitchRefs.decButton;
            so.FindProperty("pitchIncButton").objectReferenceValue = pitchRefs.incButton;

            so.FindProperty("spatialBlendSlider").objectReferenceValue = spatialRefs.slider;
            so.FindProperty("spatialBlendValueText").objectReferenceValue = spatialRefs.valueText;
            so.FindProperty("spatialBlendDecButton").objectReferenceValue = spatialRefs.decButton;
            so.FindProperty("spatialBlendIncButton").objectReferenceValue = spatialRefs.incButton;

            so.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log($"[IVRC_Kaiten] 音声サイドパネル中身を生成完了.");
        }

        // ============ RotationController ensure（位置・親は触らない） ============

        private static RotationController EnsureRotationController(
            GameObject xrOrigin, Transform headTransform)
        {
            GameObject existing = GameObject.Find(ControllerName);
            RotationController controller;
            if (existing != null)
            {
                controller = existing.GetComponent<RotationController>();
                if (controller == null) controller = existing.AddComponent<RotationController>();
            }
            else
            {
                GameObject go = new GameObject(ControllerName);
                Undo.RegisterCreatedObjectUndo(go, "Create RotationController");
                controller = go.AddComponent<RotationController>();
            }

            // 参照配線（位置・親は変更しない）
            GameObject worldRootGo = GameObject.Find("WorldRoot");
            InputActionAsset rotationAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsAssetPath);
            InputActionAsset xriDefault = AssetDatabase.LoadAssetAtPath<InputActionAsset>(XRIDefaultInputActionsPath);

            SerializedObject so = new SerializedObject(controller);
            so.FindProperty("worldRoot").objectReferenceValue = worldRootGo != null ? worldRootGo.transform : null;
            so.FindProperty("playerRoot").objectReferenceValue = xrOrigin != null ? xrOrigin.transform : null;
            so.FindProperty("headTransform").objectReferenceValue = headTransform;
            so.FindProperty("rotationInputAsset").objectReferenceValue = rotationAsset;
            so.FindProperty("xriDefaultActions").objectReferenceValue = xriDefault;
            so.ApplyModifiedPropertiesWithoutUndo();
            return controller;
        }

        private static GameObject FindXROrigin()
        {
            System.Type xrOriginType = System.Type.GetType(
                "Unity.XR.CoreUtils.XROrigin, Unity.XR.CoreUtils");
            if (xrOriginType != null)
            {
                Object origin = Object.FindFirstObjectByType(xrOriginType);
                if (origin is Component comp) return comp.gameObject;
            }
            string[] candidates =
            {
                "Complete XR Origin Set Up Variant",
                "Complete XR Origin Set Up Hands Variant",
                "XR Origin (XR Rig)",
                "XR Origin",
            };
            foreach (string name in candidates)
            {
                GameObject go = GameObject.Find(name);
                if (go != null) return go;
            }
            return null;
        }

        private static Transform TryFindHead(GameObject xrOrigin)
        {
            if (xrOrigin == null) return null;
            System.Type xrOriginType = System.Type.GetType(
                "Unity.XR.CoreUtils.XROrigin, Unity.XR.CoreUtils");
            if (xrOriginType != null)
            {
                var component = xrOrigin.GetComponent(xrOriginType);
                if (component != null)
                {
                    var cameraProp = xrOriginType.GetProperty("Camera");
                    if (cameraProp != null && cameraProp.GetValue(component) is Camera cam)
                        return cam.transform;
                }
            }
            Transform[] all = xrOrigin.GetComponentsInChildren<Transform>(true);
            foreach (Transform t in all)
            {
                if (t.name == "Main Camera" || t.name == "CenterEyeAnchor" || t.name == "Head")
                    return t;
            }
            Camera fallbackCam = xrOrigin.GetComponentInChildren<Camera>(true);
            return fallbackCam != null ? fallbackCam.transform : null;
        }

        // ============ UI Widget Generators（位置設定なし、Layout に従う） ============

        private struct StepperRefs
        {
            public Slider slider;
            public Button decButton;
            public Button incButton;
            public TMP_Text valueText;
        }

        /// <summary>List Item Button プレファブを使い、行全幅で中央配置のボタンを生成する。</summary>
        private static Button CreateFullWidthButton(Transform parent, string label)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ListItemButtonPrefabPath);
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            instance.name = $"FullWidthButton_{label}";

            // 行高さを LayoutElement で確保
            LayoutElement le = instance.GetComponent<LayoutElement>();
            if (le == null) le = instance.AddComponent<LayoutElement>();
            le.minHeight = 60f;
            le.preferredHeight = 60f;

            Button button = instance.GetComponentInChildren<Button>(true);

            // メインテキスト書き換え（"Text (TMP) " or "Text (TMP)" 両対応）
            foreach (TMP_Text tmp in instance.GetComponentsInChildren<TMP_Text>(true))
            {
                string n = tmp.gameObject.name;
                if (n == "Text (TMP) " || n == "Text (TMP)")
                {
                    tmp.text = label;
                    tmp.fontSize = 32f;
                    tmp.alignment = TextAlignmentOptions.Center;
                }
            }
            // "Label"（プレファブ既存の "Button" テキスト）は重複表示の元なので非表示
            Transform labelGo = FindChildRecursive(instance.transform, "Label");
            if (labelGo != null) labelGo.gameObject.SetActive(false);

            return button;
        }

        private static (Button button, TMP_Text valueLabel) CreateLabeledButtonRow(
            Transform parent, string leftLabelText, string initialValueText)
        {
            GameObject row = new GameObject($"Row_{leftLabelText}", typeof(RectTransform));
            row.transform.SetParent(parent, false);
            LayoutElement le = row.AddComponent<LayoutElement>();
            le.minHeight = 60f;
            le.preferredHeight = 60f;

            GameObject leftGo = new GameObject("LeftLabel", typeof(RectTransform));
            leftGo.transform.SetParent(row.transform, false);
            RectTransform leftRT = leftGo.GetComponent<RectTransform>();
            leftRT.anchorMin = new Vector2(0f, 0f);
            leftRT.anchorMax = new Vector2(0.30f, 1f);
            leftRT.offsetMin = Vector2.zero;
            leftRT.offsetMax = Vector2.zero;
            TextMeshProUGUI leftTmp = leftGo.AddComponent<TextMeshProUGUI>();
            leftTmp.text = leftLabelText;
            leftTmp.fontSize = 22f;
            leftTmp.alignment = TextAlignmentOptions.MidlineLeft;
            leftTmp.color = new Color(0.85f, 0.85f, 0.85f, 1f);
            leftTmp.raycastTarget = false;
            ApplyJapaneseFont(leftTmp);

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ListItemButtonPrefabPath);
            GameObject btnInstance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, row.transform);
            btnInstance.name = "ValueButton";
            RectTransform btnRT = btnInstance.GetComponent<RectTransform>();
            btnRT.anchorMin = new Vector2(0.30f, 0f);
            btnRT.anchorMax = new Vector2(1f, 1f);
            btnRT.offsetMin = Vector2.zero;
            btnRT.offsetMax = Vector2.zero;
            btnRT.pivot = new Vector2(0.5f, 0.5f);
            btnRT.anchoredPosition = Vector2.zero;
            btnRT.sizeDelta = Vector2.zero;

            Button button = btnInstance.GetComponentInChildren<Button>(true);
            TMP_Text valueLabel = null;
            foreach (TMP_Text tmp in btnInstance.GetComponentsInChildren<TMP_Text>(true))
            {
                string n = tmp.gameObject.name;
                if (n == "Text (TMP) " || n == "Text (TMP)")
                {
                    tmp.text = initialValueText;
                    tmp.fontSize = 32f;
                    tmp.alignment = TextAlignmentOptions.Center;
                    if (valueLabel == null) valueLabel = tmp;
                }
            }
            Transform labelGo = FindChildRecursive(btnInstance.transform, "Label");
            if (labelGo != null) labelGo.gameObject.SetActive(false);

            return (button, valueLabel);
        }

        private static GameObject CreateSectionContainer(Transform parent, string name)
        {
            GameObject go = new GameObject(name,
                typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            go.transform.SetParent(parent, false);
            VerticalLayoutGroup vlg = go.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            ContentSizeFitter csf = go.GetComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return go;
        }

        private static GameObject CreateSectionHeader(Transform parent, string text)
        {
            GameObject go = new GameObject($"Header_{text}", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = 22f;
            tmp.color = new Color(0.85f, 0.85f, 0.85f, 1f);
            tmp.alignment = TextAlignmentOptions.Left;
            tmp.raycastTarget = false;
            ApplyJapaneseFont(tmp);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.minHeight = 32f;
            le.preferredHeight = 32f;
            return go;
        }

        private static StepperRefs InstantiateStepperSlider(Transform parent, float initialDeg)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ListItemSliderPrefabPath);
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            instance.name = "ListItemStepperSlider";

            Transform labelT = FindChildRecursive(instance.transform, "Label");
            if (labelT != null) labelT.gameObject.SetActive(false);

            Transform sliderT = FindChildRecursive(instance.transform, "MinMax Slider");
            if (sliderT != null)
            {
                RectTransform rt = sliderT.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.12f, 0.5f);
                rt.anchorMax = new Vector2(0.88f, 0.5f);
            }

            Button decBtn = CreateStepperButton(instance.transform, "Button_Dec", "－",
                new Vector2(0f, 0f), new Vector2(0.12f, 1f));
            Button incBtn = CreateStepperButton(instance.transform, "Button_Inc", "＋",
                new Vector2(0.88f, 0f), new Vector2(1f, 1f));

            Slider slider = instance.GetComponentInChildren<Slider>(true);
            if (slider != null)
            {
                slider.wholeNumbers = true;
                slider.minValue = 0;
                slider.maxValue = 12;
                slider.SetValueWithoutNotify(Mathf.Round(Mathf.Clamp(initialDeg, 0f, 720f) / 60f));
            }

            TMP_Text valueText = null;
            Transform valueT = FindChildRecursive(instance.transform, "Value Text");
            if (valueT != null) valueText = valueT.GetComponent<TMP_Text>();
            if (valueText != null && slider != null)
                valueText.text = $"{slider.value * 60f:0}";

            Transform typeT = FindChildRecursive(instance.transform, "Type Text");
            if (typeT != null)
            {
                TMP_Text typeText = typeT.GetComponent<TMP_Text>();
                if (typeText != null) typeText.text = "";
            }

            return new StepperRefs
            {
                slider = slider,
                decButton = decBtn,
                incButton = incBtn,
                valueText = valueText,
            };
        }

        private static Button CreateStepperButton(Transform parent, string goName, string label,
            Vector2 anchorMin, Vector2 anchorMax)
        {
            GameObject go = new GameObject(goName, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Image bg = go.GetComponent<Image>();
            bg.color = new Color(0.24f, 0.24f, 0.24f, 1f);

            Button btn = go.GetComponent<Button>();
            btn.targetGraphic = bg;
            ColorBlock cb = btn.colors;
            cb.normalColor = new Color(0.24f, 0.24f, 0.24f, 1f);
            cb.highlightedColor = new Color(0.13f, 0.59f, 0.95f, 1f);
            cb.pressedColor = new Color(0.13f, 0.59f, 0.95f, 1f);
            cb.selectedColor = new Color(0.13f, 0.59f, 0.95f, 1f);
            btn.colors = cb;

            GameObject labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(go.transform, false);
            TextMeshProUGUI tmp = labelGo.AddComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = 32f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
            ApplyJapaneseFont(tmp);
            FillParent(labelGo.GetComponent<RectTransform>());

            return btn;
        }

        private static Toggle InstantiateBackgroundToggle(Transform parent, string label, bool initialOn)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ListItemTogglePrefabPath);
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            instance.name = $"BgToggle_{label}";

            Toggle toggle = instance.GetComponentInChildren<Toggle>(true);
            if (toggle != null) toggle.SetIsOnWithoutNotify(initialOn);

            Transform labelT = FindChildRecursive(instance.transform, "Label");
            if (labelT != null)
            {
                TMP_Text tmp = labelT.GetComponent<TMP_Text>();
                if (tmp != null) tmp.text = label;
            }
            return toggle;
        }

        // ============ Helpers ============

        private static Transform FindChildRecursive(Transform parent, string name)
        {
            if (parent == null) return null;
            foreach (Transform child in parent)
            {
                if (child.name == name) return child;
                Transform found = FindChildRecursive(child, name);
                if (found != null) return found;
            }
            return null;
        }

        private static void FillParent(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static void ApplyJapaneseFont(TextMeshProUGUI tmp)
        {
            if (tmp == null) return;
            TMP_FontAsset font = JapaneseFont;
            if (font != null) tmp.font = font;
        }

        private static void ApplyJapaneseFontRecursive(GameObject root)
        {
            if (root == null) return;
            TMP_FontAsset font = JapaneseFont;
            if (font == null) return;
            TextMeshProUGUI[] tmps = root.GetComponentsInChildren<TextMeshProUGUI>(true);
            foreach (TextMeshProUGUI tmp in tmps)
            {
                tmp.font = font;
            }
        }

        private static void EditorSceneMarkDirty()
        {
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
                UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
        }
    }
}
