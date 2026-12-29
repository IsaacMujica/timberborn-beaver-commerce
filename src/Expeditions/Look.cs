using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace BeaverExpeditions
{
    /// <summary>Buttons and lines in the colours of the game's panels.</summary>
    internal static class Look
    {
        internal static readonly Color Text = new Color(.93f, .89f, .78f);
        private static readonly Color ButtonFill = new Color(.30f, .42f, .24f);
        private static readonly Color ButtonEdge = new Color(.80f, .68f, .40f, .45f);

        internal static Button Button(string text, Action onClick)
        {
            var button = new Button(onClick) { text = text };
            var style = button.style;
            style.minHeight = 26;
            style.marginTop = 6;
            style.whiteSpace = WhiteSpace.Normal;
            style.unityTextAlign = TextAnchor.MiddleCenter;
            style.backgroundColor = ButtonFill;
            style.color = Text;
            Edge(button, ButtonEdge, 1);
            return button;
        }

        internal static Label Line(string text, int size = 14, bool bold = false)
        {
            var label = new Label(text);
            label.style.color = Text;
            label.style.fontSize = size;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.unityTextAlign = TextAnchor.UpperLeft;
            if (bold) label.style.unityFontStyleAndWeight = FontStyle.Bold;
            return label;
        }

        internal static void Edge(VisualElement element, Color color, float width)
        {
            var style = element.style;
            style.borderTopWidth = style.borderBottomWidth = style.borderLeftWidth = style.borderRightWidth = width;
            style.borderTopColor = style.borderBottomColor = style.borderLeftColor = style.borderRightColor = color;
        }
    }
}
