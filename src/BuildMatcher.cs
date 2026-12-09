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
        public static string LastLoadMessage { get; private set; }
        private static string _buildsJsonPath;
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
            ReloadDatabase();
        }

        public static string GetBuildsJsonPath()
        {
            return _buildsJsonPath ?? "";
        }

        public static void ReloadDatabase()
        {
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
                        LastLoadMessage = string.Format(
                            "Loaded builds.json ({0} PC, {1} Companions, {2} Archetype Fallbacks)",
                            db.PcBuilds.Count,
                            db.CompanionBuilds.Count,
                            db.UniversalArchetypeFallbacks.Count);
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

        private static void NormalizeDatabase(BuildsDatabase db)
        {
            if (db.PcBuilds == null) db.PcBuilds = new List<BuildProfile>();
            if (db.CompanionBuilds == null)
                db.CompanionBuilds = new Dictionary<string, BuildProfile>(StringComparer.OrdinalIgnoreCase);
            else
                db.CompanionBuilds = new Dictionary<string, BuildProfile>(db.CompanionBuilds, StringComparer.OrdinalIgnoreCase);

            if (db.UniversalArchetypeFallbacks == null)
                db.UniversalArchetypeFallbacks = new Dictionary<string, BuildProfile>(StringComparer.OrdinalIgnoreCase);
            else
                db.UniversalArchetypeFallbacks = new Dictionary<string, BuildProfile>(db.UniversalArchetypeFallbacks, StringComparer.OrdinalIgnoreCase);

            if (db.GlobalMetaFallbackFeatures == null) db.GlobalMetaFallbackFeatures = new List<string>();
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
                PriorityFeatures = new List<string> { "Wildfire", "Confident Approach", "Where It Hurts", "Peak Condition", "Degrade Defense", "Psy Rating" }
            };
            db.PcBuilds.Add(generic);
            return db;
        }

        public static BuildProfile GetSelectedPcBuild()
        {
            if (Database == null || Database.PcBuilds == null || Database.PcBuilds.Count == 0)
            {
                return null;
            }
            string selectedId = Main.Settings != null ? Main.Settings.SelectedPcBuildId : null;
            if (!string.IsNullOrEmpty(selectedId))
            {
                for (int i = 0; i < Database.PcBuilds.Count; i++)
                {
                    if (string.Equals(Database.PcBuilds[i].Id, selectedId, StringComparison.OrdinalIgnoreCase))
                    {
                        return Database.PcBuilds[i];
                    }
                }
            }
            return Database.PcBuilds[0];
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

            string bpName = unit.Blueprint != null ? unit.Blueprint.name : null;
            string origBpName = unit.OriginalBlueprint != null ? unit.OriginalBlueprint.name : null;
            string bpGuid = unit.Blueprint != null ? unit.Blueprint.AssetGuid : null;
            string origGuid = unit.OriginalBlueprint != null ? unit.OriginalBlueprint.AssetGuid : null;

            // 1. Direct companion name match
            BuildProfile matched;
            if (!string.IsNullOrEmpty(origBpName) && Database.CompanionBuilds.TryGetValue(origBpName, out matched))
                return matched;
            if (!string.IsNullOrEmpty(bpName) && Database.CompanionBuilds.TryGetValue(bpName, out matched))
                return matched;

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
                        return p;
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
                        return kv.Value;
                    }
                }
            }

            // 4. Universal Tier-1 archetype fallback (handles mercenaries & modded companions)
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
            string[] enNames = new string[legalItems.Count];
            string[] curNames = new string[legalItems.Count];

            for (int i = 0; i < legalItems.Count; i++)
            {
                BlueprintFeature f = legalItems[i].Feature;
                guids[i] = f.AssetGuid ?? "";
                bpNames[i] = f.name ?? "";
                enNames[i] = GetEnglishFeatureName(f);
                curNames[i] = f.Name ?? "";
            }

            for (int p = 0; p < priorities.Count; p++)
            {
                string target = priorities[p];
                if (string.IsNullOrEmpty(target)) continue;

                for (int i = 0; i < legalItems.Count; i++)
                {
                    if (string.Equals(guids[i], target, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(bpNames[i], target, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(enNames[i], target, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(curNames[i], target, StringComparison.OrdinalIgnoreCase))
                    {
                        return legalItems[i];
                    }
                }
            }

            // Secondary partial match (for entries like "Psy Rating" matching "Psy Rating 1" or "Carnival of Misery")
            for (int p = 0; p < priorities.Count; p++)
            {
                string target = priorities[p];
                if (string.IsNullOrEmpty(target) || target.Length < 4) continue;

                for (int i = 0; i < legalItems.Count; i++)
                {
                    if (enNames[i].IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        bpNames[i].IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return legalItems[i];
                    }
                }
            }

            return null;
        }

        private static string GetEnglishFeatureName(BlueprintFeature feature)
        {
            if (feature == null) return "";
            try
            {
                if (feature.LocalizedName != null && !string.IsNullOrEmpty(feature.LocalizedName.Key))
                {
                    LocalizationManager lm = LocalizationManager.Instance;
                    if (lm != null && lm.BackupPack != null)
                    {
                        string text;
                        if (lm.BackupPack.TryGetText(feature.LocalizedName.Key, out text, false) && !string.IsNullOrEmpty(text))
                        {
                            return text;
                        }
                    }
                }
            }
            catch
            {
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
            if (n.IndexOf("Psyker", StringComparison.OrdinalIgnoreCase) >= 0 || en.IndexOf("Psy Rating", StringComparison.OrdinalIgnoreCase) >= 0) score += 35;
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
