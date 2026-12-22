using System;
using System.Reflection;
using HarmonyLib;
using MiSidePeaceMode;
using UnityEngine;

namespace AlwaysAI;

/// <summary>
/// To'liq AI: ovqat, uyqu, sovg'a, sillash, quchoqlash, kompliment, follow,
/// tier o'zgarishi, salomlashish — har bir hodisada AI javob beradi.
/// Barcha patchlar xavfsiz: original oqim avval ishlaydi, AI javobi keyin qo'shiladi.
/// </summary>
public static class FullAIHooks
{
    public static void Patch(Harmony harmony)
    {
        var dirType = AccessTools.TypeByName("MiSidePeaceMode.PeaceDirector");
        if (dirType == null) return;

        void TryPostfix(string methodName, string logName)
        {
            var m = AccessTools.Method(dirType, methodName);
            if (m == null)
            {
                AlwaysAIPlugin.Log.LogWarning($"[alwaysai] {logName}: metod topilmadi");
                return;
            }
            try
            {
                harmony.Patch(m, postfix: new HarmonyMethod(typeof(FullAIHooks), nameof(Generic_Postfix)));
                AlwaysAIPlugin.Log.LogInfo($"[alwaysai] patched: {logName}");
            }
            catch (Exception ex)
            {
                AlwaysAIPlugin.Log.LogWarning($"[alwaysai] {logName} patch xato: {ex.Message}");
            }
        }

        // Hodisa metodlari — postfix (original oqim keyin AI qo'shiladi)
        TryPostfix("DoPat", "DoPat (sillash)");
        TryPostfix("DoHug", "DoHug (quchoqlash)");
        TryPostfix("DoCompliment", "DoCompliment (kompliment)");
        TryPostfix("DoSpecial", "DoSpecial (maxsus)");
        TryPostfix("DoSleep", "DoSleep (uyqu)");
        TryPostfix("DoMeal", "DoMeal (ovqat)");
        TryPostfix("DoCook", "DoCook (pishirish)");
        TryPostfix("OnCarrotCut", "OnCarrotCut (sabzi)");
        TryPostfix("StartFollow", "StartFollow (ergashish)");
        TryPostfix("StopFollow", "StopFollow (ergashish o'chiq)");
        TryPostfix("DoNightTalk", "DoNightTalk (kechki suhbat)");

        // Parameterli metodlar
        var doGift = AccessTools.Method(dirType, "DoGift");
        if (doGift != null)
        {
            try
            {
                harmony.Patch(doGift, postfix: new HarmonyMethod(typeof(FullAIHooks), nameof(DoGift_Postfix)));
                AlwaysAIPlugin.Log.LogInfo("[alwaysai] patched: DoGift (sovga)");
            }
            catch (Exception ex)
            {
                AlwaysAIPlugin.Log.LogWarning("[alwaysai] DoGift patch xato: " + ex.Message);
            }
        }

        // TickMeal — har kadr, faqat ovqat tugaganda AI gapiradi
        TryPostfix("TickMeal", "TickMeal (ovqat tick)");

        // CheckTierChange — yurak o'zgarganda
        TryPostfix("CheckTierChange", "CheckTierChange (tier)");
    }

    // ---- Holat kuzatish ----
    private static float _lastMealAITalk = -999f;
    private static int _lastTier = -1;
    private static float _lastAITalkAt = 0f;
    private const float MinGapBetweenAI = 8f; // AI javoblari orasidagi minimal bo'shliq

    /// <summary>Umumiy postfix: hodisa nomiga qarab AI javobi yuboriladi.</summary>
    private static void Generic_Postfix(object __instance, MethodBase __originalMethod)
    {
        if (!AlwaysAIPlugin.CfgEnabled.Value) return;
        try
        {
            var name = __originalMethod.Name;

            // TickMeal har kadr — faqat ovqat tugagan paytda
            if (name == "TickMeal")
            {
                var mealWait = AccessTools.Field(__instance.GetType(), "mealWaiting")?.GetValue(__instance);
                if (mealWait is bool mw && mw) return;
                if (Time.time - _lastMealAITalk < 180f) return;
                _lastMealAITalk = Time.time;
                AskEventAI(__instance, "meal",
                    "(ovqat ye'ib bo'lingdi — Mita ta'm, kayfiyat haqida o'zicha gapiradi, o'yinchiga savol beradi)");
                return;
            }

            // CheckTierChange — faqat tier rostdan o'zgarganda
            if (name == "CheckTierChange")
            {
                try
                {
                    var s = GetMember(__instance, "S");
                    var affObj = GetMember(s, "Affection");
                    int aff = affObj != null ? (int)affObj : 0;
                    int tier = TierOf(aff);
                    if (_lastTier == -1) { _lastTier = tier; return; }
                    if (tier == _lastTier) return;
                    int delta = tier - _lastTier;
                    _lastTier = tier;
                    if (Time.time - _lastAITalkAt < MinGapBetweenAI) return;
                    AskEventAI(__instance, "tier",
                        delta > 0
                            ? $"(munosabat darajasi oshdi — {tier}-darajaga yetdingiz — Mita xursand, shu haqida tabiiy gapiradi)"
                            : $"(munosabat darajasi tushdi — {tier}-darajaga qaytdi — Mita xafa yoki tushunish bilan javob beradi)");
                }
                catch { }
                return;
            }

            // Follow holati — qisqa gap
            if (name == "StartFollow" || name == "StopFollow")
            {
                if (Time.time - _lastAITalkAt < MinGapBetweenAI) return;
                // follow o'z scripted qatorlarini o'ynatadi — AI ularga qo'shimcha gapiradi
                AskEventAI(__instance, "follow",
                    name == "StartFollow"
                        ? "(o'yinchiga ergashyapsiz — yoqimli izoh yoki hazil qiling)"
                        : "(ergashishni to'xtatdingiz — kichik izoh qiling, so'ng boshqa ishga o'ting)");
                return;
            }

            // Qolgan hodisalar
            string intent = name switch
            {
                "DoPat" => "(o'yinchi boshingizni silladi — tabiiy reaksiya, so'ng savol yoki taklif)",
                "DoHug" => "(o'yinchi sizni quchoqladi — hissiy reaksiya, minnatdorchilik yoki hazil)",
                "DoCompliment" => "(o'yinchi sizga kompliment qildi — uyalgan/xursand reaksiya, qarshi kompliment)",
                "DoSpecial" => "(o'zingizga xos maxsus hodisa — personajingizga mos javob)",
                "DoSleep" => "(o'yinchi siz bilan uxlashga yotdi — yotiq xayolsiz gap, so'ng uyquga ketishingiz)",
                "DoCook" => "(pishirishni boshladik — retsept, suhbat, o'yinchi bilan hamkorlik)",
                "OnCarrotCut" => "(pishirish muvaffaqiyatli — reaksiya, rag'bat)",
                "DoNightTalk" => "(kechki tinch suhbat — xayollar, yulduzlar, uyqu haqida mayin gapirish)",
                _ => "(hodisa sodir bo'ldi — personajingizga mos tabiiy javob)"
            };
            AskEventAI(__instance, name.ToLower().StartsWith("do") ? name.Substring(2).ToLower() : name.ToLower(), intent);
        }
        catch (Exception ex)
        {
            if (Time.frameCount % 600 == 0)
                AlwaysAIPlugin.Log.LogWarning("[alwaysai] generic_postfix: " + ex.Message);
        }
    }

    /// <summary>Maydonni topish (AlwaysAIHooks orqali).</summary>
    private static object GetMember(object obj, string name) => AlwaysAIHooks.GetMemberPublic(obj, name);

    private static void DoGift_Postfix(object __instance, string id)
    {
        if (!AlwaysAIPlugin.CfgEnabled.Value) return;
        try
        {
            AskEventAI(__instance, "gift",
                $"(o'yinchi sizga '{id}' sovg'asini berdi — shu sovg'aga personajingizga mos hissiy reaksiya bering)");
        }
        catch (Exception ex)
        {
            AlwaysAIPlugin.Log.LogWarning("[alwaysai] gift_postfix: " + ex.Message);
        }
    }

    // ---- Affection -> Tier hisoblash (moddagi TierMin bilan bir xil) ----
    private static int TierOf(int aff)
    {
        int[] mins = { -2147483648, -39, -19, -5, 5, 15, 30, 50, 80, 120 };
        int tier = 1;
        for (int i = 0; i < mins.Length; i++)
        {
            if (aff >= mins[i]) tier = i + 1;
        }
        return tier;
    }

    /// <summary>Hodisa uchun AI chaqiruvi — himoyalangan.</summary>
    private static void AskEventAI(object dir, string kind, string intent)
    {
        try
        {
            // interval tekshiruvi
            if (Time.time - _lastAITalkAt < MinGapBetweenAI) return;

            var busy = AccessTools.Field(dir.GetType(), "busy")?.GetValue(dir);
            if (busy is bool b && b) return;
            var chatOpen = AccessTools.Field(dir.GetType(), "chatOpen")?.GetValue(dir);
            if (chatOpen is bool co && co) return;
            var chatWaiting = AccessTools.Field(dir.GetType(), "chatWaiting")?.GetValue(dir);
            if (chatWaiting is bool w && w) return;

            // AiEnabled — statik FIELD (property emas!)
            var pmType = AccessTools.TypeByName("MiSidePeaceMode.PeaceMode");
            var aiEnabled = AccessTools.Field(pmType, "AiEnabled")?.GetValue(null) as BepInEx.Configuration.ConfigEntry<bool>;
            if (aiEnabled == null || !aiEnabled.Value) return;

            _lastAITalkAt = Time.time;
            AlwaysAIHooks.AskAI(dir, intent, kind, null);
        }
        catch (Exception ex)
        {
            AlwaysAIPlugin.Log.LogWarning("[alwaysai] ask_event: " + ex.Message);
        }
    }
}
