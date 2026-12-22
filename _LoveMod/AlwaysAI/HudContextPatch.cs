using System;
using System.Reflection;
using HarmonyLib;
using MiSidePeaceMode;
using UnityEngine;

namespace AlwaysAI;

/// <summary>
/// HUD card'ga context ko'rsatkichi: "2.2K/1M (1%)" kabi.
/// SetStatus'ga postfix bilan amalga oshiriladi.
/// </summary>
public static class HudContextPatch
{
    private static MethodInfo _miSetStatus;
    private static float _nextUpdate;

    // Context hisob-kitobi: taxminiy tokenlar (4 belgi ~ 1 token)
    public const long ContextLimit = 1_048_576; // 1M token (Qwen4)

    public static void Patch(Harmony harmony)
    {
        var uiType = AccessTools.TypeByName("MiSidePeaceMode.PeaceUI");
        if (uiType == null) return;
        _miSetStatus = AccessTools.Method(uiType, "SetStatus");
        if (_miSetStatus == null) return;

        harmony.Patch(_miSetStatus,
            prefix: new HarmonyMethod(typeof(HudContextPatch), nameof(SetStatus_Prefix)));
        AlwaysAIPlugin.Log.LogInfo("[alwaysai] HUD context ko'rsatkichi ulandi");
    }

    /// <summary>SetStatus(hearts) ga context matnini qo'shib yuboramiz.</summary>
    private static bool SetStatus_Prefix(ref string name, ref string day, ref string time, ref string hearts, ref bool show)
    {
        if (!AlwaysAIPlugin.CfgEnabled.Value) return true;
        try
        {
            // Har 0.5 sekundda yangilash (har kadr emas)
            if (Time.unscaledTime < _nextUpdate) return true;
            _nextUpdate = Time.unscaledTime + 0.5f;

            long used = ContextUsage.Tokens;
            string usedStr = FormatK(used);
            string ctx = $"{usedStr}/1M ({used * 100 / ContextLimit}%)";

            // hearts qatoriga context qo'shamiz
            hearts = hearts + "  " + ctx;
            return true;
        }
        catch { return true; }
    }

    private static string FormatK(long n)
    {
        if (n >= 1000) return (n / 1000.0).ToString("0.#") + "K";
        return n.ToString();
    }
}

/// <summary>Kontekst foydalanishini hisoblash (taxminiy tokenlar).</summary>
public static class ContextUsage
{
    public const long ContextLimit = 1_048_576; // 1M token (Qwen4)

    private static long _tokens;
    private static float _nextCalc;
    private static object _lastDir;

    public static long Tokens
    {
        get
        {
            if (Time.unscaledTime < _nextCalc) return _tokens;
            _nextCalc = Time.unscaledTime + 2f;
            try
            {
                var dir = AlwaysAIHooks.Director;
                if (dir == null) return _tokens;
                return TokensNow(dir);
            }
            catch { }
            return _tokens;
        }
    }

    /// <summary>Berilgan director uchun token hisoblash (keshsiz).</summary>
    public static long TokensNow(object dir)
    {
        try
        {
            if (dir == null) return 0;
            var hist = AlwaysAIHooks.GetHistory(dir);
            long chars = 15_000; // system prompt + xotira taxmini
            if (hist != null)
            {
                int take = AlwaysAIPlugin.CfgHistoryLimit.Value;
                int start = Math.Max(0, hist.Count - take);
                for (int i = start; i < hist.Count; i++)
                    chars += hist[i].content?.Length ?? 0;
            }
            _tokens = chars / 4;
            return _tokens;
        }
        catch { return 0; }
    }
}
