using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IVRC_Kaiten
{
    /// <summary>
    /// 音声検証用サイドパネルの制御。
    /// - AudioSource の位置を PlayerBaseTransform から指定距離・指定方向に配置
    /// - プレイヤー頭の向きと音源方向の角度関係に応じて音量を変調
    ///   (前後にあるときは frontBack 音量、横(耳)にあるときは ear 音量に近づく)
    /// </summary>
    public class AudioSettingsUI : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private RotationController controller;
        [SerializeField] private Transform playerBaseTransform;
        [Tooltip("AudioSource 本体。distanceスライダーは AudioSource.transform.position を直接動かす (音が鳴る位置と視覚が一致するため)")]
        [SerializeField] private AudioSource audioSource;
        [Tooltip("視覚マーカー (Capsule など)。AudioSource と同じ位置に強制同期する。null可")]
        [SerializeField] private Transform visualMarkerTransform;

        [Header("UI: Distance")]
        [SerializeField] private Slider distanceSlider;
        [SerializeField] private TMP_Text distanceValueText;
        [SerializeField] private Button distanceDecButton;
        [SerializeField] private Button distanceIncButton;

        [Header("UI: Ear Volume (横/側方の音量)")]
        [SerializeField] private Slider earVolumeSlider;
        [SerializeField] private TMP_Text earVolumeValueText;
        [SerializeField] private Button earDecButton;
        [SerializeField] private Button earIncButton;

        [Header("UI: Front/Back Volume (前後の音量)")]
        [SerializeField] private Slider frontBackVolumeSlider;
        [SerializeField] private TMP_Text frontBackVolumeValueText;
        [SerializeField] private Button frontBackDecButton;
        [SerializeField] private Button frontBackIncButton;

        [Header("UI: Pitch (再生速度=音程)")]
        [SerializeField] private Slider pitchSlider;
        [SerializeField] private TMP_Text pitchValueText;
        [SerializeField] private Button pitchDecButton;
        [SerializeField] private Button pitchIncButton;

        [Header("UI: Spatial Blend (2D⇔3D)")]
        [SerializeField] private Slider spatialBlendSlider;
        [SerializeField] private TMP_Text spatialBlendValueText;
        [SerializeField] private Button spatialBlendDecButton;
        [SerializeField] private Button spatialBlendIncButton;

        // 距離レンジ (m)。初期値は Awake で初期音源距離をキャプチャして上書き
        private const float DistanceMin = 0.1f;
        private const float DistanceMax = 3f;
        // 音量レンジ
        private const float VolumeMin = 0f;
        private const float VolumeMax = 1f;
        private const float EarDefault = 0.7f;
        private const float FrontBackDefault = 0.5f;
        // ピッチレンジ (Unity AudioSource.pitch は 0.5〜2.0 が実用範囲)
        private const float PitchMin = 0.5f;
        private const float PitchMax = 2f;
        private const float PitchDefault = 1f;
        // Spatial Blend (0=2D, 1=3D)
        private const float SpatialBlendMin = 0f;
        private const float SpatialBlendMax = 1f;
        private const float SpatialBlendDefault = 1f;  // デフォルト 3D マックス
        // ステップ
        private const float DistanceStep = 0.5f;
        private const float VolumeStep = 0.05f;
        private const float PitchStep = 0.1f;
        private const float SpatialBlendStep = 0.1f;

        private float _currentDistance = 1f;
        private float _currentEarVolume = EarDefault;
        private float _currentFrontBackVolume = FrontBackDefault;
        private float _currentPitch = PitchDefault;
        private float _currentSpatialBlend = SpatialBlendDefault;  // 起動時に 3D マックス強制

        // 完全 World 固定の直線を定義:
        //   起点 = 初期 PlayerBase の XZ (Y は初期 audio Y 固定)
        //   方向 = 初期 PlayerBase→初期 audio の XZ正規化方向
        //   audio 位置 = 起点 + 方向 * 現在距離
        // PB がその後動いても線は固定。WorldRoot 回転で audio が引きずられても LateUpdate で強制復帰。
        private Vector3 _audioDirectionFromBase = Vector3.forward;
        private Vector3 _initialBasePosXZ;
        private float _initialDistance;
        private float _initialAudioY;
        private bool _initialPoseCaptured;

        private void Awake()
        {
            CaptureInitialAudioPose();
        }

        /// <summary>PlayerBaseTransform と AudioContainer の初期位置から、移動方向と初期距離を記録。
        /// distance スライダーは「PlayerBase から初期音源を通る直線上」を移動するようになる。</summary>
        private void CaptureInitialAudioPose()
        {
            if (_initialPoseCaptured) return;
            if (audioSource == null || playerBaseTransform == null)
            {
                if (!_captureFailedLogged)
                {
                    _captureFailedLogged = true;
                    Debug.LogWarning($"[AudioSettingsUI] capture失敗 (refs不足): " +
                        $"audioSource={(audioSource != null ? audioSource.name : "NULL")}, " +
                        $"playerBase={(playerBaseTransform != null ? playerBaseTransform.name : "NULL")}");
                }
                return;
            }
            // AudioSource.transform.position が音の鳴る実位置 (= 視覚位置)。これを基準にする。
            Vector3 audioPos = audioSource.transform.position;
            Vector3 basePos = playerBaseTransform.position;
            _initialBasePosXZ = new Vector3(basePos.x, 0f, basePos.z);
            // 水平面 (XZ) のみで方向と距離を計算。Y は初期 audio Y で固定
            Vector3 deltaXZ = new Vector3(audioPos.x - basePos.x, 0f, audioPos.z - basePos.z);
            _initialDistance = deltaXZ.magnitude;
            _initialAudioY = audioPos.y;
            if (_initialDistance > 0.0001f)
            {
                _audioDirectionFromBase = deltaXZ / _initialDistance;
            }
            else
            {
                Vector3 fwdXZ = playerBaseTransform.forward;
                fwdXZ.y = 0f;
                _audioDirectionFromBase = fwdXZ.sqrMagnitude > 0.0001f ? fwdXZ.normalized : Vector3.forward;
                Debug.LogWarning($"[AudioSettingsUI] 初期水平距離がほぼ0 ({_initialDistance:F4}m) → forward fallback使用: {_audioDirectionFromBase}");
            }
            _currentDistance = _initialDistance;
            _initialPoseCaptured = true;
            Debug.Log($"[AudioSettingsUI] capture成功: audioSourcePos={audioPos}, basePos={basePos}, deltaXZ={deltaXZ}, dir={_audioDirectionFromBase}, dist={_initialDistance:F3}m (水平), audioY固定={_initialAudioY:F3}");
        }

        private bool _captureFailedLogged;

        private void OnEnable()
        {
            if (!_initialPoseCaptured) CaptureInitialAudioPose();
            // 起動時に spatialBlend をデフォルト (3D マックス) に強制
            _currentSpatialBlend = SpatialBlendDefault;
            if (audioSource != null) audioSource.spatialBlend = _currentSpatialBlend;

            ConfigureSliderRange(distanceSlider, DistanceMin, DistanceMax, _currentDistance);
            ConfigureSliderRange(earVolumeSlider, VolumeMin, VolumeMax, _currentEarVolume);
            ConfigureSliderRange(frontBackVolumeSlider, VolumeMin, VolumeMax, _currentFrontBackVolume);
            ConfigureSliderRange(pitchSlider, PitchMin, PitchMax, _currentPitch);
            ConfigureSliderRange(spatialBlendSlider, SpatialBlendMin, SpatialBlendMax, _currentSpatialBlend);

            if (distanceSlider != null) distanceSlider.onValueChanged.AddListener(OnDistanceChanged);
            if (earVolumeSlider != null) earVolumeSlider.onValueChanged.AddListener(OnEarVolumeChanged);
            if (frontBackVolumeSlider != null) frontBackVolumeSlider.onValueChanged.AddListener(OnFrontBackVolumeChanged);
            if (pitchSlider != null) pitchSlider.onValueChanged.AddListener(OnPitchChanged);
            if (spatialBlendSlider != null) spatialBlendSlider.onValueChanged.AddListener(OnSpatialBlendChanged);

            BindStepButton(distanceDecButton, distanceSlider, -DistanceStep);
            BindStepButton(distanceIncButton, distanceSlider, +DistanceStep);
            BindStepButton(earDecButton, earVolumeSlider, -VolumeStep);
            BindStepButton(earIncButton, earVolumeSlider, +VolumeStep);
            BindStepButton(frontBackDecButton, frontBackVolumeSlider, -VolumeStep);
            BindStepButton(frontBackIncButton, frontBackVolumeSlider, +VolumeStep);
            BindStepButton(pitchDecButton, pitchSlider, -PitchStep);
            BindStepButton(pitchIncButton, pitchSlider, +PitchStep);
            BindStepButton(spatialBlendDecButton, spatialBlendSlider, -SpatialBlendStep);
            BindStepButton(spatialBlendIncButton, spatialBlendSlider, +SpatialBlendStep);

            // 初期ピッチを AudioSource に即適用
            if (audioSource != null) audioSource.pitch = _currentPitch;

            UpdateDistanceText();
            UpdateEarVolumeText();
            UpdateFrontBackVolumeText();
            UpdatePitchText();
            UpdateSpatialBlendText();
        }

        private void OnDisable()
        {
            if (distanceSlider != null) distanceSlider.onValueChanged.RemoveListener(OnDistanceChanged);
            if (earVolumeSlider != null) earVolumeSlider.onValueChanged.RemoveListener(OnEarVolumeChanged);
            if (frontBackVolumeSlider != null) frontBackVolumeSlider.onValueChanged.RemoveListener(OnFrontBackVolumeChanged);
            if (pitchSlider != null) pitchSlider.onValueChanged.RemoveListener(OnPitchChanged);
            if (spatialBlendSlider != null) spatialBlendSlider.onValueChanged.RemoveListener(OnSpatialBlendChanged);

            if (distanceDecButton != null) distanceDecButton.onClick.RemoveAllListeners();
            if (distanceIncButton != null) distanceIncButton.onClick.RemoveAllListeners();
            if (earDecButton != null) earDecButton.onClick.RemoveAllListeners();
            if (earIncButton != null) earIncButton.onClick.RemoveAllListeners();
            if (frontBackDecButton != null) frontBackDecButton.onClick.RemoveAllListeners();
            if (frontBackIncButton != null) frontBackIncButton.onClick.RemoveAllListeners();
            if (pitchDecButton != null) pitchDecButton.onClick.RemoveAllListeners();
            if (pitchIncButton != null) pitchIncButton.onClick.RemoveAllListeners();
            if (spatialBlendDecButton != null) spatialBlendDecButton.onClick.RemoveAllListeners();
            if (spatialBlendIncButton != null) spatialBlendIncButton.onClick.RemoveAllListeners();
        }

        private bool _missingRefLogged;

        private void Update()
        {
            UpdateAudioVolume();
        }

        // 位置は LateUpdate で確定 (RotationController が WorldRoot を回した後に強制復帰させる)
        private void LateUpdate()
        {
            UpdateAudioPosition();
        }

        /// <summary>audioContainerTransform を「PlayerBase から初期音源座標を通る直線」上の指定距離に配置。
        /// _audioDirectionFromBase は初期キャプチャ時に固定されているので、PlayerBase が移動しても
        /// 方向は不変、距離だけ slider で動く。</summary>
        private void UpdateAudioPosition()
        {
            if (!_initialPoseCaptured) CaptureInitialAudioPose();
            if (audioSource == null)
            {
                LogMissingRefOnce();
                return;
            }
            if (!_initialPoseCaptured) return;

            // World 完全固定の線: 起点は初期 PlayerBase の XZ、方向は初期キャプチャ時の XZ 方向、Y は初期 audio Y
            Vector3 newPos = new Vector3(
                _initialBasePosXZ.x + _audioDirectionFromBase.x * _currentDistance,
                _initialAudioY,
                _initialBasePosXZ.z + _audioDirectionFromBase.z * _currentDistance);
            audioSource.transform.position = newPos;
            // 視覚マーカー (Capsule 等) を音源と同じ位置に強制同期。視覚位置 == 実音源位置 == 線の終端
            if (visualMarkerTransform != null) visualMarkerTransform.position = newPos;

            // Scene View: 黄=移動可能ライン全長、赤=現在の音源位置
            Vector3 lineStart = new Vector3(_initialBasePosXZ.x, _initialAudioY, _initialBasePosXZ.z);
            Debug.DrawLine(lineStart, lineStart + _audioDirectionFromBase * DistanceMax, Color.yellow);
            Debug.DrawLine(lineStart, newPos, Color.red);
        }

        private void LogMissingRefOnce()
        {
            if (_missingRefLogged) return;
            _missingRefLogged = true;
            Debug.LogWarning(
                $"[AudioSettingsUI] 参照不足: " +
                $"playerBase={(playerBaseTransform != null ? playerBaseTransform.name : "NULL")}, " +
                $"audioSource={(audioSource != null ? audioSource.name : "NULL")}");
        }

        /// <summary>音源と頭の相対角に応じて音量を線形補間。
        /// dot=±1 (前後一致) → frontBack 音量、dot=0 (耳の線) → ear 音量。abs を使って前後対称。</summary>
        private void UpdateAudioVolume()
        {
            if (audioSource == null) return;
            Transform head = controller != null ? controller.HeadTransform : null;
            if (head == null && Camera.main != null) head = Camera.main.transform;
            if (head == null) return;

            Vector3 toAudio = audioSource.transform.position - head.position;
            toAudio.y = 0f;
            if (toAudio.sqrMagnitude < 0.0001f) { audioSource.volume = _currentFrontBackVolume; return; }
            toAudio.Normalize();

            Vector3 fwd = head.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) return;
            fwd.Normalize();

            float dotAbs = Mathf.Abs(Vector3.Dot(toAudio, fwd));  // 0=耳, 1=前後
            audioSource.volume = Mathf.Lerp(_currentEarVolume, _currentFrontBackVolume, dotAbs);
        }

        // ============ Slider Handlers ============

        private void OnDistanceChanged(float v) { _currentDistance = v; UpdateDistanceText(); }
        private void OnEarVolumeChanged(float v) { _currentEarVolume = v; UpdateEarVolumeText(); }
        private void OnFrontBackVolumeChanged(float v) { _currentFrontBackVolume = v; UpdateFrontBackVolumeText(); }
        private void OnPitchChanged(float v)
        {
            _currentPitch = v;
            if (audioSource != null) audioSource.pitch = v;
            UpdatePitchText();
        }
        private void OnSpatialBlendChanged(float v)
        {
            _currentSpatialBlend = v;
            if (audioSource != null) audioSource.spatialBlend = v;
            UpdateSpatialBlendText();
        }

        private void UpdateDistanceText()
        {
            if (distanceValueText == null) return;
            distanceValueText.text = $"{_currentDistance:0.0} m";
        }
        private void UpdateEarVolumeText()
        {
            if (earVolumeValueText == null) return;
            earVolumeValueText.text = $"{_currentEarVolume * 100f:0}%";
        }
        private void UpdateFrontBackVolumeText()
        {
            if (frontBackVolumeValueText == null) return;
            frontBackVolumeValueText.text = $"{_currentFrontBackVolume * 100f:0}%";
        }
        private void UpdatePitchText()
        {
            if (pitchValueText == null) return;
            pitchValueText.text = $"{_currentPitch:0.00}x";
        }
        private void UpdateSpatialBlendText()
        {
            if (spatialBlendValueText == null) return;
            // 0=2D, 1=3D, 中間値は % で表示
            string label;
            if (_currentSpatialBlend <= 0.001f) label = "2D";
            else if (_currentSpatialBlend >= 0.999f) label = "3D";
            else label = $"{_currentSpatialBlend * 100f:0}% 3D";
            spatialBlendValueText.text = label;
        }

        // ============ Helpers ============

        private static void ConfigureSliderRange(Slider slider, float min, float max, float value)
        {
            if (slider == null) return;
            slider.wholeNumbers = false;
            slider.minValue = min;
            slider.maxValue = max;
            slider.SetValueWithoutNotify(Mathf.Clamp(value, min, max));
        }

        private static void BindStepButton(Button btn, Slider slider, float delta)
        {
            if (btn == null || slider == null) return;
            btn.onClick.AddListener(() =>
            {
                slider.value = Mathf.Clamp(slider.value + delta, slider.minValue, slider.maxValue);
            });
        }
    }
}
