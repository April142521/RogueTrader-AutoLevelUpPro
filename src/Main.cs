using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using HarmonyLib;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Newtonsoft.Json;
using UnityEngine;
using UnityModManagerNet;

namespace AutoLevelUpPro
{
    public static class Main
    {
        public const string HarmonyId = "com.miyaz.wh40krt.autoleveluppro";

        public static bool Enabled { get; private set; }
        public static UnityModManager.ModEntry ModEntry { get; private set; }
        public static ModSettings Settings { get; private set; }

        private static Harmony _harmony;
        private static string _settingsPath;
        private static bool _showLogs;
        private static string _plannerCodeInput = "";
        private static string _plannerCustomName = "";
        private static string _plannerTargetKey = "AUTO";
        private static string _plannerTargetLabel = "";
        private static string _plannerStatusEn = "";
        private static string _plannerStatusZh = "";
        private static bool _plannerStatusError;
        private static string _expandedGearUnitGuid = "";
        private static bool _showEquipLogs = false;
        private static string _equipStatusEn = "";
        private static string _equipStatusZh = "";
        private static bool _equipStatusError = false;
        private static string _lastGuiError = "";
        private static float _lastGuiErrorLogTime = -100f;
        private static float _nextHiddenScanTime = -100f;
        private static int _cachedTrappedBagNpcs;
        private static int _cachedTrappedBagItems;
        private static int _cachedTotalHiddenNpcs;
        private static int _cachedTotalHiddenItems;

        public static bool Load(UnityModManager.ModEntry modEntry)
        {
            ModEntry = modEntry;
            Enabled = modEntry.Enabled;
            _settingsPath = Path.Combine(modEntry.Path, "Settings.json");

            // Register UMM callbacks FIRST so Options UI always opens and can display diagnostics
            // even if a data file or patch encounters an error during startup.
            modEntry.OnToggle = OnToggle;
            modEntry.OnUnload = OnUnload;
            modEntry.OnUpdate = OnUpdate;
            modEntry.OnGUI = OnGUI;
            modEntry.OnSaveGUI = OnSaveGUI;

            try { LoadSettings(); }
            catch (Exception ex)
            {
                Settings = new ModSettings();
                modEntry.Logger.Error("LoadSettings error: " + ex);
            }

            try { BuildMatcher.Initialize(modEntry.Path); }
            catch (Exception ex) { modEntry.Logger.Error("BuildMatcher.Initialize error: " + ex); }

            try { AutoEquipEngine.Initialize(modEntry.Path); }
            catch (Exception ex) { modEntry.Logger.Error("AutoEquipEngine.Initialize error: " + ex); }

            try
            {
                _harmony = new Harmony(HarmonyId);
                Patches.ApplyAll(_harmony);
                modEntry.Logger.Log(string.Format(
                    "AutoLevelUpPro loaded successfully. Harmony patches active: {0}.",
                    Patches.PatchedCount));
                return true;
            }
            catch (Exception ex)
            {
                modEntry.Logger.Error("Failed to initialize AutoLevelUpPro: " + ex);
                return false;
            }
        }

        private static bool OnToggle(UnityModManager.ModEntry modEntry, bool value)
        {
            Enabled = value;
            if (value)
            {
                LevelUpEngine.RequestBackgroundSweep(1.0f);
            }
            return true;
        }

        private static bool OnUnload(UnityModManager.ModEntry modEntry)
        {
            SaveSettings();
            try
            {
                if (_harmony != null)
                {
                    _harmony.UnpatchAll(HarmonyId);
                }
            }
            catch (Exception ex)
            {
                modEntry.Logger.Error("Error unpatching AutoLevelUpPro: " + ex);
            }
            return true;
        }

        private static void OnUpdate(UnityModManager.ModEntry modEntry, float dt)
        {
            LevelUpEngine.OnUpdate();
        }

        private static void OnSaveGUI(UnityModManager.ModEntry modEntry)
        {
            SaveSettings();
        }

        private static void LoadSettings()
        {
            try
            {
                if (!string.IsNullOrEmpty(_settingsPath) && File.Exists(_settingsPath))
                {
                    string json = File.ReadAllText(_settingsPath, Encoding.UTF8);
                    ModSettings parsed = JsonConvert.DeserializeObject<ModSettings>(json);
                    if (parsed != null)
                    {
                        if (parsed.ExcludedUnitGuids == null)
                            parsed.ExcludedUnitGuids = new List<string>();
                        if (parsed.SelectedCompanionBuildIds == null)
                            parsed.SelectedCompanionBuildIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        else
                            parsed.SelectedCompanionBuildIds = new Dictionary<string, string>(parsed.SelectedCompanionBuildIds, StringComparer.OrdinalIgnoreCase);
                        Settings = parsed;
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                if (ModEntry != null)
                {
                    ModEntry.Logger.Warning("Failed to read Settings.json, using defaults: " + ex.Message);
                }
            }
            Settings = new ModSettings();
        }

        public static void SaveSettings()
        {
            try
            {
                if (!string.IsNullOrEmpty(_settingsPath) && Settings != null)
                {
                    string json = JsonConvert.SerializeObject(Settings, Formatting.Indented);
                    File.WriteAllText(_settingsPath, json, Encoding.UTF8);
                }
            }
            catch (Exception ex)
            {
                if (ModEntry != null)
                {
                    ModEntry.Logger.Warning("Failed to save Settings.json: " + ex.Message);
                }
            }
        }

        private static bool IsSafeInGameForUI()
        {
            try
            {
                if (!Game.HasInstance) return false;
                Game game = Game.Instance;
                if (game == null || game.Player == null) return false;
                if (game.CurrentMode == GameModeType.None) return false;
                if (game.Player.MainCharacterEntity == null) return false;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void InvalidateHiddenNpcScanCache()
        {
            _nextHiddenScanTime = -100f;
        }

        private static void OnGUI(UnityModManager.ModEntry modEntry)
        {
            if (Settings == null)
            {
                Settings = new ModSettings();
            }

            try
            {
                DrawMainGui(modEntry);
            }
            catch (Exception ex)
            {
                _lastGuiError = ex.GetType().Name + ": " + ex.Message;
                if (modEntry != null && Time.unscaledTime - _lastGuiErrorLogTime > 5.0f)
                {
                    _lastGuiErrorLogTime = Time.unscaledTime;
                    modEntry.Logger.Error("OnGUI exception caught safely: " + ex);
                }
                try
                {
                    GUILayout.BeginVertical(GUI.skin.box);
                    GUILayout.Label("<color=#ff6666><b>AutoLevelUpPro UI Recovery</b></color>");
                    GUILayout.Label("An error occurred while rendering this panel (safely caught so UMM stays usable): " + _lastGuiError);
                    if (GUILayout.Button("Clear Error & Retry", GUILayout.ExpandWidth(false)))
                    {
                        _lastGuiError = "";
                    }
                    GUILayout.EndVertical();
                }
                catch
                {
                }
            }
        }

        private static void DrawMainGui(UnityModManager.ModEntry modEntry)
        {
            bool zh = UiText.IsChinese();
            List<BuildProfile> allPcBuilds = BuildMatcher.GetAllPcBuilds();
            if (allPcBuilds == null) allPcBuilds = new List<BuildProfile>();

            bool inGame = IsSafeInGameForUI();
            List<BaseUnitEntity> rosterUnits = new List<BaseUnitEntity>();
            if (inGame)
            {
                try
                {
                    List<BaseUnitEntity> fetched = LevelUpEngine.GetAllManageableUnits();
                    if (fetched != null) rosterUnits = fetched;
                }
                catch (Exception ex)
                {
                    inGame = false;
                    _lastGuiError = "Roster load error: " + ex.Message;
                }
            }

            if (inGame)
            {
                if (Time.unscaledTime >= _nextHiddenScanTime)
                {
                    _nextHiddenScanTime = Time.unscaledTime + 2.0f;
                    try
                    {
                        AutoEquipEngine.CountHiddenNpcGear(
                            out _cachedTrappedBagNpcs,
                            out _cachedTrappedBagItems,
                            out _cachedTotalHiddenNpcs,
                            out _cachedTotalHiddenItems);
                    }
                    catch
                    {
                        _cachedTrappedBagNpcs = 0;
                        _cachedTrappedBagItems = 0;
                        _cachedTotalHiddenNpcs = 0;
                        _cachedTotalHiddenItems = 0;
                    }
                }
            }
            else
            {
                _cachedTrappedBagNpcs = 0;
                _cachedTrappedBagItems = 0;
                _cachedTotalHiddenNpcs = 0;
                _cachedTotalHiddenItems = 0;
            }

            GUILayout.BeginVertical();
            try
            {

            // Header + Language Switch
            string ver = (modEntry != null && modEntry.Info != null && !string.IsNullOrEmpty(modEntry.Info.Version))
                ? modEntry.Info.Version
                : "2.3.0";
            GUILayout.BeginHorizontal();
            GUILayout.Label(UiText.T(
                "<b>Auto Level-Up & Smart Auto-Equip v" + ver + "</b> (DLC1-DLC4 + rt-planner + Semantic Auto-Equip)",
                "<b>智能自动加点与一键分装 v" + ver + "</b>（全 DLC1–DLC4 + rt-planner 导入 + 词条语义智能分装）"));
            GUILayout.FlexibleSpace();
            GUILayout.Label(UiText.T("UI Language:", "界面语言:"), GUILayout.ExpandWidth(false));
            if (GUILayout.Button("Auto", GUILayout.ExpandWidth(false))) { Settings.LanguageOverride = "Auto"; SaveSettings(); }
            if (GUILayout.Button("中文", GUILayout.ExpandWidth(false))) { Settings.LanguageOverride = "zhCN"; SaveSettings(); }
            if (GUILayout.Button("EN", GUILayout.ExpandWidth(false))) { Settings.LanguageOverride = "enGB"; SaveSettings(); }
            GUILayout.EndHorizontal();

            GUILayout.Label(string.Format(
                UiText.T("Patches: {0} active | Builds DB: {1}", "Harmony 补丁: {0} 个已生效 | 配装库: {1}"),
                Patches.PatchedCount, BuildMatcher.LastLoadMessage ?? ""));

            if (!string.IsNullOrEmpty(_lastGuiError))
            {
                GUILayout.Label("<color=#ffaa66>Note: " + _lastGuiError + "</color>");
            }

            GUILayout.Space(8f);

            // Section 1: Background Auto-Level & Anti-Softlock Settings
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(UiText.T("<b>1. Automation & Anti-Softlock Protection</b>", "<b>1. 后台自动升级与改属性防卡死保护</b>"));

            bool newCompAuto = GUILayout.Toggle(
                Settings.AutoLevelCompanionsInBackground,
                UiText.T(" Auto-level ALL Companions in background when XP is gained (safe outside combat/cutscenes)",
                         " 队友获得经验升级时自动在后台加点（仅在非战斗/非过场时安全执行）"));
            if (newCompAuto != Settings.AutoLevelCompanionsInBackground)
            {
                Settings.AutoLevelCompanionsInBackground = newCompAuto;
                SaveSettings();
                if (newCompAuto) LevelUpEngine.RequestBackgroundSweep(0.5f);
            }

            bool newPcAuto = GUILayout.Toggle(
                Settings.AutoLevelPlayerInBackground,
                UiText.T(" Auto-level Rogue Trader (Main Character) in background using selected PC Meta Build",
                         " 行商浪人（主角）升级时也按下方选中的主角强力配装自动在后台加点"));
            if (newPcAuto != Settings.AutoLevelPlayerInBackground)
            {
                Settings.AutoLevelPlayerInBackground = newPcAuto;
                SaveSettings();
                if (newPcAuto) LevelUpEngine.RequestBackgroundSweep(0.5f);
            }

            bool newPetAuto = GUILayout.Toggle(
                Settings.AutoLevelPetsInBackground,
                UiText.T(" Auto-level Pets / Familiars in background (Cyber-Mastiff, Psyber-Raven, etc.)",
                         " 自动在后台升级宠物/使魔（生化獒犬、生化渡鸦等）"));
            if (newPetAuto != Settings.AutoLevelPetsInBackground)
            {
                Settings.AutoLevelPetsInBackground = newPetAuto;
                SaveSettings();
                if (newPetAuto) LevelUpEngine.RequestBackgroundSweep(0.5f);
            }

            bool newAntiSoftlock = GUILayout.Toggle(
                Settings.AntiSoftlockDeadlockBreaker,
                UiText.T(" Anti-Softlock Deadlock Breaker (bypass maxed/unclickable skill/stat slots like Carouse/Medicae in BOTH auto & manual level-up!)",
                         " 改属性防卡死保护（当饮酒/医疗等技能或属性槽位全灰无法点击时自动放行，自动与手动升级均生效！）"));
            if (newAntiSoftlock != Settings.AntiSoftlockDeadlockBreaker)
            {
                Settings.AntiSoftlockDeadlockBreaker = newAntiSoftlock;
                SaveSettings();
            }
            GUILayout.EndVertical();

            GUILayout.Space(8f);

            // Section 2: Rogue Trader (PC) Meta Build Selector (Built-in + Imported Planner Builds)
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(UiText.T("<b>2. Rogue Trader (PC) Builds (Built-in + Imported)</b>", "<b>2. 行商浪人（主角）配装选择（内置强力 + 已导入）</b>"));

            for (int i = 0; i < allPcBuilds.Count; i++)
            {
                BuildProfile pcBuild = allPcBuilds[i];
                bool isSelected = string.Equals(Settings.SelectedPcBuildId, pcBuild.Id, StringComparison.OrdinalIgnoreCase);
                bool isImported = BuildMatcher.IsImportedBuild(pcBuild);
                string prefix = isSelected ? "[●] " : "[  ] ";

                GUILayout.BeginHorizontal();
                if (GUILayout.Button(prefix + pcBuild.GetDisplayName(zh), GUILayout.ExpandWidth(true)))
                {
                    Settings.SelectedPcBuildId = pcBuild.Id;
                    SaveSettings();
                }
                if (isImported)
                {
                    if (GUILayout.Button(" × ", GUILayout.ExpandWidth(false)))
                    {
                        BuildMatcher.RemovePcImportedBuild(pcBuild.Id);
                        GUILayout.EndHorizontal();
                        break;
                    }
                }
                GUILayout.EndHorizontal();

                if (isSelected)
                {
                    GUIStyle descStyle = new GUIStyle(GUI.skin.label);
                    descStyle.wordWrap = true;
                    GUILayout.Label("    " + pcBuild.GetDescription(zh), descStyle);
                    string gear = pcBuild.GetGearTips(zh);
                    if (!string.IsNullOrEmpty(gear))
                    {
                        GUILayout.Label("    <color=#ffd27d>" + UiText.T("Gear & Implants: ", "推荐装备与植入物：") + "</color>" + gear, descStyle);
                    }
                }
            }
            GUILayout.EndVertical();

            GUILayout.Space(8f);

            // Section 3: Companion Tier-2 Build Presets (2-Way Choice)
            List<string> dualPresetKeys = BuildMatcher.GetDualPresetCompanionKeys();
            if (dualPresetKeys != null && dualPresetKeys.Count > 0)
            {
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label(UiText.T(
                    "<b>3. Companion Tier-2 Build Presets (2-Way Choice)</b>",
                    "<b>3. 队友二阶职业双预设（二选一）</b>"));
                GUIStyle dualHintStyle = new GUIStyle(GUI.skin.label);
                dualHintStyle.wordWrap = true;
                GUILayout.Label("<color=#bbbbbb>" + UiText.T(
                    "Pick between two built-in Tier-2 routes for companions with alternate v1.7 meta builds. Imported rt-planner codes still take priority until Reset.",
                    "为拥有双二阶流派的队友自由切换内置预设（自动同步对应智能分装）。若已为该队友导入 rt-planner 代码，仍以导入代码优先，点击队列中的【还原】即可切回。") + "</color>", dualHintStyle);

                for (int i = 0; i < dualPresetKeys.Count; i++)
                {
                    string compKey = dualPresetKeys[i];
                    BuildProfile primary;
                    BuildProfile alt;
                    if (!BuildMatcher.TryGetCompanionPresetPair(compKey, out primary, out alt)) continue;

                    BaseUnitEntity liveUnit = null;
                    for (int r = 0; r < rosterUnits.Count; r++)
                    {
                        BaseUnitEntity cand = rosterUnits[r];
                        if (cand == null || cand.IsMainCharacter || cand.IsPet) continue;
                        if (BuildMatcher.DoesUnitMatchCompanionKey(cand, compKey))
                        {
                            liveUnit = cand;
                            break;
                        }
                    }

                    BuildProfile effective = BuildMatcher.GetEffectiveCompanionBuiltInProfile(compKey, liveUnit);
                    bool isPrimary = effective != null && string.Equals(effective.Id, primary.Id, StringComparison.OrdinalIgnoreCase);
                    bool isAlt = effective != null && string.Equals(effective.Id, alt.Id, StringComparison.OrdinalIgnoreCase);
                    bool isOverridden = liveUnit != null && BuildMatcher.HasCompanionOverride(liveUnit);

                    string compLabel = GetCompanionShortLabel(compKey, zh);
                    if (isOverridden)
                    {
                        compLabel += UiText.T(" [Imported]", " [已导入]");
                    }

                    GUILayout.BeginHorizontal();
                    GUILayout.Label(compLabel, GUILayout.MinWidth(95f), GUILayout.ExpandWidth(false));
                    if (GUILayout.Button((isPrimary ? "[●] " : "[  ] ") + primary.GetDisplayName(zh), GUILayout.ExpandWidth(true)))
                    {
                        Settings.SetSelectedCompanionBuildId(compKey, primary.Id);
                        SaveSettings();
                    }
                    if (GUILayout.Button((isAlt ? "[●] " : "[  ] ") + alt.GetDisplayName(zh), GUILayout.ExpandWidth(true)))
                    {
                        Settings.SetSelectedCompanionBuildId(compKey, alt.Id);
                        SaveSettings();
                    }
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndVertical();

                GUILayout.Space(8f);
            }

            // Section 4: Import rt-planner.pages.dev Build Code
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(UiText.T(
                "<b>4. Import rt-planner.pages.dev Build Code</b> (paste share code or full ?buildCode= URL)",
                "<b>4. 导入 rt-planner.pages.dev 配装代码</b>（支持直接粘贴代码或完整 ?buildCode= 分享链接）"));

            GUILayout.BeginHorizontal();
            GUILayout.Label(UiText.T("Code / URL:", "代码/链接:"), GUILayout.ExpandWidth(false));
            _plannerCodeInput = GUILayout.TextField(_plannerCodeInput ?? "", GUILayout.MinWidth(140f), GUILayout.ExpandWidth(true));
            if (GUILayout.Button(UiText.T("Paste", "粘贴"), GUILayout.ExpandWidth(false)))
            {
                string clip = GUIUtility.systemCopyBuffer;
                if (!string.IsNullOrEmpty(clip))
                {
                    _plannerCodeInput = clip.Trim();
                }
            }
            if (GUILayout.Button(UiText.T("Clear", "清空"), GUILayout.ExpandWidth(false)))
            {
                _plannerCodeInput = "";
                _plannerCustomName = "";
                _plannerStatusEn = "";
                _plannerStatusZh = "";
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label(UiText.T("Target:", "套用目标:"), GUILayout.ExpandWidth(false));
            string targetDisplay;
            if (string.Equals(_plannerTargetKey, "AUTO", StringComparison.OrdinalIgnoreCase))
                targetDisplay = UiText.T("Auto-detect from code", "自动识别代码所属角色");
            else if (string.Equals(_plannerTargetKey, "PC", StringComparison.OrdinalIgnoreCase))
                targetDisplay = UiText.T("Rogue Trader (PC)", "行商浪人（主角）");
            else
                targetDisplay = !string.IsNullOrEmpty(_plannerTargetLabel) ? _plannerTargetLabel : _plannerTargetKey;

            if (GUILayout.Button(targetDisplay + " ▸", GUILayout.ExpandWidth(false)))
            {
                CyclePlannerTarget(rosterUnits);
            }
            if (!string.Equals(_plannerTargetKey, "AUTO", StringComparison.OrdinalIgnoreCase))
            {
                if (GUILayout.Button(UiText.T("Auto", "自动"), GUILayout.ExpandWidth(false)))
                {
                    _plannerTargetKey = "AUTO";
                    _plannerTargetLabel = "";
                }
            }

            GUILayout.Label(UiText.T("Name (opt):", "备注名(选填):"), GUILayout.ExpandWidth(false));
            _plannerCustomName = GUILayout.TextField(_plannerCustomName ?? "", GUILayout.MinWidth(100f), GUILayout.ExpandWidth(true));

            if (GUILayout.Button(UiText.T("Import & Apply", "导入并应用"), GUILayout.ExpandWidth(false)))
            {
                string sEn;
                string sZh;
                bool ok = BuildMatcher.ImportPlannerBuild(
                    _plannerCodeInput,
                    _plannerTargetKey,
                    _plannerTargetLabel,
                    _plannerCustomName,
                    out sEn,
                    out sZh);
                _plannerStatusEn = sEn;
                _plannerStatusZh = sZh;
                _plannerStatusError = !ok;
                if (ok)
                {
                    _plannerCodeInput = "";
                    _plannerCustomName = "";
                }
            }
            GUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(_plannerStatusEn) || !string.IsNullOrEmpty(_plannerStatusZh))
            {
                GUIStyle statusStyle = new GUIStyle(GUI.skin.label);
                statusStyle.wordWrap = true;
                string msg = zh ? _plannerStatusZh : _plannerStatusEn;
                string colorTag = _plannerStatusError ? "<color=#ff6666>" : "<color=#66ee88>";
                GUILayout.Label(colorTag + msg + "</color>", statusStyle);
            }
            GUILayout.EndVertical();

            GUILayout.Space(8f);

            // Section 5: One-Click Manual Auto-Level Controls
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(UiText.T("<b>5. One-Click Auto Level-Up (Roster)</b>", "<b>5. 一键自动升满与队伍状态</b>"));

            if (!inGame)
            {
                GUILayout.Label(UiText.T(
                    "Load a save game to see your roster and use one-click level-up.",
                    "请先读取存档以查看队伍列表并使用一键自动升级。"));
            }
            else
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(UiText.T("Level Up ALL Companions (Skip PC)", "一键升满全部队友（跳过主角）"), GUILayout.ExpandWidth(true)))
                {
                    LevelUpEngine.LevelUpAllEligibleUnits(false, Settings.AutoLevelPetsInBackground);
                }
                if (GUILayout.Button(UiText.T("Level Up ENTIRE Party (Incl. PC)", "一键升满全队（含主角）"), GUILayout.ExpandWidth(true)))
                {
                    LevelUpEngine.LevelUpAllEligibleUnits(true, Settings.AutoLevelPetsInBackground);
                }
                if (GUILayout.Button(UiText.T("Select All", "全选"), GUILayout.ExpandWidth(false)))
                {
                    SetAllCompanionsExcluded(rosterUnits, false);
                }
                if (GUILayout.Button(UiText.T("Select None", "全不选"), GUILayout.ExpandWidth(false)))
                {
                    SetAllCompanionsExcluded(rosterUnits, true);
                }
                if (GUILayout.Button(UiText.T("Reload Builds", "重新加载配装"), GUILayout.ExpandWidth(false)))
                {
                    BuildMatcher.ReloadDatabase();
                    AutoEquipEngine.ReloadGearDatabase();
                }
                GUILayout.EndHorizontal();

                GUIStyle hintStyle = new GUIStyle(GUI.skin.label);
                hintStyle.wordWrap = true;
                GUILayout.Label("<color=#bbbbbb>" + UiText.T(
                    "Tip: Uncheck any companion's box on the left to exclude them from background & one-click all auto-leveling (keep them manual).",
                    "提示：取消勾选队友左侧复选框 = 排除该角色（后台自动升级与一键升满全队均跳过，留给自己手动加点）。") + "</color>", hintStyle);

                GUILayout.Space(4f);

                for (int i = 0; i < rosterUnits.Count; i++)
                {
                    BaseUnitEntity u = rosterUnits[i];
                    if (u == null || u.Progression == null) continue;

                    int curLv = u.Progression.CharacterLevel;
                    int maxLv = u.Progression.ExperienceLevel;
                    int pending = Math.Max(0, maxLv - curLv);
                    BuildProfile prof = u.IsPet ? null : BuildMatcher.ResolveProfileForUnit(u);
                    string buildLabel = u.IsPet
                        ? UiText.T("Familiar / Pet Auto-Level & PetProtocol", "机械宠物/使魔自动升级与协议芯片")
                        : (prof != null ? prof.GetDisplayName(zh) : "-");
                    string unitGuid = LevelUpEngine.GetUnitIdentifierGuid(u);
                    bool hasOverride = !u.IsMainCharacter && BuildMatcher.HasCompanionOverride(u);

                    GUILayout.BeginHorizontal();

                    // Per-companion background include checkbox (for non-PC units)
                    if (!u.IsMainCharacter)
                    {
                        bool excluded = Settings.IsUnitExcluded(unitGuid);
                        bool include = GUILayout.Toggle(!excluded, "", GUILayout.ExpandWidth(false));
                        if (include == excluded)
                        {
                            Settings.SetUnitExcluded(unitGuid, !include);
                            SaveSettings();
                        }
                    }
                    else
                    {
                        GUILayout.Label("★", GUILayout.ExpandWidth(false));
                    }

                    string roleTag = u.IsMainCharacter ? UiText.T("[PC] ", "[主角] ") : (u.IsPet ? UiText.T("[Pet] ", "[宠物] ") : "");
                    string lvText = pending > 0
                        ? string.Format("Lv.{0}/{1} (+{2})", curLv, maxLv, pending)
                        : string.Format("Lv.{0}", curLv);

                    GUILayout.Label(string.Format("{0}{1}  ({2})", roleTag, u.CharacterName, lvText), GUILayout.MinWidth(180f), GUILayout.ExpandWidth(false));
                    GUILayout.Label(buildLabel, GUILayout.ExpandWidth(true));

                    string unitGear = prof != null ? prof.GetGearTips(zh) : "";
                    bool hasGearInfo = !string.IsNullOrEmpty(unitGear);
                    bool isGearOpen = hasGearInfo && string.Equals(_expandedGearUnitGuid, unitGuid, StringComparison.OrdinalIgnoreCase);

                    if (hasGearInfo)
                    {
                        if (GUILayout.Button(isGearOpen ? UiText.T("Hide", "收起") : UiText.T("Gear", "装备"), GUILayout.ExpandWidth(false)))
                        {
                            _expandedGearUnitGuid = isGearOpen ? "" : unitGuid;
                        }
                    }

                    if (hasOverride)
                    {
                        if (GUILayout.Button(UiText.T("Reset", "还原"), GUILayout.ExpandWidth(false)))
                        {
                            BuildMatcher.RemoveCompanionOverride(u);
                        }
                    }

                    if (!u.IsPet || (u.Body != null && u.Body.PetProtocol != null))
                    {
                        if (GUILayout.Button(UiText.T("Equip", "分装"), GUILayout.ExpandWidth(false)))
                        {
                            string eEn;
                            string eZh;
                            bool ok = AutoEquipEngine.AutoEquipSingleUnit(u, Settings.EquipFillEmptyOnly, out eEn, out eZh);
                            _equipStatusEn = eEn;
                            _equipStatusZh = eZh;
                            _equipStatusError = !ok;
                            InvalidateHiddenNpcScanCache();
                        }
                    }

                    GUI.enabled = pending > 0;
                    if (GUILayout.Button(UiText.T("+Tier", "升本阶"), GUILayout.ExpandWidth(false)))
                    {
                        LevelUpEngine.LevelUpSingleStep(u, true);
                    }
                    if (GUILayout.Button(UiText.T("Max", "升满"), GUILayout.ExpandWidth(false)))
                    {
                        LevelUpEngine.LevelUpUnitFully(u, true);
                    }
                    GUI.enabled = curLv > 1 && !u.IsPet;
                    if (GUILayout.Button(UiText.T("Respec", "洗点"), GUILayout.ExpandWidth(false)))
                    {
                        LevelUpEngine.RespecUnit(u);
                    }
                    GUI.enabled = true;

                    GUILayout.EndHorizontal();

                    if (isGearOpen)
                    {
                        GUILayout.BeginVertical(GUI.skin.box);
                        GUIStyle gearStyle = new GUIStyle(GUI.skin.label);
                        gearStyle.wordWrap = true;
                        string desc = prof != null ? prof.GetDescription(zh) : "";
                        if (!string.IsNullOrEmpty(desc))
                        {
                            GUILayout.Label("<color=#a8d8ff>" + UiText.T("Build Role: ", "定位说明：") + "</color>" + desc, gearStyle);
                        }
                        GUILayout.Label("<color=#ffd27d>" + UiText.T("Recommended Gear & Implants: ", "推荐装备与植入物：") + "</color>" + unitGear, gearStyle);
                        GUILayout.EndVertical();
                    }
                }
            }
            GUILayout.EndVertical();

            GUILayout.Space(8f);

            // Section 6: Smart One-Click Auto-Equip (Active 6 Priority + Bench + Undo, Excludes Implants!)
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(UiText.T(
                "<b>6. Smart Auto-Equip (Active 6 Priority + Bench, Excludes Implants)</b>",
                "<b>6. 一键智能分装（首发 6 人组优先 + 替补顺延，绝不碰植入物）</b>"));

            if (!inGame)
            {
                GUILayout.Label(UiText.T(
                    "Load a save game to auto-equip gear from your shared stash.",
                    "请先读取存档以从共享仓库自动分配装备。"));
            }
            else
            {
                GUIStyle eqHintStyle = new GUIStyle(GUI.skin.label);
                eqHintStyle.wordWrap = true;
                GUILayout.Label("<color=#bbbbbb>" + UiText.T(
                    "Resolves BiS conflicts by meta synergy (Active 6 + Pets first, then Bench). Supports Familiar PetProtocols; strictly skips Implants/QuickSlots/Cargo/Halo Device.",
                    "按论坛最强契合度解决神器冲突（首发 6 人组+使魔优先，第二轮替补席分剩余装备）；支持给生化獒犬/渡鸦/伺服颅骨/猎鹰自动装协议芯片，绝不碰植入物/消耗品/货舱/光环装置。") + "</color>", eqHintStyle);

                GUILayout.BeginHorizontal();
                bool newBench = GUILayout.Toggle(
                    Settings.EquipIncludeBench,
                    UiText.T(" Also equip Bench with remaining stash gear", " 替补席顺延分配仓库剩余装备"),
                    GUILayout.ExpandWidth(false));
                if (newBench != Settings.EquipIncludeBench)
                {
                    Settings.EquipIncludeBench = newBench;
                    SaveSettings();
                }
                GUILayout.Space(12f);
                bool newEmptyOnly = GUILayout.Toggle(
                    Settings.EquipFillEmptyOnly,
                    UiText.T(" Fill empty slots only (keep current gear)", " 仅补空槽（不替换身上现有装备）"),
                    GUILayout.ExpandWidth(false));
                if (newEmptyOnly != Settings.EquipFillEmptyOnly)
                {
                    Settings.EquipFillEmptyOnly = newEmptyOnly;
                    SaveSettings();
                }
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                if (GUILayout.Button(UiText.T("Auto-Equip Companions (Skip PC)", "一键分装队友（跳过主角）"), GUILayout.ExpandWidth(true)))
                {
                    string eEn;
                    string eZh;
                    bool ok = AutoEquipEngine.AutoEquipParty(false, Settings.EquipIncludeBench, Settings.EquipFillEmptyOnly, out eEn, out eZh);
                    _equipStatusEn = eEn;
                    _equipStatusZh = eZh;
                    _equipStatusError = !ok;
                    InvalidateHiddenNpcScanCache();
                }
                if (GUILayout.Button(UiText.T("Auto-Equip ENTIRE Party (Incl. PC)", "一键分装全队（含主角）"), GUILayout.ExpandWidth(true)))
                {
                    string eEn;
                    string eZh;
                    bool ok = AutoEquipEngine.AutoEquipParty(true, Settings.EquipIncludeBench, Settings.EquipFillEmptyOnly, out eEn, out eZh);
                    _equipStatusEn = eEn;
                    _equipStatusZh = eZh;
                    _equipStatusError = !ok;
                    InvalidateHiddenNpcScanCache();
                }
                GUI.enabled = AutoEquipEngine.CanUndo;
                if (GUILayout.Button(UiText.T("Undo Last Equip", "撤回上次分装"), GUILayout.ExpandWidth(false)))
                {
                    string uEn;
                    string uZh;
                    bool ok = AutoEquipEngine.UndoLastAutoEquip(out uEn, out uZh);
                    _equipStatusEn = uEn;
                    _equipStatusZh = uZh;
                    _equipStatusError = !ok;
                    InvalidateHiddenNpcScanCache();
                }
                GUI.enabled = true;
                GUILayout.EndHorizontal();

                int trappedBagNpcs = _cachedTrappedBagNpcs;
                int trappedBagItems = _cachedTrappedBagItems;
                int totalHiddenItems = _cachedTotalHiddenItems;
                if (trappedBagItems > 0)
                {
                    GUILayout.BeginHorizontal();
                    string recoverLabel = zh
                        ? string.Format("找回离队/临时 NPC 私人背包中被吞的装备（检测到 {0} 人共 {1} 件，v2.0.0 急救）", trappedBagNpcs, trappedBagItems)
                        : string.Format("Recover Swallowed Gear from Ex/Temp NPCs ({0} NPCs, {1} items - v2.0.0 fix)", trappedBagNpcs, trappedBagItems);
                    if (GUILayout.Button(recoverLabel, GUILayout.ExpandWidth(true)))
                    {
                        string rEn;
                        string rZh;
                        bool ok = AutoEquipEngine.RecoverGearFromHiddenNpcs(out rEn, out rZh);
                        _equipStatusEn = rEn;
                        _equipStatusZh = rZh;
                        _equipStatusError = !ok;
                        InvalidateHiddenNpcScanCache();
                    }
                    GUILayout.EndHorizontal();
                }

                if (!string.IsNullOrEmpty(_equipStatusEn) || !string.IsNullOrEmpty(_equipStatusZh))
                {
                    GUIStyle eqStatusStyle = new GUIStyle(GUI.skin.label);
                    eqStatusStyle.wordWrap = true;
                    string msg = zh ? _equipStatusZh : _equipStatusEn;
                    string colorTag = _equipStatusError ? "<color=#ff6666>" : "<color=#66ee88>";
                    GUILayout.Label(colorTag + msg + "</color>", eqStatusStyle);
                }

                GUILayout.BeginHorizontal();
                _showEquipLogs = GUILayout.Toggle(_showEquipLogs, UiText.T(
                    string.Format(" Show Auto-Equip Swap Log ({0})", AutoEquipEngine.RecentLogs.Count),
                    string.Format(" 查看换装明细日志 ({0})", AutoEquipEngine.RecentLogs.Count)));
                if (totalHiddenItems > 0 && trappedBagItems == 0)
                {
                    if (GUILayout.Button(UiText.T("v2.0.0 Recover Ex-NPC Gear", "v2.0.0 找回离队NPC装"), GUILayout.ExpandWidth(false)))
                    {
                        string rEn;
                        string rZh;
                        bool ok = AutoEquipEngine.RecoverGearFromHiddenNpcs(out rEn, out rZh);
                        _equipStatusEn = rEn;
                        _equipStatusZh = rZh;
                        _equipStatusError = !ok;
                        InvalidateHiddenNpcScanCache();
                    }
                }
                if (_showEquipLogs && GUILayout.Button(UiText.T("Clear", "清空"), GUILayout.ExpandWidth(false)))
                {
                    AutoEquipEngine.ClearLogs();
                }
                if (GUILayout.Button(UiText.T("Export Diagnostics", "导出诊断报告"), GUILayout.ExpandWidth(false)))
                {
                    string dEn;
                    string dZh;
                    bool ok = AutoEquipEngine.ExportDiagnosticReport(out dEn, out dZh);
                    _equipStatusEn = dEn;
                    _equipStatusZh = dZh;
                    _equipStatusError = !ok;
                }
                GUILayout.EndHorizontal();

                if (_showEquipLogs)
                {
                    GUILayout.BeginVertical(GUI.skin.box);
                    if (AutoEquipEngine.RecentLogs.Count == 0)
                    {
                        GUILayout.Label(UiText.T("(No gear swaps logged yet)", "（暂无换装记录）"));
                    }
                    else
                    {
                        GUIStyle eqLogStyle = new GUIStyle(GUI.skin.label);
                        eqLogStyle.wordWrap = true;
                        int maxShow = Math.Min(25, AutoEquipEngine.RecentLogs.Count);
                        for (int i = 0; i < maxShow; i++)
                        {
                            GUILayout.Label(AutoEquipEngine.RecentLogs[i], eqLogStyle);
                        }
                    }
                    GUILayout.EndVertical();
                }
            }
            GUILayout.EndVertical();

            GUILayout.Space(6f);

            // Section 7: Recent Auto-Level Logs
            GUILayout.BeginHorizontal();
            _showLogs = GUILayout.Toggle(_showLogs, UiText.T(
                string.Format(" Show Auto-Level Log ({0})", LevelUpEngine.RecentLogs.Count),
                string.Format(" 查看自动加点记录 ({0})", LevelUpEngine.RecentLogs.Count)));
            if (_showLogs && GUILayout.Button(UiText.T("Clear Log", "清空日志"), GUILayout.ExpandWidth(false)))
            {
                LevelUpEngine.ClearLogs();
            }
            GUILayout.EndHorizontal();

            if (_showLogs)
            {
                GUILayout.BeginVertical(GUI.skin.box);
                if (LevelUpEngine.RecentLogs.Count == 0)
                {
                    GUILayout.Label(UiText.T("(No level-ups logged yet)", "（暂无加点记录）"));
                }
                else
                {
                    GUIStyle logStyle = new GUIStyle(GUI.skin.label);
                    logStyle.wordWrap = true;
                    int maxShow = Math.Min(15, LevelUpEngine.RecentLogs.Count);
                    for (int i = 0; i < maxShow; i++)
                    {
                        GUILayout.Label(LevelUpEngine.RecentLogs[i], logStyle);
                    }
                }
                GUILayout.EndVertical();
            }

            GUIStyle pathStyle = new GUIStyle(GUI.skin.label);
            pathStyle.wordWrap = true;
            GUILayout.Label(UiText.T(
                "Builds: " + BuildMatcher.GetBuildsJsonPath() + " | Gear: " + AutoEquipEngine.GetGearJsonPath() + " | Imported: " + BuildMatcher.GetImportedJsonPath(),
                "加点配装: " + BuildMatcher.GetBuildsJsonPath() + " | 分装配置: " + AutoEquipEngine.GetGearJsonPath() + " | 已导入: " + BuildMatcher.GetImportedJsonPath()), pathStyle);

            }
            finally
            {
                GUILayout.EndVertical();
            }
        }

        private static string GetCompanionShortLabel(string companionKey, bool zh)
        {
            if (string.Equals(companionKey, "AbelardCompanion", StringComparison.OrdinalIgnoreCase))
                return zh ? "阿贝拉德" : "Abelard";
            if (string.Equals(companionKey, "YrlietCompanion", StringComparison.OrdinalIgnoreCase))
                return zh ? "伊莉耶特" : "Yrliet";
            if (string.Equals(companionKey, "KibellahCompanion", StringComparison.OrdinalIgnoreCase))
                return zh ? "绮贝菈" : "Kibellah";
            if (string.Equals(companionKey, "EogannCompanion", StringComparison.OrdinalIgnoreCase))
                return zh ? "伊奥贡" : "Eogunn";
            return companionKey.Replace("Companion", "");
        }

        private static void SetAllCompanionsExcluded(List<BaseUnitEntity> rosterUnits, bool excluded)
        {
            if (rosterUnits == null || Settings == null) return;
            for (int i = 0; i < rosterUnits.Count; i++)
            {
                BaseUnitEntity u = rosterUnits[i];
                if (u == null || u.IsMainCharacter) continue;
                string g = LevelUpEngine.GetUnitIdentifierGuid(u);
                if (!string.IsNullOrEmpty(g))
                {
                    Settings.SetUnitExcluded(g, excluded);
                }
            }
            SaveSettings();
        }

        private static void CyclePlannerTarget(List<BaseUnitEntity> rosterUnits)
        {
            List<string> keys = new List<string> { "AUTO", "PC" };
            List<string> labels = new List<string> { "", "" };

            if (rosterUnits != null)
            {
                for (int i = 0; i < rosterUnits.Count; i++)
                {
                    BaseUnitEntity u = rosterUnits[i];
                    if (u == null || u.IsMainCharacter || u.IsPet) continue;
                    string g = LevelUpEngine.GetUnitIdentifierGuid(u);
                    if (string.IsNullOrEmpty(g)) continue;
                    keys.Add(g);
                    labels.Add(u.CharacterName ?? g);
                }
            }

            int idx = 0;
            for (int i = 0; i < keys.Count; i++)
            {
                if (string.Equals(keys[i], _plannerTargetKey, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }

            int next = (idx + 1) % keys.Count;
            _plannerTargetKey = keys[next];
            _plannerTargetLabel = labels[next];
        }
    }
}
