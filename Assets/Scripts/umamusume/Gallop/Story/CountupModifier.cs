using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace Gallop
{
    public sealed class CountupModifier : MonoBehaviour
    {
        [SerializeField] private string _format, _prefix, _suffix;
        [SerializeField] private AnimationCurve _valueCurve;
        [SerializeField] private bool _isRandomCountUpLowerDigits;
        private Text label;
        private double current, from;
        private int target;
        private float elapsed, duration;

        internal void SetCount(int value, float seconds)
        {
            if (!label) label = GetComponent<Text>();
            target = value;
            from = current;
            elapsed = 0f;
            duration = seconds;
            if (duration <= 0f) current = target;
            Write(current);
        }

        internal void Advance(float delta)
        {
            if (elapsed >= duration) return;
            elapsed += delta;
            if (elapsed >= duration)
            {
                current = target;
                Write(current);
                return;
            }
            float fraction = elapsed / duration;
            if (_valueCurve != null && _valueCurve.length != 0) fraction = _valueCurve.Evaluate(fraction);
            current = from + (target - from) * fraction;
            Write(_isRandomCountUpLowerDigits ? RandomCountUpLowerDigits(current, target) : current);
        }

        private static int RandomCountUpLowerDigits(double value, int end)
        {
            string number = System.Math.Abs(value) < 1e-6 ? "0" : value.ToString("#", CultureInfo.InvariantCulture);
            double remaining = System.Math.Abs(end - value);
            int places = remaining < 1 ? 0 : (int)(System.Math.Log10(remaining) + 1);
            if (places > 2)
            {
                char[] digits = number.ToCharArray();
                for (int index = System.Math.Max(0, digits.Length - places + 2); index < digits.Length; index++)
                    digits[index] = (char)('0' + UnityEngine.Random.Range(0, 10));
                number = new string(digits);
            }
            return int.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result) ? result : (int)value;
        }

        private void Write(double value)
        {
            if (label) label.text = _prefix + value.ToString(_format, CultureInfo.InvariantCulture) + _suffix;
        }
    }
}
