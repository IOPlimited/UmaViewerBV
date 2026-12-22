using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

public static class UiFont
{
    private static Font chinese;
    private static TMP_FontAsset chineseTmp;
    private static TMP_FontAsset notoTmp;

    internal static Font Story => Config.Instance?.Language == Language.Cn
        ? Chinese : Resources.Load<Font>("Fonts/LiveTitle-Dynamic01");

    internal static Font Chinese
    {
        get
        {
            if (chinese == null) chinese = Resources.Load<Font>("Fonts/UmaViewerCN");
            return chinese != null ? chinese : GetFallback();
        }
    }

    internal static TMP_FontAsset ChineseTmp
    {
        get
        {
            if (chineseTmp == null)
            {
                chineseTmp = TMP_FontAsset.CreateFontAsset(Chinese, 90, 9, GlyphRenderMode.SDFAA,
                    1024, 1024, AtlasPopulationMode.Dynamic, true);
                if (chineseTmp != null)
                {
                    chineseTmp.name = "UmaViewer CN Dynamic";
                    AddCjkFallback(chineseTmp);
                }
            }
            return chineseTmp;
        }
    }

    internal static void AddCjkFallback(TMP_FontAsset font)
    {
        if (font == null) return;
        if (notoTmp == null)
        {
            notoTmp = TMP_FontAsset.CreateFontAsset(GetFallback(), 90, 7, GlyphRenderMode.SDFAA,
                2048, 2048, AtlasPopulationMode.Dynamic, true);
            if (notoTmp == null) return;
            notoTmp.name = "NotoSansCJK (dynamic)";
        }
        if (font == notoTmp) return;
        font.fallbackFontAssetTable ??= new List<TMP_FontAsset>();
        if (!font.fallbackFontAssetTable.Contains(notoTmp))
            font.fallbackFontAssetTable.Add(notoTmp);
    }

    internal static void ApplyChinese(TMP_Text label)
    {
        if (ChineseTmp == null) return;
        label.font = ChineseTmp;
        label.fontStyle &= ~FontStyles.Bold;
    }

    internal static void ApplyToChildren(Component root)
    {
        if (Config.Instance?.Language != Language.Cn) return;
        foreach (var label in root.GetComponentsInChildren<TMP_Text>(true))
            ApplyChinese(label);
        foreach (var label in root.GetComponentsInChildren<Text>(true))
            label.font = Chinese;
    }

    private static Font cached;

    /// <summary>按优先级挑一个带完整汉字的系统字体名。</summary>
    private static readonly string[] Candidates =
    {
        // Windows
        "Microsoft YaHei", "Microsoft YaHei UI", "SimHei", "SimSun",
        // macOS
        "PingFang SC", "Hiragino Sans GB", "Heiti SC",
        // Linux / Android
        "Noto Sans CJK SC", "Noto Sans SC", "Source Han Sans SC", "WenQuanYi Micro Hei",
        // 最后兜底：Unity 内置（无汉字，仅保证不返回 null）
        "Arial",
    };

    private const string BundledFontPath = "Fonts/NotoSansCJKsc-Bold";

    public static Font Get(int size = 24) =>
        Config.Instance?.Language == Language.Cn ? Chinese : GetFallback(size);

    private static Font GetFallback(int size = 24)
    {
        if (cached != null)
            return cached;

        // 优先用工程自带的那份，保证和 TMP 的字形完全一致
        Font bundled = Resources.Load<Font>(BundledFontPath);

        if (bundled != null)
        {
            cached = bundled;
            Debug.Log("[UiFont] legacy Text 使用内置字体: " + BundledFontPath);
            return cached;
        }

        // 逐个试，CreateDynamicFontFromOSFont 找不到字体会返回 null
        foreach (string family in Candidates)
        {
            Font f = Font.CreateDynamicFontFromOSFont(family, size);

            if (f != null)
            {
                cached = f;
                Debug.Log($"[UiFont] legacy Text 使用系统字体: {family}");
                return cached;
            }
        }

        cached = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Debug.LogWarning("[UiFont] 没有可用的系统中文字体，回退到内置 Arial（中文可能逐字换字体）");
        return cached;
    }
}
