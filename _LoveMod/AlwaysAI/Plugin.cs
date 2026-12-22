using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace AlwaysAI;

/// <summary>
/// AlwaysAI — MiSide Peace Mode uchun kengaytma:
/// 1. T tugmasi -> darhol AI chat oynasi (menyu emas)
/// 2. Barcha "tayyor so'zlar" (IdleTalk, Talk topics) o'rniga doim AI javob beradi
/// 3. Kengaytirilgan kontekst (60 xabar) va katta avtomatik compact qilingan xotira
/// 4. Cooking/idle/follow paytida ham Mita AI bilan gapiradi
///
/// MiSidePeaceMode 1.1.3 ustiga Harmony patchlar orqali ishlaydi.
/// </summary>
[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
[BepInProcess("MiSideFull.exe")]
public class AlwaysAIPlugin : BasePlugin
{
    public const string PluginGuid = "com.abubakr.miside.alwaysai";
    public const string PluginName = "AlwaysAI (Peace Mode)";
    public const string PluginVersion = "1.0.0";

    internal static new ManualLogSource Log;
    internal static Harmony Harmony;

    // Sozlamalar
    internal static ConfigEntry<bool> CfgEnabled;
    internal static ConfigEntry<bool> CfgEOpensChat;      // E ham darhol chat ochsinmi
    internal static ConfigEntry<bool> CfgAiIdleTalk;      // idle talk = AI
    internal static ConfigEntry<bool> CfgAiTopics;        // Talk mavzular = AI
    internal static ConfigEntry<int> CfgHistoryLimit;     // kontekst xabarlar soni
    internal static ConfigEntry<int> CfgMaxTokens;
    internal static ConfigEntry<int> CfgMemoryLines;      // xotira qatorlari
    internal static ConfigEntry<int> CfgMemoryChars;      // har qator uzunligi
    internal static ConfigEntry<float> CfgIdleMin;        // AI idle talk min soniya
    internal static ConfigEntry<float> CfgIdleMax;
    internal static ConfigEntry<bool> CfgTTS;             // AI javoblarini ovoz bilan aytish
    internal static ConfigEntry<string> CfgVoice;         // Edge-TTS ovoz nomi

    public override void Load()
    {
        Log = base.Log;
        Log.LogInfo("AlwaysAI yuklanmoqda...");

        var cfg = Config;
        CfgEnabled      = cfg.Bind("AlwaysAI", "Enabled", true, "Plugin yoqilganmi");
        CfgEOpensChat   = cfg.Bind("AlwaysAI", "EOpensChat", false, "E bosilganda ham darhol chat ochilsinmi (T har doim ochadi)");
        CfgAiIdleTalk   = cfg.Bind("AlwaysAI", "AiIdleTalk", false, "IdleTalk (o'zi gapirishi) AI orqali bo'lsin (eksperimental)");
        CfgAiTopics     = cfg.Bind("AlwaysAI", "AiTopics", true, "Talk/TalkTopics menyusi AI orqali javob bersin");
        CfgHistoryLimit = cfg.Bind("AlwaysAI", "HistoryLimit", 60, "AI'ga yuboriladigan kontekst xabarlar soni");
        CfgMaxTokens    = cfg.Bind("AlwaysAI", "MaxTokens", 500, "AI javob token limiti");
        CfgMemoryLines  = cfg.Bind("AlwaysAI", "MemoryLines", 60, "Xotira qatorlari (compact qilingan)");
        CfgMemoryChars  = cfg.Bind("AlwaysAI", "MemoryCharsPerLine", 200, "Xotira qatorining maksimal uzunligi");
        CfgIdleMin      = cfg.Bind("AlwaysAI", "IdleMinSec", 35f, "AI idle talk minimal oraliq (soniya)");
        CfgIdleMax      = cfg.Bind("AlwaysAI", "IdleMaxSec", 90f, "AI idle talk maksimal oraliq (soniya)");
        CfgTTS          = cfg.Bind("AlwaysAI", "TTS", true, "AI javoblarini ovoz bilan gapirish (Edge-TTS)");
        CfgVoice        = cfg.Bind("AlwaysAI", "Voice", "en-US-AnaNeural", "Edge-TTS ovoz nomi");

        // AI sozlamalarini o'zgartirish kerak bo'lsa (masalan MaxTokens)
        AlwaysAIHooks.ApplyConfigOverrides();

        Harmony = new Harmony(PluginGuid);

        // T tugmasi kuzatuvchisi — patchlarni u kechiktirilgan holda qiladi
        // (Peace Mode plugini AlwaysAI'dan keyin yuklanishi mumkin)
        ClassInjector.RegisterTypeInIl2Cpp<AlwaysAITicker>();
        var go = new GameObject("AlwaysAI_Host");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<AlwaysAITicker>();

        // TTS ovoz pleyeri
        ClassInjector.RegisterTypeInIl2Cpp<VoicePlayer>();
        VoicePlayer.Ensure();

        Log.LogInfo("AlwaysAI yuklandi (patchlar kechiktirilgan rejimda). T = AI chat.");
    }
}

/// <summary>
/// Har kadr: T bosilganda darhol AI chat ochish (menyu emas).
/// </summary>
public class AlwaysAITicker : MonoBehaviour
{
    public AlwaysAITicker(IntPtr ptr) : base(ptr) { }

    private static bool _patched;
    private float _patchRetryAt;

    private GUIStyle _nameStyle;
    private FieldInfo _busyField;

    /// <summary>Subtitr tepasida kichik "Cappie" ism belgisi.</summary>
    private void OnGUI()
    {
        try
        {
            var dir = AlwaysAIHooks.Director;
            if (dir == null) return;
            _busyField ??= AccessTools.Field(dir.GetType(), "busy");
            var busy = _busyField?.GetValue(dir);
            if (busy is not bool b || !b) return;

            if (_nameStyle == null)
            {
                _nameStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 17,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                };
                _nameStyle.normal.textColor = new Color(1f, 0.45f, 0.65f, 0.9f);
            }
            var name = AlwaysAIHooks.SpeakerName(dir);
            GUI.Label(new Rect(Screen.width / 2f - 150, Screen.height - 190, 300, 28), name, _nameStyle);
        }
        catch { }

        ContextOverlay.OnGUI();
    }

    private void Update()
    {
        if (!AlwaysAIPlugin.CfgEnabled.Value) return;

        // Watchdog: AI so'rovi juda uzoq kutilsa holatni bo'shatamiz
        AlwaysAIHooks.Watchdog();

        // Patchlar hali qo'llanmagan bo'lsa — PeaceDirector tayyor bo'lganda patch qil
        if (!_patched)
        {
            if (Time.unscaledTime < _patchRetryAt) { return; }
            _patchRetryAt = Time.unscaledTime + 2f;
            try
            {
                _patched = AlwaysAIHooks.TryPatchDeferred(AlwaysAIPlugin.Harmony);
            }
            catch (Exception ex)
            {
                AlwaysAIPlugin.Log.LogWarning("[alwaysai] deferred patch: " + ex.Message);
                _patchRetryAt = Time.unscaledTime + 5f;
            }
            if (_patched) return;
        }

        try
        {
            var dir = AlwaysAIHooks.Director;
            if (dir != null)
            {
                InputLimitPatch.Tick(); // yozish limitini 1000 ga oshirish

                if (AlwaysAIHooks.DirectorReady(dir) && Input.GetKeyDown(KeyCode.T))
                {
                    AlwaysAIHooks.OpenAIChat(dir, "hotkey T");
                }
            }
        }
        catch (Exception ex)
        {
            AlwaysAIPlugin.Log.LogWarning("[alwaysai] tick: " + ex.Message);
        }
    }
}
