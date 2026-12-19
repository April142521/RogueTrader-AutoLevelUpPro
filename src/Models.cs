using System;
using System.Collections.Generic;
using Kingmaker.Localization;
using Kingmaker.Localization.Enums;

namespace AutoLevelUpPro
{
    public class ModSettings
    {
        public bool AutoLevelCompanionsInBackground = true;
        public bool AutoLevelPlayerInBackground = false;
        public bool AutoLevelPetsInBackground = true;
        public bool AntiSoftlockDeadlockBreaker = true;
        public bool EquipIncludeBench = true;
        public bool EquipFillEmptyOnly = false;
        public string SelectedPcBuildId = "pc_noble_archmilitant";
        public Dictionary<string, string> SelectedCompanionBuildIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string LanguageOverride = "Auto"; // Auto, zhCN, enGB
        public List<string> ExcludedUnitGuids = new List<string>();

        public string GetSelectedCompanionBuildId(string companionKey)
        {
            if (string.IsNullOrEmpty(companionKey) || SelectedCompanionBuildIds == null)
            {
                return null;
            }
            string id;
            if (SelectedCompanionBuildIds.TryGetValue(companionKey, out id))
            {
                return id;
            }
            return null;
        }

        public void SetSelectedCompanionBuildId(string companionKey, string buildId)
        {
            if (string.IsNullOrEmpty(companionKey))
            {
                return;
            }
            if (SelectedCompanionBuildIds == null)
            {
                SelectedCompanionBuildIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
            if (string.IsNullOrEmpty(buildId))
            {
                SelectedCompanionBuildIds.Remove(companionKey);
            }
            else
            {
                SelectedCompanionBuildIds[companionKey] = buildId;
            }
        }

        public bool IsUnitExcluded(string unitGuid)
        {
            if (string.IsNullOrEmpty(unitGuid) || ExcludedUnitGuids == null)
            {
                return false;
            }
            for (int i = 0; i < ExcludedUnitGuids.Count; i++)
            {
                if (string.Equals(ExcludedUnitGuids[i], unitGuid, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public void SetUnitExcluded(string unitGuid, bool excluded)
        {
            if (string.IsNullOrEmpty(unitGuid))
            {
                return;
            }
            if (ExcludedUnitGuids == null)
            {
                ExcludedUnitGuids = new List<string>();
            }
            for (int i = ExcludedUnitGuids.Count - 1; i >= 0; i--)
            {
                if (string.Equals(ExcludedUnitGuids[i], unitGuid, StringComparison.OrdinalIgnoreCase))
                {
                    ExcludedUnitGuids.RemoveAt(i);
                }
            }
            if (excluded)
            {
                ExcludedUnitGuids.Add(unitGuid);
            }
        }
    }

    public class BuildProfile
    {
        public string Id;
        public string NameEn;
        public string NameZh;
        public string DescriptionEn;
        public string DescriptionZh;
        public string GearTipsEn;
        public string GearTipsZh;
        public string SourceTag;
        public string PlannerCode;
        public List<string> UnitGuids = new List<string>();
        public List<string> Tier1Careers = new List<string>();
        public List<string> Tier2Careers = new List<string>();
        public List<string> Tier3Careers = new List<string>();
        public List<string> Attributes = new List<string>();
        public List<string> Skills = new List<string>();
        public List<string> PriorityFeatures = new List<string>();
        public Dictionary<string, string> ExactSlotPicks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<int, List<string>> LevelPicks = new Dictionary<int, List<string>>();

        public string GetDisplayName(bool isZh)
        {
            if (isZh && !string.IsNullOrEmpty(NameZh)) return NameZh;
            if (!string.IsNullOrEmpty(NameEn)) return NameEn;
            return Id ?? "Default";
        }

        public string GetDescription(bool isZh)
        {
            if (isZh && !string.IsNullOrEmpty(DescriptionZh)) return DescriptionZh;
            return DescriptionEn ?? "";
        }

        public string GetGearTips(bool isZh)
        {
            if (isZh && !string.IsNullOrEmpty(GearTipsZh)) return GearTipsZh;
            return GearTipsEn ?? "";
        }
    }

    public class ImportedBuildsStore
    {
        public List<BuildProfile> PcImportedBuilds = new List<BuildProfile>();
        public Dictionary<string, BuildProfile> CompanionOverrides = new Dictionary<string, BuildProfile>(StringComparer.OrdinalIgnoreCase);
    }

    public class BuildsDatabase
    {
        public string Version = "1.0.0";
        public List<BuildProfile> PcBuilds = new List<BuildProfile>();
        public Dictionary<string, BuildProfile> CompanionBuilds = new Dictionary<string, BuildProfile>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, BuildProfile> CompanionAltBuilds = new Dictionary<string, BuildProfile>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, BuildProfile> UniversalArchetypeFallbacks = new Dictionary<string, BuildProfile>(StringComparer.OrdinalIgnoreCase);
        public List<string> GlobalMetaFallbackFeatures = new List<string>();
    }

    public static class UiText
    {
        public static bool IsChinese()
        {
            if (Main.Settings != null)
            {
                if (string.Equals(Main.Settings.LanguageOverride, "zhCN", StringComparison.OrdinalIgnoreCase))
                    return true;
                if (string.Equals(Main.Settings.LanguageOverride, "enGB", StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            try
            {
                if (LocalizationManager.Instance != null)
                {
                    return LocalizationManager.Instance.CurrentLocale == Locale.zhCN;
                }
            }
            catch
            {
            }
            return false;
        }

        public static string T(string en, string zh)
        {
            return IsChinese() ? zh : en;
        }
    }
}
