using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace AlwaysAI;

/// <summary>
/// Chat input'ning characterLimit'ini runtime'da oshiradi (DLL'ni patch qilmasdan).
/// PeaceUI ichidagi InputField private maydon orqali topiladi va limit kattalashtiriladi.
/// </summary>
public static class InputLimitPatch
{
    private static FieldInfo _fiInput;
    private static Type _uiType;
    private static float _nextCheck;
    private static readonly int Limit = 1000;

    /// <summary>Har kadr chaqiriladi (Ticker'dan).</summary>
    public static void Tick()
    {
        try
        {
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 1f;

            var dir = AlwaysAIHooks.Director;
            if (dir == null) return;
            _uiType ??= AccessTools.TypeByName("MiSidePeaceMode.PeaceUI");
            if (_uiType == null) return;
            _fiInput ??= AccessTools.Field(_uiType, "input");
            var ui = AccessTools.Property(dir.GetType(), "DevUiObj")?.GetValue(dir);
            if (ui == null) return;
            var input = _fiInput?.GetValue(ui) as InputField;
            if (input == null) return;
            if (input.characterLimit != 0 && input.characterLimit < Limit)
            {
                input.characterLimit = Limit;
                AlwaysAIPlugin.Log.LogInfo($"[alwaysai] input characterLimit -> {Limit}");
            }
        }
        catch (Exception ex)
        {
            if (Time.frameCount % 600 == 0)
                AlwaysAIPlugin.Log.LogWarning("[alwaysai] input_limit: " + ex.Message);
        }
    }
}
