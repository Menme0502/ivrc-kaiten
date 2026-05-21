using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace IVRC_Kaiten
{
    public class RotationSettingsUI : MonoBehaviour
    {
        // スライダー直接操作: 30度刻み（細かく操作可）
        // ±ボタン操作: 60度刻み = スライダー2目盛分
        private const float SliderStepDeg = 30f;
        private const float MaxDeg = 1080f;
        private const int SliderMax = 36;          // 36 * 30 = 1080
        private const int ButtonStepUnits = 2;      // 2 * 30 = 60

        [Header("Controller")]
        [SerializeField] private RotationController controller;

        [Header("Panel")]
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private CanvasGroup panelCanvasGroup;
        [SerializeField] private bool panelVisibleAtStart = true;

        [Header("Reset Player Position")]
        [SerializeField] private Button resetPositionButton;
        [Tooltip("リセット時、HMDカメラの位置がこのTransformの座標に来るようXR Originを移動する")]
        [SerializeField] private Transform playerBaseTransform;

        [Header("Target Toggle (text cycling)")]
        [SerializeField] private Button targetToggleButton;
        [SerializeField] private TMP_Text targetLabel;

        [Header("Mode Toggle (text cycling)")]
        [SerializeField] private Button modeToggleButton;
        [SerializeField] private TMP_Text modeLabel;

        [Header("Sliders (whole 0..24, *30 = deg)")]
        [SerializeField] private Slider accelerationSlider;
        [SerializeField] private Slider maxSpeedSlider;
        [SerializeField] private Slider constantSpeedSlider;

        [Header("Step Buttons")]
        [SerializeField] private Button accelDecButton;
        [SerializeField] private Button accelIncButton;
        [SerializeField] private Button maxSpeedDecButton;
        [SerializeField] private Button maxSpeedIncButton;
        [SerializeField] private Button constSpeedDecButton;
        [SerializeField] private Button constSpeedIncButton;

        [Header("Value Display")]
        [SerializeField] private TMP_Text accelValueText;
        [SerializeField] private TMP_Text maxSpeedValueText;
        [SerializeField] private TMP_Text constSpeedValueText;

        [Header("Mode Group Roots")]
        [SerializeField] private GameObject accelerationGroupRoot;
        [SerializeField] private GameObject constantSpeedGroupRoot;

        [Header("Glow Emission")]
        [SerializeField] private Material glowMaterial;
        [SerializeField] private Slider glowIntensitySlider;
        [SerializeField] private TMP_Text glowValueText;
        // EV(f-stops) で制御。最終Emission = 2^EV を RGB各成分に適用
        private const float GlowMin = 8f;
        private const float GlowMax = 18f;
        private const float GlowDefault = 12f;
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Header("Background Toggles")]
        [SerializeField] private GameObject baseRoot;
        [SerializeField] private GameObject lightRoot;
        [SerializeField] private GameObject gridRoot;
        [SerializeField] private GameObject audioRoot;
        [SerializeField] private Toggle baseToggle;
        [SerializeField] private Toggle lightToggle;
        [SerializeField] private Toggle gridToggle;
        [SerializeField] private Toggle audioToggle;

        [Header("Input")]
        [SerializeField] private InputActionAsset togglePanelAsset;
        [SerializeField] private string togglePanelActionPath = "Rotation/TogglePanel";
        [SerializeField] private string resetUIPositionActionPath = "Rotation/ResetUIPosition";
        private InputAction _togglePanelAction;
        private InputAction _resetUIPositionAction;

        // パネル初期位置・回転（リセット用）
        private Vector3 _initialLocalPosition;
        private Quaternion _initialLocalRotation;
        private bool _initialPoseStored;

        private void Awake()
        {
            AutoResolvePanelRootIfNeeded();
            StoreInitialPanelPose();
            ApplyPanelVisibility(panelVisibleAtStart);
        }

        /// <summary>HMDカメラの世界位置が playerBaseTransform の世界座標に一致するよう XR Origin を移動する。
        /// camOffset を使った逆算により、HMDの物理オフセット（部屋内位置）を考慮する。回転は触らない。</summary>
        public void ResetPlayerPosition()
        {
            if (playerBaseTransform == null)
            {
                Debug.LogWarning("[RotationSettingsUI] playerBaseTransform 未設定のため座標リセット不可");
                return;
            }
            if (controller == null || controller.PlayerRoot == null)
            {
                Debug.LogWarning("[RotationSettingsUI] PlayerRoot 未解決のため座標リセット不可");
                return;
            }
            Transform head = controller.HeadTransform != null ? controller.HeadTransform
                : (Camera.main != null ? Camera.main.transform : null);
            if (head == null)
            {
                Debug.LogWarning("[RotationSettingsUI] HMDカメラが見つからないため座標リセット不可");
                return;
            }

            Transform origin = controller.PlayerRoot;
            Vector3 camOffset = head.position - origin.position;
            origin.position = playerBaseTransform.position - camOffset;
            Debug.Log($"[RotationSettingsUI] プレイヤー座標リセット: head → {playerBaseTransform.position}");
        }

        /// <summary>panelRoot 未設定時、XR Origin 直下の "UI" GameObject を自動検索して接続。</summary>
        private void AutoResolvePanelRootIfNeeded()
        {
            if (panelRoot != null) return;

            // XR Origin を型解決
            System.Type xrOriginType = System.Type.GetType("Unity.XR.CoreUtils.XROrigin, Unity.XR.CoreUtils");
            if (xrOriginType != null)
            {
                Object origin = FindFirstObjectByType(xrOriginType);
                if (origin is Component comp)
                {
                    Transform uiT = comp.transform.Find("UI");
                    if (uiT != null)
                    {
                        panelRoot = uiT.gameObject;
                        Debug.Log($"[RotationSettingsUI] panelRoot 自動接続: {comp.name}/UI");
                        return;
                    }
                }
            }

            // フォールバック: シーン全体検索
            GameObject globalUI = GameObject.Find("UI");
            if (globalUI != null)
            {
                panelRoot = globalUI;
                Debug.LogWarning("[RotationSettingsUI] panelRoot をシーン全体検索で接続（XR Origin直下に 'UI' が見つからなかった）");
            }
        }

        private void StoreInitialPanelPose()
        {
            if (panelRoot == null || _initialPoseStored) return;
            _initialLocalPosition = panelRoot.transform.localPosition;
            _initialLocalRotation = panelRoot.transform.localRotation;
            _initialPoseStored = true;
        }

        public void ResetPanelPose()
        {
            // ★ panelRoot の値に依存せず、必ず「UI」という名前のGameObjectを動かす（ユーザー要件）
            GameObject uiGo = FindUIGameObject();
            if (uiGo == null)
            {
                Debug.LogError($"[RotationSettingsUI] 移動対象が見つからない。XR Origin直下の 'UI' 配下に '{ResetTargetObjectName}' を置いてください。");
                return;
            }

            Camera mainCam = Camera.main;
            if (mainCam == null)
            {
                Debug.LogWarning("[RotationSettingsUI] Camera.main がnull");
                return;
            }

            Transform head = mainCam.transform;
            Vector3 forwardFlat = head.forward;
            forwardFlat.y = 0f;
            if (forwardFlat.sqrMagnitude < 0.0001f) forwardFlat = Vector3.forward;
            forwardFlat.Normalize();

            Vector3 targetCenter = head.position + forwardFlat * 2.0f;
            Quaternion worldRot = Quaternion.LookRotation(forwardFlat, Vector3.up);

            // UIの「中心」が targetCenter に来るよう pivot補正。
            // RectTransform.position は pivotのワールド座標を指すので、
            // pivotが (0.5, 0.5) でない場合は中心からのオフセット分だけ最終位置を調整する。
            Vector3 finalPos = targetCenter;
            RectTransform rt = uiGo.GetComponent<RectTransform>();
            if (rt != null)
            {
                Vector2 pivot = rt.pivot;
                Vector2 size = rt.sizeDelta;
                Vector3 ls = uiGo.transform.lossyScale;
                Vector3 pivotOffset = worldRot * new Vector3(
                    (pivot.x - 0.5f) * size.x * ls.x,
                    (pivot.y - 0.5f) * size.y * ls.y,
                    0f);
                finalPos = targetCenter + pivotOffset;
            }

            uiGo.transform.SetPositionAndRotation(finalPos, worldRot);
            Debug.Log($"[RotationSettingsUI] 'UI' を HMD前方2m に移動。center={targetCenter}, finalPos={finalPos}, pivot={(rt != null ? rt.pivot.ToString() : "no RT")}");
        }

        // リセット時に動かす対象オブジェクトの名前（"UI"配下を再帰検索）
        private const string ResetTargetObjectName = "Spatial Panel Manipulator UI Examples";

        private GameObject FindUIGameObject()
        {
            // 1. XR Origin直下の "UI" を探す
            GameObject uiRoot = null;
            System.Type xrOriginType = System.Type.GetType("Unity.XR.CoreUtils.XROrigin, Unity.XR.CoreUtils");
            if (xrOriginType != null)
            {
                Object origin = FindFirstObjectByType(xrOriginType);
                if (origin is Component comp)
                {
                    Transform uiT = comp.transform.Find("UI");
                    if (uiT != null) uiRoot = uiT.gameObject;
                }
            }
            if (uiRoot == null) uiRoot = GameObject.Find("UI");
            if (uiRoot == null) return null;

            // 2. "UI" 配下から "Spatial Panel Manipulator UI Examples" を再帰検索
            Transform target = FindChildRecursive(uiRoot.transform, ResetTargetObjectName);
            return target != null ? target.gameObject : null;
        }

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

        private void ApplyPanelVisibility(bool show)
        {
            // SetActive ではなく CanvasGroup で制御。
            // panelRoot を Inactive にすると、その子の RotationSettingsUI 自身も死ぬ場合があるため。
            if (panelCanvasGroup != null)
            {
                panelCanvasGroup.alpha = show ? 1f : 0f;
                panelCanvasGroup.blocksRaycasts = show;
                panelCanvasGroup.interactable = show;
            }
            else if (panelRoot != null)
            {
                // フォールバック: CanvasGroup未設定ならSetActiveで制御
                panelRoot.SetActive(show);
            }
        }

        private bool IsPanelVisible()
        {
            if (panelCanvasGroup != null) return panelCanvasGroup.alpha > 0.5f;
            if (panelRoot != null) return panelRoot.activeSelf;
            return false;
        }

        private void OnEnable()
        {
            if (controller == null) return;

            ConfigureSlider(accelerationSlider, controller.Acceleration);
            ConfigureSlider(maxSpeedSlider, controller.MaxSpeed);
            ConfigureSlider(constantSpeedSlider, controller.ConstantSpeed);

            UpdateValueText(accelValueText, accelerationSlider);
            UpdateValueText(maxSpeedValueText, maxSpeedSlider);
            UpdateValueText(constSpeedValueText, constantSpeedSlider);

            UpdateTargetLabel();
            UpdateModeLabel();
            UpdateModeGroupVisibility();

            BindTextToggleButtons();
            BindSliders();
            BindStepButtons();
            BindResetPositionButton();

            ResolveTogglePanelAction();
            if (_togglePanelAction != null)
            {
                _togglePanelAction.performed += OnTogglePanelPerformed;
                if (!_togglePanelAction.enabled) _togglePanelAction.Enable();
            }
            if (_resetUIPositionAction != null)
            {
                _resetUIPositionAction.performed += OnResetUIPositionPerformed;
                if (!_resetUIPositionAction.enabled) _resetUIPositionAction.Enable();
            }

            BindBackgroundToggles();
            BindGlowSlider();
        }

        private void OnResetUIPositionPerformed(InputAction.CallbackContext ctx)
        {
            Debug.Log($"[RotationSettingsUI] ResetUIPosition pressed (control: {ctx.control?.path})");
            ResetPanelPose();
        }

        private void BindBackgroundToggles()
        {
            // audioRoot 未設定なら自動検索（"Audio" GameObject）
            if (audioRoot == null) audioRoot = GameObject.Find("Audio");

            if (baseToggle != null)
            {
                if (baseRoot != null) baseToggle.SetIsOnWithoutNotify(baseRoot.activeSelf);
                baseToggle.onValueChanged.AddListener(OnBaseToggleChanged);
            }
            if (lightToggle != null)
            {
                if (lightRoot != null) lightToggle.SetIsOnWithoutNotify(lightRoot.activeSelf);
                lightToggle.onValueChanged.AddListener(OnLightToggleChanged);
            }
            if (gridToggle != null)
            {
                if (gridRoot != null) gridToggle.SetIsOnWithoutNotify(gridRoot.activeSelf);
                gridToggle.onValueChanged.AddListener(OnGridToggleChanged);
            }
            if (audioToggle != null)
            {
                if (audioRoot != null) audioToggle.SetIsOnWithoutNotify(audioRoot.activeSelf);
                audioToggle.onValueChanged.AddListener(OnAudioToggleChanged);
            }
        }

        private void UnbindBackgroundToggles()
        {
            if (baseToggle != null) baseToggle.onValueChanged.RemoveListener(OnBaseToggleChanged);
            if (lightToggle != null) lightToggle.onValueChanged.RemoveListener(OnLightToggleChanged);
            if (gridToggle != null) gridToggle.onValueChanged.RemoveListener(OnGridToggleChanged);
            if (audioToggle != null) audioToggle.onValueChanged.RemoveListener(OnAudioToggleChanged);
        }

        private void BindGlowSlider()
        {
            if (glowIntensitySlider == null) return;
            glowIntensitySlider.minValue = GlowMin;
            glowIntensitySlider.maxValue = GlowMax;
            glowIntensitySlider.wholeNumbers = false;
            float initial = GlowDefault;
            if (glowMaterial != null && glowMaterial.HasProperty(EmissionColorId))
            {
                Color c = glowMaterial.GetColor(EmissionColorId);
                float max = Mathf.Max(c.maxColorComponent, 0.0001f);
                float ev = Mathf.Log(max, 2f);
                initial = Mathf.Clamp(ev, GlowMin, GlowMax);
            }
            glowIntensitySlider.SetValueWithoutNotify(initial);
            ApplyGlowIntensity(initial);
            UpdateGlowText();
            glowIntensitySlider.onValueChanged.AddListener(OnGlowSliderChanged);
        }

        private void UnbindGlowSlider()
        {
            if (glowIntensitySlider != null) glowIntensitySlider.onValueChanged.RemoveListener(OnGlowSliderChanged);
        }

        private void OnGlowSliderChanged(float v)
        {
            ApplyGlowIntensity(v);
            UpdateGlowText();
        }

        private void ApplyGlowIntensity(float ev)
        {
            if (glowMaterial == null) return;
            float linear = Mathf.Pow(2f, ev);
            glowMaterial.SetColor(EmissionColorId, new Color(linear, linear, linear, 1f));
        }

        private void UpdateGlowText()
        {
            if (glowValueText == null || glowIntensitySlider == null) return;
            glowValueText.text = $"{glowIntensitySlider.value:0.0}";
        }

        private void OnBaseToggleChanged(bool isOn) { if (baseRoot != null) baseRoot.SetActive(isOn); }
        private void OnLightToggleChanged(bool isOn) { if (lightRoot != null) lightRoot.SetActive(isOn); }
        private void OnGridToggleChanged(bool isOn) { if (gridRoot != null) gridRoot.SetActive(isOn); }
        private void OnAudioToggleChanged(bool isOn) { if (audioRoot != null) audioRoot.SetActive(isOn); }

        private void ResolveTogglePanelAction()
        {
            if (togglePanelAsset == null)
            {
                Debug.LogError("[RotationSettingsUI] togglePanelAsset 未設定。Inspectorで Asset を割当ててください。");
                return;
            }
            _togglePanelAction = togglePanelAsset.FindAction(togglePanelActionPath, throwIfNotFound: false);
            if (_togglePanelAction == null)
                Debug.LogError($"[RotationSettingsUI] アクション未解決: {togglePanelActionPath}");

            _resetUIPositionAction = togglePanelAsset.FindAction(resetUIPositionActionPath, throwIfNotFound: false);
            if (_resetUIPositionAction == null)
                Debug.LogError($"[RotationSettingsUI] アクション未解決: {resetUIPositionActionPath}");
            else
                Debug.Log($"[RotationSettingsUI] ResetUIPositionAction OK. bindings: {_resetUIPositionAction.bindings.Count}");
        }

        private void OnDisable()
        {
            UnbindTextToggleButtons();
            UnbindSliders();
            UnbindStepButtons();
            UnbindBackgroundToggles();
            UnbindGlowSlider();
            UnbindResetPositionButton();

            if (_togglePanelAction != null)
            {
                _togglePanelAction.performed -= OnTogglePanelPerformed;
            }
            if (_resetUIPositionAction != null)
            {
                _resetUIPositionAction.performed -= OnResetUIPositionPerformed;
            }
        }

        private static void ConfigureSlider(Slider slider, float initialDeg)
        {
            if (slider == null) return;
            slider.wholeNumbers = true;
            slider.minValue = 0;
            slider.maxValue = SliderMax;
            slider.SetValueWithoutNotify(Mathf.Round(Mathf.Clamp(initialDeg, 0f, MaxDeg) / SliderStepDeg));
        }

        private void BindResetPositionButton()
        {
            if (resetPositionButton != null) resetPositionButton.onClick.AddListener(ResetPlayerPosition);
        }

        private void UnbindResetPositionButton()
        {
            if (resetPositionButton != null) resetPositionButton.onClick.RemoveListener(ResetPlayerPosition);
        }

        private void BindTextToggleButtons()
        {
            if (targetToggleButton != null) targetToggleButton.onClick.AddListener(CycleTarget);
            if (modeToggleButton != null) modeToggleButton.onClick.AddListener(CycleMode);
        }

        private void UnbindTextToggleButtons()
        {
            if (targetToggleButton != null) targetToggleButton.onClick.RemoveListener(CycleTarget);
            if (modeToggleButton != null) modeToggleButton.onClick.RemoveListener(CycleMode);
        }

        private void CycleTarget()
        {
            controller.Target = controller.Target == RotationTarget.Player
                ? RotationTarget.World
                : RotationTarget.Player;
            UpdateTargetLabel();
        }

        private void CycleMode()
        {
            controller.Mode = controller.Mode == RotationMode.Acceleration
                ? RotationMode.ConstantSpeed
                : RotationMode.Acceleration;
            UpdateModeLabel();
            UpdateModeGroupVisibility();
        }

        private void UpdateTargetLabel()
        {
            if (targetLabel == null) return;
            targetLabel.text = controller.Target == RotationTarget.Player ? "プレイヤー" : "背景";
        }

        private void UpdateModeLabel()
        {
            if (modeLabel == null) return;
            modeLabel.text = controller.Mode == RotationMode.Acceleration ? "加速" : "一定速";
        }

        private void BindSliders()
        {
            if (accelerationSlider != null) accelerationSlider.onValueChanged.AddListener(OnAccelerationSliderChanged);
            if (maxSpeedSlider != null) maxSpeedSlider.onValueChanged.AddListener(OnMaxSpeedSliderChanged);
            if (constantSpeedSlider != null) constantSpeedSlider.onValueChanged.AddListener(OnConstantSpeedSliderChanged);
        }

        private void UnbindSliders()
        {
            if (accelerationSlider != null) accelerationSlider.onValueChanged.RemoveListener(OnAccelerationSliderChanged);
            if (maxSpeedSlider != null) maxSpeedSlider.onValueChanged.RemoveListener(OnMaxSpeedSliderChanged);
            if (constantSpeedSlider != null) constantSpeedSlider.onValueChanged.RemoveListener(OnConstantSpeedSliderChanged);
        }

        private void BindStepButtons()
        {
            if (accelDecButton != null) accelDecButton.onClick.AddListener(() => StepSlider(accelerationSlider, -ButtonStepUnits));
            if (accelIncButton != null) accelIncButton.onClick.AddListener(() => StepSlider(accelerationSlider, +ButtonStepUnits));
            if (maxSpeedDecButton != null) maxSpeedDecButton.onClick.AddListener(() => StepSlider(maxSpeedSlider, -ButtonStepUnits));
            if (maxSpeedIncButton != null) maxSpeedIncButton.onClick.AddListener(() => StepSlider(maxSpeedSlider, +ButtonStepUnits));
            if (constSpeedDecButton != null) constSpeedDecButton.onClick.AddListener(() => StepSlider(constantSpeedSlider, -ButtonStepUnits));
            if (constSpeedIncButton != null) constSpeedIncButton.onClick.AddListener(() => StepSlider(constantSpeedSlider, +ButtonStepUnits));
        }

        private void UnbindStepButtons()
        {
            if (accelDecButton != null) accelDecButton.onClick.RemoveAllListeners();
            if (accelIncButton != null) accelIncButton.onClick.RemoveAllListeners();
            if (maxSpeedDecButton != null) maxSpeedDecButton.onClick.RemoveAllListeners();
            if (maxSpeedIncButton != null) maxSpeedIncButton.onClick.RemoveAllListeners();
            if (constSpeedDecButton != null) constSpeedDecButton.onClick.RemoveAllListeners();
            if (constSpeedIncButton != null) constSpeedIncButton.onClick.RemoveAllListeners();
        }

        private static void StepSlider(Slider slider, int delta)
        {
            if (slider == null) return;
            slider.value = Mathf.Clamp(slider.value + delta, slider.minValue, slider.maxValue);
        }

        private void OnAccelerationSliderChanged(float v)
        {
            controller.Acceleration = v * SliderStepDeg;
            UpdateValueText(accelValueText, accelerationSlider);
        }

        private void OnMaxSpeedSliderChanged(float v)
        {
            controller.MaxSpeed = v * SliderStepDeg;
            UpdateValueText(maxSpeedValueText, maxSpeedSlider);
        }

        private void OnConstantSpeedSliderChanged(float v)
        {
            controller.ConstantSpeed = v * SliderStepDeg;
            UpdateValueText(constSpeedValueText, constantSpeedSlider);
        }

        private static void UpdateValueText(TMP_Text text, Slider slider)
        {
            if (text == null || slider == null) return;
            text.text = $"{slider.value * SliderStepDeg:0}";
        }

        private void UpdateModeGroupVisibility()
        {
            bool isAccel = controller.Mode == RotationMode.Acceleration;
            if (accelerationGroupRoot != null) accelerationGroupRoot.SetActive(isAccel);
            if (constantSpeedGroupRoot != null) constantSpeedGroupRoot.SetActive(!isAccel);
        }

        private void OnTogglePanelPerformed(InputAction.CallbackContext ctx) => TogglePanel();

        public void TogglePanel()
        {
            ApplyPanelVisibility(!IsPanelVisible());
        }
    }
}
