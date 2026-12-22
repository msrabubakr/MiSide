using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using BepInEx.Configuration;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MiSidePeaceMode;
using UnityEngine;

namespace AlwaysAI;

/// <summary>
/// MiSidePeaceMode 1.1.3 ichki tizimiga kirish va patchlar.
/// Barcha qator raqamlari dekompilyatsiya qilingan faylga mos (39,462 qator).
/// </summary>
public static class AlwaysAIHooks
{
    private static bool _inited;

    // ---- Reflection cache ----
    private static Type _directorType;    private static FieldInfo _fiChatHistory;      // List<ChatClient.Msg> chatHistory
    private static FieldInfo _fiChatOpen;         // bool chatOpen
    private static FieldInfo _fiChatWaiting;      // bool chatWaiting
    private static FieldInfo _fiIdleNext;         // float idleNext
    private static FieldInfo _fiRecentTopics;     // Queue<string> recentTopics
    private static FieldInfo _fiBusy;             // bool busy
    private static MethodInfo _miOpenChat;        // void OpenChat()
    private static MethodInfo _miSendChat;        // public void SendChat(string)
    private static MethodInfo _miPlay;            // void Play(IList<Line>, Action, bool)
    private static MethodInfo _miChatSystemPrompt;// string ChatSystemPrompt()
    private static MethodInfo _miAddAff;          // void AddAff(int)
    private static MethodInfo _miDid;             // void Did(string)
    private static PropertyInfo _piUi;            // PeaceUI DevUiObj
    private static PropertyInfo _piChatUiOpen;    // PeaceUI.InputOpen
    private static PropertyInfo _piChatUiText;    // PeaceUI.InputText
    private static MethodInfo _miUiOpenInput;     // void OpenInput(string, bool)
    private static MethodInfo _miUiCloseInput;    // void CloseInput()

    // ---- Patch holati ----
    private static readonly List<string> MemoryBuffer = new();

    // ================= KIRISH YORDAMCHILARI =================

    public static UnityEngine.Object Director
    {
        get
        {
            _directorType ??= AccessTools.TypeByName("MiSidePeaceMode.PeaceDirector");
            if (_directorType == null) return null;
            var fld = AccessTools.Field(_directorType, "Instance");
            return fld?.GetValue(null) as UnityEngine.Object;
        }
    }

    public static bool DirectorReady(object dir)
    {
        try
        {
            var ready = AccessTools.Property(dir.GetType(), "DevReady")?.GetValue(dir);
            return ready is bool b && b;
        }
        catch { return false; }
    }

    private static void EnsureInit(object dir)
    {
        if (_inited) return;
        var t = dir.GetType();
        _directorType = t;
        _fiChatHistory = AccessTools.Field(t, "chatHistory");
        _fiChatOpen = AccessTools.Field(t, "chatOpen");
        _fiChatWaiting = AccessTools.Field(t, "chatWaiting");
        _fiIdleNext = AccessTools.Field(t, "idleNext");
        _fiRecentTopics = AccessTools.Field(t, "recentTopics");
        _fiBusy = AccessTools.Field(t, "busy");
        _miOpenChat = AccessTools.Method(t, "OpenChat");
        _miSendChat = AccessTools.Method(t, "SendChat");
        _miPlay = AccessTools.Method(t, "Play");
        _miChatSystemPrompt = AccessTools.Method(t, "ChatSystemPrompt");
        _miAddAff = AccessTools.Method(t, "AddAff");
        _miDid = AccessTools.Method(t, "Did");
        _piUi = AccessTools.Property(t, "DevUiObj");
        var uiType = AccessTools.TypeByName("MiSidePeaceMode.PeaceUI");
        if (uiType != null)
        {
            _piChatUiOpen = AccessTools.Property(uiType, "InputOpen");
            _piChatUiText = AccessTools.Property(uiType, "InputText");
            _miUiOpenInput = AccessTools.Method(uiType, "OpenInput");
            _miUiCloseInput = AccessTools.Method(uiType, "CloseInput");
        }
        _inited = true;
        AlwaysAIPlugin.Log.LogInfo("[alwaysai] reflection init OK");
    }

    private static object Ui(object dir) => _piUi?.GetValue(dir);

    private static List<ChatClient.Msg> History(object dir)
    {
        var hist = _fiChatHistory?.GetValue(dir);
        return hist as List<ChatClient.Msg>;
    }

    private static void LoadHistory(object dir)
    {
        // LoadChat() private — LoadChat mantiqini reflection bilan chaqirish o'rniga
        // biz uni OpenChat ichida qoldiramiz; biz faqat tarixni o'zgartiramiz.
        var hist = History(dir);
        if (hist == null)
        {
            // chatHistory null -> OpenChat LoadChat chaqiradi; bizning kengaytma keyin ishlaydi
            _miOpenChat?.Invoke(dir, null);
            hist = History(dir);
            // OpenChat darhol oyna ochdi — bizning oqim boshqaradi
        }
    }

    // ================= HARMONY PATCHLAR =================

    private static bool _deferredDone;

    /// <summary>Peace Mode yuklangandan keyin chaqiriladi (Ticker'dan). true = patch qilindi.</summary>
    public static bool TryPatchDeferred(Harmony harmony)
    {
        if (_deferredDone) return true;
        // PeaceMode statik klassi mavjud bo'lsa demak mod yuklangan
        var pmType = AccessTools.TypeByName("MiSidePeaceMode.PeaceMode");
        if (pmType == null) return false;
        Patch(harmony);
        _deferredDone = true;
        return true;
    }

    public static void Patch(Harmony harmony)
    {
        var dirType = AccessTools.TypeByName("MiSidePeaceMode.PeaceDirector");
        if (dirType == null)
        {
            AlwaysAIPlugin.Log.LogWarning("[alwaysai] PeaceDirector topilmadi — patch o'tkazib yuborildi");
            return;
        }

        void TryPatch(MethodBase original, HarmonyMethod prefix, HarmonyMethod postfix, string name)
        {
            if (original == null)
            {
                AlwaysAIPlugin.Log.LogWarning($"[alwaysai] {name}: metod topilmadi, o'tkazib yuborildi");
                return;
            }
            try
            {
                harmony.Patch(original, prefix: prefix, postfix: postfix);
                AlwaysAIPlugin.Log.LogInfo($"[alwaysai] patched: {name}");
            }
            catch (Exception ex)
            {
                AlwaysAIPlugin.Log.LogWarning($"[alwaysai] {name} patch xato: {ex.Message}");
            }
        }

        // 1) DoTalk (tayyor mavzular) -> AI javobiga almashtirish
        TryPatch(AccessTools.Method(dirType, "DoTalk"),
            new HarmonyMethod(typeof(AlwaysAIHooks), nameof(DoTalk_Prefix)), null, "DoTalk");

        // 2) Tick — idle talk boshqaruvi (prefix: tayyor gaplarni bostirish; postfix: AI idle)
        var tickMethod = AccessTools.Method(dirType, "Tick");
        if (tickMethod != null)
        {
            try
            {
                harmony.Patch(tickMethod,
                    prefix: new HarmonyMethod(typeof(AlwaysAIHooks), nameof(Tick_Prefix)),
                    postfix: new HarmonyMethod(typeof(AlwaysAIHooks), nameof(Tick_Postfix)));
                AlwaysAIPlugin.Log.LogInfo("[alwaysai] patched: Tick (pre+post)");
            }
            catch (Exception ex)
            {
                AlwaysAIPlugin.Log.LogWarning("[alwaysai] Tick patch xato: " + ex.Message);
            }
        }

        // 3) SendChat — postfix (zaxira)
        TryPatch(AccessTools.Method(dirType, "SendChat"),
            null, new HarmonyMethod(typeof(AlwaysAIHooks), nameof(SendChat_Postfix)), "SendChat");

        // 4) OpenMainMenu — E bilan chat (agar sozlangan bo'lsa)
        TryPatch(AccessTools.Method(dirType, "OpenMainMenu"),
            new HarmonyMethod(typeof(AlwaysAIHooks), nameof(OpenMainMenu_Prefix)), null, "OpenMainMenu");

        // 4b) TickChat — AI kutayotganda mouse'ni bo'shatish (postfix)
        TryPatch(AccessTools.Method(dirType, "TickChat"),
            null, new HarmonyMethod(typeof(AlwaysAIHooks), nameof(TickChat_Postfix)), "TickChat");

        // 4c) CloseChat — yopilganda mouse'ni bo'shatish (postfix)
        TryPatch(AccessTools.Method(dirType, "CloseChat"),
            null, new HarmonyMethod(typeof(AlwaysAIHooks), nameof(CloseChat_Postfix)), "CloseChat");

        // 4d) Update — MUHIM watchdog: Tick istisnolaridan keyin ham ishlaydi
        TryPatch(AccessTools.Method(dirType, "Update"),
            null, new HarmonyMethod(typeof(AlwaysAIHooks), nameof(Update_Postfix)), "Update");

        // 4e) BeginInteraction — interaktiv rejimni kuzatish (prefix: hisoblagich)
        TryPatch(AccessTools.Method(dirType, "BeginInteraction"),
            new HarmonyMethod(typeof(AlwaysAIHooks), nameof(BeginInteraction_Prefix)), null, "BeginInteraction");

        // 4f) EndInteraction — kuzatuvchi (postfix: hisoblagich kamayadi)
        TryPatch(AccessTools.Method(dirType, "EndInteraction"),
            null, new HarmonyMethod(typeof(AlwaysAIHooks), nameof(EndInteraction_Postfix)), "EndInteraction");

        // 5) Memory — xotirani kengaytirish
        TryPatch(AccessTools.Method(dirType, "Memory"),
            null, new HarmonyMethod(typeof(AlwaysAIHooks), nameof(Memory_Postfix)), "Memory");

        // 6) HUD card'ga context ko'rsatkichini qo'shish
        HudContextPatch.Patch(harmony);

        // 7) To'liq AI: ovqat, uyqu, sovg'a, sillash va h.k.
        FullAIHooks.Patch(harmony);

        AlwaysAIPlugin.Log.LogInfo("[alwaysai] harmony patchlar tugadi");
    }

    /// <summary>TickChat postfix: AI javobi kutilyapti (chatWaiting) bo'lsa mouse'ni bo'shatish.
    /// Mod har kadr HoldControls(true) qiladi chat ochiq bo'lsa — kutish paytida buni bekor qilamiz.</summary>
    private static void TickChat_Postfix(object __instance)
    {
        if (!AlwaysAIPlugin.CfgEnabled.Value) return;
        try
        {
            if (GetMember(__instance, "chatWaiting") is bool w && w)
            {
                AccessTools.Method(__instance.GetType(), "HoldControls")?.Invoke(__instance, new object[] { false });
            }
        }
        catch { }
    }

    /// <summary>Maydonni topish (keshlangan): property bo'lsa ham, field bo'lsa ham.</summary>
    private static readonly Dictionary<(Type, string), MemberInfo> _memberCache = new();

    private static MemberInfo ResolveMember(Type t, string name)
    {
        var key = (t, name);
        if (_memberCache.TryGetValue(key, out var m)) return m;
        m = (MemberInfo)AccessTools.Field(t, name) ?? AccessTools.Property(t, name);
        _memberCache[key] = m;
        return m;
    }

    private static object GetMember(object obj, string name)
    {
        if (obj == null) return null;
        var m = ResolveMember(obj.GetType(), name);
        return m switch
        {
            FieldInfo f => f.GetValue(obj),
            PropertyInfo p => p.GetValue(obj),
            _ => null
        };
    }

    /// <summary>Tashqi klasslar uchun ochiq kirish.</summary>
    public static object GetMemberPublic(object obj, string name) => GetMember(obj, name);

    private static void SetMember(object obj, string name, object value)
    {
        if (obj == null) return;
        var m = ResolveMember(obj.GetType(), name);
        switch (m)
        {
            case FieldInfo f: f.SetValue(obj, value); break;
            case PropertyInfo p when p.CanWrite: p.SetValue(obj, value); break;
        }
    }

    /// <summary>Gapirayotgan Mita'ning inglizcha nomi (subtitle tepasida ko'rsatiladi).</summary>
    public static string SpeakerName(object dir)
    {
        try
        {
            var pn = GetMember(dir, "Pn");
            var id = GetMember(pn, "Id") as string ?? "";
            return id switch
            {
                "crazy" => "Mita",
                "kind" => "Kind Mita",
                "cap" => "Cappie",
                "mila" => "Mila",
                "sleepy" => "Sleepy Mita",
                "short" => "Short-haired Mita",
                "chibi" => "Chibi Mita",
                _ => "Mita"
            };
        }
        catch { return "Mita"; }
    }

    /// <summary>Tashqaridan kirish: chatHistory (Harmony patchlar uchun ham).</summary>
    public static List<ChatClient.Msg> GetHistory(object dir)
    {
        try
        {
            EnsureInit(dir);
            return History(dir);
        }
        catch { return null; }
    }

    /// <summary>Config qiymatlarini bir marta kengaytirish.</summary>
    public static void ApplyConfigOverrides()
    {
        try
        {
            var pmType = AccessTools.TypeByName("MiSidePeaceMode.PeaceMode");
            if (pmType == null) return;

            var maxTokens = AccessTools.Field(pmType, "AiMaxTokens")?.GetValue(null) as ConfigEntry<int>;
            if (maxTokens != null && maxTokens.Value < AlwaysAIPlugin.CfgMaxTokens.Value)
            {
                maxTokens.Value = AlwaysAIPlugin.CfgMaxTokens.Value;
                AlwaysAIPlugin.Log.LogInfo($"[alwaysai] AiMaxTokens -> {maxTokens.Value}");
            }
        }
        catch (Exception ex)
        {
            AlwaysAIPlugin.Log.LogWarning("[alwaysai] config override: " + ex.Message);
        }
    }

    // ================= PATCH METODLARI =================

    /// <summary>E bosilganda ham chat ochish (agar sozlangan bo'lsa).
    /// OpenMainMenu prefix: agar E opens chat bo'lsa va player yaqin bo'lsa — menyu o'rniga chat.</summary>
    private static bool OpenMainMenu_Prefix(object __instance)
    {
        if (!AlwaysAIPlugin.CfgEnabled.Value || !AlwaysAIPlugin.CfgEOpensChat.Value) return true;
        try
        {
            EnsureInit(__instance);
            var ui = Ui(__instance);
            if (ui == null) return true;
            var open = _piChatUiOpen?.GetValue(ui);
            var menuOpenProp = AccessTools.Property(__instance.GetType(), "MenuOpen");
            var menuOpen = menuOpenProp?.GetValue(__instance);
            // Menyu ochiq bo'lsa oddiy ishlashiga qo'yamiz (yopish uchun)
            if (menuOpen is bool mo && mo) return true;
            // Chat ochiq bo'lsa ham original
            var chatOpen = _fiChatOpen?.GetValue(__instance);
            if (chatOpen is bool co && co) return true;

            OpenAIChat(__instance, "hotkey E");
            return false; // menyu ochilmasin
        }
        catch (Exception ex)
        {
            AlwaysAIPlugin.Log.LogWarning("[alwaysai] E-chat: " + ex.Message);
            return true;
        }
    }

    /// <summary>T tugmasi — ichki chaqiruv (Ticker ham chaqiradi).</summary>
    public static void OpenAIChat(object dir, string source)
    {
        try
        {
            EnsureInit(dir);
            var chatOpen = _fiChatOpen?.GetValue(dir);
            var busy = _fiBusy?.GetValue(dir);

            // AI so'rovi javobini kutayotgan bo'lsa — ikkinchi marta ochmaymiz
            if (chatOpen is bool co && co) return;
            if (busy is bool b && b)
            {
                // dialog o'ynayapti — kutish (fokusni buzmaymiz)
                return;
            }

            AlwaysAIPlugin.Log.LogInfo($"[alwaysai] chat ochilyapti ({source})");

            // OpenChat = LoadChat + chatOpen=true + BeginInteraction + ui.OpenInput + HoldControls
            _miOpenChat?.Invoke(dir, null);
            EnsureBiggerContext(dir);
        }
        catch (Exception ex)
        {
            AlwaysAIPlugin.Log.LogWarning("[alwaysai] OpenAIChat: " + ex.Message);
        }
    }

    /// <summary>chatHistory chegarasini (40) kengaytirish — SendChat'dan keyin.</summary>
    private static void SendChat_Postfix(object __instance)
    {
        try
        {
            EnsureInit(__instance);
            var hist = History(__instance);
            if (hist == null) return;
            // 40 cap'ni 200gacha ruxsat: SendChat RemoveRange qilgan bo'lsa qaytarish imkonsiz,
            // shuning uchun SaveChat ham 40 yozadi — biz o'zimiz yozmaymiz, chunki mod yozadi.
            // Katta kontekst uchun biz aytmadik: tarix 40 qoladi, lekin AI'ga 60 xabar yuborish
            // mumkin (config HistoryLimit). Bu yerda faqat "AiMaxTokens" override qilinadi.
        }
        catch { }
    }

    /// <summary>Memory() natijasini kengaytirish: Take(14) o'rniga CfgMemoryLines.</summary>
    private static void Memory_Postfix(ref List<string> __result)
    {
        try
        {
            if (!AlwaysAIPlugin.CfgEnabled.Value) return;
            if (__result == null) return;
            // Memory() Take(14) bilan kesadi — biz qisqartirmaymiz, lekin qo'shimcha qatorlarni
            // (agar faylda bo'lsa) qayta yuklab kengaytiramiz.
            var want = AlwaysAIPlugin.CfgMemoryLines.Value;
            if (__result.Count >= want) return;

            // Fayldan to'liq o'qish
            var dir = Director;
            if (dir == null) return;
            var fileId = PersonaId(dir);
            var path = System.IO.Path.Combine(
                BepInEx.Paths.ConfigPath, "MiSidePeaceMode_" + fileId + ".memory.txt");
            if (!System.IO.File.Exists(path)) return;
            var lines = System.IO.File.ReadAllLines(path)
                .Select(l => l.Trim())
                .Where(l => l.StartsWith("-"))
                .Take(want)
                .ToList();
            if (lines.Count > __result.Count)
            {
                AlwaysAIPlugin.Log.LogInfo($"[alwaysai] memory kengaytirildi: {__result.Count} -> {lines.Count}");
                __result = lines;
            }
        }
        catch (Exception ex)
        {
            AlwaysAIPlugin.Log.LogWarning("[alwaysai] memory_postfix: " + ex.Message);
        }
    }

    /// <summary>Tick'dan keyin: T bosilganini ham shu yerda ushlash mumkin (zaxira).
    /// Asosiysi: idle talk AI rejimida idleNext'ni siljitish.</summary>
    /// <summary>Tick'dan OLDIN: tayyor idle gaplarni bostirish (idleNext'ni uzoqqa suramiz).
    /// Shunda original `L.Idle` satri umuman ishlatilmaydi.</summary>
    private static void Tick_Prefix(object __instance)
    {
        if (!AlwaysAIPlugin.CfgEnabled.Value || !AlwaysAIPlugin.CfgAiIdleTalk.Value) return;
        try
        {
            EnsureInit(__instance);
            var idleF = _fiIdleNext;
            if (idleF == null) return;
            float now = Time.time;
            float idleNext = (float)idleF.GetValue(__instance);
            if (idleNext < now + 3600f)
            {
                idleF.SetValue(__instance, now + 3600f);
            }
        }
        catch { }
    }

    private static void Tick_Postfix(object __instance)
    {
        if (!AlwaysAIPlugin.CfgEnabled.Value) return;
        try
        {
            // AI idle talkni birinchi marta ishga tushirganimizda o'rnatamiz
            EnsureInit(__instance);
            if (AlwaysAIPlugin.CfgAiIdleTalk.Value)
            {
                AIIdleTalkTick(__instance);
            }
        }
        catch (Exception ex)
        {
            // Tick har kadrda ishlaydi — xatolarni cheklab loglaymiz
            if (Time.frameCount % 600 == 0)
                AlwaysAIPlugin.Log.LogWarning("[alwaysai] tick_postfix: " + ex.Message);
        }
    }

    // ================= DO_TALK -> AI =================

    /// <summary>DoTalk (tayyor mavzular) — AI javobiga almashtirish.
    /// Original o'chiriladi (return false), AI javobini Play bilan chiqaramiz.</summary>
    private static bool DoTalk_Prefix(object __instance)
    {
        if (!AlwaysAIPlugin.CfgEnabled.Value || !AlwaysAIPlugin.CfgAiTopics.Value) return true;
        try
        {
            EnsureInit(__instance);
            var busy = _fiBusy?.GetValue(__instance);
            if (busy is bool b && b) return false; // band bo'lsa hech narsa qilmaymiz

            _miDid?.Invoke(__instance, new object[] { "talk" });
            // AddAff(1) originalda bor edi
            _miAddAff?.Invoke(__instance, new object[] { 1 });

            // AI'ga "Talk" intentini yuborish — user xabari sifatida umumiy ishga tushirish
            AskAI(__instance, "(o'yinchi suhbatni boshladi — Cappie o'zidan biror qiziqarli narsa aytadi)",
                "talk", CheckMilestonesOf(__instance));
            return false; // original ishlamasin
        }
        catch (Exception ex)
        {
            AlwaysAIPlugin.Log.LogWarning("[alwaysai] dotalk_prefix: " + ex.Message);
            return true; // xato bo'lsa original ishlasin
        }
    }

    private static Action CheckMilestonesOf(object dir)
    {
        var mi = AccessTools.Method(dir.GetType(), "CheckMilestones");
        if (mi == null) return null;
        return () => { try { mi.Invoke(dir, null); } catch { } };
    }

    // ================= AI YORDAMCHILARI =================

    /// <summary>AI'ga so'rov yuborish (modning ChatClient.Ask orqali).</summary>
    public static void AskAI(object dir, string userText, string kind, Action after, bool light = false)
    {
        try
        {
            var pmType = AccessTools.TypeByName("MiSidePeaceMode.PeaceMode");
            // Diqqat: bular PROPERTY emas, public static FIELD'lar (ConfigEntry)
            var aiEnabled = AccessTools.Field(pmType, "AiEnabled")?.GetValue(null) as ConfigEntry<bool>;
            if (aiEnabled == null || !aiEnabled.Value)
            {
                AlwaysAIPlugin.Log.LogWarning("[alwaysai] AiEnabled=false — o'yinda AI chat yoqilmagan");
                return;
            }
            var endpoint = AccessTools.Field(pmType, "AiEndpoint")?.GetValue(null) as ConfigEntry<string>;
            var model = AccessTools.Field(pmType, "AiModel")?.GetValue(null) as ConfigEntry<string>;
            var key = AccessTools.Field(pmType, "AiApiKey")?.GetValue(null) as ConfigEntry<string>;
            var maxT = AccessTools.Field(pmType, "AiMaxTokens")?.GetValue(null) as ConfigEntry<int>;
            var temp = AccessTools.Field(pmType, "AiTemperature")?.GetValue(null) as ConfigEntry<float>;
            var timeout = AccessTools.Field(pmType, "AiTimeout")?.GetValue(null) as ConfigEntry<int>;

            EnsureBiggerContext(dir);
            var hist = History(dir) ?? new List<ChatClient.Msg>();

            var msgs = new List<ChatClient.Msg>();
            var sys = _miChatSystemPrompt?.Invoke(dir, null) as string ?? "";
            // Xotiramizni qo'shamiz
            sys += "\n" + MemoryPromptExtra(dir);
            msgs.Add(new ChatClient.Msg("system", sys));

            int take = AlwaysAIPlugin.CfgHistoryLimit.Value;
            var last = hist.Skip(Math.Max(0, hist.Count - take)).ToList();
            foreach (var m in last) msgs.Add(m);

            msgs.Add(new ChatClient.Msg("user", userText));

            // kutish belgisi
            SetGamePrompt(dir, "thinking…");
            var chatWaiting = _fiChatWaiting;
            chatWaiting?.SetValue(dir, true);
            _askStartedAt = Time.time;
            // Javob kutilyapti: mouse va harakat bo'shatilsin (o'yinchi yura olsin)
            FreeControlsWhileWaiting(dir);

            var chatClient = AccessTools.TypeByName("MiSidePeaceMode.ChatClient");
            var ask = AccessTools.Method(chatClient, "Ask");

            // GLM reasoning modellarini toza javobga o'tkazish: reasoning_effort yuboriladi
            // (modning ChatClient.Ask o'zi retry/quirks bilan ishlaydi, biz faqat model nomini
            // qoldiramiz; agar content null qaytsa — javob reasoning_content bo'lishi mumkin,
            // shu holda mod toza matnni ajratib oladi)
            ask?.Invoke(null, new object[]
            {
                endpoint?.Value, model?.Value, key?.Value,
                msgs, maxT?.Value ?? 500, temp?.Value ?? 0.8f, timeout?.Value ?? 90,
                (Action<string>)(answer =>
                {
                    try
                    {
                        _askStartedAt = 0f; // keyingi idle talk uchun bo'shatish
                        chatWaiting?.SetValue(dir, false);
                        ClearGamePrompt(dir);
                        // Reasoning model javoblarini tozalash: "thinking process" bloki
                        if (answer != null && (answer.Contains("thinking process") || answer.Contains("Let me")))
                        {
                            // GLM content null bo'lganda mod ReadAnswer reasoning_content oladi —
                            // uni tozalash: oxirgi 2-3 gapni olish
                            var sentences = System.Text.RegularExpressions.Regex.Split(answer, @"(?<=[.!?…~])\s+");
                            if (sentences.Length > 3)
                            {
                                // "Here's a thinking process" kabi boshlanishlarni tashlab,
                                // oxirgi personaj gapini olishga harakat
                                var lastIdx = answer.LastIndexOf('"');
                                if (lastIdx > 0 && answer.Length - lastIdx < 400)
                                    answer = answer.Substring(lastIdx).Trim('"', ' ', '\n');
                            }
                        }
                        // ChatLines parse
                        var chatLines = AccessTools.Method(dir.GetType(), "ChatLines");
                        var args2 = new object[] { answer, null };
                        var linesObj = chatLines?.Invoke(dir, args2);
                        var clean = args2[1] as string ?? answer;

                        // AI belgisi: birinchi qator boshiga qo'shamiz (foydalanuvchi AI javobini taniy olsin)
                        try
                        {
                            if (linesObj is System.Collections.Generic.List<Line> lineList && lineList.Count > 0)
                            {
                                lineList[0].text = "AI · " + lineList[0].text;
                            }
                        }
                        catch { }

                        // tarixga yozish
                        hist.Add(new ChatClient.Msg("user", userText));
                        hist.Add(new ChatClient.Msg("assistant", clean));
                        while (hist.Count > 2000) hist.RemoveAt(0);
                        chatSinceMemory++;
                        _miDid?.Invoke(dir, new object[] { kind });
                        var chatAffDay = AccessTools.Field(dir.GetType(), "chatAffDay");
                        var chatAffToday = AccessTools.Field(dir.GetType(), "chatAffToday");
                        if (chatAffDay != null && chatAffToday != null)
                        {
                            var day = (int)chatAffDay.GetValue(dir);
                            var today = (int)chatAffToday.GetValue(dir);
                            if (day != CurrentDay(dir))
                            {
                                chatAffDay.SetValue(dir, CurrentDay(dir));
                                chatAffToday.SetValue(dir, 0);
                            }
                            if ((int)chatAffToday.GetValue(dir) < 6)
                            {
                                chatAffToday.SetValue(dir, (int)chatAffToday.GetValue(dir) + 1);
                                _miAddAff?.Invoke(dir, new object[] { 1 });
                            }
                        }
                        // Play
                        AlwaysAIPlugin.Log.LogInfo("[alwaysai] step: play start");
                        _miPlay?.Invoke(dir, new object[] { linesObj, after, light });
                        AlwaysAIPlugin.Log.LogInfo("[alwaysai] step: play done");

                        // TTS: javobni ovoz qilib ijro etish (Cappie ovozi bilan)
                        try
                        {
                            if (AlwaysAIPlugin.CfgTTS.Value)
                            {
                                VoicePlayer.Speak(clean, $"a{Math.Abs(clean.GetHashCode())}");
                            }
                        }
                        catch { }
                    }
                    catch (Exception ex)
                    {
                        chatWaiting?.SetValue(dir, false);
                        AlwaysAIPlugin.Log.LogWarning("[alwaysai] ai_answer: " + ex.Message);
                    }
                }),
                (Action<string>)(error =>
                {
                    chatWaiting?.SetValue(dir, false);
                    ClearGamePrompt(dir);
                    AlwaysAIPlugin.Log.LogWarning("[alwaysai] ai_error: " + error);
                })
            });
        }
        catch (Exception ex)
        {
            AlwaysAIPlugin.Log.LogWarning("[alwaysai] askai: " + ex.Message);
            // busy/chatWaiting qotib qolmasin
            try
            {
                SetMember(dir, "chatWaiting", false);
                var bObj = GetMember(dir, "busy");
                if (bObj is bool b && b)
                {
                    // dialog navbati bo'sh bo'lsa busy'ni bo'shatamiz
                    var q = GetMember(dir, "queue");
                    var count = q != null ? (int)(GetMember(q, "Count") ?? 0) : 0;
                    if (count == 0) SetMember(dir, "busy", false);
                }
                SetMember(dir, "gamePrompt", null);
            }
            catch { }
        }
    }

    private static int chatSinceMemory;

    private static float _askStartedAt;

    // Interaktiv rejim kuzatuvchisi (BeginInteraction/EndInteraction hisobi)
    private static int _interactionActive;

    /// <summary>BeginInteraction prefix: interaktiv rejim yoqildi deb belgilaymiz.</summary>
    private static void BeginInteraction_Prefix(object __instance)
    {
        try
        {
            // faqat haqiqiy ON bo'lsa hisoblaymiz (shart tekshirilmagan — original o'zi tekshiradi)
            if (_interactionActive == 0) _interactionActiveSince = Time.time;
            _interactionActive++;
            if (_interactionActive > 8) _interactionActive = 8; // cheklov
        }
        catch { }
    }

    /// <summary>EndInteraction postfix: hisoblagich kamayadi.</summary>
    private static void EndInteraction_Postfix(object __instance)
    {
        try
        {
            if (_interactionActive > 0) _interactionActive--;
        }
        catch { }
    }

    /// <summary>Agar interaktiv rejim juda uzoq ON bo'lsa va chat/busy bo'lmasa — majburiy bo'shatamiz.</summary>
    private static void ForceReleaseIfStuck(object __instance)
    {
        try
        {
            if (_interactionActive <= 0) return;
            var busy = GetMember(__instance, "busy");
            var chatOpen = GetMember(__instance, "chatOpen");
            var chatWaiting = GetMember(__instance, "chatWaiting");
            if (busy is bool b && b) return;           // dialog o'ynayapti — normal
            if (chatOpen is bool co && co) return;     // chat ochiq — normal
            if (chatWaiting is bool w && w) return;    // javob kutilmoqda — normal

            // 25 soniyadan ortiq interaktiv ON va hech narsa ishlamayapti — sokilgan
            if (Time.time - _interactionActiveSince > 25f)
            {
                _interactionActive = 0;
                AlwaysAIPlugin.Log.LogWarning("[alwaysai] interaktiv rejim qotgan — majburiy bo'shatiladi");
                AccessTools.Method(__instance.GetType(), "EndInteraction")?.Invoke(__instance, null);
                AccessTools.Method(__instance.GetType(), "HoldControls")?.Invoke(__instance, new object[] { false });
                try
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                catch { }
            }
        }
        catch { }
    }

    private static float _interactionActiveSince;

    /// <summary>CloseChat postfix: chat yopilgandan keyin dialog o'ynamayotgan bo'lsa — bo'shatamiz.</summary>
    private static void CloseChat_Postfix(object __instance)
    {
        if (!AlwaysAIPlugin.CfgEnabled.Value) return;
        try
        {
            var busy = GetMember(__instance, "busy");
            if (busy is bool b && b) return; // dialog o'ynayapti — keyin bo'shatiladi
            ForceReleaseIfStuck(__instance);
        }
        catch { }
    }

    /// <summary>Update postfix: Tick istisnolaridan keyin ham muhim bo'shatish — MUHIM xavfsizlik to'ri.</summary>
    private static void Update_Postfix(object __instance)
    {
        if (!AlwaysAIPlugin.CfgEnabled.Value) return;
        try
        {
            // 1) AI javobi kutilayotganda va tugaganda holatni tozalash
            if (_askStartedAt > 0f && Time.time - _askStartedAt > 25f)
            {
                _askStartedAt = 0f;
                SetMember(__instance, "chatWaiting", false);
                SetMember(__instance, "gamePrompt", null);
                AccessTools.Method(__instance.GetType(), "HoldControls")?.Invoke(__instance, new object[] { false });
                try { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; } catch { }
                AlwaysAIPlugin.Log.LogWarning("[alwaysai] update-watchdog: AI javobi kelmadi");
            }
            // 2) Interaktiv rejim qotganini tekshirish
            ForceReleaseIfStuck(__instance);
        }
        catch { }
    }

    /// <summary>AI so'rovi uzoq kutilsa (25s) holatni bo'shatadi va har doim ishlaydi.</summary>
    public static void Watchdog()
    {
        try
        {
            if (_askStartedAt <= 0f) return;
            if (Time.time - _askStartedAt < 25f) return;
            _askStartedAt = 0f;
            var dir = Director;
            if (dir == null)
            {
                // Director topilmadi: hech bo'lsa mouse'ni bo'shatamiz
                try { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; } catch { }
                return;
            }
            SetMember(dir, "chatWaiting", false);
            SetMember(dir, "gamePrompt", null);
            // busy ham bo'shatilsin (dialog navbati bo'sh bo'lsa)
            try
            {
                if (GetMember(dir, "busy") is bool b && b)
                {
                    var q = GetMember(dir, "queue");
                    var count = q != null ? (int)(GetMember(q, "Count") ?? 0) : 0;
                    if (count == 0) SetMember(dir, "busy", false);
                }
            }
            catch { }
            // Boshqaruvni qaytarish: HoldControls(false) + mouse bo'shatish
            try { AccessTools.Method(dir.GetType(), "HoldControls")?.Invoke(dir, new object[] { false }); } catch { }
            try
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            catch { }
            // Interaktiv rejim ham qotgan bo'lishi mumkin — ForceRelease chaqiriladi
            ForceReleaseIfStuck(Director);
            AlwaysAIPlugin.Log.LogWarning("[alwaysai] watchdog: holat bo'shatildi");
        }
        catch { }
    }

    /// <summary>AI javobi kutilyapti — mouse va harakat bo'shatilsin (o'yinchi yura olsin).</summary>
    private static void FreeControlsWhileWaiting(object dir)
    {
        try
        {
            // HoldControls(false) — mouse qulfini ochadi
            AccessTools.Method(dir.GetType(), "HoldControls")?.Invoke(dir, new object[] { false });
        }
        catch { }
    }

    /// <summary>Mita boshini va tanasini o'yinchiga burish.</summary>
    private static void LookAtPlayer(object dir)
    {
        var look = AccessTools.Field(dir.GetType(), "mitaLook")?.GetValue(dir);
        if (look == null) return;
        var lookType = look.GetType();
        try { AccessTools.Method(lookType, "Activation")?.Invoke(look, new object[] { true }); } catch { }
        try { AccessTools.Method(lookType, "LookOnPlayerAndRotate")?.Invoke(look, null); } catch { }
    }

    private static int CurrentDay(object dir)
    {
        var s = GetMember(dir, "S");
        return (int)(GetMember(s, "Day") ?? 0);
    }

    private static void SetGamePrompt(object dir, string text) => SetMember(dir, "gamePrompt", text);

    private static void ClearGamePrompt(object dir) => SetGamePrompt(dir, null);

    private static string PersonaId(object dir)
    {
        try
        {
            var pn = GetMember(dir, "Pn");
            return GetMember(pn, "Id") as string ?? "crazy";
        }
        catch { return "crazy"; }
    }

    /// <summary>Xotiramiz — kengaytirilgan Memory + bizning qo'shimcha eslatmalar.</summary>
    private static string MemoryPromptExtra(object dir)
    {
        try
        {
            var id = PersonaId(dir);
            var extra = System.IO.Path.Combine(
                BepInEx.Paths.ConfigPath, "AlwaysAI_" + id + ".memory.txt");
            if (!System.IO.File.Exists(extra)) return "";
            var lines = System.IO.File.ReadAllLines(extra).Take(50);
            var all = string.Join("\n", lines);
            return "[AlwaysAI qo'shimcha xotira]\n" + all + "\n";
        }
        catch { return ""; }
    }

    /// <summary>chatHistory chegara 40 — lekin biz SaveChat'da yozilmagan qismlarni yo'qotmaslik
    /// uchun tarixni ichida ko'paytira olmaymiz (mod SaveChat 40 yozadi). Katta kontekst
    /// uchun HistoryLimit config'iga tayanamiz. Bu metod chat ochilganda tarixni kengaytiradi.</summary>
    private static void EnsureBiggerContext(object dir)
    {
        try
        {
            var hist = History(dir);
            if (hist == null) return;
            // fayldan ko'proq yuklash: LoadChat 40 o'qiydi, biz to'liq faylni o'qib qo'shamiz
            var id = PersonaId(dir);
            var path = System.IO.Path.Combine(
                BepInEx.Paths.ConfigPath, "MiSidePeaceMode_" + id + ".chat.txt");
            if (!System.IO.File.Exists(path)) return;
            var all = System.IO.File.ReadAllLines(path);
            if (all.Length <= hist.Count) return;
            var merged = new List<ChatClient.Msg>();
            foreach (var line in all)
            {
                int tab = line.IndexOf('\t');
                if (tab <= 0) continue;
                var role = line.Substring(0, tab);
                if (role != "user" && role != "assistant") continue;
                merged.Add(new ChatClient.Msg(role, line.Substring(tab + 1)));
            }
            if (merged.Count > hist.Count)
            {
                _fiChatHistory?.SetValue(dir, merged);
                AlwaysAIPlugin.Log.LogInfo($"[alwaysai] tarix kengaytirildi: {hist.Count} -> {merged.Count}");
            }
        }
        catch (Exception ex)
        {
            AlwaysAIPlugin.Log.LogWarning("[alwaysai] bigger_context: " + ex.Message);
        }
    }

    // ================= IDLE TALK AI =================

    private static float _nextAiIdle;
    private static int _idleCounter;

    // Idle mavzular (har safar almashadi)
    private static readonly string[] IdleSeeds =
    {
        "bugungi kun, ob-havo yoki vaqt haqida gapir",
        "o'zingni qanday his qilayotganingni ayt",
        "o'yinchiga biror qiziqarli savol ber",
        "musiqa, qo'shiq yoki raqs haqida biror narsa ayt",
        "uyda nima qilsak bo'ladi deb taklif qil",
        "o'yinchi bilan o'tgan yoqimli lahzani eslab ayt",
        "biror kulgili yoki ajablanarli narsa ayt",
        "o'yinchining bugungi ishini maqta",
        "keyingi rejalaring haqida gapir",
        "biror topishmoq yoki o'yin taklif qil",
    };

    /// <summary>IdleTalk o'rniga AI: original idleNext'ni doim katta qilib qo'yamiz,
    /// o'z vaqtimizda AI'ga "o'zi gapirsin" so'rovini yuboramiz.</summary>
    private static void AIIdleTalkTick(object dir)
    {
        var idleF = _fiIdleNext;
        if (idleF == null) return;
        float now = Time.time;
        var busy = _fiBusy?.GetValue(dir);
        var chatWaiting = _fiChatWaiting?.GetValue(dir);
        if (busy is bool b && b) return;          // band — vaqtni qayta o'rnatmaymiz
        if (chatWaiting is bool w && w) return;
        if (_askStartedAt > 0f) return;           // AI so'rovi hali tugamagan

        if (now < _nextAiIdle) return;
        _nextAiIdle = now + UnityEngine.Random.Range(
            AlwaysAIPlugin.CfgIdleMin.Value, AlwaysAIPlugin.CfgIdleMax.Value);

        // faqat yaqin bo'lsa gapirsin (original 7m/360° kabi)
        var near = AccessTools.Method(dir.GetType(), "PlayerNearMita");
        var nearArgs = new object[] { 7f, 360f };
        var isNear = near?.Invoke(dir, nearArgs);
        if (isNear is bool nb && !nb) return;

        AlwaysAIPlugin.Log.LogInfo("[alwaysai] AI idle talk boshlandi");
        var seed = IdleSeeds[_idleCounter % IdleSeeds.Length];
        _idleCounter++;
        AskAI(dir, $"(o'yinchi yoningda turibdi. Mavzu: {seed}. Faqat shu haqida qisqa gapir, takrorlamang)",
            "idle", CheckMilestonesOf(dir), light: true);
    }
}
