using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Localization;
using Kingmaker.UnitLogic.Levelup.Selections.Feature;
using Kingmaker.UnitLogic.Progression.Features;
using Kingmaker.UnitLogic.Progression.Features.Advancements;
using Kingmaker.UnitLogic.Progression.Paths;
using Newtonsoft.Json;

namespace AutoLevelUpPro
{
    public static class BuildMatcher
    {
        public static BuildsDatabase Database { get; private set; }
        public static ImportedBuildsStore ImportedStore { get; private set; }
        public static string LastLoadMessage { get; private set; }
        private static string _buildsJsonPath;
        private static string _importedJsonPath;
        private static string _enFeatureGuidsPath;
        private static Dictionary<string, List<string>> _enNameToGuids =
            new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> _guidToEnName =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _rememberedTier1CareerGuid =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _rememberedTier1CareerName =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static void RememberUnitTier1Career(BaseUnitEntity unit)
        {
            if (unit == null || unit.Progression == null) return;
            string uid = LevelUpEngine.GetUnitIdentifierGuid(unit);
            if (string.IsNullOrEmpty(uid)) return;

            foreach (ValueTuple<BlueprintCareerPath, int> entry in unit.Progression.AllCareerPaths)
            {
                BlueprintCareerPath path = entry.Item1;
                if (path != null && path.Tier == CareerPathTier.One)
                {
                    if (!string.IsNullOrEmpty(path.AssetGuid))
                    {
                        _rememberedTier1CareerGuid[uid] = path.AssetGuid;
                    }
                    if (!string.IsNullOrEmpty(path.name))
                    {
                        _rememberedTier1CareerName[uid] = path.name;
                    }
                    return;
                }
            }
        }

        public static void Initialize(string modPath)
        {
            _buildsJsonPath = Path.Combine(modPath, "Builds", "builds.json");
            _importedJsonPath = Path.Combine(modPath, "Builds", "imported_builds.json");
            _enFeatureGuidsPath = Path.Combine(modPath, "Builds", "en_feature_guids.json");
            PlannerCodeDecoder.Initialize(modPath);
            ReloadDatabase();
        }

        public static string GetBuildsJsonPath()
        {
            return _buildsJsonPath ?? "";
        }

        public static string GetImportedJsonPath()
        {
            return _importedJsonPath ?? "";
        }

        public static void ReloadDatabase()
        {
            LoadEnglishFeatureGuids();
            LoadImportedStore();
            PlannerCodeDecoder.ReloadMap();
            try
            {
                if (!string.IsNullOrEmpty(_buildsJsonPath) && File.Exists(_buildsJsonPath))
                {
                    string json = File.ReadAllText(_buildsJsonPath, Encoding.UTF8);
                    BuildsDatabase db = JsonConvert.DeserializeObject<BuildsDatabase>(json);
                    if (db != null)
                    {
                        NormalizeDatabase(db);
                        Database = db;
                        int importedCount = (ImportedStore.PcImportedBuilds != null ? ImportedStore.PcImportedBuilds.Count : 0) +
                                            (ImportedStore.CompanionOverrides != null ? ImportedStore.CompanionOverrides.Count : 0);
                        LastLoadMessage = string.Format(
                            "Loaded builds.json ({0} PC, {1} Companions, {2} Alt, {3} Imported)",
                            db.PcBuilds.Count,
                            db.CompanionBuilds.Count,
                            db.CompanionAltBuilds != null ? db.CompanionAltBuilds.Count : 0,
                            importedCount);
                        if (Main.ModEntry != null)
                        {
                            Main.ModEntry.Logger.Log(LastLoadMessage);
                        }
                        return;
                    }
                }
                LastLoadMessage = "builds.json missing or empty; using minimal built-in fallback.";
            }
            catch (Exception ex)
            {
                LastLoadMessage = "Error loading builds.json: " + ex.Message;
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Error("Failed to load builds.json: " + ex);
                }
            }

            Database = CreateMinimalFallbackDatabase();
        }

        private static void LoadEnglishFeatureGuids()
        {
            Dictionary<string, List<string>> nameMap = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> guidMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!string.IsNullOrEmpty(_enFeatureGuidsPath) && File.Exists(_enFeatureGuidsPath))
                {
                    string json = File.ReadAllText(_enFeatureGuidsPath, Encoding.UTF8);
                    Dictionary<string, List<string>> parsed = JsonConvert.DeserializeObject<Dictionary<string, List<string>>>(json);
                    if (parsed != null)
                    {
                        foreach (KeyValuePair<string, List<string>> kv in parsed)
                        {
                            if (string.IsNullOrEmpty(kv.Key) || kv.Value == null || kv.Value.Count == 0) continue;
                            nameMap[kv.Key] = kv.Value;
                            for (int i = 0; i < kv.Value.Count; i++)
                            {
                                string g = kv.Value[i];
                                if (!string.IsNullOrEmpty(g) && !guidMap.ContainsKey(g))
                                {
                                    guidMap[g] = kv.Key;
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Warning("Failed to load en_feature_guids.json: " + ex.Message);
                }
            }
            _enNameToGuids = nameMap;
            _guidToEnName = guidMap;
        }

        private static void LoadImportedStore()
        {
            try
            {
                if (!string.IsNullOrEmpty(_importedJsonPath) && File.Exists(_importedJsonPath))
                {
                    string json = File.ReadAllText(_importedJsonPath, Encoding.UTF8);
                    ImportedBuildsStore store = JsonConvert.DeserializeObject<ImportedBuildsStore>(json);
                    if (store != null)
                    {
                        NormalizeImportedStore(store);
                        ImportedStore = store;
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Warning("Failed to load imported_builds.json: " + ex.Message);
                }
            }
            ImportedStore = new ImportedBuildsStore();
        }

        private static void NormalizeImportedStore(ImportedBuildsStore store)
        {
            if (store.PcImportedBuilds == null)
                store.PcImportedBuilds = new List<BuildProfile>();
            if (store.CompanionOverrides == null)
                store.CompanionOverrides = new Dictionary<string, BuildProfile>(StringComparer.OrdinalIgnoreCase);
            else
                store.CompanionOverrides = new Dictionary<string, BuildProfile>(store.CompanionOverrides, StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < store.PcImportedBuilds.Count; i++)
            {
                NormalizeProfile(store.PcImportedBuilds[i]);
            }
            foreach (KeyValuePair<string, BuildProfile> kv in store.CompanionOverrides)
            {
                NormalizeProfile(kv.Value);
            }
        }

        private static void NormalizeProfile(BuildProfile p)
        {
            if (p == null) return;
            if (p.UnitGuids == null) p.UnitGuids = new List<string>();
            if (p.Tier1Careers == null) p.Tier1Careers = new List<string>();
            if (p.Tier2Careers == null) p.Tier2Careers = new List<string>();
            if (p.Tier3Careers == null) p.Tier3Careers = new List<string>();
            if (p.Attributes == null) p.Attributes = new List<string>();
            if (p.Skills == null) p.Skills = new List<string>();
            if (p.PriorityFeatures == null) p.PriorityFeatures = new List<string>();
            if (p.ExactSlotPicks == null)
                p.ExactSlotPicks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            else
                p.ExactSlotPicks = new Dictionary<string, string>(p.ExactSlotPicks, StringComparer.OrdinalIgnoreCase);
            if (p.LevelPicks == null)
                p.LevelPicks = new Dictionary<int, List<string>>();
        }

        public static void SaveImportedStore()
        {
            try
            {
                if (string.IsNullOrEmpty(_importedJsonPath) || ImportedStore == null) return;
                string dir = Path.GetDirectoryName(_importedJsonPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                string json = JsonConvert.SerializeObject(ImportedStore, Formatting.Indented);
                File.WriteAllText(_importedJsonPath, json, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Error("Failed to save imported_builds.json: " + ex);
                }
            }
        }

        public static bool ImportPlannerBuild(
            string rawInput,
            string overrideTargetKey,
            string overrideTargetLabel,
            string customName,
            out string statusEn,
            out string statusZh)
        {
            PlannerDecodeResult decoded = PlannerCodeDecoder.Decode(rawInput, customName);
            if (!decoded.Success)
            {
                statusEn = decoded.ErrorEn;
                statusZh = decoded.ErrorZh;
                return false;
            }

            if (ImportedStore == null)
            {
                ImportedStore = new ImportedBuildsStore();
            }

            bool targetIsPc;
            string targetGuid = null;
            string targetNameEn = decoded.CharacterNameEn;
            string targetNameZh = decoded.CharacterNameZh;

            if (string.IsNullOrEmpty(overrideTargetKey) ||
                string.Equals(overrideTargetKey, "AUTO", StringComparison.OrdinalIgnoreCase))
            {
                targetIsPc = decoded.IsMainCharacter;
                targetGuid = decoded.CharacterGuid;
            }
            else if (string.Equals(overrideTargetKey, "PC", StringComparison.OrdinalIgnoreCase))
            {
                targetIsPc = true;
                targetNameEn = "Rogue Trader (PC)";
                targetNameZh = "行商浪人（主角）";
            }
            else
            {
                targetIsPc = false;
                targetGuid = overrideTargetKey;
                if (!string.IsNullOrEmpty(overrideTargetLabel))
                {
                    targetNameEn = overrideTargetLabel;
                    targetNameZh = overrideTargetLabel;
                }
            }

            BuildProfile prof = decoded.Profile;
            NormalizeProfile(prof);

            if (targetIsPc)
            {
                // Replace if identical Id already exists
                int existingIdx = -1;
                for (int i = 0; i < ImportedStore.PcImportedBuilds.Count; i++)
                {
                    if (string.Equals(ImportedStore.PcImportedBuilds[i].Id, prof.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        existingIdx = i;
                        break;
                    }
                }
                if (existingIdx >= 0)
                    ImportedStore.PcImportedBuilds[existingIdx] = prof;
                else
                    ImportedStore.PcImportedBuilds.Add(prof);

                if (Main.Settings != null)
                {
                    Main.Settings.SelectedPcBuildId = prof.Id;
                    Main.SaveSettings();
                }
                SaveImportedStore();

                statusEn = string.Format("Imported & selected for PC: {0} ({1} picks).", prof.NameEn, decoded.TotalPicks);
                statusZh = string.Format("已导入并选中为主角配装：{0}（共 {1} 项精准加点）。", prof.NameZh, decoded.TotalPicks);
                return true;
            }

            if (string.IsNullOrEmpty(targetGuid))
            {
                statusEn = "Could not determine target unit GUID.";
                statusZh = "无法确定目标角色的 GUID。";
                return false;
            }

            ImportedStore.CompanionOverrides[targetGuid] = prof;
            SaveImportedStore();

            statusEn = string.Format("Imported & applied to {0}: {1} ({2} picks).", targetNameEn, prof.NameEn, decoded.TotalPicks);
            statusZh = string.Format("已导入并套用到 {0}：{1}（共 {2} 项精准加点）。", targetNameZh, prof.NameZh, decoded.TotalPicks);
            return true;
        }

        public static List<BuildProfile> GetAllPcBuilds()
        {
            List<BuildProfile> all = new List<BuildProfile>();
            if (Database != null && Database.PcBuilds != null)
            {
                all.AddRange(Database.PcBuilds);
            }
            if (ImportedStore != null && ImportedStore.PcImportedBuilds != null)
            {
                all.AddRange(ImportedStore.PcImportedBuilds);
            }
            return all;
        }

        public static bool IsImportedBuild(BuildProfile profile)
        {
            return profile != null && string.Equals(profile.SourceTag, "rt-planner", StringComparison.OrdinalIgnoreCase);
        }

        public static void RemovePcImportedBuild(string buildId)
        {
            if (ImportedStore == null || ImportedStore.PcImportedBuilds == null || string.IsNullOrEmpty(buildId)) return;
            for (int i = ImportedStore.PcImportedBuilds.Count - 1; i >= 0; i--)
            {
                if (string.Equals(ImportedStore.PcImportedBuilds[i].Id, buildId, StringComparison.OrdinalIgnoreCase))
                {
                    ImportedStore.PcImportedBuilds.RemoveAt(i);
                }
            }
            if (Main.Settings != null && string.Equals(Main.Settings.SelectedPcBuildId, buildId, StringComparison.OrdinalIgnoreCase))
            {
                if (Database != null && Database.PcBuilds != null && Database.PcBuilds.Count > 0)
                {
                    Main.Settings.SelectedPcBuildId = Database.PcBuilds[0].Id;
                    Main.SaveSettings();
                }
            }
            SaveImportedStore();
        }

        public static bool HasCompanionOverride(BaseUnitEntity unit)
        {
            BuildProfile ignored;
            return TryGetCompanionOverride(unit, out ignored);
        }

        private static bool TryGetCompanionOverride(BaseUnitEntity unit, out BuildProfile matched)
        {
            matched = null;
            if (unit == null || unit.IsMainCharacter || ImportedStore == null || ImportedStore.CompanionOverrides == null)
            {
                return false;
            }
            string origGuid = unit.OriginalBlueprint != null ? unit.OriginalBlueprint.AssetGuid : null;
            string bpGuid = unit.Blueprint != null ? unit.Blueprint.AssetGuid : null;
            string uniq = unit.UniqueId;

            if (!string.IsNullOrEmpty(origGuid) && ImportedStore.CompanionOverrides.TryGetValue(origGuid, out matched))
                return true;
            if (!string.IsNullOrEmpty(bpGuid) && ImportedStore.CompanionOverrides.TryGetValue(bpGuid, out matched))
                return true;
            if (!string.IsNullOrEmpty(uniq) && ImportedStore.CompanionOverrides.TryGetValue(uniq, out matched))
                return true;
            return false;
        }

        public static void RemoveCompanionOverride(BaseUnitEntity unit)
        {
            if (unit == null || ImportedStore == null || ImportedStore.CompanionOverrides == null) return;
            bool removed = false;
            string origGuid = unit.OriginalBlueprint != null ? unit.OriginalBlueprint.AssetGuid : null;
            string bpGuid = unit.Blueprint != null ? unit.Blueprint.AssetGuid : null;
            string uniq = unit.UniqueId;

            if (!string.IsNullOrEmpty(origGuid) && ImportedStore.CompanionOverrides.Remove(origGuid)) removed = true;
            if (!string.IsNullOrEmpty(bpGuid) && ImportedStore.CompanionOverrides.Remove(bpGuid)) removed = true;
            if (!string.IsNullOrEmpty(uniq) && ImportedStore.CompanionOverrides.Remove(uniq)) removed = true;
            if (removed)
            {
                SaveImportedStore();
            }
        }

        private static void NormalizeDatabase(BuildsDatabase db)
        {
            if (db.PcBuilds == null) db.PcBuilds = new List<BuildProfile>();
            if (db.CompanionBuilds == null)
                db.CompanionBuilds = new Dictionary<string, BuildProfile>(StringComparer.OrdinalIgnoreCase);
            else
                db.CompanionBuilds = new Dictionary<string, BuildProfile>(db.CompanionBuilds, StringComparer.OrdinalIgnoreCase);

            if (db.CompanionAltBuilds == null)
                db.CompanionAltBuilds = new Dictionary<string, BuildProfile>(StringComparer.OrdinalIgnoreCase);
            else
                db.CompanionAltBuilds = new Dictionary<string, BuildProfile>(db.CompanionAltBuilds, StringComparer.OrdinalIgnoreCase);

            if (db.UniversalArchetypeFallbacks == null)
                db.UniversalArchetypeFallbacks = new Dictionary<string, BuildProfile>(StringComparer.OrdinalIgnoreCase);
            else
                db.UniversalArchetypeFallbacks = new Dictionary<string, BuildProfile>(db.UniversalArchetypeFallbacks, StringComparer.OrdinalIgnoreCase);

            if (db.GlobalMetaFallbackFeatures == null) db.GlobalMetaFallbackFeatures = new List<string>();

            for (int i = 0; i < db.PcBuilds.Count; i++)
            {
                NormalizeProfile(db.PcBuilds[i]);
            }
            foreach (KeyValuePair<string, BuildProfile> kv in db.CompanionBuilds)
            {
                NormalizeProfile(kv.Value);
            }
            foreach (KeyValuePair<string, BuildProfile> kv in db.CompanionAltBuilds)
            {
                NormalizeProfile(kv.Value);
            }
            foreach (KeyValuePair<string, BuildProfile> kv in db.UniversalArchetypeFallbacks)
            {
                NormalizeProfile(kv.Value);
            }
        }

        public static List<string> GetDualPresetCompanionKeys()
        {
            List<string> result = new List<string>();
            if (Database == null || Database.CompanionBuilds == null || Database.CompanionAltBuilds == null)
            {
                return result;
            }
            string[] preferredOrder = new string[]
            {
                "AbelardCompanion",
                "YrlietCompanion",
                "KibellahCompanion",
                "EogannCompanion"
            };
            for (int i = 0; i < preferredOrder.Length; i++)
            {
                string key = preferredOrder[i];
                if (Database.CompanionBuilds.ContainsKey(key) && Database.CompanionAltBuilds.ContainsKey(key))
                {
                    result.Add(key);
                }
            }
            foreach (KeyValuePair<string, BuildProfile> kv in Database.CompanionAltBuilds)
            {
                if (!Database.CompanionBuilds.ContainsKey(kv.Key)) continue;
                bool exists = false;
                for (int i = 0; i < result.Count; i++)
                {
                    if (string.Equals(result[i], kv.Key, StringComparison.OrdinalIgnoreCase))
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists) result.Add(kv.Key);
            }
            return result;
        }

        public static bool TryGetCompanionPresetPair(string companionKey, out BuildProfile primary, out BuildProfile alt)
        {
            primary = null;
            alt = null;
            if (Database == null || string.IsNullOrEmpty(companionKey)) return false;
            if (Database.CompanionBuilds == null || !Database.CompanionBuilds.TryGetValue(companionKey, out primary) || primary == null)
            {
                return false;
            }
            if (Database.CompanionAltBuilds != null)
            {
                Database.CompanionAltBuilds.TryGetValue(companionKey, out alt);
            }
            return alt != null;
        }

        private static bool UnitHasCareerInList(BaseUnitEntity unit, CareerPathTier tier, List<string> careerIds)
        {
            if (unit == null || unit.Progression == null || careerIds == null || careerIds.Count == 0) return false;
            foreach (ValueTuple<BlueprintCareerPath, int> entry in unit.Progression.AllCareerPaths)
            {
                BlueprintCareerPath path = entry.Item1;
                if (path == null || path.Tier != tier) continue;
                string g = path.AssetGuid ?? "";
                string n = path.name ?? "";
                for (int i = 0; i < careerIds.Count; i++)
                {
                    string target = careerIds[i];
                    if (string.IsNullOrEmpty(target)) continue;
                    if (string.Equals(g, target, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(n, target, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public static BuildProfile GetEffectiveCompanionBuiltInProfile(string companionKey, BaseUnitEntity unit)
        {
            if (Database == null || Database.CompanionBuilds == null || string.IsNullOrEmpty(companionKey))
            {
                return null;
            }
            BuildProfile primary;
            if (!Database.CompanionBuilds.TryGetValue(companionKey, out primary) || primary == null)
            {
                return null;
            }
            BuildProfile alt = null;
            if (Database.CompanionAltBuilds == null || !Database.CompanionAltBuilds.TryGetValue(companionKey, out alt) || alt == null)
            {
                return primary;
            }

            string selectedId = Main.Settings != null ? Main.Settings.GetSelectedCompanionBuildId(companionKey) : null;
            if (!string.IsNullOrEmpty(selectedId))
            {
                if (string.Equals(selectedId, alt.Id, StringComparison.OrdinalIgnoreCase)) return alt;
                if (string.Equals(selectedId, primary.Id, StringComparison.OrdinalIgnoreCase)) return primary;
            }

            // Mid-save upgrade protection: if user has no explicit selection yet and the unit already picked alt's primary Tier-2 career
            if (unit != null && unit.Progression != null &&
                primary.Tier2Careers != null && primary.Tier2Careers.Count > 0 &&
                alt.Tier2Careers != null && alt.Tier2Careers.Count > 0)
            {
                List<string> priFirst = new List<string> { primary.Tier2Careers[0] };
                List<string> altFirst = new List<string> { alt.Tier2Careers[0] };
                if (!UnitHasCareerInList(unit, CareerPathTier.Two, priFirst) &&
                    UnitHasCareerInList(unit, CareerPathTier.Two, altFirst))
                {
                    return alt;
                }
            }

            return primary;
        }

        public static bool DoesUnitMatchCompanionKey(BaseUnitEntity unit, string companionKey)
        {
            if (unit == null || Database == null || Database.CompanionBuilds == null || string.IsNullOrEmpty(companionKey))
            {
                return false;
            }
            BuildProfile primary;
            if (!Database.CompanionBuilds.TryGetValue(companionKey, out primary) || primary == null)
            {
                return false;
            }
            string bpName = unit.Blueprint != null ? unit.Blueprint.name : null;
            string origBpName = unit.OriginalBlueprint != null ? unit.OriginalBlueprint.name : null;
            string bpGuid = unit.Blueprint != null ? unit.Blueprint.AssetGuid : null;
            string origGuid = unit.OriginalBlueprint != null ? unit.OriginalBlueprint.AssetGuid : null;

            if (!string.IsNullOrEmpty(origBpName) && string.Equals(origBpName, companionKey, StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.IsNullOrEmpty(bpName) && string.Equals(bpName, companionKey, StringComparison.OrdinalIgnoreCase)) return true;
            if (primary.UnitGuids != null)
            {
                for (int i = 0; i < primary.UnitGuids.Count; i++)
                {
                    string g = primary.UnitGuids[i];
                    if (string.Equals(g, origGuid, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(g, bpGuid, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            string checkName = (origBpName ?? bpName ?? "").ToLowerInvariant();
            string keyRoot = companionKey.Replace("Companion", "").Replace("_", "").ToLowerInvariant();
            if (!string.IsNullOrEmpty(checkName) && keyRoot.Length >= 3 && checkName.Contains(keyRoot))
            {
                return true;
            }
            return false;
        }

        private static BuildsDatabase CreateMinimalFallbackDatabase()
        {
            BuildsDatabase db = new BuildsDatabase();
            BuildProfile generic = new BuildProfile
            {
                Id = "pc_noble_archmilitant",
                NameEn = "Default Meta Carry",
                NameZh = "默认强力模板",
                Tier2Careers = new List<string> { "651684417def4c258c72ba91f481b817", "d6c0498a227040c891e4e2703eb55c13", "a31b390cabe7464fbfd0e1ba53c4112f" },
                Tier3Careers = new List<string> { "bcefe9c41c7841c9a99b1dbac1793025" },
                Attributes = new List<string> { "WarhammerWeaponSkill", "WarhammerBallisticSkill", "WarhammerAgility", "WarhammerToughness", "WarhammerWillpower" },
                Skills = new List<string> { "SkillAwareness", "SkillAthletics", "SkillMedicae", "SkillPersuasion" },
                PriorityFeatures = new List<string> { "Wildfire", "Confident Approach", "Where It Hurts", "Peak Condition", "Degrade Defense", "Psyker Minoris", "Psyker Majoris", "Psyker Terminus", "Psyker Extremis" }
            };
            db.PcBuilds.Add(generic);
            return db;
        }

        public static BuildProfile GetSelectedPcBuild()
        {
            List<BuildProfile> allPc = GetAllPcBuilds();
            if (allPc.Count == 0)
            {
                return null;
            }
            string selectedId = Main.Settings != null ? Main.Settings.SelectedPcBuildId : null;
            if (!string.IsNullOrEmpty(selectedId))
            {
                for (int i = 0; i < allPc.Count; i++)
                {
                    if (string.Equals(allPc[i].Id, selectedId, StringComparison.OrdinalIgnoreCase))
                    {
                        return allPc[i];
                    }
                }
            }
            return allPc[0];
        }

        public static BuildProfile ResolveProfileForUnit(BaseUnitEntity unit)
        {
            if (unit == null || Database == null)
            {
                return null;
            }

            if (unit.IsMainCharacter)
            {
                return GetSelectedPcBuild();
            }

            // 0. Imported rt-planner companion/mercenary override (highest priority)
            BuildProfile importedOverride;
            if (TryGetCompanionOverride(unit, out importedOverride))
            {
                return importedOverride;
            }

            string bpName = unit.Blueprint != null ? unit.Blueprint.name : null;
            string origBpName = unit.OriginalBlueprint != null ? unit.OriginalBlueprint.name : null;
            string bpGuid = unit.Blueprint != null ? unit.Blueprint.AssetGuid : null;
            string origGuid = unit.OriginalBlueprint != null ? unit.OriginalBlueprint.AssetGuid : null;

            // 1. Direct companion name match
            if (!string.IsNullOrEmpty(origBpName) && Database.CompanionBuilds.ContainsKey(origBpName))
                return GetEffectiveCompanionBuiltInProfile(origBpName, unit);
            if (!string.IsNullOrEmpty(bpName) && Database.CompanionBuilds.ContainsKey(bpName))
                return GetEffectiveCompanionBuiltInProfile(bpName, unit);

            // 2. Direct companion GUID match
            foreach (KeyValuePair<string, BuildProfile> kv in Database.CompanionBuilds)
            {
                BuildProfile p = kv.Value;
                if (p == null || p.UnitGuids == null) continue;
                for (int i = 0; i < p.UnitGuids.Count; i++)
                {
                    string g = p.UnitGuids[i];
                    if (string.Equals(g, origGuid, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(g, bpGuid, StringComparison.OrdinalIgnoreCase))
                    {
                        return GetEffectiveCompanionBuiltInProfile(kv.Key, unit);
                    }
                }
            }

            // 3. Partial companion name match (handles variants like Stella_Companion)
            string checkName = (origBpName ?? bpName ?? "").ToLowerInvariant();
            if (!string.IsNullOrEmpty(checkName))
            {
                foreach (KeyValuePair<string, BuildProfile> kv in Database.CompanionBuilds)
                {
                    string keyRoot = kv.Key.Replace("Companion", "").Replace("_", "").ToLowerInvariant();
                    if (keyRoot.Length >= 3 && checkName.Contains(keyRoot))
                    {
                        return GetEffectiveCompanionBuiltInProfile(kv.Key, unit);
                    }
                }
            }

            // 4. Universal Tier-1 archetype fallback (handles mercenaries & modded companions)
            BuildProfile matched;
            if (unit.Progression != null)
            {
                foreach (ValueTuple<BlueprintCareerPath, int> entry in unit.Progression.AllCareerPaths)
                {
                    BlueprintCareerPath path = entry.Item1;
                    if (path != null && path.Tier == CareerPathTier.One)
                    {
                        if (Database.UniversalArchetypeFallbacks.TryGetValue(path.name, out matched))
                        {
                            return matched;
                        }
                    }
                }

                // If the unit was respecced to Level 0 (e.g. ToyBox Respec From Level 0), use remembered Tier-1 career
                string uid = LevelUpEngine.GetUnitIdentifierGuid(unit);
                string rememberedName;
                if (!string.IsNullOrEmpty(uid) &&
                    _rememberedTier1CareerName.TryGetValue(uid, out rememberedName) &&
                    Database.UniversalArchetypeFallbacks.TryGetValue(rememberedName, out matched))
                {
                    return matched;
                }
            }

            return GetSelectedPcBuild();
        }

        public static BlueprintCareerPath ResolveNextCareerPath(BaseUnitEntity unit, BuildProfile profile)
        {
            if (unit == null || unit.Progression == null)
            {
                return null;
            }

            bool hasTier1 = false;
            bool hasTier2 = false;
            bool hasTier3 = false;

            // 1. Continue any unfinished career path already started on the unit
            foreach (ValueTuple<BlueprintCareerPath, int> entry in unit.Progression.AllCareerPaths)
            {
                BlueprintCareerPath path = entry.Item1;
                int rank = entry.Item2;
                if (path == null) continue;

                if (path.Tier == CareerPathTier.One) hasTier1 = true;
                else if (path.Tier == CareerPathTier.Two) hasTier2 = true;
                else if (path.Tier == CareerPathTier.Three) hasTier3 = true;

                if (rank < path.Ranks)
                {
                    return path;
                }
            }

            // 2. Determine next required tier
            CareerPathTier neededTier;
            List<string> preferredIds = null;

            if (!hasTier1)
            {
                neededTier = CareerPathTier.One;
                if (profile != null && profile.Tier1Careers != null && profile.Tier1Careers.Count > 0)
                {
                    preferredIds = profile.Tier1Careers;
                }
                else
                {
                    string uid = LevelUpEngine.GetUnitIdentifierGuid(unit);
                    string rememberedGuid;
                    if (!string.IsNullOrEmpty(uid) && _rememberedTier1CareerGuid.TryGetValue(uid, out rememberedGuid))
                    {
                        preferredIds = new List<string> { rememberedGuid };
                    }
                }
            }
            else if (!hasTier2)
            {
                neededTier = CareerPathTier.Two;
                if (profile != null) preferredIds = profile.Tier2Careers;
            }
            else if (!hasTier3)
            {
                neededTier = CareerPathTier.Three;
                if (profile != null) preferredIds = profile.Tier3Careers;
            }
            else
            {
                return null;
            }

            // 3. Try preferred career GUIDs / names in build order
            if (preferredIds != null)
            {
                for (int i = 0; i < preferredIds.Count; i++)
                {
                    BlueprintCareerPath candidate = FindCareerPath(preferredIds[i]);
                    if (IsCareerLegalForUnit(unit, candidate, neededTier))
                    {
                        return candidate;
                    }
                }
            }

            // 4. Fallback: scan all legal careers in ProgressionRoot for neededTier
            if (Game.HasInstance && Game.Instance.BlueprintRoot != null && Game.Instance.BlueprintRoot.Progression != null)
            {
                foreach (BlueprintCareerPath candidate in Game.Instance.BlueprintRoot.Progression.CareerPaths)
                {
                    if (IsCareerLegalForUnit(unit, candidate, neededTier))
                    {
                        return candidate;
                    }
                }
            }

            return null;
        }

        private static BlueprintCareerPath FindCareerPath(string guidOrName)
        {
            if (string.IsNullOrEmpty(guidOrName))
            {
                return null;
            }

            try
            {
                BlueprintCareerPath byGuid = ResourcesLibrary.TryGetBlueprint<BlueprintCareerPath>(guidOrName);
                if (byGuid != null)
                {
                    return byGuid;
                }
            }
            catch
            {
            }

            if (Game.HasInstance && Game.Instance.BlueprintRoot != null && Game.Instance.BlueprintRoot.Progression != null)
            {
                foreach (BlueprintCareerPath path in Game.Instance.BlueprintRoot.Progression.CareerPaths)
                {
                    if (path != null && string.Equals(path.name, guidOrName, StringComparison.OrdinalIgnoreCase))
                    {
                        return path;
                    }
                }
            }

            return null;
        }

        private static bool IsCareerLegalForUnit(BaseUnitEntity unit, BlueprintCareerPath path, CareerPathTier expectedTier)
        {
            if (path == null) return false;
            if (path.Tier != expectedTier) return false;
            if (path.HideInCharacterSheetAndLevelUp) return false;
            if (!path.IsAvailable) return false;
            if (unit.Progression.GetPathRank(path) >= path.Ranks) return false;
            if (path.Prerequisites != null && !path.Prerequisites.Meet(unit)) return false;
            return true;
        }

        public static FeatureSelectionItem? ChooseBestFeature(BaseUnitEntity unit, SelectionStateFeature selection, BuildProfile profile)
        {
            if (selection == null || selection.Items.Count == 0)
            {
                return null;
            }

            List<FeatureSelectionItem> legalItems = new List<FeatureSelectionItem>();
            for (int i = 0; i < selection.Items.Count; i++)
            {
                FeatureSelectionItem item = selection.Items[i];
                if (item.Feature == null) continue;
                try
                {
                    if (selection.CanSelect(item))
                    {
                        legalItems.Add(item);
                    }
                }
                catch
                {
                }
            }

            if (legalItems.Count == 0)
            {
                return null;
            }

            if (legalItems.Count == 1)
            {
                return legalItems[0];
            }

            // 0. Exact slot / level pick matching (for imported rt-planner.pages.dev builds)
            if (profile != null)
            {
                FeatureSelectionItem? exactPick = MatchExactPlannerPick(selection, legalItems, profile);
                if (exactPick.HasValue) return exactPick.Value;
            }

            // Determine if this slot is primarily Attributes or Skills
            bool hasAttributes = false;
            bool hasSkills = false;
            for (int i = 0; i < legalItems.Count; i++)
            {
                if (legalItems[i].Feature is BlueprintAttributeAdvancement) hasAttributes = true;
                else if (legalItems[i].Feature is BlueprintSkillAdvancement) hasSkills = true;
            }

            // 1. Attribute advancement priority matching
            if (hasAttributes && profile != null && profile.Attributes != null && profile.Attributes.Count > 0)
            {
                FeatureSelectionItem? attrPick = MatchStatPriority(legalItems, profile.Attributes, true);
                if (attrPick.HasValue) return attrPick.Value;
            }

            // 2. Skill advancement priority matching
            if (hasSkills && profile != null && profile.Skills != null && profile.Skills.Count > 0)
            {
                FeatureSelectionItem? skillPick = MatchStatPriority(legalItems, profile.Skills, false);
                if (skillPick.HasValue) return skillPick.Value;
            }

            // 3. Profile PriorityFeatures exact matching (GUID / Blueprint name / enGB display name / current display name)
            if (profile != null && profile.PriorityFeatures != null && profile.PriorityFeatures.Count > 0)
            {
                FeatureSelectionItem? featPick = MatchFeaturePriority(legalItems, profile.PriorityFeatures);
                if (featPick.HasValue) return featPick.Value;
            }

            // 4. Global meta fallback priority matching
            if (Database != null && Database.GlobalMetaFallbackFeatures != null && Database.GlobalMetaFallbackFeatures.Count > 0)
            {
                FeatureSelectionItem? globalPick = MatchFeaturePriority(legalItems, Database.GlobalMetaFallbackFeatures);
                if (globalPick.HasValue) return globalPick.Value;
            }

            // 5. Smart heuristic fallback: prefer career-specific / non-empty-name features over generic filler
            FeatureSelectionItem best = legalItems[0];
            int bestScore = int.MinValue;
            for (int i = 0; i < legalItems.Count; i++)
            {
                FeatureSelectionItem cand = legalItems[i];
                int score = ScoreFallbackFeature(cand.Feature);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = cand;
                }
            }
            return best;
        }

        private static FeatureSelectionItem? MatchExactPlannerPick(
            SelectionStateFeature selection,
            List<FeatureSelectionItem> legalItems,
            BuildProfile profile)
        {
            if (selection == null || profile == null) return null;

            string pathGuid = selection.Path != null ? selection.Path.AssetGuid : "";
            int pathRank = selection.PathRank;
            string selGuid = selection.Blueprint != null ? selection.Blueprint.AssetGuid : "";

            // 0a. Exact (CareerPathGuid : PathRank : SelectionBlueprintGuid) match
            if (profile.ExactSlotPicks != null && profile.ExactSlotPicks.Count > 0 &&
                !string.IsNullOrEmpty(pathGuid) && !string.IsNullOrEmpty(selGuid))
            {
                string slotKey = pathGuid + ":" + pathRank + ":" + selGuid;
                string wantedGuid;
                if (profile.ExactSlotPicks.TryGetValue(slotKey, out wantedGuid) && !string.IsNullOrEmpty(wantedGuid))
                {
                    for (int i = 0; i < legalItems.Count; i++)
                    {
                        if (legalItems[i].Feature != null &&
                            string.Equals(legalItems[i].Feature.AssetGuid, wantedGuid, StringComparison.OrdinalIgnoreCase))
                        {
                            return legalItems[i];
                        }
                    }
                }
            }

            // 0b. Level-based exact GUID / canonical English name / Stat:* matching
            if (profile.LevelPicks != null && profile.LevelPicks.Count > 0)
            {
                int charLevel = ComputeCharacterLevel(selection);
                if (charLevel > 0)
                {
                    List<string> levelTokens;
                    if (profile.LevelPicks.TryGetValue(charLevel, out levelTokens) && levelTokens != null && levelTokens.Count > 0)
                    {
                        FeatureSelectionItem? exactLvPick = MatchLevelPickTokens(selection, legalItems, levelTokens, false);
                        if (exactLvPick.HasValue) return exactLvPick.Value;
                    }

                    // 0c. Mid-save chronological catch-up scan (for non-stat talent/ability/upgrade slots):
                    //     if current level's planned pick isn't legal or was already taken, pick the earliest missed planned feature.
                    if (!IsStatSelectionSlot(legalItems))
                    {
                        for (int lv = 1; lv < charLevel; lv++)
                        {
                            List<string> prevTokens;
                            if (profile.LevelPicks.TryGetValue(lv, out prevTokens) && prevTokens != null && prevTokens.Count > 0)
                            {
                                FeatureSelectionItem? catchUp = MatchLevelPickTokens(selection, legalItems, prevTokens, true);
                                if (catchUp.HasValue) return catchUp.Value;
                            }
                        }
                    }
                }
            }

            return null;
        }

        private static bool IsStatSelectionSlot(List<FeatureSelectionItem> legalItems)
        {
            if (legalItems == null) return false;
            for (int i = 0; i < legalItems.Count; i++)
            {
                BlueprintFeature f = legalItems[i].Feature;
                if (f is BlueprintAttributeAdvancement || f is BlueprintSkillAdvancement) return true;
            }
            return false;
        }

        private static bool IsLikelyCommonTalent(BlueprintFeature f)
        {
            if (f == null) return false;
            string n = f.name ?? "";
            string en = GetEnglishFeatureName(f);
            if (en.IndexOf("Proficiency", StringComparison.OrdinalIgnoreCase) >= 0 ||
                en.IndexOf("Weapon Expert", StringComparison.OrdinalIgnoreCase) >= 0 ||
                en.IndexOf("Characteristic Training:", StringComparison.OrdinalIgnoreCase) >= 0 ||
                en.IndexOf("Base Skill:", StringComparison.OrdinalIgnoreCase) >= 0 ||
                en.IndexOf("Advanced Skill:", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
            if (n.IndexOf("Common", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("WeaponProficiency", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("ArmourProficiency", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("WeaponExpert", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("CharacteristicTraining", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
            return false;
        }

        private static FeatureSelectionItem? MatchSingleLevelToken(List<FeatureSelectionItem> legalItems, string wanted, bool isStatSlot)
        {
            if (string.IsNullOrEmpty(wanted) || legalItems == null) return null;

            if (wanted.StartsWith("Stat:", StringComparison.OrdinalIgnoreCase))
            {
                if (!isStatSlot) return null;
                string statName = wanted.Substring(5);
                for (int i = 0; i < legalItems.Count; i++)
                {
                    BlueprintFeature f = legalItems[i].Feature;
                    BlueprintAttributeAdvancement attr = f as BlueprintAttributeAdvancement;
                    if (attr != null && string.Equals(attr.Stat.ToString(), statName, StringComparison.OrdinalIgnoreCase))
                    {
                        return legalItems[i];
                    }
                    BlueprintSkillAdvancement sk = f as BlueprintSkillAdvancement;
                    if (sk != null && string.Equals(sk.Stat.ToString(), statName, StringComparison.OrdinalIgnoreCase))
                    {
                        return legalItems[i];
                    }
                }
                return null;
            }

            if (isStatSlot) return null;

            List<string> mappedGuids = null;
            if (_enNameToGuids != null)
            {
                _enNameToGuids.TryGetValue(wanted, out mappedGuids);
            }

            for (int i = 0; i < legalItems.Count; i++)
            {
                BlueprintFeature f = legalItems[i].Feature;
                if (f == null) continue;
                string fGuid = f.AssetGuid ?? "";

                if (!string.IsNullOrEmpty(fGuid) && string.Equals(fGuid, wanted, StringComparison.OrdinalIgnoreCase))
                {
                    return legalItems[i];
                }
                if (mappedGuids != null && !string.IsNullOrEmpty(fGuid))
                {
                    for (int g = 0; g < mappedGuids.Count; g++)
                    {
                        if (string.Equals(fGuid, mappedGuids[g], StringComparison.OrdinalIgnoreCase))
                        {
                            return legalItems[i];
                        }
                    }
                }
                if (string.Equals(f.name ?? "", wanted, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(GetEnglishFeatureName(f), wanted, StringComparison.OrdinalIgnoreCase))
                {
                    return legalItems[i];
                }
            }
            return null;
        }

        private static FeatureSelectionItem? MatchLevelPickTokens(
            SelectionStateFeature selection,
            List<FeatureSelectionItem> legalItems,
            List<string> tokens,
            bool skipStatTokens)
        {
            if (tokens == null || tokens.Count == 0 || legalItems == null || legalItems.Count == 0) return null;

            bool isStatSlot = IsStatSelectionSlot(legalItems);
            if (skipStatTokens && isStatSlot) return null;

            string selName = (selection != null && selection.Blueprint != null && selection.Blueprint.name != null)
                ? selection.Blueprint.name
                : "";
            bool isCommonSlot = selName.IndexOf("Common", StringComparison.OrdinalIgnoreCase) >= 0;

            FeatureSelectionItem? firstCommonFallback = null;
            for (int p = 0; p < tokens.Count; p++)
            {
                string tok = tokens[p];
                if (string.IsNullOrEmpty(tok)) continue;
                if (skipStatTokens && tok.StartsWith("Stat:", StringComparison.OrdinalIgnoreCase)) continue;

                FeatureSelectionItem? hit = MatchSingleLevelToken(legalItems, tok, isStatSlot);
                if (!hit.HasValue) continue;

                // In non-Common (Archetype) talent slots, prefer career-specific picks over Common/Proficiency picks
                // when both are planned at the same level, so the Archetype slot never steals the Common slot's pick.
                if (!isStatSlot && !isCommonSlot && IsLikelyCommonTalent(hit.Value.Feature))
                {
                    if (!firstCommonFallback.HasValue)
                    {
                        firstCommonFallback = hit.Value;
                    }
                    continue;
                }

                return hit.Value;
            }

            return firstCommonFallback;
        }

        private static int ComputeCharacterLevel(SelectionStateFeature selection)
        {
            if (selection == null) return 0;
            BlueprintCareerPath cp = selection.Path as BlueprintCareerPath;
            if (cp == null) return selection.PathRank;
            if (cp.Tier == CareerPathTier.One) return selection.PathRank;
            if (cp.Tier == CareerPathTier.Two) return 15 + selection.PathRank;
            if (cp.Tier == CareerPathTier.Three) return 35 + selection.PathRank;
            return selection.PathRank;
        }

        private static FeatureSelectionItem? MatchStatPriority(List<FeatureSelectionItem> legalItems, List<string> priorityStats, bool isAttribute)
        {
            for (int p = 0; p < priorityStats.Count; p++)
            {
                string wanted = priorityStats[p];
                if (string.IsNullOrEmpty(wanted)) continue;

                for (int i = 0; i < legalItems.Count; i++)
                {
                    BlueprintFeature f = legalItems[i].Feature;
                    if (isAttribute)
                    {
                        BlueprintAttributeAdvancement attr = f as BlueprintAttributeAdvancement;
                        if (attr != null && string.Equals(attr.Stat.ToString(), wanted, StringComparison.OrdinalIgnoreCase))
                        {
                            return legalItems[i];
                        }
                    }
                    else
                    {
                        BlueprintSkillAdvancement sk = f as BlueprintSkillAdvancement;
                        if (sk != null && string.Equals(sk.Stat.ToString(), wanted, StringComparison.OrdinalIgnoreCase))
                        {
                            return legalItems[i];
                        }
                    }
                }
            }
            return null;
        }

        private static FeatureSelectionItem? MatchFeaturePriority(List<FeatureSelectionItem> legalItems, List<string> priorities)
        {
            // Precompute identifiers for legal items once
            string[] guids = new string[legalItems.Count];
            string[] bpNames = new string[legalItems.Count];
            string[] normBpNames = new string[legalItems.Count];
            string[] enNames = new string[legalItems.Count];
            string[] curNames = new string[legalItems.Count];

            for (int i = 0; i < legalItems.Count; i++)
            {
                BlueprintFeature f = legalItems[i].Feature;
                guids[i] = f.AssetGuid ?? "";
                bpNames[i] = f.name ?? "";
                normBpNames[i] = NormalizeAlnum(bpNames[i]);
                enNames[i] = GetEnglishFeatureName(f);
                curNames[i] = f.Name ?? "";
            }

            // Pass 1: Exact match (including language-independent English name -> AssetGuid lookup!)
            for (int p = 0; p < priorities.Count; p++)
            {
                string target = priorities[p];
                if (string.IsNullOrEmpty(target)) continue;

                List<string> mappedGuids = null;
                if (_enNameToGuids != null)
                {
                    _enNameToGuids.TryGetValue(target, out mappedGuids);
                }

                for (int i = 0; i < legalItems.Count; i++)
                {
                    if (mappedGuids != null && !string.IsNullOrEmpty(guids[i]))
                    {
                        for (int g = 0; g < mappedGuids.Count; g++)
                        {
                            if (string.Equals(guids[i], mappedGuids[g], StringComparison.OrdinalIgnoreCase))
                            {
                                return legalItems[i];
                            }
                        }
                    }

                    if (string.Equals(guids[i], target, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(bpNames[i], target, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(enNames[i], target, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(curNames[i], target, StringComparison.OrdinalIgnoreCase))
                    {
                        return legalItems[i];
                    }
                }
            }

            // Pass 2: Partial English name & space/punctuation-insensitive Blueprint name match
            for (int p = 0; p < priorities.Count; p++)
            {
                string target = priorities[p];
                if (string.IsNullOrEmpty(target) || target.Length < 4) continue;
                string normTarget = NormalizeAlnum(target);

                for (int i = 0; i < legalItems.Count; i++)
                {
                    if (enNames[i].IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        bpNames[i].IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        (normTarget.Length >= 5 && normBpNames[i].IndexOf(normTarget, StringComparison.Ordinal) >= 0))
                    {
                        return legalItems[i];
                    }
                }
            }

            return null;
        }

        private static string NormalizeAlnum(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            StringBuilder sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
                {
                    sb.Append(c);
                }
                else if (c >= 'A' && c <= 'Z')
                {
                    sb.Append((char)(c + 32));
                }
            }
            return sb.ToString();
        }

        private static string GetEnglishFeatureName(BlueprintFeature feature)
        {
            if (feature == null) return "";

            // O(1) language-independent GUID -> English Display Name index (works across all client locales)
            string guid = feature.AssetGuid;
            if (!string.IsNullOrEmpty(guid) && _guidToEnName != null)
            {
                string mapped;
                if (_guidToEnName.TryGetValue(guid, out mapped) && !string.IsNullOrEmpty(mapped))
                {
                    return mapped;
                }
            }
            return feature.Name ?? feature.name ?? "";
        }

        private static int ScoreFallbackFeature(BlueprintFeature feature)
        {
            if (feature == null) return -1000;
            int score = 0;
            string n = feature.name ?? "";
            string en = GetEnglishFeatureName(feature);

            // Strongly avoid wasting common talent slots on unlisted random weapon proficiencies/experts
            // (e.g. Melta/Laser/Plasma/Solid Projectile Expert on a melee build)
            if (en.IndexOf("Weapon Expert", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("WeaponExpert", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                score -= 40;
            }
            if (en.IndexOf("Weapon Proficiency", StringComparison.OrdinalIgnoreCase) >= 0 ||
                en.IndexOf("Proficiency", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                score -= 30;
            }

            // Prefer signature origin/archetype/heroic features
            if (n.IndexOf("Miraculist", StringComparison.OrdinalIgnoreCase) >= 0) score += 40;
            if (n.IndexOf("Manipulus", StringComparison.OrdinalIgnoreCase) >= 0) score += 40;
            if (n.IndexOf("Navigator", StringComparison.OrdinalIgnoreCase) >= 0) score += 35;
            if (n.IndexOf("Psyker", StringComparison.OrdinalIgnoreCase) >= 0 ||
                en.IndexOf("Psyker Minoris", StringComparison.OrdinalIgnoreCase) >= 0 ||
                en.IndexOf("Psyker Majoris", StringComparison.OrdinalIgnoreCase) >= 0 ||
                en.IndexOf("Psyker Terminus", StringComparison.OrdinalIgnoreCase) >= 0 ||
                en.IndexOf("Psyker Extremis", StringComparison.OrdinalIgnoreCase) >= 0) score += 45;
            if (n.IndexOf("Executioner", StringComparison.OrdinalIgnoreCase) >= 0) score += 30;
            if (n.IndexOf("Veteran", StringComparison.OrdinalIgnoreCase) >= 0) score += 28;
            if (n.IndexOf("Strategist", StringComparison.OrdinalIgnoreCase) >= 0) score += 28;
            if (n.IndexOf("Zealot", StringComparison.OrdinalIgnoreCase) >= 0) score += 28;
            if (n.IndexOf("Master_", StringComparison.OrdinalIgnoreCase) >= 0) score += 25;
            if (en.IndexOf("Upgrade", StringComparison.OrdinalIgnoreCase) >= 0) score += 18;
            if (n.IndexOf("Talent", StringComparison.OrdinalIgnoreCase) >= 0) score += 8;
            if (n.IndexOf("Skill", StringComparison.OrdinalIgnoreCase) >= 0) score -= 12;

            return score;
        }
    }
}
