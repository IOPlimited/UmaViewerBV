using UnityEngine;

namespace Gallop.Live.Cutt
{
    // The character-lighting consumer of a BgColor1 timeline update. Director's
    // OnUpdateBgColor1 handler owns this write; the two-sided conformance replay
    // calls the same method so it exercises the production sequence instead of
    // a copy. Keep the field list and order identical to the original
    // StageController.UpdateCharaColor1 (0x4eb7ec0) consumer.
    public static class LiveCharacterColorBlock
    {
        // UpdateCharaColor1 0x4eb7ec0 scales the key's outlineWidthPower by the
        // constant at 0x64c4e6c (0.325f) before SetOutlineParameter 0x52a9070
        // stores it at model+0x5c8. LiveMiniColorRuntime.SetOutlineWidthForPower
        // uses the same constant.
        const float OutlineWidthBase = 0.325f;

        public static void Apply(Renderer renderer, MaterialPropertyBlock block, in BgColor1UpdateInfo info)
        {
            renderer.GetPropertyBlock(block);
            block.SetColor("_CharaColor", info.color * info.colorPower);
            block.SetColor("_ToonDarkColor", info.toonDarkColor);
            block.SetColor("_ToonBrightColor", info.toonBrightColor);
            WriteOutline(block, info.outlineWidthPower, info.outlineColor, (int)info.outlineColorBlend);
            // Original BgColor1 producer UpdateCharaColor1 0x4eb7ec0 writes
            // _VertexColorToonPower (property 20) into the model block from the
            // key's vertexColorToonPower; the value mapping [rdi+0x58] is an
            // assumption recorded in adapter-map.json.
            block.SetFloat("_VertexColorToonPower", info.vertexColorToonPower);
            // FacialToon owns the eye's final saturation in LateUpdate; a
            // renderer-wide MPB would mask it.
            foreach (var material in renderer.sharedMaterials)
                if (material != null && material.HasProperty("_Saturation"))
                    material.SetFloat("_Saturation", info.Saturation);
            renderer.SetPropertyBlock(block);
        }
        // Shared ModelController setters. Callers own the model cache and the
        // renderer submission; these only merge their owned block fields.
        // Race common Toon writer uses raw vectors (no color-space conversion).
        public static void WriteToon(MaterialPropertyBlock block, Color bright, Color dark,
            float vertexPower, float noseThreshold)
        {
            block.SetVector("_ToonBrightColor", bright);
            block.SetVector("_ToonDarkColor", dark);
            block.SetFloat("_VertexColorToonPower", vertexPower);
            block.SetFloat("_NosePretenseThreshold", noseThreshold);
        }

        public static Color EncodeOutlineColor(Color color, int blend)
        {
            color.a = blend == 0 ? (1f - color.a) * .5f : blend == 1 ? color.a * .5f + .5f : .5f;
            return color;
        }

        public static void WriteOutline(MaterialPropertyBlock block, float widthPower, Color color, int blend)
        {
            WriteOutlineParameters(block, widthPower * OutlineWidthBase, EncodeOutlineColor(color, blend));
        }

        public static void WriteOutlineParameters(MaterialPropertyBlock block, float width, Color encodedColor, bool colorAsVector = false)
        {
            block.SetFloat("_OutlineWidth", width);
            if (colorAsVector) block.SetVector("_OutlineColor", encodedColor);
            else block.SetColor("_OutlineColor", encodedColor);
        }

        // Native common Rim writer submits color/step/feather/spec/offsets.
        // Global shadow rates belong to separate consumers (CutIn submits them).
        public static void WriteRim(MaterialPropertyBlock block, bool second, Color color,
            float step, float feather, float spec, float horizon, float vertical, bool colorAsVector = false)
        {
            string suffix = second ? "2" : string.Empty;
            if (colorAsVector) block.SetVector("_RimColor" + suffix, color);
            else block.SetColor("_RimColor" + suffix, color);
            block.SetFloat("_RimStep" + suffix, step);
            block.SetFloat("_RimFeather" + suffix, feather);
            block.SetFloat("_RimSpecRate" + suffix, spec);
            block.SetFloat("_RimHorizonOffset" + suffix, horizon);
            block.SetFloat("_RimVerticalOffset" + suffix, vertical);
        }
    }
}
