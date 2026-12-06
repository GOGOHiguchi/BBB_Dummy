using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// The Midgard Drive look for UI Toolkit Inspectors: a header with the status pill, summary tiles, a tab bar and
    /// cards with a title and a one-line explanation. Only presentation: the fields inside stay bound PropertyFields.
    /// </summary>
    internal static class InspectorStyle
    {
        private const string StyleSheetName = "MidgardDriveInspector";
        private static StyleSheet _sheet;

        /// <summary>Applies the style sheet and the skin class to an Inspector root.</summary>
        public static void Apply(VisualElement root)
        {
            root.AddToClassList("md-root");
            if (!EditorGUIUtility.isProSkin) root.AddToClassList("md-light");
            var sheet = Sheet();
            if (sheet != null && !root.styleSheets.Contains(sheet)) root.styleSheets.Add(sheet);
        }

        private static StyleSheet Sheet()
        {
            if (_sheet != null) return _sheet;
            foreach (var guid in AssetDatabase.FindAssets(StyleSheetName + " t:StyleSheet"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith("/" + StyleSheetName + ".uss", StringComparison.Ordinal)) continue;
                _sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
                break;
            }

            return _sheet;
        }

        /// <summary>The header band: brand line, title, subtitle and a status pill on the right.</summary>
        public static VisualElement Header(string brand, string title, string subtitle, out Label pill, out VisualElement actions)
        {
            var header = new VisualElement();
            header.AddToClassList("md-header");
            header.style.backgroundImage = new StyleBackground(HeaderGradient());
            var row = new VisualElement();
            row.AddToClassList("md-header-row");
            var text = new VisualElement();
            text.Add(Text(brand, "md-brand"));
            text.Add(Text(title, "md-title"));
            if (!string.IsNullOrEmpty(subtitle)) text.Add(Text(subtitle, "md-subtitle"));
            row.Add(text);
            pill = Text(string.Empty, "md-pill");
            row.Add(pill);
            header.Add(row);
            actions = new VisualElement();
            actions.AddToClassList("md-actions");
            header.Add(actions);
            return header;
        }

        private static Texture2D _gradient;
        private static bool _gradientPro;

        // A horizontal gradient for the header band (USS has no gradients): deep blue-teal to the panel colour.
        private static Texture2D HeaderGradient()
        {
            var pro = EditorGUIUtility.isProSkin;
            if (_gradient != null && _gradientPro == pro) return _gradient;
            var from = pro ? new Color32(26, 52, 70, 255) : new Color32(214, 236, 246, 255);
            var to = pro ? new Color32(18, 27, 36, 255) : new Color32(234, 240, 244, 255);
            _gradient = new Texture2D(128, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            for (var x = 0; x < 128; x++)
            {
                var t = Mathf.SmoothStep(0f, 1f, x / 127f);
                _gradient.SetPixel(x, 0, Color32.Lerp(from, to, t));
            }

            _gradient.Apply();
            _gradientPro = pro;
            return _gradient;
        }

        /// <summary>Sets the pill text and colour from the validation counts.</summary>
        public static void SetStatus(Label pill, int errors, int warnings, int notes)
        {
            pill.RemoveFromClassList("md-pill--ok");
            pill.RemoveFromClassList("md-pill--warn");
            pill.RemoveFromClassList("md-pill--error");
            if (errors > 0)
            {
                pill.text = errors == 1 ? "1 error" : errors + " errors";
                pill.AddToClassList("md-pill--error");
            }
            else if (warnings > 0)
            {
                pill.text = warnings == 1 ? "1 warning" : warnings + " warnings";
                pill.AddToClassList("md-pill--warn");
            }
            else
            {
                pill.text = notes > 0 ? "Ready · " + (notes == 1 ? "1 note" : notes + " notes") : "Ready";
                pill.AddToClassList("md-pill--ok");
            }
        }

        public static Button Action(string text, string tooltip, Action onClick, bool primary = false)
        {
            var button = new Button(onClick) { text = text, tooltip = tooltip };
            button.AddToClassList("md-action");
            if (primary) button.AddToClassList("md-action--primary");
            return button;
        }

        /// <summary>A small labelled value; the value label is returned so it can be refreshed.</summary>
        public static VisualElement Tile(string label, string value, string hint, out Label valueLabel, out Label hintLabel)
        {
            var tile = new VisualElement();
            tile.AddToClassList("md-tile");
            tile.Add(Text(label.ToUpperInvariant(), "md-tile-label"));
            valueLabel = Text(value, "md-tile-value");
            tile.Add(valueLabel);
            hintLabel = Text(hint ?? string.Empty, "md-tile-hint");
            tile.Add(hintLabel);
            return tile;
        }

        /// <summary>A card: accent bar, title, optional one-line explanation; add the fields to the returned body.</summary>
        public static VisualElement Card(string title, string description = null)
        {
            var card = new VisualElement();
            card.AddToClassList("md-card");
            var header = new VisualElement();
            header.AddToClassList("md-card-header");
            var accent = new VisualElement();
            accent.AddToClassList("md-card-accent");
            header.Add(accent);
            header.Add(Text(title, "md-card-title"));
            card.Add(header);
            if (!string.IsNullOrEmpty(description)) card.Add(Text(description, "md-card-desc"));
            return card;
        }

        /// <summary>
        /// A card whose header opens and closes it; add the fields to <paramref name="body"/>. The open state is kept for
        /// the session per <paramref name="key"/>.
        /// </summary>
        public static VisualElement CollapsibleCard(string title, string description, string key, bool openByDefault, out VisualElement body)
        {
            var card = Card(title, description);
            card.AddToClassList("md-card--collapsible");
            var header = card.Q(className: "md-card-header");
            var summary = card.Q(className: "md-card-desc");
            var chevron = Text(string.Empty, "md-card-chevron");
            header.Add(chevron);
            var content = new VisualElement();
            content.AddToClassList("md-card-body");
            card.Add(content);
            body = content;

            void Show(bool open)
            {
                SessionState.SetBool(key, open);
                content.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
                chevron.text = open ? "▾" : "▸";
                if (open) card.RemoveFromClassList("md-card--closed");
                else card.AddToClassList("md-card--closed");
            }

            Show(SessionState.GetBool(key, openByDefault));
            header.RegisterCallback<ClickEvent>(_ => Show(content.style.display == DisplayStyle.None));
            if (summary != null) summary.RegisterCallback<ClickEvent>(_ => Show(content.style.display == DisplayStyle.None));
            return card;
        }

        public static Label Note(string text) => Text(text, "md-note");

        public static Label Text(string text, string className)
        {
            var label = new Label(text);
            label.AddToClassList(className);
            return label;
        }

        /// <summary>
        /// A tab bar over pages: one page shows at a time, and the choice is kept for the session per
        /// <paramref name="key"/>. Returns the bar; pages are added to <paramref name="pagesParent"/>.
        /// </summary>
        public sealed class Tabs
        {
            private readonly string _key;
            private readonly List<(Button tab, VisualElement page, string name)> _items = new List<(Button, VisualElement, string)>();

            public Tabs(string key)
            {
                _key = key;
                Bar = new VisualElement();
                Bar.AddToClassList("md-tabs");
                Pages = new VisualElement();
            }

            public VisualElement Bar { get; }
            public VisualElement Pages { get; }

            public VisualElement Add(string name, string tooltip = null)
            {
                var page = new VisualElement();
                // userData keeps the plain name: the text gains a badge (Overview "● 2").
                var tab = new Button { text = name, tooltip = tooltip, userData = name };
                tab.AddToClassList("md-tab");
                var index = _items.Count;
                tab.clicked += () => Select(index);
                _items.Add((tab, page, name));
                Bar.Add(tab);
                Pages.Add(page);
                return page;
            }

            public void Select(int index)
            {
                index = Mathf.Clamp(index, 0, _items.Count - 1);
                // Kept by name: add-on tabs (Input, Feel) shift the indices.
                SessionState.SetString(_key, _items[index].name);
                for (var i = 0; i < _items.Count; i++)
                {
                    var on = i == index;
                    _items[i].page.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                    if (on) _items[i].tab.AddToClassList("md-tab--active");
                    else _items[i].tab.RemoveFromClassList("md-tab--active");
                }
            }

            public void Select(string name) => Select(_items.FindIndex(item => item.name == name));

            public void SetBadge(string name, string badge)
            {
                var item = _items.Find(entry => entry.name == name);
                if (item.tab != null) item.tab.text = string.IsNullOrEmpty(badge) ? name : name + "  " + badge;
            }

            public void RestoreSelection() => Select(Math.Max(0, _items.FindIndex(item => item.name == SessionState.GetString(_key, string.Empty))));

            public bool Has(string name) => _items.Exists(item => item.name == name);
        }
    }
}
