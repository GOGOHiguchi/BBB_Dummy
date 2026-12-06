using System.Globalization;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// A number field for tuning: label, a slider whose track shows the recommended band, the exact value, the unit, and a
    /// line that says whether the value is inside the usual band. The slider and the number bind to the same
    /// SerializedProperty, so Undo, multi-object editing and prefab override marks work as on any bound field. Values
    /// outside the slider's range can still be typed; nothing is clamped.
    /// </summary>
    internal sealed class RangeField : VisualElement
    {
        private readonly TuningRange _range;
        private readonly Label _status;

        public RangeField(SerializedObject serializedObject, FieldCensusEntry entry, TuningRange range)
            : this(serializedObject, entry.Path, entry.Label, entry.Tooltip, range, true)
        {
            if (entry.VisibleWhen != null)
            {
                void UpdateVisibility() => style.display = entry.VisibleWhen(serializedObject) ? DisplayStyle.Flex : DisplayStyle.None;
                UpdateVisibility();
                this.TrackSerializedObjectValue(serializedObject, _ => UpdateVisibility());
            }
        }

        /// <summary>
        /// A slider field for any float. With <paramref name="showStatus"/> off (a plain [Range] without a recommended
        /// band) it is only the slider, the number and the unit.
        /// </summary>
        public RangeField(SerializedObject serializedObject, string path, string labelText, string tooltipText, TuningRange range, bool showStatus)
        {
            _range = range;
            name = path;
            tooltip = tooltipText;
            AddToClassList("md-range");
            var property = serializedObject.FindProperty(path);

            var row = new VisualElement();
            row.AddToClassList("md-range-row");
            var label = new Label(StripUnit(labelText)) { tooltip = tooltipText };
            label.AddToClassList("md-range-label");
            var slider = new Slider(range.Min, range.Max) { tooltip = tooltipText };
            slider.AddToClassList("md-range-slider");
            slider.BindProperty(property);
            var input = new FloatField { tooltip = tooltipText };
            input.AddToClassList("md-range-input");
            input.BindProperty(property);
            var unit = new Label(range.Unit);
            unit.AddToClassList("md-range-unit");
            row.Add(label);
            row.Add(slider);
            row.Add(input);
            row.Add(unit);
            Add(row);

            if (!showStatus)
            {
                AddToClassList("md-range--plain");
                return;
            }

            var band = new VisualElement();
            band.AddToClassList("md-range-band");
            var span = range.Max - range.Min;
            band.style.left = new Length((range.Low - range.Min) / span * 100f, LengthUnit.Percent);
            band.style.width = new Length((range.High - range.Low) / span * 100f, LengthUnit.Percent);
            slider.Q(className: "unity-base-slider__tracker")?.Add(band);

            var info = new VisualElement();
            info.AddToClassList("md-range-info");
            var spacer = new VisualElement();
            spacer.AddToClassList("md-range-spacer");
            info.Add(spacer);
            var dot = new VisualElement();
            dot.AddToClassList("md-range-dot");
            _status = new Label();
            _status.AddToClassList("md-range-status");
            info.Add(dot);
            info.Add(_status);
            Add(info);

            Refresh(property);
            this.TrackPropertyValue(property, Refresh);
        }

        private void Refresh(SerializedProperty property)
        {
            RemoveFromClassList("md-range--out");
            var band = $"{Number(_range.Low)}–{Number(_range.High)}{UnitSuffix()}";
            if (property.hasMultipleDifferentValues)
            {
                _status.text = "Values differ between the selected objects · usual " + band;
                return;
            }

            var value = property.floatValue;
            var extra = _range.Convert != null ? "  " + _range.Convert(value) : string.Empty;
            if (value < _range.Low || value > _range.High)
            {
                AddToClassList("md-range--out");
                _status.text = (value < _range.Low ? "Below" : "Above") + " the usual " + band + extra;
                return;
            }

            _status.text = "Recommended " + band + extra + (string.IsNullOrEmpty(_range.Reference) ? string.Empty : "  ·  " + _range.Reference);
        }

        private string UnitSuffix() => string.IsNullOrEmpty(_range.Unit) ? string.Empty : " " + _range.Unit;

        private string Number(float value) => value.ToString(_range.Format, CultureInfo.InvariantCulture);

        // "Mass (kg)" -> "Mass": the unit sits next to the number.
        internal static string StripUnit(string label)
        {
            var open = label.LastIndexOf(" (", System.StringComparison.Ordinal);
            return open > 0 && label.EndsWith(")", System.StringComparison.Ordinal) ? label.Substring(0, open) : label;
        }
    }
}
