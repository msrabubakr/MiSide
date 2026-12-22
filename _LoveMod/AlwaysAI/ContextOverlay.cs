using System;
using HarmonyLib;
using UnityEngine;

namespace AlwaysAI;

/// <summary>
/// HUD card tepasida context ko'rsatkichi: "2.2K/1M (1%)".
/// ImGui orqali chiziladi (card matniga aralashmasdan).
/// </summary>
public static class ContextOverlay
{
    private static GUIStyle _style;
    private static long _cachedTokens;
    private static float _nextCalc;

    public static void OnGUI()
    {
        try
        {
            var dir = AlwaysAIHooks.Director;
            if (dir == null) return;

            if (Time.unscaledTime > _nextCalc)
            {
                _nextCalc = Time.unscaledTime + 1f;
                _cachedTokens = ContextUsage.TokensNow(dir);
            }

            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 15,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleRight,
                };
                _style.normal.textColor = new Color(0.55f, 0.85f, 1f, 0.95f);
            }

            long used = _cachedTokens;
            string usedStr = used >= 1000 ? (used / 1000.0).ToString("0.#") + "K" : used.ToString();
            long limit = ContextUsage.ContextLimit;
            string limitStr = limit >= 1_000_000 ? "1M" : (limit / 1000) + "K";
            long pct = used * 100 / limit;
            string text = $"{usedStr}/{limitStr} ({pct}%)";

            // HUD card ostida, yuqori o'ng burchak
            GUI.Label(new Rect(Screen.width - 360, 130, 320, 24), text, _style);
        }
        catch { }
    }
}
