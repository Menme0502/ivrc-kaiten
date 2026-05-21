using UnityEngine;
using UnityEngine.InputSystem;

namespace IVRC_Kaiten
{
    public enum RotationMode
    {
        Acceleration,
        ConstantSpeed,
    }

    public enum RotationTarget
    {
        Player,
        World,
    }

    public class RotationController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform playerRoot;
        [SerializeField] private Transform worldRoot;
        [SerializeField] private Transform headTransform;

        [Header("Input")]
        [SerializeField] private InputActionAsset rotationInputAsset;
        [SerializeField] private string leftThumbstickPath = "Rotation/LeftThumbstick";
        [SerializeField] private string rightThumbstickPath = "Rotation/RightThumbstick";
        [SerializeField] private string emergencyStopPath = "Rotation/EmergencyStop";

        private InputAction _leftThumbstick;
        private InputAction _rightThumbstick;
        private InputAction _emergencyStop;

        [Header("Disable Default Locomotion Action Maps")]
        [SerializeField] private InputActionAsset xriDefaultActions;
        [SerializeField] private string[] actionMapsToDisable = {
            "XRI Left Locomotion", "XRI Right Locomotion"
        };

        [Header("Mode & Target")]
        [SerializeField] private RotationMode mode = RotationMode.Acceleration;
        [SerializeField] private RotationTarget target = RotationTarget.Player;

        [Header("Parameters (deg/s, deg/s^2)")]
        [Range(0f, 1080f)]
        [SerializeField] private float acceleration = 360f;
        [Range(0f, 1080f)]
        [SerializeField] private float maxSpeed = 360f;
        [Range(0f, 1080f)]
        [SerializeField] private float constantSpeed = 180f;

        [Header("Input Settings")]
        // UI操作中に手が触れた程度の微小傾きで回転が発動するのを抑制するため、十分大きめのデッドゾーンを取る。
        [Range(0f, 0.7f)]
        [SerializeField] private float deadzone = 0.35f;

        private float currentAngularVelocity;
        private bool inputLockedUntilRelease;

        public Transform PlayerRoot => playerRoot;
        public Transform HeadTransform => headTransform;

        public RotationMode Mode { get => mode; set => mode = value; }
        public RotationTarget Target
        {
            get => target;
            set
            {
                if (target == value) return;
                currentAngularVelocity = 0f;
                target = value;
            }
        }
        public float Acceleration { get => acceleration; set => acceleration = Mathf.Clamp(value, 0f, 1080f); }
        public float MaxSpeed { get => maxSpeed; set => maxSpeed = Mathf.Clamp(value, 0f, 1080f); }
        public float ConstantSpeed { get => constantSpeed; set => constantSpeed = Mathf.Clamp(value, 0f, 1080f); }

        public float CurrentAngularVelocity => currentAngularVelocity;

        private void OnEnable()
        {
            ResolveActions();
            EnableAction(_leftThumbstick);
            EnableAction(_rightThumbstick);
            EnableAction(_emergencyStop);
            RemoveXRIDefaultFromInputActionManagers();
            DisableConflictingActionMaps();
        }

        private void ResolveActions()
        {
            if (rotationInputAsset == null)
            {
                Debug.LogError("[RotationController] rotationInputAsset が未設定。Inspector で IVRC_Kaiten_Actions.inputactions を割当ててください。");
                return;
            }
            _leftThumbstick = rotationInputAsset.FindAction(leftThumbstickPath, throwIfNotFound: false);
            _rightThumbstick = rotationInputAsset.FindAction(rightThumbstickPath, throwIfNotFound: false);
            _emergencyStop = rotationInputAsset.FindAction(emergencyStopPath, throwIfNotFound: false);

            if (_leftThumbstick == null) Debug.LogError($"[RotationController] アクション未解決: {leftThumbstickPath}");
            if (_rightThumbstick == null) Debug.LogError($"[RotationController] アクション未解決: {rightThumbstickPath}");
            if (_emergencyStop == null) Debug.LogError($"[RotationController] アクション未解決: {emergencyStopPath}");

            Debug.Log($"[RotationController] Resolved: left={(_leftThumbstick != null ? "OK" : "NULL")}, " +
                      $"right={(_rightThumbstick != null ? "OK" : "NULL")}, " +
                      $"stop={(_emergencyStop != null ? "OK" : "NULL")}, " +
                      $"playerRoot={(playerRoot != null ? playerRoot.name : "NULL")}, " +
                      $"worldRoot={(worldRoot != null ? worldRoot.name : "NULL")}, " +
                      $"head={(headTransform != null ? headTransform.name : "NULL")}");
        }

        // テンプレが何度 Enable し直しても確実に Disable し続けるため、毎フレーム強制
        private void LateUpdate()
        {
            DisableConflictingActionMaps();
        }

        private void DisableConflictingActionMaps()
        {
            if (xriDefaultActions == null || actionMapsToDisable == null) return;
            foreach (string mapName in actionMapsToDisable)
            {
                InputActionMap map = xriDefaultActions.FindActionMap(mapName);
                if (map != null && map.enabled) map.Disable();
            }
        }

        // シーン内の InputActionManager から XRI Default Input Actions を除外。
        // これで InputActionManager 起動時の自動 Enable から外れる。
        private void RemoveXRIDefaultFromInputActionManagers()
        {
            if (xriDefaultActions == null) return;
            System.Type managerType = System.Type.GetType(
                "UnityEngine.XR.Interaction.Toolkit.Inputs.InputActionManager, Unity.XR.Interaction.Toolkit");
            if (managerType == null) return;

            var managers = FindObjectsByType(managerType, FindObjectsSortMode.None);
            int removedCount = 0;
            var field = managerType.GetField("actionAssets",
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic);
            if (field == null) return;

            foreach (var mgr in managers)
            {
                var list = field.GetValue(mgr) as System.Collections.Generic.List<InputActionAsset>;
                if (list != null && list.Remove(xriDefaultActions)) removedCount++;
            }
            if (removedCount > 0)
                Debug.Log($"[IVRC_Kaiten] Removed XRI Default from {removedCount} InputActionManager(s).");
        }

        private void OnDisable()
        {
            DisableAction(_leftThumbstick);
            DisableAction(_rightThumbstick);
            DisableAction(_emergencyStop);
        }

        private float _logStickX;
        private float _logVel;

        private void Update()
        {
            float rawStickX = ReadStickX();
            float stickX = rawStickX;

            if (_emergencyStop != null && _emergencyStop.WasPressedThisFrame())
            {
                Debug.Log("[RotationController] EmergencyStop pressed");
                EmergencyStop();
            }

            if (inputLockedUntilRelease)
            {
                if (Mathf.Abs(stickX) < deadzone) inputLockedUntilRelease = false;
                else stickX = 0f;
            }

            if (Mathf.Abs(stickX) < deadzone) stickX = 0f;

            UpdateAngularVelocity(stickX, Time.deltaTime);

            // 状態が変化した時だけログ出力（スパムを防ぐ）
            if (Mathf.Abs(rawStickX - _logStickX) > 0.05f)
            {
                Debug.Log($"[RotationController] stick={rawStickX:F2} (deadzoned={stickX:F2}) vel={currentAngularVelocity:F1} mode={mode} target={target}");
                _logStickX = rawStickX;
            }
            if (Mathf.Abs(currentAngularVelocity - _logVel) > 1f)
            {
                _logVel = currentAngularVelocity;
            }

            ApplyRotation(Time.deltaTime);
        }

        private float ReadStickX()
        {
            float left = _leftThumbstick != null
                ? _leftThumbstick.ReadValue<Vector2>().x
                : 0f;
            float right = _rightThumbstick != null
                ? _rightThumbstick.ReadValue<Vector2>().x
                : 0f;
            return Mathf.Abs(left) >= Mathf.Abs(right) ? left : right;
        }

        private void UpdateAngularVelocity(float stickX, float dt)
        {
            switch (mode)
            {
                case RotationMode.Acceleration:
                    UpdateAcceleration(stickX, dt);
                    break;
                case RotationMode.ConstantSpeed:
                    UpdateConstantSpeed(stickX);
                    break;
            }
        }

        private void UpdateAcceleration(float stickX, float dt)
        {
            if (Mathf.Approximately(stickX, 0f))
            {
                float decel = acceleration * dt;
                currentAngularVelocity = Mathf.MoveTowards(currentAngularVelocity, 0f, decel);
                return;
            }

            float accelDelta = stickX * acceleration * dt;
            currentAngularVelocity = Mathf.Clamp(currentAngularVelocity + accelDelta, -maxSpeed, maxSpeed);
        }

        private void UpdateConstantSpeed(float stickX)
        {
            currentAngularVelocity = stickX * constantSpeed;
        }

        private bool _loggedNullTargetOnce;

        private void ApplyRotation(float dt)
        {
            if (Mathf.Approximately(currentAngularVelocity, 0f)) return;

            float angle = currentAngularVelocity * dt;
            Vector3 axis = Vector3.up;
            Vector3 pivot = headTransform != null ? headTransform.position : Vector3.zero;
            pivot.y = 0f;

            if (target == RotationTarget.Player)
            {
                if (playerRoot == null)
                {
                    if (!_loggedNullTargetOnce)
                    {
                        Debug.LogError($"[RotationController] playerRoot がnull");
                        _loggedNullTargetOnce = true;
                    }
                    return;
                }
                playerRoot.RotateAround(pivot, axis, angle);
            }
            else  // World: シーンルートを動的に取得して回す（Static Batching対策）
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                var roots = scene.GetRootGameObjects();
                foreach (var rootGo in roots)
                {
                    if (rootGo == null) continue;
                    Transform rt = rootGo.transform;
                    if (IsExcludedFromWorldRotation(rt)) continue;
                    rt.RotateAround(pivot, axis, angle);
                }
            }
        }

        private bool IsExcludedFromWorldRotation(Transform t)
        {
            if (t == null) return true;
            if (playerRoot != null && t == playerRoot) return true;
            string n = t.name;
            if (n == "EventSystem") return true;
            if (n == "RotationController") return true;
            return false;
        }

        private Transform ResolveTargetTransform()
        {
            return target == RotationTarget.Player ? playerRoot : worldRoot;
        }

        public void EmergencyStop()
        {
            currentAngularVelocity = 0f;
            inputLockedUntilRelease = true;
        }

        private static void EnableAction(InputAction action)
        {
            if (action != null && !action.enabled) action.Enable();
        }

        private static void DisableAction(InputAction action)
        {
            if (action != null && action.enabled) action.Disable();
        }
    }
}
