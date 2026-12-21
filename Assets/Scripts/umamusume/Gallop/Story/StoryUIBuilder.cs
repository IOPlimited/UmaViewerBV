using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Gallop
{
    internal static class StoryUIBuilder
    {
        internal static RectTransform Build(JObject node, Transform parent, Font font, Func<string, string, Sprite> sprite)
        {
            var gameObject = new GameObject((string)node["name"], typeof(RectTransform));
            gameObject.layer = 5;
            var rect = gameObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2Value(node["anchorMin"]);
            rect.anchorMax = Vector2Value(node["anchorMax"]);
            rect.pivot = Vector2Value(node["pivot"]);
            rect.anchoredPosition = Vector2Value(node["position"]);
            rect.sizeDelta = Vector2Value(node["size"]);
            rect.localScale = node["scale"].ToObject<Vector3>();
            rect.localRotation = node["rotation"].ToObject<Quaternion>();
            string kind = (string)node["graphicType"];
            var data = node["graphic"];
            Graphic graphic = null;
            if (kind == "TextCommon")
            {
                var text = gameObject.AddComponent<Text>();
                text.font = font;
                text.fontSize = (int)data["fontSize"];
                text.fontStyle = (FontStyle)(int)data["fontStyle"];
                text.alignment = (TextAnchor)(int)data["alignment"];
                text.lineSpacing = (float)data["lineSpacing"];
                text.supportRichText = (bool)data["richText"];
                text.horizontalOverflow = (HorizontalWrapMode)(int)data["horizontalOverflow"];
                text.verticalOverflow = (VerticalWrapMode)(int)data["verticalOverflow"];
                text.resizeTextForBestFit = (bool)data["bestFit"];
                text.resizeTextMinSize = (int)data["minSize"];
                text.resizeTextMaxSize = (int)data["maxSize"];
                text.text = (string)data["text"];
                graphic = text;
            }
            else if (kind == "ImageCommon")
            {
                var image = gameObject.AddComponent<Image>();
                image.type = (Image.Type)(int)data["imageType"];
                image.preserveAspect = (bool)data["preserveAspect"];
                image.pixelsPerUnitMultiplier = (float)data["pixelsPerUnitMultiplier"];
                string atlas = (string)data["atlasName"], spriteName = (string)data["spriteName"];
                if (!string.IsNullOrEmpty(atlas) && !string.IsNullOrEmpty(spriteName))
                    image.sprite = sprite(atlas, spriteName);
                graphic = image;
            }
            else if (kind == "RawImageCommon")
            {
                var raw = gameObject.AddComponent<RawImage>();
                raw.enabled = false;
                graphic = raw;
            }
            if (graphic)
            {
                var color = data["color"].ToObject<float[]>();
                graphic.color = new Color(color[0], color[1], color[2], color[3]);
                graphic.raycastTarget = (bool)data["raycastTarget"];
                graphic.enabled &= (bool)data["enabled"];
            }
            foreach (var child in node["children"].OfType<JObject>())
                Build(child, rect, font, sprite);
            gameObject.SetActive((bool)node["active"]);
            return rect;
        }

        private static Vector2 Vector2Value(JToken value) => new Vector2((float)value["x"], (float)value["y"]);
    }
}
