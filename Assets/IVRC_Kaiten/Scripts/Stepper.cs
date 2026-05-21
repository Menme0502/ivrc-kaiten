using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IVRC_Kaiten
{
    public class Stepper : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] private Button decrementButton;
        [SerializeField] private Button incrementButton;
        [SerializeField] private TMP_Text valueLabel;

        [Header("Range")]
        [SerializeField] private float minValue = 0f;
        [SerializeField] private float maxValue = 720f;
        [SerializeField] private float stepSize = 60f;
        [SerializeField] private float currentValue = 360f;

        [Header("Display")]
        [SerializeField] private string format = "{0:0}";
        [SerializeField] private string suffix = "";

        public event Action<float> OnValueChanged;

        public float Value
        {
            get => currentValue;
            set => SetValueInternal(value, notify: true);
        }

        public float MinValue => minValue;
        public float MaxValue => maxValue;
        public float StepSize => stepSize;

        private void Awake()
        {
            if (decrementButton != null) decrementButton.onClick.AddListener(OnDecrementClicked);
            if (incrementButton != null) incrementButton.onClick.AddListener(OnIncrementClicked);
            ApplyDisplay();
            ApplyButtonInteractable();
        }

        private void OnDestroy()
        {
            if (decrementButton != null) decrementButton.onClick.RemoveListener(OnDecrementClicked);
            if (incrementButton != null) incrementButton.onClick.RemoveListener(OnIncrementClicked);
        }

        public void SetValueWithoutNotify(float value) => SetValueInternal(value, notify: false);

        public void Configure(float min, float max, float step, float initial)
        {
            minValue = min;
            maxValue = max;
            stepSize = step;
            SetValueInternal(initial, notify: false);
        }

        private void OnDecrementClicked() => SetValueInternal(currentValue - stepSize, notify: true);
        private void OnIncrementClicked() => SetValueInternal(currentValue + stepSize, notify: true);

        private void SetValueInternal(float value, bool notify)
        {
            float clamped = Mathf.Clamp(value, minValue, maxValue);
            if (Mathf.Approximately(clamped, currentValue))
            {
                ApplyButtonInteractable();
                return;
            }

            currentValue = clamped;
            ApplyDisplay();
            ApplyButtonInteractable();
            if (notify) OnValueChanged?.Invoke(currentValue);
        }

        private void ApplyDisplay()
        {
            if (valueLabel != null)
            {
                valueLabel.text = string.Format(format, currentValue) + suffix;
            }
        }

        private void ApplyButtonInteractable()
        {
            if (decrementButton != null) decrementButton.interactable = currentValue > minValue;
            if (incrementButton != null) incrementButton.interactable = currentValue < maxValue;
        }
    }
}
