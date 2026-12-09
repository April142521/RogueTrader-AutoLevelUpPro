using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using HarmonyLib;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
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

        public static bool Load(UnityModManager.ModEntry modEntry)
        {
            ModEntry = modEntry;
            Enabled = modEntry.Enabled;
            _settingsPath = Path.Combine(modEntry.Path, "Settings.json");

            LoadSettings();
            BuildMatcher.Initialize(modEntry.Path);

            modEntry.OnToggle = OnToggle;
            modEntry.OnUnload = OnUnload;
            modEntry.OnUpdate = OnUpdate;
            modEntry.OnGUI = OnGUI;
            modEntry.OnSaveGUI = OnSaveGUI;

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

        private static void OnGUI(UnityModManager.ModEntry modEntry)
        {
            bool zh = UiText.IsChinese();

            GUILayout.BeginVertical();

            // Header + Language Switch
            GUILayout.BeginHorizontal();
            GUILayout.Label(UiText.T(
                "<b>Auto Level-Up & Meta Builds v1.0.3</b> (Base Game + DLC1/DLC2/DLC3 Eogunn/DLC4 Stella)",
                "<b>智能自动加点与强力配装 v1.0.3</b>（本体 + DLC1 绮贝菈 / DLC2 索罗蒙 / DLC3 伊奥贡 / DLC4 斯特拉）"));
            GUILayout.FlexibleSpace();
            GUILayout.Label(UiText.T("UI Language:", "界面语言:"), GUILayout.ExpandWidth(false));
            if (GUILayout.Button("Auto", GUILayout.Width(50f))) { Settings.LanguageOverride = "Auto"; SaveSettings(); }
            if (GUILayout.Button("中文", GUILayout.Width(50f))) { Settings.LanguageOverride = "zhCN"; SaveSettings(); }
            if (GUILayout.Button("EN", GUILayout.Width(45f))) { Settings.LanguageOverride = "enGB"; SaveSettings(); }
            GUILayout.EndHorizontal();

            GUILayout.Label(string.Format(
                UiText.T("Patches: {0} active | Builds DB: {1}", "Harmony 补丁: {0} 个已生效 | 配装库: {1}"),
                Patches.PatchedCount, BuildMatcher.LastLoadMessage));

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

            // Section 2: Rogue Trader (PC) Meta Build Selector
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(UiText.T("<b>2. Rogue Trader (PC) Built-in Top Meta Builds</b>", "<b>2. 行商浪人（主角）内置强力配装选择</b>"));

            if (BuildMatcher.Database != null && BuildMatcher.Database.PcBuilds != null)
            {
                for (int i = 0; i < BuildMatcher.Database.PcBuilds.Count; i++)
                {
                    BuildProfile pcBuild = BuildMatcher.Database.PcBuilds[i];
                    bool isSelected = string.Equals(Settings.SelectedPcBuildId, pcBuild.Id, StringComparison.OrdinalIgnoreCase);
                    string prefix = isSelected ? "[●] " : "[  ] ";
                    if (GUILayout.Button(prefix + pcBuild.GetDisplayName(zh), GUILayout.Height(24f)))
                    {
                        Settings.SelectedPcBuildId = pcBuild.Id;
                        SaveSettings();
                    }
                    if (isSelected)
                    {
                        GUIStyle descStyle = new GUIStyle(GUI.skin.label);
                        descStyle.wordWrap = true;
                        GUILayout.Label("    " + pcBuild.GetDescription(zh), descStyle);
                    }
                }
            }
            GUILayout.EndVertical();

            GUILayout.Space(8f);

            // Section 3: One-Click Manual Auto-Level Controls
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(UiText.T("<b>3. One-Click Auto Level-Up (Roster)</b>", "<b>3. 一键自动升满与队伍状态</b>"));

            bool inGame = Game.HasInstance && Game.Instance.Player != null;
            if (!inGame)
            {
                GUILayout.Label(UiText.T(
                    "Load a save game to see your roster and use one-click level-up.",
                    "请先读取存档以查看队伍列表并使用一键自动升级。"));
            }
            else
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(UiText.T("Level Up ALL Companions (Skip PC)", "一键升满全部队友（跳过主角）"), GUILayout.Height(28f)))
                {
                    LevelUpEngine.LevelUpAllEligibleUnits(false, Settings.AutoLevelPetsInBackground);
                }
                if (GUILayout.Button(UiText.T("Level Up ENTIRE Party (Incl. PC)", "一键升满全队（含主角）"), GUILayout.Height(28f)))
                {
                    LevelUpEngine.LevelUpAllEligibleUnits(true, Settings.AutoLevelPetsInBackground);
                }
                if (GUILayout.Button(UiText.T("Reload builds.json", "重新加载 builds.json"), GUILayout.Height(28f), GUILayout.Width(160f)))
                {
                    BuildMatcher.ReloadDatabase();
                }
                GUILayout.EndHorizontal();

                GUILayout.Space(6f);

                List<BaseUnitEntity> units = LevelUpEngine.GetAllManageableUnits();
                for (int i = 0; i < units.Count; i++)
                {
                    BaseUnitEntity u = units[i];
                    if (u == null || u.Progression == null) continue;

                    int curLv = u.Progression.CharacterLevel;
                    int maxLv = u.Progression.ExperienceLevel;
                    int pending = Math.Max(0, maxLv - curLv);
                    BuildProfile prof = BuildMatcher.ResolveProfileForUnit(u);
                    string buildLabel = prof != null ? prof.GetDisplayName(zh) : "-";
                    string unitGuid = LevelUpEngine.GetUnitIdentifierGuid(u);

                    GUILayout.BeginHorizontal();

                    // Per-companion background include checkbox (for non-PC units)
                    if (!u.IsMainCharacter)
                    {
                        bool excluded = Settings.IsUnitExcluded(unitGuid);
                        bool include = GUILayout.Toggle(!excluded, "", GUILayout.Width(20f));
                        if (include == excluded)
                        {
                            Settings.SetUnitExcluded(unitGuid, !include);
                            SaveSettings();
                        }
                    }
                    else
                    {
                        GUILayout.Label("★", GUILayout.Width(20f));
                    }

                    string roleTag = u.IsMainCharacter ? UiText.T("[PC] ", "[主角] ") : (u.IsPet ? UiText.T("[Pet] ", "[宠物] ") : "");
                    string lvText = pending > 0
                        ? string.Format("Lv.{0}/{1} (+{2})", curLv, maxLv, pending)
                        : string.Format("Lv.{0}", curLv);

                    GUILayout.Label(string.Format("{0}{1}  ({2})", roleTag, u.CharacterName, lvText), GUILayout.Width(220f));
                    GUILayout.Label(buildLabel, GUILayout.ExpandWidth(true));

                    GUI.enabled = pending > 0;
                    if (GUILayout.Button(UiText.T("+Tier", "升本阶"), GUILayout.Width(56f)))
                    {
                        LevelUpEngine.LevelUpSingleStep(u, true);
                    }
                    if (GUILayout.Button(UiText.T("Max", "升满"), GUILayout.Width(50f)))
                    {
                        LevelUpEngine.LevelUpUnitFully(u, true);
                    }
                    GUI.enabled = curLv > 1;
                    if (GUILayout.Button(UiText.T("Respec", "洗点"), GUILayout.Width(56f)))
                    {
                        LevelUpEngine.RespecUnit(u);
                    }
                    GUI.enabled = true;

                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndVertical();

            GUILayout.Space(6f);

            // Section 4: Recent Auto-Level Logs
            GUILayout.BeginHorizontal();
            _showLogs = GUILayout.Toggle(_showLogs, UiText.T(
                string.Format(" Show Auto-Level Log ({0})", LevelUpEngine.RecentLogs.Count),
                string.Format(" 查看自动加点记录 ({0})", LevelUpEngine.RecentLogs.Count)));
            if (_showLogs && GUILayout.Button(UiText.T("Clear Log", "清空日志"), GUILayout.Width(90f)))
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

            GUILayout.Label(UiText.T(
                "Custom builds file: " + BuildMatcher.GetBuildsJsonPath(),
                "自定义配装文件路径: " + BuildMatcher.GetBuildsJsonPath()));

            GUILayout.EndVertical();
        }
    }
}
