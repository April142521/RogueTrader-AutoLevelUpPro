using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Items.Armors;
using Kingmaker.Blueprints.Items.Components;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.Blueprints.Items.Shields;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.EntitySystem.Stats.Base;
using Kingmaker.Enums;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Progression.Paths;
using Newtonsoft.Json;

namespace AutoLevelUpPro
{
    public class GearProfile
    {
        public string ArmorPreference = "Heavy"; // Heavy, LightDodge, Psyker
        public string PrimaryWeaponStyle = "TwoHandedMelee";
        public string SecondaryWeaponStyle = "TwoHandedMelee";
        public int RolePriority = 85;
        public List<string> StatKeywords = new List<string>();
        public List<string> BisItems = new List<string>();
    }

    public class GearProfilesDatabase
    {
        public string Version = "2.0.0";
        public List<string> ForbiddenItemSubstrings = new List<string>();
        public Dictionary<string, GearProfile> Profiles = new Dictionary<string, GearProfile>(StringComparer.OrdinalIgnoreCase);
    }

    public static class AutoEquipEngine
    {
        private const int MaxLogEntries = 60;
        private static readonly List<string> _recentLogs = new List<string>();
        private static GearProfilesDatabase _gearDb;
        private static string _gearJsonPath;
        private static string _itemTagsJsonPath;
        private static Dictionary<string, string> _itemDescTags =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static List<SlotSnapshot> _lastUndoSnapshot;

        public static string LastLoadStatus { get; private set; }

        public static List<string> RecentLogs
        {
            get { return _recentLogs; }
        }

        public static bool CanUndo
        {
            get { return _lastUndoSnapshot != null && _lastUndoSnapshot.Count > 0; }
        }

        private class SlotSnapshot
        {
            public BaseUnitEntity Unit;
            public ItemSlot Slot;
            public ItemEntity OriginalItem;
        }

        private class EquipCandidate
        {
            public BaseUnitEntity Unit;
            public GearProfile Profile;
            public ItemSlot Slot;
            public string SlotLabel;
            public ItemEntity Item;
            public float Score;
            public bool IsCurrentItem;
        }

        private class WeaponCandidate
        {
            public BaseUnitEntity Unit;
            public GearProfile Profile;
            public HandsEquipmentSet HandSet;
            public int SetIndex;
            public ItemEntity Item;
            public float Score;
            public bool IsCurrentItem;
        }

        private class UnitCapabilities
        {
            public bool IsSoldier;
            public bool IsWarrior;
            public bool IsOfficer;
            public bool IsOperative;
            public bool IsBladeDancer;
            public bool IsZealot;
            public bool IsVanguard;
            public bool IsAssassin;
            public bool IsArchMilitant;
            public bool IsBountyHunter;
            public bool IsStrategist;
            public bool IsTactician;
            public bool IsExecutioner;
            public bool IsOverseer;
            public bool IsPsyker;
            public bool IsPyromancer;
            public bool IsNavigator;
            public bool IsDeathCult;
            public bool IsArbitrator;
            public bool IsTechPriest;
            public bool IsMinistorumPriest;
            public bool IsCommissar;
            public bool IsNoble;
            public bool IsNavyOfficer;
            public bool IsCrimeLord;
            public bool IsAstraMilitarum;
            public bool CanUseMedikit;
            public bool HasHighMedicae;

            public bool PrimaryIsMelee;
            public bool PrimaryIsRanged;
            public bool HasAnyMelee;
            public bool HasAnyRanged;

            public bool UsesShotgun;
            public bool UsesBolter;
            public bool UsesPlasma;
            public bool UsesFlamer;
            public bool UsesMelta;
            public bool UsesLas;
            public bool UsesSniper;
            public bool UsesPistol;
            public bool UsesHeavyWeap;
            public bool UsesShield;
            public bool UsesDual;
            public bool UsesDualMelee;
            public bool UsesDualPistol;
            public bool Uses2H;
            public bool UsesBurst;
            public bool UsesForce;
            public bool UsesArc;
            public bool UsesArea;
            public bool UsesGrenadeLauncher;
            public bool HasPowerArmourProf;

            public HashSet<string> LearnedFactGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public int PermStrBonus;
            public int PermTouBonus;
            public int PermAgiBonus;
            public int PermIntBonus;
            public int PermPerBonus;
            public int PermWpBonus;
            public int PermFelBonus;
        }

        private static bool UnitHasAnyActiveNonItemFact(BaseUnitEntity u)
        {
            if (u == null || u.Facts == null) return false;
            foreach (EntityFact fact in u.Facts.List)
            {
                if (fact == null || fact.Blueprint == null) continue;
                try
                {
                    if (fact.SourceItem == null && fact.IsActive) return true;
                }
                catch
                {
                }
            }
            return false;
        }

        private static bool IsRealLearnedUnitFact(EntityFact fact, bool requireActive)
        {
            if (fact == null || fact.Blueprint == null) return false;
            try
            {
                if (fact.SourceItem != null) return false;
                if (requireActive && !fact.IsActive) return false;
            }
            catch
            {
            }
            return true;
        }

        private static int GetPermanentAttrBonus(BaseUnitEntity u, StatType stat)
        {
            if (u == null || u.Stats == null) return 0;
            try
            {
                ModifiableValueAttributeStat attr = u.Stats.GetStatOptional<ModifiableValueAttributeStat>(stat);
                if (attr != null)
                {
                    int b = attr.PermanentBonus;
                    if (b <= 0) b = attr.BaseValue / 10;
                    return b > 0 ? Math.Min(b, 15) : 0;
                }
            }
            catch
            {
            }
            return 0;
        }

        public static void Initialize(string modPath)
        {
            _gearJsonPath = Path.Combine(modPath, "Builds", "gear_profiles.json");
            _itemTagsJsonPath = Path.Combine(modPath, "Builds", "item_tags.json");
            ReloadGearDatabase();
        }

        public static string GetGearJsonPath()
        {
            return _gearJsonPath ?? "";
        }

        public static void ClearLogs()
        {
            _recentLogs.Clear();
        }

        private static void AddLog(string msg)
        {
            string stamped = string.Format("[{0:HH:mm:ss}] {1}", DateTime.Now, msg);
            _recentLogs.Insert(0, stamped);
            while (_recentLogs.Count > MaxLogEntries)
            {
                _recentLogs.RemoveAt(_recentLogs.Count - 1);
            }
            if (Main.ModEntry != null)
            {
                Main.ModEntry.Logger.Log("[AutoEquip] " + msg);
            }
        }

        public static void ReloadGearDatabase()
        {
            LoadItemSemanticTags();
            try
            {
                if (!string.IsNullOrEmpty(_gearJsonPath) && File.Exists(_gearJsonPath))
                {
                    string json = File.ReadAllText(_gearJsonPath, Encoding.UTF8);
                    GearProfilesDatabase db = JsonConvert.DeserializeObject<GearProfilesDatabase>(json);
                    if (db != null)
                    {
                        if (db.ForbiddenItemSubstrings == null) db.ForbiddenItemSubstrings = new List<string>();
                        if (db.Profiles == null)
                            db.Profiles = new Dictionary<string, GearProfile>(StringComparer.OrdinalIgnoreCase);
                        else
                            db.Profiles = new Dictionary<string, GearProfile>(db.Profiles, StringComparer.OrdinalIgnoreCase);
                        _gearDb = db;
                        LastLoadStatus = string.Format("gear_profiles.json ready ({0} profiles, {1} tagged items)", db.Profiles.Count, _itemDescTags.Count);
                        return;
                    }
                }
                _gearDb = new GearProfilesDatabase();
                LastLoadStatus = "gear_profiles.json not found (using fallback scoring).";
            }
            catch (Exception ex)
            {
                _gearDb = new GearProfilesDatabase();
                LastLoadStatus = "Error loading gear_profiles.json: " + ex.Message;
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Error(LastLoadStatus);
                }
            }
        }

        private static void LoadItemSemanticTags()
        {
            Dictionary<string, string> loaded = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!string.IsNullOrEmpty(_itemTagsJsonPath) && File.Exists(_itemTagsJsonPath))
                {
                    string json = File.ReadAllText(_itemTagsJsonPath, Encoding.UTF8);
                    Dictionary<string, string> parsed = JsonConvert.DeserializeObject<Dictionary<string, string>>(json);
                    if (parsed != null)
                    {
                        foreach (KeyValuePair<string, string> kv in parsed)
                        {
                            if (!string.IsNullOrEmpty(kv.Key) && !string.IsNullOrEmpty(kv.Value))
                            {
                                loaded[kv.Key] = kv.Value;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Warning("Failed to load item_tags.json: " + ex.Message);
                }
            }
            _itemDescTags = loaded;
        }

        public static GearProfile ResolveGearProfile(BaseUnitEntity unit)
        {
            if (unit == null || _gearDb == null || _gearDb.Profiles == null)
            {
                return new GearProfile();
            }

            if (unit.IsPet)
            {
                return new GearProfile();
            }

            GearProfile matched;
            if (unit.IsMainCharacter)
            {
                BuildProfile pcBuild = BuildMatcher.GetSelectedPcBuild();
                if (pcBuild != null && !string.IsNullOrEmpty(pcBuild.Id) &&
                    _gearDb.Profiles.TryGetValue(pcBuild.Id, out matched))
                {
                    return matched;
                }
                // Custom PC build or imported rt-planner PC code -> synthesize dynamically from live careers & proficiencies!
                return SynthesizeDynamicGearProfile(unit, null);
            }

            GearProfile baseProfile = null;
            string origBpName = unit.OriginalBlueprint != null ? unit.OriginalBlueprint.name : null;
            string bpName = unit.Blueprint != null ? unit.Blueprint.name : null;

            // 0. Check if active built-in companion build (e.g. dual-preset Tier-2 selection) has its own dedicated gear profile
            BuildProfile resolvedBuild = BuildMatcher.ResolveProfileForUnit(unit);
            if (resolvedBuild != null && !BuildMatcher.IsImportedBuild(resolvedBuild) &&
                !string.IsNullOrEmpty(resolvedBuild.Id) &&
                _gearDb.Profiles.TryGetValue(resolvedBuild.Id, out matched))
            {
                baseProfile = matched;
            }
            else if (!string.IsNullOrEmpty(origBpName) && _gearDb.Profiles.TryGetValue(origBpName, out matched))
                baseProfile = matched;
            else if (!string.IsNullOrEmpty(bpName) && _gearDb.Profiles.TryGetValue(bpName, out matched))
                baseProfile = matched;
            else
            {
                string checkName = (origBpName ?? bpName ?? "").ToLowerInvariant();
                if (!string.IsNullOrEmpty(checkName))
                {
                    foreach (KeyValuePair<string, GearProfile> kv in _gearDb.Profiles)
                    {
                        string keyRoot = kv.Key.Replace("Companion", "").Replace("_", "").ToLowerInvariant();
                        if (keyRoot.Length >= 3 && checkName.Contains(keyRoot))
                        {
                            baseProfile = kv.Value;
                            break;
                        }
                    }
                }
            }

            // If this companion has an imported rt-planner override OR player customized them into a different Tier-2 career,
            // dynamically adapt their armor & weapon styles from live facts while preserving their unique/origin BiS items!
            if (baseProfile == null || BuildMatcher.HasCompanionOverride(unit) || HasCustomizedDivergentCareer(unit, baseProfile))
            {
                return SynthesizeDynamicGearProfile(unit, baseProfile);
            }

            return baseProfile;
        }

        private static bool BuildRequestsPowerArmour(BaseUnitEntity unit)
        {
            if (unit == null) return false;
            try
            {
                BuildProfile resolved = BuildMatcher.ResolveProfileForUnit(unit);
                if (resolved == null || resolved.PriorityFeatures == null) return false;
                for (int i = 0; i < resolved.PriorityFeatures.Count; i++)
                {
                    string f = resolved.PriorityFeatures[i];
                    if (string.IsNullOrEmpty(f)) continue;
                    if (string.Equals(f, "Power Armour Proficiency", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(f, "PowerArmourProficiency", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(f, "5069a24051354e50a663da0125e19b02", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static bool HasCustomizedDivergentCareer(BaseUnitEntity unit, GearProfile baseProfile)
        {
            if (unit == null || unit.Progression == null || baseProfile == null) return false;
            string t2 = GetUnitCareerNameByTier(unit, CareerPathTier.Two);
            if (string.IsNullOrEmpty(t2)) return false;

            string style = baseProfile.PrimaryWeaponStyle ?? "";
            // Detect major role shifts (e.g. Heavy Vanguard turned into Assassin/Executioner, or Sniper turned into Vanguard/Executioner)
            if (t2.IndexOf("Assassin", StringComparison.OrdinalIgnoreCase) >= 0 &&
                string.Equals(baseProfile.ArmorPreference, "Heavy", StringComparison.OrdinalIgnoreCase))
                return true;
            if (t2.IndexOf("Executioner", StringComparison.OrdinalIgnoreCase) >= 0 &&
                string.Equals(style, "TwoHandedMelee", StringComparison.OrdinalIgnoreCase))
                return true;
            if (t2.IndexOf("Vanguard", StringComparison.OrdinalIgnoreCase) >= 0 &&
                !string.Equals(baseProfile.ArmorPreference, "Heavy", StringComparison.OrdinalIgnoreCase))
                return true;
            // Detect companion respec into explicit Shield Tank, Power Armour (only when active build requests it), or Grenade Launcher
            if (unit.Facts != null)
            {
                bool requireActive = UnitHasAnyActiveNonItemFact(unit);
                bool isHeavyPref = string.Equals(baseProfile.ArmorPreference, "Heavy", StringComparison.OrdinalIgnoreCase);
                bool allowPowerArmourDiv = !isHeavyPref && BuildRequestsPowerArmour(unit);
                bool hasGlStyle = string.Equals(baseProfile.PrimaryWeaponStyle, "GrenadeLauncher", StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(baseProfile.SecondaryWeaponStyle, "GrenadeLauncher", StringComparison.OrdinalIgnoreCase);
                foreach (EntityFact fact in unit.Facts.List)
                {
                    if (!IsRealLearnedUnitFact(fact, requireActive)) continue;
                    string fg = fact.Blueprint.AssetGuid ?? "";
                    string fn = fact.Blueprint.name ?? "";
                    if (string.Equals(style, "TwoHandedMelee", StringComparison.OrdinalIgnoreCase) &&
                        (string.Equals(fg, "b5c3a94695684d0c8575150db4c57b93", StringComparison.OrdinalIgnoreCase) ||
                         fn.IndexOf("ShieldMastery", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        return true;
                    }
                    if (allowPowerArmourDiv &&
                        (string.Equals(fg, "5069a24051354e50a663da0125e19b02", StringComparison.OrdinalIgnoreCase) ||
                         fn.IndexOf("PowerArmour", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         fn.IndexOf("PowerArmor", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        return true;
                    }
                    if (!hasGlStyle &&
                        (fn.IndexOf("GrenadeLauncher", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         string.Equals(fg, "afc147cb5af34827847814dda729197d", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(fg, "a64dbeceb50c4b109892c8f378a0aed4", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(fg, "08ab3dd29e7e4637882c85ef25734a3b", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(fg, "4f05489fa76f4838a93f2bd634dcd20d", StringComparison.OrdinalIgnoreCase)))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static string GetUnitCareerNameByTier(BaseUnitEntity unit, CareerPathTier tier)
        {
            if (unit == null || unit.Progression == null) return "";
            foreach (ValueTuple<BlueprintCareerPath, int> entry in unit.Progression.AllCareerPaths)
            {
                BlueprintCareerPath path = entry.Item1;
                if (path != null && path.Tier == tier)
                {
                    return path.name ?? "";
                }
            }
            return "";
        }

        private static GearProfile SynthesizeDynamicGearProfile(BaseUnitEntity unit, GearProfile originBase)
        {
            GearProfile dyn = new GearProfile();
            dyn.RolePriority = unit.IsMainCharacter ? 98 : (originBase != null ? originBase.RolePriority : 86);

            string t1 = GetUnitCareerNameByTier(unit, CareerPathTier.One);
            string t2 = GetUnitCareerNameByTier(unit, CareerPathTier.Two);

            bool isPsyker = false;
            bool isNavigator = false;
            bool isAstartes = false;
            bool isPasqalTechPriest = false;
            bool isManipulus = false;
            bool isZealot = (t1.IndexOf("Zealot", StringComparison.OrdinalIgnoreCase) >= 0);
            bool hasPowerArmour = false;
            bool hasHeavyArmour = false;
            bool hasHeavyWeapon = false;
            bool hasBolter = false;
            bool hasPlasma = false;
            bool hasFlamer = false;
            bool hasMelta = false;
            bool hasDualWeapon = false;
            bool hasShotgun = false;
            bool hasShieldMastery = false;
            bool hasGrenadeLauncher = false;
            bool wantsDualPistolName = false;

            string origUnitBp = unit.OriginalBlueprint != null ? (unit.OriginalBlueprint.name ?? "") : "";
            string curUnitBp = unit.Blueprint != null ? (unit.Blueprint.name ?? "") : "";
            if (origUnitBp.IndexOf("Pascal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                curUnitBp.IndexOf("Pascal", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                isPasqalTechPriest = true;
            }
            if (origUnitBp.IndexOf("Eogann", StringComparison.OrdinalIgnoreCase) >= 0 ||
                curUnitBp.IndexOf("Eogann", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                isManipulus = true;
            }

            try
            {
                BuildProfile resolvedBuild = BuildMatcher.ResolveProfileForUnit(unit);
                string buildTitle = resolvedBuild != null ? (resolvedBuild.NameEn ?? "") : "";
                if (buildTitle.IndexOf("dual gunslinger", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    buildTitle.IndexOf("dual pistol", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    wantsDualPistolName = true;
                }
            }
            catch
            {
            }

            try
            {
                if (unit.Facts != null)
                {
                    bool requireActive = UnitHasAnyActiveNonItemFact(unit);
                    foreach (EntityFact fact in unit.Facts.List)
                    {
                        if (!IsRealLearnedUnitFact(fact, requireActive)) continue;
                        string fn = fact.Blueprint.name ?? "";
                        string fg = fact.Blueprint.AssetGuid ?? "";
                        // Exclude DLC4 Miraculist talents & skill advancement PsykerLoreWarpAdvancement from Psyker detection (Rule 13!)
                        bool isMiraculistFact = fn.IndexOf("Miraculist", StringComparison.OrdinalIgnoreCase) >= 0;
                        bool isLoreWarpSkill = fn.IndexOf("LoreWarp", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (isMiraculistFact) isZealot = true;
                        bool isPsyRating1to4 =
                            string.Equals(fg, "3d0bf78f300a4c618d0f8f2f8f38d429", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fg, "222a60a6bf4c442289378b037c186fde", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fg, "92e05f1a6eb34c44b39353f67bf56601", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fg, "d6a82ff97f524294b8323ce50c100a48", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fn, "PsyRating1", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fn, "PsyRating2", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fn, "PsyRating3", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fn, "PsyRating4", StringComparison.OrdinalIgnoreCase);
                        if ((!isMiraculistFact && !isLoreWarpSkill &&
                            (fn.IndexOf("Psyker", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             fn.IndexOf("Pyromancy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             fn.IndexOf("Sanctic", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             fn.IndexOf("Telepathy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             fn.IndexOf("Biomancy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             fn.IndexOf("Divination", StringComparison.OrdinalIgnoreCase) >= 0)) ||
                            isPsyRating1to4)
                            isPsyker = true;
                        if (fn.IndexOf("Navigator", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("LidlessStare", StringComparison.OrdinalIgnoreCase) >= 0)
                            isNavigator = true;
                        if (fn.IndexOf("Astartes", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("SpaceMarine", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            string.Equals(fg, "affa5fdded7e404b910b990f5d344a8c", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fg, "a69ab12837ae4bfea6bb56f834892d7f", StringComparison.OrdinalIgnoreCase))
                            isAstartes = true;
                        if (string.Equals(fg, "0dec70fc6ade41bdb0d52d0dcb571664", StringComparison.OrdinalIgnoreCase) ||
                            fn.IndexOf("PascalMechadendrite", StringComparison.OrdinalIgnoreCase) >= 0)
                            isPasqalTechPriest = true;
                        if (string.Equals(fg, "b901e045ca514d53bae43f4a9ecdf0b4", StringComparison.OrdinalIgnoreCase) ||
                            fn.IndexOf("ManipulusOccupation", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("Manipulus_Talent", StringComparison.OrdinalIgnoreCase) >= 0)
                            isManipulus = true;
                        if (string.Equals(fg, "5069a24051354e50a663da0125e19b02", StringComparison.OrdinalIgnoreCase) ||
                            fn.IndexOf("PowerArmour", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("PowerArmor", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            hasPowerArmour = true;
                            hasHeavyArmour = true;
                        }
                        if (fn.IndexOf("HeavyArmour", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("HeavyArmor", StringComparison.OrdinalIgnoreCase) >= 0)
                            hasHeavyArmour = true;
                        if (fn.IndexOf("HeavyWeapon", StringComparison.OrdinalIgnoreCase) >= 0)
                            hasHeavyWeapon = true;
                        if (fn.IndexOf("BolterWeapon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("BolterProficiency", StringComparison.OrdinalIgnoreCase) >= 0)
                            hasBolter = true;
                        if (fn.IndexOf("PlasmaWeapon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("PlasmaProficiency", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            string.Equals(fg, "dddb6710ce25490e98608a2c07fbfc51", StringComparison.OrdinalIgnoreCase))
                            hasPlasma = true;
                        if (fn.IndexOf("FlameWeapon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("FlameProficiency", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("Flamer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            string.Equals(fg, "fc6d24dc538f45dc97f10f8b6486c043", StringComparison.OrdinalIgnoreCase))
                            hasFlamer = true;
                        if (fn.IndexOf("MeltaWeapon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("MeltaProficiency", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            string.Equals(fg, "2818d76d82b341adb2b792ed52f4c203", StringComparison.OrdinalIgnoreCase))
                            hasMelta = true;
                        if (fn.IndexOf("DualWeapon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("TwoWeaponFighting", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            string.Equals(fg, "1b26e486d9974b9ca26d055413fb3e01", StringComparison.OrdinalIgnoreCase))
                            hasDualWeapon = true;
                        if (fn.IndexOf("Arbitrator", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("Shotgun", StringComparison.OrdinalIgnoreCase) >= 0)
                            hasShotgun = true;
                        if (string.Equals(fg, "b5c3a94695684d0c8575150db4c57b93", StringComparison.OrdinalIgnoreCase) ||
                            fn.IndexOf("ShieldMastery", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("EnduringShield", StringComparison.OrdinalIgnoreCase) >= 0)
                            hasShieldMastery = true;
                        if (fn.IndexOf("GrenadeLauncher", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            string.Equals(fg, "afc147cb5af34827847814dda729197d", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fg, "a64dbeceb50c4b109892c8f378a0aed4", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fg, "08ab3dd29e7e4637882c85ef25734a3b", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fg, "4f05489fa76f4838a93f2bd634dcd20d", StringComparison.OrdinalIgnoreCase))
                            hasGrenadeLauncher = true;
                    }
                }
            }
            catch
            {
            }

            // 1. Determine ArmorPreference dynamically
            if (isNavigator)
            {
                dyn.ArmorPreference = "LightDodge";
            }
            else if (hasPowerArmour || isAstartes || isPasqalTechPriest || isManipulus || isZealot || hasHeavyArmour ||
                     t2.IndexOf("Vanguard", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                dyn.ArmorPreference = "Heavy";
            }
            else if (isPsyker)
            {
                dyn.ArmorPreference = "Psyker";
            }
            else if (t1.IndexOf("Reaper", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     t2.IndexOf("Assassin", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     t2.IndexOf("Strategist", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     t2.IndexOf("Executioner", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                dyn.ArmorPreference = "LightDodge";
            }
            else
            {
                dyn.ArmorPreference = (originBase != null && !string.IsNullOrEmpty(originBase.ArmorPreference))
                    ? originBase.ArmorPreference
                    : (t1.IndexOf("Fighter", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       t1.IndexOf("Zealot", StringComparison.OrdinalIgnoreCase) >= 0 ? "Heavy" : "LightDodge");
            }

            // 2. Determine Primary & Secondary Weapon Styles dynamically from live careers & proficiencies
            if (isNavigator)
            {
                dyn.PrimaryWeaponStyle = "NavigatorStaff";
                dyn.SecondaryWeaponStyle = "NavigatorStaff";
            }
            else if (isAstartes)
            {
                dyn.PrimaryWeaponStyle = "AstartesBolterAndMelee";
                dyn.SecondaryWeaponStyle = "HeavyBolter";
            }
            else if (isPasqalTechPriest)
            {
                dyn.PrimaryWeaponStyle = "OmnissianAxeAndPlasma";
                dyn.SecondaryWeaponStyle = "OmnissianAxeAndArc";
            }
            else if (isManipulus)
            {
                if (t2.IndexOf("Strategist", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    dyn.PrimaryWeaponStyle = "MeltaAndOmnissianAxe";
                    dyn.SecondaryWeaponStyle = "None";
                }
                else
                {
                    dyn.PrimaryWeaponStyle = "ArcAndOmnissianAxe";
                    dyn.SecondaryWeaponStyle = "None";
                }
            }
            else if (isZealot)
            {
                dyn.PrimaryWeaponStyle = "BluntHammer";
                dyn.SecondaryWeaponStyle = "TwoHandedHammer";
            }
            else if (isPsyker &&
                     (t1.IndexOf("Fighter", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      t1.IndexOf("Reaper", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                dyn.PrimaryWeaponStyle = hasDualWeapon ? "DualMelee" : "ForceSword";
                dyn.SecondaryWeaponStyle = "PsykerStaff";
            }
            else if (isPsyker &&
                     (t1.IndexOf("Leader", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      t1.IndexOf("Adept", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      t1.IndexOf("Soldier", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                dyn.PrimaryWeaponStyle = "PsykerStaff";
                dyn.SecondaryWeaponStyle = "PsykerStaff";
            }
            else if (hasShotgun)
            {
                dyn.PrimaryWeaponStyle = "ShotgunAndShield";
                dyn.SecondaryWeaponStyle = hasGrenadeLauncher ? "GrenadeLauncher" : "ShotgunOrShield";
            }
            else if (wantsDualPistolName || (t1.IndexOf("Leader", StringComparison.OrdinalIgnoreCase) >= 0 && hasDualWeapon))
            {
                dyn.PrimaryWeaponStyle = "DualPistol";
                dyn.SecondaryWeaponStyle = hasGrenadeLauncher ? "GrenadeLauncher" : "DualPistol";
            }
            else if (t2.IndexOf("Executioner", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     t1.IndexOf("Reaper", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                dyn.PrimaryWeaponStyle = "DualMelee";
                dyn.SecondaryWeaponStyle = "TwoHandedMelee";
            }
            else if (t2.IndexOf("Vanguard", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (hasShieldMastery)
                {
                    dyn.PrimaryWeaponStyle = "SwordAndShield";
                    dyn.SecondaryWeaponStyle = "SwordAndShield";
                }
                else
                {
                    dyn.PrimaryWeaponStyle = "TwoHandedMelee";
                    dyn.SecondaryWeaponStyle = "SwordAndShield";
                }
            }
            else if (hasShieldMastery && t1.IndexOf("Fighter", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                dyn.PrimaryWeaponStyle = "SwordAndShield";
                dyn.SecondaryWeaponStyle = "SwordAndShield";
            }
            else if (t1.IndexOf("Fighter", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                bool prefersDual = hasDualWeapon ||
                    t2.IndexOf("Veteran", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    t2.IndexOf("Assassin", StringComparison.OrdinalIgnoreCase) >= 0;
                dyn.PrimaryWeaponStyle = prefersDual ? "DualMelee" : "TwoHandedMelee";
                dyn.SecondaryWeaponStyle = prefersDual ? "TwoHandedMelee" : "SwordAndShield";
            }
            else if (hasGrenadeLauncher && t1.IndexOf("Soldier", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                dyn.PrimaryWeaponStyle = "GrenadeLauncher";
                dyn.SecondaryWeaponStyle = hasHeavyWeapon ? "HeavyBolter" : "Bolter";
            }
            else if (hasPlasma)
            {
                dyn.PrimaryWeaponStyle = "Plasma";
                dyn.SecondaryWeaponStyle = "ArcOrPlasma";
            }
            else if (hasHeavyWeapon || (hasBolter && t1.IndexOf("Soldier", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                dyn.PrimaryWeaponStyle = "HeavyBolter";
                dyn.SecondaryWeaponStyle = (hasFlamer || hasMelta) ? "FlamerOrMelta" : "Bolter";
            }
            else if (hasFlamer || hasMelta)
            {
                dyn.PrimaryWeaponStyle = "FlamerOrMelta";
                dyn.SecondaryWeaponStyle = "TwoHandedMelee";
            }
            else if (t2.IndexOf("Assassin", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     t1.IndexOf("Adept", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                dyn.PrimaryWeaponStyle = "Sniper";
                dyn.SecondaryWeaponStyle = hasDualWeapon ? "DualMelee" : "Sniper";
            }
            else if (t2.IndexOf("Veteran", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     t1.IndexOf("Soldier", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                dyn.PrimaryWeaponStyle = hasDualWeapon ? "SwordAndPistol" : "Bolter";
                dyn.SecondaryWeaponStyle = "HeavyBolter";
            }
            else if (t1.IndexOf("Leader", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                dyn.PrimaryWeaponStyle = "PistolOrSniper";
                dyn.SecondaryWeaponStyle = hasGrenadeLauncher ? "GrenadeLauncher" : "DualPistol";
            }
            else if (originBase != null)
            {
                dyn.PrimaryWeaponStyle = originBase.PrimaryWeaponStyle;
                dyn.SecondaryWeaponStyle = originBase.SecondaryWeaponStyle;
            }

            // 3. Assemble dynamic StatKeywords & BiS items (preserving originBase signature items first!)
            if (originBase != null)
            {
                if (originBase.StatKeywords != null) AddUniqueRange(dyn.StatKeywords, originBase.StatKeywords);
                if (originBase.BisItems != null) AddUniqueRange(dyn.BisItems, originBase.BisItems);
            }

            if (hasPowerArmour && !isAstartes)
            {
                AddUniqueRange(dyn.StatKeywords, new string[] { "PowerArmour", "PowerArmor", "Armour" });
                PrependUniqueRange(dyn.BisItems, new string[] { "PurityOfHumanity_PowerArmor_Item", "DragonScalePowerArmour_Item", "FamilialPowerArmor_Item", "Coil_Reactive_PowerArmor_Item" });
            }
            if (hasGrenadeLauncher)
            {
                AddUniqueRange(dyn.StatKeywords, new string[] { "GrenadeLauncher", "Demolition" });
                PrependUniqueRange(dyn.BisItems, new string[] { "GrenadeLauncher_Unique_V2_Item", "GrenadeLauncher_Unique_V1_Item", "GrenadeLauncher_Ch4_Item", "GrenadeLauncher_Ch1_Item" });
            }
            if (isPsyker && !isZealot)
            {
                AddUniqueRange(dyn.StatKeywords, new string[] { "Psyker", "Warp", "Sanctic", "Pyro", "Telepath", "Willpower", "Spirit", "Ghost" });
                if (hasPowerArmour)
                    AddUniqueRange(dyn.BisItems, new string[] { "SanctifiedStaff_Item", "PyromancersStaff_Item", "TelepathsStaff_Item", "GhostHelm_Item", "StarmistScarf_Item", "WarpConductorGloves_Item", "BattlePsykerBoots_Item", "PsykerBoots_Item", "SpiritDrape_Item", "WarpSurgeBrooch_Item" });
                else
                    AddUniqueRange(dyn.BisItems, new string[] { "SanctifiedStaff_Item", "PyromancersStaff_Item", "TelepathsStaff_Item", "PsykerTempestusCarapace_Item", "GhostHelm_Item", "StarmistScarf_Item", "WarpConductorGloves_Item", "BattlePsykerBoots_Item", "PsykerBoots_Item", "SpiritDrape_Item", "WarpSurgeBrooch_Item" });
            }
            if (isPsyker && isZealot)
            {
                AddUniqueRange(dyn.StatKeywords, new string[] { "Psyker", "Warp", "Zealot", "Miraculist", "Willpower" });
                AddUniqueRange(dyn.BisItems, new string[] { "WarpSurgeBrooch_Item", "PsyFocus_Item", "ThassertiumMask_Item", "HandOfOffense_Item", "Requiemator_Item" });
            }
            if (isManipulus && t2.IndexOf("Strategist", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                AddUniqueRange(dyn.StatKeywords, new string[] { "Melta", "Arc", "Manipulus" });
                PrependUniqueRange(dyn.BisItems, new string[] { "MeltaCH4Unique_Item", "MeltaT2CH4_variation2_Item", "MeltaT2CH4_Item" });
            }
            if (t1.IndexOf("Fighter", StringComparison.OrdinalIgnoreCase) >= 0 && t2.IndexOf("Veteran", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                AddUniqueRange(dyn.StatKeywords, new string[] { "Manipulator", "Combi", "Veteran", "Malpian" });
                AddUniqueRange(dyn.BisItems, new string[] { "CombatManipulator_Item", "MilitaryCombiTool_Item", "BladesCloneField_Item", "VeteranBoots_Item" });
            }
            if (t2.IndexOf("Strategist", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                AddUniqueRange(dyn.StatKeywords, new string[] { "Chrono", "Officer", "Resolve", "Focus", "Aquila" });
                AddUniqueRange(dyn.BisItems, new string[] { "CommandersChrono_Item", "ArcheotechChrono_Item", "FocusIncense_Item", "LeadingAquilaPendant_Item" });
            }
            if (t2.IndexOf("Executioner", StringComparison.OrdinalIgnoreCase) >= 0 || t1.IndexOf("Reaper", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                AddUniqueRange(dyn.StatKeywords, new string[] { "Bleed", "DeathCult", "Fencing", "Dodge", "Parry", "Medicae", "Sword" });
                AddUniqueRange(dyn.BisItems, new string[] { "FencingBoots_Item", "ParryingGloves_Item", "SwashbucklerCloak_Item", "FencingBodyglove_Item" });
            }
            if (t2.IndexOf("Vanguard", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                AddUniqueRange(dyn.StatKeywords, new string[] { "Malpian", "Heavy", "Parry", "Fencing", "Iron", "Armour" });
                AddUniqueRange(dyn.BisItems, new string[] { "MalpianShroud_Item", "DragonScalePowerArmour_Item", "FencingBoots_Item", "IronCape_Item" });
            }
            if (t2.IndexOf("Assassin", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                AddUniqueRange(dyn.StatKeywords, new string[] { "Sniper", "Camo", "Marksman", "Dodge", "Crit" });
                AddUniqueRange(dyn.BisItems, new string[] { "CamoCloak_Item", "SniperGloves_Item", "EliteMarksmanGloves_Item", "InertiaBoots_Item" });
            }
            if (hasBolter || hasHeavyWeapon)
            {
                AddUniqueRange(dyn.StatKeywords, new string[] { "Bolter", "Recoil", "Heavy", "Tempestus" });
                AddUniqueRange(dyn.BisItems, new string[] { "BlessedBolterCasing_Item", "RecoilGloves_Item", "TempestusCarapaceEliteBackPack_Item" });
            }
            if (hasPlasma)
            {
                AddUniqueRange(dyn.StatKeywords, new string[] { "Plasma", "Overcharge", "Arc" });
                AddUniqueRange(dyn.BisItems, new string[] { "OverchargeGloves_Item", "PlasmaRifleCH05Unique_Item", "PlasmaRifleDLC3Unique_Item" });
            }
            if (string.Equals(dyn.PrimaryWeaponStyle, "DualPistol", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(dyn.PrimaryWeaponStyle, "SwordAndPistol", StringComparison.OrdinalIgnoreCase))
            {
                AddUniqueRange(dyn.StatKeywords, new string[] { "Holster", "Pistol" });
                AddUniqueRange(dyn.BisItems, new string[] { "PairHolster_Item" });
            }

            return dyn;
        }

        private static void PrependUniqueRange(List<string> dest, IEnumerable<string> src)
        {
            if (dest == null || src == null) return;
            List<string> toAdd = new List<string>();
            foreach (string s in src)
            {
                if (string.IsNullOrEmpty(s)) continue;
                bool exists = false;
                for (int i = 0; i < dest.Count; i++)
                {
                    if (string.Equals(dest[i], s, StringComparison.OrdinalIgnoreCase))
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists) toAdd.Add(s);
            }
            if (toAdd.Count > 0)
            {
                dest.InsertRange(0, toAdd);
            }
        }

        private static void AddUniqueRange(List<string> dest, IEnumerable<string> src)
        {
            if (dest == null || src == null) return;
            foreach (string s in src)
            {
                if (string.IsNullOrEmpty(s)) continue;
                bool exists = false;
                for (int i = 0; i < dest.Count; i++)
                {
                    if (string.Equals(dest[i], s, StringComparison.OrdinalIgnoreCase))
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists) dest.Add(s);
            }
        }

        public static bool AutoEquipParty(
            bool includeMainCharacter,
            bool includeBench,
            bool fillEmptyOnly,
            out string summaryEn,
            out string summaryZh)
        {
            summaryEn = "";
            summaryZh = "";

            if (!IsSafeToEquip(out summaryEn, out summaryZh))
            {
                return false;
            }

            Player player = Game.Instance.Player;
            List<BaseUnitEntity> activeSix = new List<BaseUnitEntity>();
            List<BaseUnitEntity> bench = new List<BaseUnitEntity>();
            HashSet<string> activeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (player.PartyAndPets != null)
            {
                for (int i = 0; i < player.PartyAndPets.Count; i++)
                {
                    BaseUnitEntity u = player.PartyAndPets[i];
                    if (!IsEligibleForAutoEquip(u, includeMainCharacter)) continue;
                    string uid = GetUnitUniqueKey(u);
                    if (activeIds.Add(uid))
                    {
                        activeSix.Add(u);
                    }
                    BaseUnitEntity pet = LevelUpEngine.GetMasterPet(u);
                    if (pet != null && IsEligibleForAutoEquip(pet, includeMainCharacter))
                    {
                        string puid = GetUnitUniqueKey(pet);
                        if (activeIds.Add(puid)) activeSix.Add(pet);
                    }
                }
            }
            else if (player.Party != null)
            {
                for (int i = 0; i < player.Party.Count; i++)
                {
                    BaseUnitEntity u = player.Party[i];
                    if (!IsEligibleForAutoEquip(u, includeMainCharacter)) continue;
                    string uid = GetUnitUniqueKey(u);
                    if (activeIds.Add(uid))
                    {
                        activeSix.Add(u);
                    }
                    BaseUnitEntity pet = LevelUpEngine.GetMasterPet(u);
                    if (pet != null && IsEligibleForAutoEquip(pet, includeMainCharacter))
                    {
                        string puid = GetUnitUniqueKey(pet);
                        if (activeIds.Add(puid)) activeSix.Add(pet);
                    }
                }
            }

            if (includeBench && player.RemoteCompanions != null)
            {
                HashSet<string> benchIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (BaseUnitEntity u in player.RemoteCompanions)
                {
                    if (!IsEligibleForAutoEquip(u, includeMainCharacter)) continue;
                    string uid = GetUnitUniqueKey(u);
                    if (!activeIds.Contains(uid) && benchIds.Add(uid))
                    {
                        bench.Add(u);
                    }
                    BaseUnitEntity pet = LevelUpEngine.GetMasterPet(u);
                    if (pet != null && IsEligibleForAutoEquip(pet, includeMainCharacter))
                    {
                        string puid = GetUnitUniqueKey(pet);
                        if (!activeIds.Contains(puid) && benchIds.Add(puid))
                        {
                            bench.Add(pet);
                        }
                    }
                }
            }

            List<BaseUnitEntity> allTargets = new List<BaseUnitEntity>();
            allTargets.AddRange(activeSix);
            allTargets.AddRange(bench);

            if (allTargets.Count == 0)
            {
                summaryEn = "No eligible units selected (check left checkboxes in Roster).";
                summaryZh = "没有符合条件的角色（请检查第 4 区队伍左侧勾选框）。";
                return false;
            }

            CaptureUndoSnapshot(allTargets);

            // Clean-slate Full-Optimize: unequip all removable managed gear (both Weapon Sets including mirrored Shields,
            // Armor, Accessories, PetProtocols; NEVER Implants/QuickSlots/locked items) so Active 6 gets full access
            // to Bench BiS gear and zero Shield-mirror/cross-hand residue can ever block re-equipping!
            if (!fillEmptyOnly)
            {
                UnequipRemovableManagedGear(allTargets);
            }

            int swapsActive = EquipUnitGroup(activeSix, fillEmptyOnly);
            int swapsBench = bench.Count > 0 ? EquipUnitGroup(bench, fillEmptyOnly) : 0;
            int totalSwaps = swapsActive + swapsBench;

            summaryEn = string.Format(
                "Auto-Equip complete! Active Party ({0} units): {1} item(s) equipped{2}. Implants untouched. Click Undo to revert.",
                activeSix.Count,
                swapsActive,
                bench.Count > 0 ? string.Format(" | Bench ({0} units): {1} item(s)", bench.Count, swapsBench) : "");

            summaryZh = string.Format(
                "一键分装完成！首发队伍（{0} 人）：变更 {1} 件装备{2}。未触碰植入物，不满意可随时点「撤回上次分装」。",
                activeSix.Count,
                swapsActive,
                bench.Count > 0 ? string.Format("｜替补席（{0} 人）：变更 {1} 件装备", bench.Count, swapsBench) : "");

            AddLog(string.Format("Party Auto-Equip done: {0} swaps (Active={1}, Bench={2}, EmptyOnly={3}).",
                totalSwaps, swapsActive, swapsBench, fillEmptyOnly));
            return true;
        }

        public static bool AutoEquipSingleUnit(
            BaseUnitEntity unit,
            bool fillEmptyOnly,
            out string summaryEn,
            out string summaryZh)
        {
            summaryEn = "";
            summaryZh = "";

            if (!IsSafeToEquip(out summaryEn, out summaryZh))
            {
                return false;
            }
            if (unit == null || unit.Body == null || !LevelUpEngine.IsRealManageableUnit(unit))
            {
                summaryEn = "Unit cannot be auto-equipped (not an active/voidship playable companion).";
                summaryZh = "该角色无法自动分装（非当前可操控的正式队友）。";
                return false;
            }
            if (!unit.IsPet && unit.Inventory != null &&
                (unit.Inventory.HasOwnInventory || unit.Inventory.Collection != Game.Instance.Player.Inventory))
            {
                summaryEn = "Unit does not share the player's inventory and was blocked for safety.";
                summaryZh = "该角色未共享主角仓库，为防止吞装备已拦截。";
                return false;
            }
            if (unit.IsPet && unit.Body.PetProtocol == null)
            {
                summaryEn = "This pet has no PetProtocol equipment slot.";
                summaryZh = "该宠物没有可装配的协议槽位。";
                return false;
            }

            List<BaseUnitEntity> list = new List<BaseUnitEntity> { unit };
            CaptureUndoSnapshot(list);
            if (!fillEmptyOnly)
            {
                UnequipRemovableManagedGear(list);
            }
            int swaps = EquipUnitGroup(list, fillEmptyOnly);

            summaryEn = string.Format("Auto-Equipped {0}: {1} item(s) changed (implants untouched).", unit.CharacterName, swaps);
            summaryZh = string.Format("已为 {0} 自动分装：变更 {1} 件装备（未触碰植入物）。", unit.CharacterName, swaps);
            AddLog(string.Format("Single Auto-Equip ({0}): {1} swaps.", unit.CharacterName, swaps));
            return true;
        }

        public static bool UndoLastAutoEquip(out string summaryEn, out string summaryZh)
        {
            summaryEn = "";
            summaryZh = "";

            if (!IsSafeToEquip(out summaryEn, out summaryZh))
            {
                return false;
            }
            if (!CanUndo)
            {
                summaryEn = "No recent Auto-Equip snapshot available to undo.";
                summaryZh = "没有可撤回的换装记录。";
                return false;
            }

            int restored = 0;
            int unequipped = 0;
            ItemsCollection playerInv = Game.Instance.Player.Inventory;

            // Pass 1: Clear slots whose item changed so items return to shared inventory cleanly
            for (int i = 0; i < _lastUndoSnapshot.Count; i++)
            {
                SlotSnapshot snap = _lastUndoSnapshot[i];
                if (snap.Slot == null) continue;
                try
                {
                    if (snap.Slot.MaybeItem != snap.OriginalItem && snap.Slot.HasItem && snap.Slot.CanRemoveItem())
                    {
                        ItemEntity removedItem = snap.Slot.MaybeItem;
                        snap.Slot.RemoveItem(false, false);
                        if (removedItem != null && playerInv != null &&
                            removedItem.Collection != null && removedItem.Collection != playerInv)
                        {
                            removedItem.Collection.Transfer(removedItem, playerInv);
                        }
                        if (snap.OriginalItem == null)
                        {
                            unequipped++;
                        }
                    }
                }
                catch
                {
                }
            }

            // Pass 2: Restore exact original items
            for (int i = 0; i < _lastUndoSnapshot.Count; i++)
            {
                SlotSnapshot snap = _lastUndoSnapshot[i];
                if (snap.Slot == null || snap.OriginalItem == null) continue;
                try
                {
                    if (snap.Slot.MaybeItem == snap.OriginalItem) continue;
                    if (snap.OriginalItem.HoldingSlot != null && snap.OriginalItem.HoldingSlot != snap.Slot)
                    {
                        if (snap.OriginalItem.HoldingSlot.CanRemoveItem())
                        {
                            snap.OriginalItem.HoldingSlot.RemoveItem(false, false);
                        }
                    }
                    if (snap.Slot.CanInsertItem(snap.OriginalItem))
                    {
                        snap.Slot.InsertItem(snap.OriginalItem, false);
                        restored++;
                    }
                }
                catch
                {
                }
            }

            int totalReverted = restored + unequipped;
            _lastUndoSnapshot = null;
            summaryEn = string.Format("Undo complete: reverted {0} slot(s) ({1} restored, {2} unequipped back to stash).", totalReverted, restored, unequipped);
            summaryZh = string.Format("撤回完成：已回退 {0} 个槽位（恢复 {1} 件旧装，卸回 {2} 件新装到仓库）。", totalReverted, restored, unequipped);
            AddLog(string.Format("Undo Auto-Equip: reverted {0} slots (restored={1}, unequipped={2}).", totalReverted, restored, unequipped));
            return true;
        }

        private static bool IsHiddenExOrTempNpc(BaseUnitEntity u)
        {
            if (u == null || u.Body == null) return false;
            try
            {
                if (u.IsMainCharacter || u.IsPet) return false;
                if (u.IsDisposed || u.IsDisposingNow || u.IsPreview || u.IsPreviewUnit || u.IsCloneOfMainCharacter) return false;
                return !LevelUpEngine.IsRealManageableUnit(u);
            }
            catch
            {
                return false;
            }
        }

        public static void CountHiddenNpcGear(out int trappedBagNpcs, out int trappedBagItems, out int totalHiddenNpcs, out int totalHiddenItems)
        {
            trappedBagNpcs = 0;
            trappedBagItems = 0;
            totalHiddenNpcs = 0;
            totalHiddenItems = 0;
            try
            {
            if (!Game.HasInstance || Game.Instance.Player == null || Game.Instance.Player.AllCharacters == null)
            {
                return;
            }
            ItemsCollection playerInv = Game.Instance.Player.Inventory;
            List<BaseUnitEntity> all = Game.Instance.Player.AllCharacters;
            for (int i = 0; i < all.Count; i++)
            {
                BaseUnitEntity u = all[i];
                if (!IsHiddenExOrTempNpc(u)) continue;

                int bagFound = 0;
                int slotFound = 0;
                try
                {
                    if (u.Inventory != null && u.Inventory.Collection != null && u.Inventory.Collection != playerInv)
                    {
                        for (int k = 0; k < u.Inventory.Collection.Items.Count; k++)
                        {
                            ItemEntity it = u.Inventory.Collection.Items[k];
                            if (it != null && it.HoldingSlot == null && IsItemAllowed(it))
                            {
                                bagFound++;
                            }
                        }
                    }

                    PartUnitBody body = u.Body;
                    List<ItemSlot> slots = GetManagedNonWeaponSlots(u, body);
                    for (int s = 0; s < slots.Count; s++)
                    {
                        ItemSlot sl = slots[s];
                        if (sl != null && sl.HasItem && sl.CanRemoveItem() && IsItemAllowed(sl.MaybeItem))
                        {
                            slotFound++;
                        }
                    }
                    if (body.HandsEquipmentSets != null)
                    {
                        int maxSets = Math.Min(2, body.HandsEquipmentSets.Count);
                        for (int h = 0; h < maxSets; h++)
                        {
                            HandsEquipmentSet hs = body.HandsEquipmentSets[h];
                            if (hs == null || hs.IsOverridePrimaryHand || hs.IsOverrideSecondaryHand) continue;
                            if (hs.PrimaryHand != null && hs.PrimaryHand.HasItem && hs.PrimaryHand.CanRemoveItem() && IsItemAllowed(hs.PrimaryHand.MaybeItem))
                                slotFound++;
                            if (hs.SecondaryHand != null && hs.SecondaryHand.HasItem && hs.SecondaryHand.CanRemoveItem() && IsItemAllowed(hs.SecondaryHand.MaybeItem))
                                slotFound++;
                        }
                    }
                }
                catch
                {
                }

                if (bagFound > 0)
                {
                    trappedBagNpcs++;
                    trappedBagItems += bagFound;
                }
                if (bagFound + slotFound > 0)
                {
                    totalHiddenNpcs++;
                    totalHiddenItems += (bagFound + slotFound);
                }
            }
            }
            catch
            {
            }
        }

        public static bool RecoverGearFromHiddenNpcs(out string summaryEn, out string summaryZh)
        {
            summaryEn = "";
            summaryZh = "";

            if (!IsSafeToEquip(out summaryEn, out summaryZh))
            {
                return false;
            }

            Player player = Game.Instance.Player;
            ItemsCollection playerInv = player.Inventory;
            if (player.AllCharacters == null)
            {
                summaryEn = "No hidden Ex-Companions or temporary NPCs found.";
                summaryZh = "未检测到离队或临时 NPC。";
                return false;
            }

            int recoveredCount = 0;
            int affectedNpcs = 0;

            for (int i = 0; i < player.AllCharacters.Count; i++)
            {
                BaseUnitEntity u = player.AllCharacters[i];
                if (!IsHiddenExOrTempNpc(u)) continue;

                int npcRecovered = 0;
                try
                {
                    PartUnitBody body = u.Body;

                    // 1. Unequip removable items in managed slots and transfer back to Player.Inventory
                    List<ItemSlot> allSlots = GetManagedNonWeaponSlots(u, body);
                    if (body.HandsEquipmentSets != null)
                    {
                        int maxSets = Math.Min(2, body.HandsEquipmentSets.Count);
                        for (int h = 0; h < maxSets; h++)
                        {
                            HandsEquipmentSet hs = body.HandsEquipmentSets[h];
                            if (hs == null || hs.IsOverridePrimaryHand || hs.IsOverrideSecondaryHand) continue;
                            if (hs.PrimaryHand != null) allSlots.Add(hs.PrimaryHand);
                            if (hs.SecondaryHand != null) allSlots.Add(hs.SecondaryHand);
                        }
                    }

                    for (int s = 0; s < allSlots.Count; s++)
                    {
                        ItemSlot sl = allSlots[s];
                        if (sl == null || !sl.HasItem || !sl.CanRemoveItem()) continue;
                        ItemEntity it = sl.MaybeItem;
                        if (!IsItemAllowed(it)) continue;

                        string itemName = it.Name ?? (it.Blueprint != null ? it.Blueprint.name : "Item");
                        sl.RemoveItem(false, false);
                        if (it.Collection != null && it.Collection != playerInv)
                        {
                            it.Collection.Transfer(it, playerInv);
                        }
                        else if (it.Collection == null)
                        {
                            playerInv.Add(it);
                        }
                        npcRecovered++;
                        recoveredCount++;
                        AddLog(string.Format("Recovered from {0} (equipped): {1} -> Player Inventory", u.CharacterName, itemName));
                    }

                    // 2. Transfer any unequipped items trapped inside this hidden NPC's private Inventory.Collection
                    if (u.Inventory != null && u.Inventory.Collection != null && u.Inventory.Collection != playerInv)
                    {
                        List<ItemEntity> trapped = new List<ItemEntity>();
                        for (int k = 0; k < u.Inventory.Collection.Items.Count; k++)
                        {
                            ItemEntity it = u.Inventory.Collection.Items[k];
                            if (it != null && it.HoldingSlot == null && IsItemAllowed(it))
                            {
                                trapped.Add(it);
                            }
                        }

                        for (int t = 0; t < trapped.Count; t++)
                        {
                            ItemEntity it = trapped[t];
                            string itemName = it.Name ?? (it.Blueprint != null ? it.Blueprint.name : "Item");
                            if (it.Collection != null && it.Collection != playerInv)
                            {
                                it.Collection.Transfer(it, playerInv);
                                npcRecovered++;
                                recoveredCount++;
                                AddLog(string.Format("Recovered from {0} (private bag): {1} -> Player Inventory", u.CharacterName, itemName));
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    AddLog(string.Format("Recovery warning ({0}): {1}", u.CharacterName, ex.Message));
                }

                if (npcRecovered > 0)
                {
                    affectedNpcs++;
                }
            }

            if (recoveredCount == 0)
            {
                summaryEn = "No swallowed gear found on any Ex-Companion or temporary NPC.";
                summaryZh = "未在任何离队或临时 NPC 身上检测到被吞装备。";
                return false;
            }

            summaryEn = string.Format("Recovered {0} item(s) from {1} Ex/Temp NPC(s) back into your inventory!", recoveredCount, affectedNpcs);
            summaryZh = string.Format("已成功从 {1} 名离队/临时 NPC 身上找回 {0} 件装备并放回主角仓库！（详见下方换装明细日志）", recoveredCount, affectedNpcs);
            return true;
        }

        private static bool IsSafeToEquip(out string errEn, out string errZh)
        {
            errEn = "";
            errZh = "";
            if (!Game.HasInstance || Game.Instance.Player == null || Game.Instance.Player.Inventory == null)
            {
                errEn = "Load a save game first.";
                errZh = "请先读取存档。";
                return false;
            }
            if (Game.Instance.Player.IsInCombat)
            {
                errEn = "Cannot auto-equip during combat!";
                errZh = "战斗中无法自动换装，请先结束战斗！";
                return false;
            }
            return true;
        }

        private static bool IsEligibleForAutoEquip(BaseUnitEntity u, bool includeMainCharacter)
        {
            if (u == null || u.Body == null) return false;
            if (!LevelUpEngine.IsRealManageableUnit(u)) return false;
            if (u.IsPet)
            {
                if (u.Body.PetProtocol == null) return false;
                string pGuid = LevelUpEngine.GetUnitIdentifierGuid(u);
                if (Main.Settings != null && Main.Settings.IsUnitExcluded(pGuid)) return false;
                return true;
            }
            // Ironclad safety check: never equip onto any unit with a separate private inventory
            if (u.Inventory != null &&
                (u.Inventory.HasOwnInventory || u.Inventory.Collection != Game.Instance.Player.Inventory))
            {
                return false;
            }
            if (u.IsMainCharacter) return includeMainCharacter;
            string guid = LevelUpEngine.GetUnitIdentifierGuid(u);
            if (Main.Settings != null && Main.Settings.IsUnitExcluded(guid)) return false;
            return true;
        }

        private static string GetUnitUniqueKey(BaseUnitEntity u)
        {
            if (u == null) return "";
            return u.UniqueId ?? LevelUpEngine.GetUnitIdentifierGuid(u);
        }

        // Owlcat DLC3 Manipulus (Eogunn) has HandsEquipmentSets.Count == 2 in backend,
        // but WeaponSetsUtils.IsWeaponSetVisible(u, 1) is FALSE (single weapon set only in UI!).
        // Never equip into hidden weapon sets or items become trapped invisibly!
        private static bool IsWeaponSetUsable(BaseUnitEntity u, int setIndex)
        {
            if (u == null || setIndex < 0) return false;
            if (setIndex == 0) return true;
            try
            {
                if (!Kingmaker.UI.Common.WeaponSetsUtils.IsWeaponSetVisible(u, setIndex))
                {
                    return false;
                }
            }
            catch
            {
            }
            return true;
        }

        private static void UnequipRemovableManagedGear(List<BaseUnitEntity> units)
        {
            if (units == null) return;
            for (int i = 0; i < units.Count; i++)
            {
                BaseUnitEntity u = units[i];
                if (u == null || u.Body == null) continue;
                PartUnitBody body = u.Body;

                // 1. Unequip Weapon Sets (Set 2 -> Set 1, SecondaryHand first so any mirrored Shield clears cleanly!)
                if (!u.IsPet && body.HandsEquipmentSets != null)
                {
                    int maxSets = Math.Min(2, body.HandsEquipmentSets.Count);
                    for (int h = maxSets - 1; h >= 0; h--)
                    {
                        HandsEquipmentSet hs = body.HandsEquipmentSets[h];
                        if (hs == null) continue;
                        if (hs.SecondaryHand != null && !hs.IsOverrideSecondaryHand &&
                            hs.SecondaryHand.HasItem && hs.SecondaryHand.CanRemoveItem() &&
                            IsItemAllowed(hs.SecondaryHand.MaybeItem))
                        {
                            try { hs.SecondaryHand.RemoveItem(false, false); } catch { }
                        }
                        if (hs.PrimaryHand != null && !hs.IsOverridePrimaryHand &&
                            hs.PrimaryHand.HasItem && hs.PrimaryHand.CanRemoveItem() &&
                            IsItemAllowed(hs.PrimaryHand.MaybeItem))
                        {
                            try { hs.PrimaryHand.RemoveItem(false, false); } catch { }
                        }
                    }
                }

                // 2. Unequip managed non-weapon slots (Armor, Accessories, PetProtocol; NEVER Implants/QuickSlots!)
                List<ItemSlot> slots = GetManagedNonWeaponSlots(u, body);
                for (int s = 0; s < slots.Count; s++)
                {
                    ItemSlot sl = slots[s];
                    if (sl == null || !sl.HasItem || !sl.CanRemoveItem()) continue;
                    if (!IsItemAllowed(sl.MaybeItem)) continue;
                    try { sl.RemoveItem(false, false); } catch { }
                }
            }
        }

        private static void CaptureUndoSnapshot(List<BaseUnitEntity> units)
        {
            List<SlotSnapshot> snaps = new List<SlotSnapshot>();
            for (int i = 0; i < units.Count; i++)
            {
                BaseUnitEntity u = units[i];
                if (u == null || u.Body == null) continue;
                PartUnitBody body = u.Body;

                List<ItemSlot> slots = GetManagedNonWeaponSlots(u, body);
                for (int s = 0; s < slots.Count; s++)
                {
                    if (slots[s] == null) continue;
                    snaps.Add(new SlotSnapshot { Unit = u, Slot = slots[s], OriginalItem = slots[s].MaybeItem });
                }

                if (!u.IsPet && body.HandsEquipmentSets != null)
                {
                    int maxSets = Math.Min(2, body.HandsEquipmentSets.Count);
                    for (int h = 0; h < maxSets; h++)
                    {
                        if (!IsWeaponSetUsable(u, h)) continue;
                        HandsEquipmentSet hs = body.HandsEquipmentSets[h];
                        if (hs == null || hs.IsOverridePrimaryHand || hs.IsOverrideSecondaryHand) continue;
                        if (hs.PrimaryHand != null)
                            snaps.Add(new SlotSnapshot { Unit = u, Slot = hs.PrimaryHand, OriginalItem = hs.PrimaryHand.MaybeItem });
                        if (hs.SecondaryHand != null)
                            snaps.Add(new SlotSnapshot { Unit = u, Slot = hs.SecondaryHand, OriginalItem = hs.SecondaryHand.MaybeItem });
                    }
                }
            }
            _lastUndoSnapshot = snaps;
        }

        // Explicitly lists ONLY real visible Rogue Trader non-implant equipment slots
        // (Augments / QuickSlots / Mechadendrites are NEVER touched; invisible Pathfinder legacy slots
        // Glasses / Wrist / Belt / Shirt are excluded to stay 100% immune to ToyBox "No Equipment Restrictions"!).
        // For Pets/Familiars, manages ONLY their PetProtocol chip slot.
        private static List<ItemSlot> GetManagedNonWeaponSlots(BaseUnitEntity unit, PartUnitBody body)
        {
            List<ItemSlot> list = new List<ItemSlot>();
            if (body == null) return list;
            if (unit != null && unit.IsPet)
            {
                if (body.PetProtocol != null) list.Add(body.PetProtocol);
                return list;
            }
            if (body.Armor != null) list.Add(body.Armor);
            if (body.Head != null) list.Add(body.Head);
            if (body.Neck != null) list.Add(body.Neck);
            if (body.Shoulders != null) list.Add(body.Shoulders);
            if (body.Gloves != null) list.Add(body.Gloves);
            if (body.Feet != null) list.Add(body.Feet);
            if (body.Ring1 != null) list.Add(body.Ring1);
            if (body.Ring2 != null) list.Add(body.Ring2);
            return list;
        }

        private static bool MatchesSlotBlueprintType(PartUnitBody body, ItemSlot slot, ItemEntity item)
        {
            if (body == null || slot == null || item == null || item.Blueprint == null) return false;
            BlueprintItem bp = item.Blueprint;
            if (slot == body.Armor) return bp is BlueprintItemArmor;
            if (slot == body.Head) return bp is BlueprintItemEquipmentHead;
            if (slot == body.Neck) return bp is BlueprintItemEquipmentNeck;
            if (slot == body.Shoulders) return bp is BlueprintItemEquipmentShoulders;
            if (slot == body.Gloves) return bp is BlueprintItemEquipmentGloves;
            if (slot == body.Feet) return bp is BlueprintItemEquipmentFeet;
            if (slot == body.Ring1 || slot == body.Ring2) return bp is BlueprintItemEquipmentRing;
            if (slot == body.PetProtocol) return bp is BlueprintItemEquipmentPetProtocol;
            if (slot is HandSlot) return (bp is BlueprintItemWeapon) || (bp is BlueprintItemShield);
            return false;
        }

        // Auto-rescue items trapped inside invisible Pathfinder legacy slots (Glasses / Wrist / Belt / Shirt)
        // OR wrong-type items (e.g. Cargo/Goods) stuck in visible slots when a player previously ran Auto-Equip
        // with ToyBox "No Equipment Restrictions" enabled.
        private static int RescueInvisibleLegacySlots(List<BaseUnitEntity> group)
        {
            if (group == null) return 0;
            int rescued = 0;
            for (int i = 0; i < group.Count; i++)
            {
                BaseUnitEntity u = group[i];
                if (u == null || u.Body == null) continue;
                PartUnitBody body = u.Body;
                if (!u.IsPet)
                {
                    ItemSlot[] hidden = new ItemSlot[] { body.Glasses, body.Wrist, body.Belt, body.Shirt };
                    for (int s = 0; s < hidden.Length; s++)
                    {
                        ItemSlot sl = hidden[s];
                        if (sl == null || !sl.HasItem || !sl.CanRemoveItem()) continue;
                        ItemEntity trapped = sl.MaybeItem;
                        if (trapped == null || trapped.IsNonRemovable) continue;
                        string lbl = GetSlotLabel(body, sl);
                        try
                        {
                            sl.RemoveItem(false, false);
                            rescued++;
                            AddLog(string.Format("{0} [HiddenLegacy:{1}]: Rescued {2} -> Stash", u.CharacterName, lbl, trapped.Name));
                        }
                        catch { }
                    }
                }
                List<ItemSlot> visibleSlots = GetManagedNonWeaponSlots(u, body);
                for (int v = 0; v < visibleSlots.Count; v++)
                {
                    ItemSlot vsl = visibleSlots[v];
                    if (vsl == null || !vsl.HasItem || !vsl.CanRemoveItem()) continue;
                    ItemEntity eq = vsl.MaybeItem;
                    if (eq == null || eq.IsNonRemovable) continue;
                    if (!MatchesSlotBlueprintType(body, vsl, eq))
                    {
                        string lbl = GetSlotLabel(body, vsl);
                        try
                        {
                            vsl.RemoveItem(false, false);
                            rescued++;
                            AddLog(string.Format("{0} [InvalidSlotItem:{1}]: Rescued {2} -> Stash", u.CharacterName, lbl, eq.Name));
                        }
                        catch { }
                    }
                }
            }
            return rescued;
        }

        private static string GetSlotLabel(PartUnitBody body, ItemSlot slot)
        {
            if (slot == body.PetProtocol) return "PetProtocol";
            if (slot == body.Armor) return "Armor";
            if (slot == body.Head) return "Head";
            if (slot == body.Glasses) return "Glasses";
            if (slot == body.Neck) return "Neck";
            if (slot == body.Shoulders) return "Cloak";
            if (slot == body.Gloves) return "Gloves";
            if (slot == body.Feet) return "Boots";
            if (slot == body.Ring1) return "Ring1";
            if (slot == body.Ring2) return "Ring2";
            if (slot == body.Wrist) return "Wrist";
            if (slot == body.Belt) return "Belt";
            if (slot == body.Shirt) return "Shirt";
            return "Slot";
        }

        private static bool IsEquippableBlueprint(BlueprintItem bp)
        {
            if (bp == null) return false;
            return (bp is BlueprintItemArmor) ||
                   (bp is BlueprintItemWeapon) ||
                   (bp is BlueprintItemShield) ||
                   (bp is BlueprintItemEquipmentHead) ||
                   (bp is BlueprintItemEquipmentNeck) ||
                   (bp is BlueprintItemEquipmentShoulders) ||
                   (bp is BlueprintItemEquipmentGloves) ||
                   (bp is BlueprintItemEquipmentFeet) ||
                   (bp is BlueprintItemEquipmentRing) ||
                   (bp is BlueprintItemEquipmentPetProtocol);
        }

        private static bool IsItemAllowed(ItemEntity item)
        {
            if (item == null || item.Blueprint == null) return false;
            if (!IsEquippableBlueprint(item.Blueprint)) return false;
            if (item.ToCargoAutomatically) return false;
            if (item.IsNonRemovable) return false;

            BlueprintItem.ItemRarity rarity = item.Blueprint.Rarity;
            if (rarity == BlueprintItem.ItemRarity.Trash || rarity == BlueprintItem.ItemRarity.Lore)
            {
                return false;
            }

            string bpName = item.Blueprint.name ?? "";
            if (_gearDb != null && _gearDb.ForbiddenItemSubstrings != null)
            {
                for (int i = 0; i < _gearDb.ForbiddenItemSubstrings.Count; i++)
                {
                    string bad = _gearDb.ForbiddenItemSubstrings[i];
                    if (!string.IsNullOrEmpty(bad) &&
                        bpName.IndexOf(bad, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        private static List<ItemEntity> GatherAvailablePool(List<BaseUnitEntity> group, bool fillEmptyOnly)
        {
            List<ItemEntity> pool = new List<ItemEntity>();
            HashSet<ItemEntity> seen = new HashSet<ItemEntity>();

            // 1. All unequipped items in shared stash
            if (Game.Instance.Player.Inventory != null)
            {
                for (int i = 0; i < Game.Instance.Player.Inventory.Items.Count; i++)
                {
                    ItemEntity item = Game.Instance.Player.Inventory.Items[i];
                    if (item == null || item.HoldingSlot != null) continue;
                    if (!IsItemAllowed(item)) continue;
                    if (seen.Add(item)) pool.Add(item);
                }
            }

            // 2. In Full-Optimize mode, include removable equipped items of THIS group so global conflict resolution
            //    can route BiS uniques to their highest-synergy carrier in the active party
            if (!fillEmptyOnly)
            {
                for (int uIdx = 0; uIdx < group.Count; uIdx++)
                {
                    BaseUnitEntity u = group[uIdx];
                    if (u == null || u.Body == null) continue;
                    PartUnitBody body = u.Body;

                    List<ItemSlot> slots = GetManagedNonWeaponSlots(u, body);
                    for (int s = 0; s < slots.Count; s++)
                    {
                        ItemSlot sl = slots[s];
                        if (sl == null || !sl.HasItem || !sl.CanRemoveItem()) continue;
                        ItemEntity it = sl.MaybeItem;
                        if (IsItemAllowed(it) && seen.Add(it)) pool.Add(it);
                    }

                    if (!u.IsPet && body.HandsEquipmentSets != null)
                    {
                        int maxSets = Math.Min(2, body.HandsEquipmentSets.Count);
                        for (int h = 0; h < maxSets; h++)
                        {
                            HandsEquipmentSet hs = body.HandsEquipmentSets[h];
                            if (hs == null || hs.IsOverridePrimaryHand || hs.IsOverrideSecondaryHand) continue;
                            if (hs.PrimaryHand != null && hs.PrimaryHand.HasItem && hs.PrimaryHand.CanRemoveItem())
                            {
                                ItemEntity it = hs.PrimaryHand.MaybeItem;
                                if (IsItemAllowed(it) && seen.Add(it)) pool.Add(it);
                            }
                            if (hs.SecondaryHand != null && hs.SecondaryHand.HasItem && hs.SecondaryHand.CanRemoveItem())
                            {
                                ItemEntity it = hs.SecondaryHand.MaybeItem;
                                if (IsItemAllowed(it) && seen.Add(it)) pool.Add(it);
                            }
                        }
                    }
                }
            }

            return pool;
        }

        private static int EquipUnitGroup(List<BaseUnitEntity> group, bool fillEmptyOnly)
        {
            if (group == null || group.Count == 0) return 0;

            int swaps = 0;
            // First rescue any items previously trapped in invisible legacy slots (e.g. ToyBox "No Equipment Restrictions")
            // so they re-enter the shared stash pool and can be equipped into their real visible slots immediately!
            swaps += RescueInvisibleLegacySlots(group);

            Dictionary<BaseUnitEntity, GearProfile> profiles = new Dictionary<BaseUnitEntity, GearProfile>();
            for (int i = 0; i < group.Count; i++)
            {
                profiles[group[i]] = ResolveGearProfile(group[i]);
            }

            List<ItemEntity> pool = GatherAvailablePool(group, fillEmptyOnly);
            HashSet<ItemEntity> claimedItems = new HashSet<ItemEntity>();

            // Build baseline UnitCapabilities (careers, origins, psyker, medikit) for Armor & Weapon hard gates
            Dictionary<BaseUnitEntity, UnitCapabilities> baseCapsMap = new Dictionary<BaseUnitEntity, UnitCapabilities>();
            for (int i = 0; i < group.Count; i++)
            {
                BaseUnitEntity u = group[i];
                baseCapsMap[u] = BuildUnitCapabilities(u, profiles[u]);
            }

            // =========================================================================
            // PHASE 1: Global Optimal Assignment for Armor (with Origin/Psyker/DeathCult hard gates!)
            // =========================================================================
            swaps += EquipNonWeaponSlotsPass(group, profiles, baseCapsMap, pool, claimedItems, true, fillEmptyOnly);

            // =========================================================================
            // PHASE 2: Global Optimal Assignment for Weapon Set 1 (Primary) & Set 2 (Secondary)
            // =========================================================================
            swaps += EquipWeaponSetPass(group, profiles, baseCapsMap, pool, claimedItems, 0, fillEmptyOnly);
            swaps += EquipWeaponSetPass(group, profiles, baseCapsMap, pool, claimedItems, 1, fillEmptyOnly);

            // =========================================================================
            // PHASE 3: Rebuild live UnitCapabilities (now seeing ACTUAL equipped weapons + shields)
            //          and run Semantic Global Optimal Assignment for Accessories & PetProtocols!
            // =========================================================================
            Dictionary<BaseUnitEntity, UnitCapabilities> capsMap = new Dictionary<BaseUnitEntity, UnitCapabilities>();
            for (int i = 0; i < group.Count; i++)
            {
                BaseUnitEntity u = group[i];
                capsMap[u] = BuildUnitCapabilities(u, profiles[u]);
            }
            swaps += EquipNonWeaponSlotsPass(group, profiles, capsMap, pool, claimedItems, false, fillEmptyOnly);

            return swaps;
        }

        private static int EquipNonWeaponSlotsPass(
            List<BaseUnitEntity> group,
            Dictionary<BaseUnitEntity, GearProfile> profiles,
            Dictionary<BaseUnitEntity, UnitCapabilities> capsMap,
            List<ItemEntity> pool,
            HashSet<ItemEntity> claimedItems,
            bool armorOnlyPass,
            bool fillEmptyOnly)
        {
            int swaps = 0;
            List<EquipCandidate> accCandidates = new List<EquipCandidate>();
            for (int uIdx = 0; uIdx < group.Count; uIdx++)
            {
                BaseUnitEntity u = group[uIdx];
                GearProfile prof = profiles[u];
                UnitCapabilities caps = (capsMap != null && capsMap.ContainsKey(u)) ? capsMap[u] : null;
                PartUnitBody body = u.Body;
                List<ItemSlot> slots = GetManagedNonWeaponSlots(u, body);

                for (int sIdx = 0; sIdx < slots.Count; sIdx++)
                {
                    ItemSlot slot = slots[sIdx];
                    if (slot == null || !slot.Active || slot.Disabled) continue;

                    bool isArmorSlot = (slot == body.Armor);
                    if (armorOnlyPass && !isArmorSlot) continue;
                    if (!armorOnlyPass && isArmorSlot) continue;

                    if (fillEmptyOnly && slot.HasItem) continue;
                    if (slot.HasItem && !slot.CanRemoveItem()) continue;

                    bool isPetSlot = (slot == body.PetProtocol);
                    string slotLabel = GetSlotLabel(body, slot);

                    for (int pIdx = 0; pIdx < pool.Count; pIdx++)
                    {
                        ItemEntity item = pool[pIdx];
                        if (claimedItems.Contains(item)) continue;
                        if (!MatchesSlotBlueprintType(body, slot, item)) continue;
                        if (isArmorSlot)
                        {
                            if (!(item is ItemEntityArmor)) continue;
                        }
                        else if (isPetSlot)
                        {
                            if (item is ItemEntityArmor || item is ItemEntityWeapon || item is ItemEntityShield) continue;
                        }
                        else
                        {
                            if (item is ItemEntityArmor || item is ItemEntityWeapon || item is ItemEntityShield) continue;
                        }

                        bool isCur = (slot.MaybeItem == item);
                        if (!isCur)
                        {
                            try
                            {
                                if (!slot.CanInsertItem(item)) continue;
                            }
                            catch
                            {
                                continue;
                            }
                        }

                        float score = isArmorSlot
                            ? ScoreArmor(caps, prof, item as ItemEntityArmor)
                            : (isPetSlot ? ScorePetProtocol(item) : ScoreAccessory(caps, prof, item));

                        // Refuse blatantly off-role / unusable armor & accessories
                        // (e.g. Death Cult armor on Abelard, Psyker Breastplate on Solomorne, First Aid Manual on Stella!)
                        if (isArmorSlot && score < -500f) continue;
                        if (!isArmorSlot && !isPetSlot && score < -100f) continue;

                        if (isCur) score += 5f; // tiny stability bonus to avoid churning equal items

                        accCandidates.Add(new EquipCandidate
                        {
                            Unit = u,
                            Profile = prof,
                            Slot = slot,
                            SlotLabel = slotLabel,
                            Item = item,
                            Score = score,
                            IsCurrentItem = isCur
                        });
                    }
                }
            }

            accCandidates.Sort(delegate(EquipCandidate a, EquipCandidate b)
            {
                int cmp = b.Score.CompareTo(a.Score);
                if (cmp != 0) return cmp;
                return b.Profile.RolePriority.CompareTo(a.Profile.RolePriority);
            });

            // Global optimal assignment (Hungarian / Kuhn-Munkres by connected slot components)
            // Resolves opportunity-cost contention across competing units while keeping fallback order intact.
            ReorderCandidatesByHungarian(
                accCandidates,
                delegate(EquipCandidate c) { return (object)c.Slot; },
                delegate(EquipCandidate c) { return (object)c.Item; },
                delegate(EquipCandidate c) { return c.Score; },
                delegate(EquipCandidate c) { return c.Profile != null ? c.Profile.RolePriority : 0; });

            HashSet<ItemSlot> filledSlots = new HashSet<ItemSlot>();
            for (int i = 0; i < accCandidates.Count; i++)
            {
                EquipCandidate c = accCandidates[i];
                if (filledSlots.Contains(c.Slot) || claimedItems.Contains(c.Item)) continue;

                if (c.Slot.MaybeItem == c.Item)
                {
                    filledSlots.Add(c.Slot);
                    claimedItems.Add(c.Item);
                    continue;
                }

                if (TrySafeEquip(c.Unit, c.Slot, c.Item, c.SlotLabel))
                {
                    filledSlots.Add(c.Slot);
                    claimedItems.Add(c.Item);
                    swaps++;
                }
            }

            // In Full-Optimize accessory pass, unequip any leftover blatantly off-role dead-weight item (score < -250)
            // back to shared stash (e.g. cleaning up old v2.0.0 ranged gloves on Abelard if no replacement glove was available)
            if (!armorOnlyPass && !fillEmptyOnly)
            {
                for (int uIdx = 0; uIdx < group.Count; uIdx++)
                {
                    BaseUnitEntity u = group[uIdx];
                    if (u == null || u.IsPet || u.Body == null) continue;
                    GearProfile prof = profiles[u];
                    UnitCapabilities caps = (capsMap != null && capsMap.ContainsKey(u)) ? capsMap[u] : null;
                    PartUnitBody body = u.Body;
                    List<ItemSlot> slots = GetManagedNonWeaponSlots(u, body);
                    for (int sIdx = 0; sIdx < slots.Count; sIdx++)
                    {
                        ItemSlot sl = slots[sIdx];
                        if (sl == null || sl == body.Armor || sl == body.PetProtocol) continue;
                        if (filledSlots.Contains(sl) || !sl.HasItem || !sl.CanRemoveItem()) continue;
                        ItemEntity cur = sl.MaybeItem;
                        if (!IsItemAllowed(cur)) continue;
                        float curScore = ScoreAccessory(caps, prof, cur);
                        if (curScore < -250f)
                        {
                            try
                            {
                                string oldName = cur.Name ?? "Item";
                                sl.RemoveItem(false, false);
                                AddLog(string.Format("{0} [{1}]: {2} -> (Unequipped off-role item)", u.CharacterName, GetSlotLabel(body, sl), oldName));
                                swaps++;
                            }
                            catch
                            {
                            }
                        }
                    }
                }
            }

            return swaps;
        }

        private static int EquipWeaponSetPass(
            List<BaseUnitEntity> group,
            Dictionary<BaseUnitEntity, GearProfile> profiles,
            Dictionary<BaseUnitEntity, UnitCapabilities> capsMap,
            List<ItemEntity> pool,
            HashSet<ItemEntity> claimedItems,
            int setIndex,
            bool fillEmptyOnly)
        {
            int swaps = 0;
            List<WeaponCandidate> primaryCands = new List<WeaponCandidate>();
            Dictionary<HandsEquipmentSet, ItemEntity> savedPrimaryMap = new Dictionary<HandsEquipmentSet, ItemEntity>();
            Dictionary<HandsEquipmentSet, ItemEntity> savedSecondaryMap = new Dictionary<HandsEquipmentSet, ItemEntity>();

            for (int uIdx = 0; uIdx < group.Count; uIdx++)
            {
                BaseUnitEntity u = group[uIdx];
                if (u == null || u.IsPet || u.Body == null) continue;
                PartUnitBody body = u.Body;
                if (body.HandsEquipmentSets == null || body.HandsEquipmentSets.Count <= setIndex) continue;

                HandsEquipmentSet hs = body.HandsEquipmentSets[setIndex];
                if (!IsWeaponSetUsable(u, setIndex))
                {
                    // Rescue any weapons previously trapped in an invisible/hidden Set 2 (e.g. DLC3 Eogunn) back to shared stash!
                    if (hs != null)
                    {
                        if (hs.SecondaryHand != null && !hs.IsOverrideSecondaryHand &&
                            hs.SecondaryHand.HasItem && hs.SecondaryHand.CanRemoveItem() &&
                            IsItemAllowed(hs.SecondaryHand.MaybeItem))
                        {
                            try
                            {
                                string rescued = hs.SecondaryHand.MaybeItem.Name ?? "Weapon";
                                hs.SecondaryHand.RemoveItem(false, false);
                                AddLog(string.Format("{0} [Hidden WeaponSet{1}-Off]: {2} -> (Rescued to stash)", u.CharacterName, setIndex + 1, rescued));
                                swaps++;
                            }
                            catch { }
                        }
                        if (hs.PrimaryHand != null && !hs.IsOverridePrimaryHand &&
                            hs.PrimaryHand.HasItem && hs.PrimaryHand.CanRemoveItem() &&
                            IsItemAllowed(hs.PrimaryHand.MaybeItem))
                        {
                            try
                            {
                                string rescued = hs.PrimaryHand.MaybeItem.Name ?? "Weapon";
                                hs.PrimaryHand.RemoveItem(false, false);
                                AddLog(string.Format("{0} [Hidden WeaponSet{1}-Main]: {2} -> (Rescued to stash)", u.CharacterName, setIndex + 1, rescued));
                                swaps++;
                            }
                            catch { }
                        }
                    }
                    continue;
                }
                if (hs == null || hs.IsOverridePrimaryHand || hs.IsOverrideSecondaryHand) continue;

                HandSlot pSlot = hs.PrimaryHand;
                // NOTE: On inactive Weapon Set 2 (setIndex == 1), pSlot.Active is FALSE while Set 1 is selected!
                // Only check pSlot.Disabled so Weapon Set 2 is properly equipped for every character!
                if (pSlot == null || pSlot.Disabled) continue;
                if (fillEmptyOnly && pSlot.HasItem) continue;
                if (pSlot.HasItem && !pSlot.CanRemoveItem()) continue;

                GearProfile prof = profiles[u];
                string style = setIndex == 0 ? prof.PrimaryWeaponStyle : prof.SecondaryWeaponStyle;

                // Explicitly skip Weapon Set 2 if style is "None" or empty (e.g. Stella only needs Set 1 Hammers!)
                if (string.IsNullOrEmpty(style) || string.Equals(style, "None", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Avoid pointless duplicate Weapon Set 2 (e.g. equipping a worse 2nd Sniper or 4 Hammers)
                // EXCEPT for Staff casters (NavigatorStaff / PsykerStaff), where 2 staves grant 2 distinct spell schools!
                if (setIndex == 1 &&
                    string.Equals(prof.PrimaryWeaponStyle, prof.SecondaryWeaponStyle, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(style, "NavigatorStaff", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(style, "PsykerStaff", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // In Full-Optimize mode, temporarily clear removable SecondaryHand (and PrimaryHand for dual-2H Tech-Priests)
                // BEFORE testing pSlot.CanInsertItem(item), so an old Shield in SecondaryHand NEVER blocks equipping a 2H weapon
                // into PrimaryHand (fixes Abelard empty-mainhand + Shield!), and Tech-Priests never deadlock!
                bool isDual2HSet = StyleAllowsTwoHandedOffhand(style);
                ItemEntity savedPrimary = null;
                ItemEntity savedSecondary = null;
                if (!fillEmptyOnly)
                {
                    HandSlot sSlotPre = hs.SecondaryHand;
                    if (isDual2HSet && pSlot.HasItem && pSlot.CanRemoveItem())
                    {
                        savedPrimary = pSlot.MaybeItem;
                        savedPrimaryMap[hs] = savedPrimary;
                        try { pSlot.RemoveItem(false, false); } catch { }
                    }
                    if (sSlotPre != null && sSlotPre.HasItem && sSlotPre.CanRemoveItem())
                    {
                        savedSecondary = sSlotPre.MaybeItem;
                        savedSecondaryMap[hs] = savedSecondary;
                        try { sSlotPre.RemoveItem(false, false); } catch { }
                    }
                }

                // For Set 2 Staff casters, record Set 1's staff Blueprint GUID so Set 2 picks a DIFFERENT spell-school staff
                string set1StaffBpGuid = null;
                if (setIndex == 1 &&
                    (string.Equals(style, "NavigatorStaff", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(style, "PsykerStaff", StringComparison.OrdinalIgnoreCase)))
                {
                    HandsEquipmentSet hs0 = body.HandsEquipmentSets[0];
                    if (hs0 != null && hs0.PrimaryHand != null && hs0.PrimaryHand.MaybeItem != null &&
                        hs0.PrimaryHand.MaybeItem.Blueprint != null)
                    {
                        set1StaffBpGuid = hs0.PrimaryHand.MaybeItem.Blueprint.AssetGuid;
                    }
                }

                for (int pIdx = 0; pIdx < pool.Count; pIdx++)
                {
                    ItemEntity item = pool[pIdx];
                    if (claimedItems.Contains(item)) continue;
                    ItemEntityWeapon weap = item as ItemEntityWeapon;
                    if (weap == null || weap.Blueprint == null) continue;
                    if (weap.IsShield || weap.Blueprint.IsNatural) continue;
                    if (!string.IsNullOrEmpty(set1StaffBpGuid) &&
                        string.Equals(weap.Blueprint.AssetGuid, set1StaffBpGuid, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    bool isCur = (pSlot.MaybeItem == item || savedPrimary == item);
                    if (pSlot.MaybeItem != item)
                    {
                        try
                        {
                            if (!pSlot.CanInsertItem(item)) continue;
                        }
                        catch
                        {
                            continue;
                        }
                    }

                    UnitCapabilities caps = (capsMap != null && capsMap.ContainsKey(u)) ? capsMap[u] : null;
                    float score = ScorePrimaryWeapon(caps, prof, style, weap);
                    if (score <= -150f) continue; // refuse blatantly off-role weapons (e.g. melee on pure sniper, Death Cult on Abelard)
                    if (isCur) score += 5f;

                    primaryCands.Add(new WeaponCandidate
                    {
                        Unit = u,
                        Profile = prof,
                        HandSet = hs,
                        SetIndex = setIndex,
                        Item = item,
                        Score = score,
                        IsCurrentItem = isCur
                    });
                }
            }

            primaryCands.Sort(delegate(WeaponCandidate a, WeaponCandidate b)
            {
                int cmp = b.Score.CompareTo(a.Score);
                if (cmp != 0) return cmp;
                return b.Profile.RolePriority.CompareTo(a.Profile.RolePriority);
            });

            ReorderCandidatesByHungarian(
                primaryCands,
                delegate(WeaponCandidate c) { return (object)c.HandSet; },
                delegate(WeaponCandidate c) { return (object)c.Item; },
                delegate(WeaponCandidate c) { return c.Score; },
                delegate(WeaponCandidate c) { return c.Profile != null ? c.Profile.RolePriority : 0; });

            HashSet<HandsEquipmentSet> assignedPrimary = new HashSet<HandsEquipmentSet>();
            for (int i = 0; i < primaryCands.Count; i++)
            {
                WeaponCandidate c = primaryCands[i];
                if (assignedPrimary.Contains(c.HandSet) || claimedItems.Contains(c.Item)) continue;

                HandSlot pSlot = c.HandSet.PrimaryHand;
                if (pSlot.MaybeItem == c.Item)
                {
                    assignedPrimary.Add(c.HandSet);
                    claimedItems.Add(c.Item);
                    continue;
                }

                // If inserting a 2H weapon and PrimaryHand cannot accept it while SecondaryHand is occupied,
                // clear SecondaryHand first (preserves Pasqal's 2H Rifle + 2H Omnissian Axe dual setup!)
                ItemEntityWeapon weap = c.Item as ItemEntityWeapon;
                if (weap != null && weap.Blueprint != null && weap.Blueprint.IsTwoHanded)
                {
                    HandSlot sSlot = c.HandSet.SecondaryHand;
                    bool canInsertAsIs = false;
                    try { canInsertAsIs = pSlot.CanInsertItem(c.Item); } catch { }
                    if (!canInsertAsIs && sSlot != null && sSlot.HasItem)
                    {
                        if (!sSlot.CanRemoveItem()) continue;
                        try { sSlot.RemoveItem(false, false); } catch { }
                    }
                }

                string label = setIndex == 0 ? "Weapon1-Main" : "Weapon2-Main";
                if (TrySafeEquip(c.Unit, pSlot, c.Item, label))
                {
                    assignedPrimary.Add(c.HandSet);
                    claimedItems.Add(c.Item);
                    swaps++;
                }
            }

            // Restore any temporarily cleared PrimaryHand if global assignment did not assign a replacement
            foreach (KeyValuePair<HandsEquipmentSet, ItemEntity> kv in savedPrimaryMap)
            {
                HandsEquipmentSet hs = kv.Key;
                ItemEntity orig = kv.Value;
                if (hs == null || hs.PrimaryHand == null || hs.PrimaryHand.HasItem || orig == null || claimedItems.Contains(orig)) continue;
                try
                {
                    if (hs.PrimaryHand.CanInsertItem(orig))
                    {
                        hs.PrimaryHand.InsertItem(orig, false);
                        claimedItems.Add(orig);
                    }
                }
                catch { }
            }

            // Off-Hand (SecondaryHand) Pass for one-handed primary weapons (Shields / Dual Melee / Dual Pistol / Sword+Pistol)
            List<WeaponCandidate> offCands = new List<WeaponCandidate>();
            for (int uIdx = 0; uIdx < group.Count; uIdx++)
            {
                BaseUnitEntity u = group[uIdx];
                if (u == null || u.IsPet || u.Body == null) continue;
                PartUnitBody body = u.Body;
                if (body.HandsEquipmentSets == null || body.HandsEquipmentSets.Count <= setIndex) continue;
                if (!IsWeaponSetUsable(u, setIndex)) continue;

                HandsEquipmentSet hs = body.HandsEquipmentSets[setIndex];
                if (hs == null || hs.IsOverridePrimaryHand || hs.IsOverrideSecondaryHand) continue;

                HandSlot pSlot = hs.PrimaryHand;
                HandSlot sSlot = hs.SecondaryHand;
                // NOTE: On inactive Weapon Set 2, sSlot.Active is FALSE while Set 1 is selected; check Disabled only!
                if (sSlot == null || sSlot.Disabled) continue;
                if (fillEmptyOnly && sSlot.HasItem) continue;
                if (sSlot.HasItem && !sSlot.CanRemoveItem()) continue;

                GearProfile prof = profiles[u];
                string style = setIndex == 0 ? prof.PrimaryWeaponStyle : prof.SecondaryWeaponStyle;

                // Explicitly skip Weapon Set 2 if style is "None" or empty (e.g. Stella only needs Set 1 Hammers!)
                if (string.IsNullOrEmpty(style) || string.Equals(style, "None", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (!StyleWantsOffhand(style)) continue;

                bool allowTwoHandedOffhand = StyleAllowsTwoHandedOffhand(style);

                // Never equip a Shield or off-hand weapon into a set whose PrimaryHand is empty
                // (except dual-2H Tech-Priests/Space Marines whose SecondaryHand is an independent weapon slot!)
                if (!allowTwoHandedOffhand && (pSlot == null || !pSlot.HasItem)) continue;

                // Skip if PrimaryHand holds a 2-handed weapon (unless style allows 2H off-hand, e.g. Pasqal's Omnissian Axe,
                // OR unit has Shotgun Mastery / CarryShotgunInOneHand for a 2H Shotgun!)
                ItemEntityWeapon mainWeap = pSlot != null ? (pSlot.MaybeItem as ItemEntityWeapon) : null;
                bool canCarryShotgunOneHand = false;
                try { canCarryShotgunOneHand = (u.Features != null && u.Features.CarryShotgunInOneHand.Value); } catch { }
                bool mainIsOneHandedShotgun = canCarryShotgunOneHand && mainWeap != null && mainWeap.Blueprint != null &&
                    mainWeap.Blueprint.Classification == WeaponClassification.Shotgun;
                if (!allowTwoHandedOffhand && mainWeap != null &&
                    (mainWeap.HoldInTwoHands || (!mainIsOneHandedShotgun && mainWeap.Blueprint != null && mainWeap.Blueprint.IsTwoHanded)))
                {
                    continue;
                }

                bool canOverrideShieldPlacement = false;
                try { canOverrideShieldPlacement = (u.Features != null && u.Features.OverrideShieldWeaponSetsPlacement.Value); } catch { }

                bool otherSetHas2H = false;
                for (int o = 0; o < Math.Min(2, body.HandsEquipmentSets.Count); o++)
                {
                    if (o == setIndex) continue;
                    if (!IsWeaponSetUsable(u, o)) continue;
                    HandsEquipmentSet ohs = body.HandsEquipmentSets[o];
                    if (ohs == null || ohs.PrimaryHand == null) continue;
                    ItemEntityWeapon ow = ohs.PrimaryHand.MaybeItem as ItemEntityWeapon;
                    if (ow == null) continue;
                    bool owIsOneHandShotgun = canCarryShotgunOneHand && ow.Blueprint != null &&
                        ow.Blueprint.Classification == WeaponClassification.Shotgun;
                    if (ow.HoldInTwoHands || (!owIsOneHandShotgun && ow.Blueprint != null && ow.Blueprint.IsTwoHanded))
                    {
                        otherSetHas2H = true;
                        break;
                    }
                }

                for (int pIdx = 0; pIdx < pool.Count; pIdx++)
                {
                    ItemEntity item = pool[pIdx];
                    if (claimedItems.Contains(item)) continue;

                    bool isShield = (item is ItemEntityShield);
                    ItemEntityWeapon offWeap = item as ItemEntityWeapon;
                    if (!isShield)
                    {
                        if (offWeap == null || offWeap.Blueprint == null) continue;
                        if (offWeap.Blueprint.IsNatural) continue;
                        if (offWeap.Blueprint.IsTwoHanded && !allowTwoHandedOffhand) continue;
                        if (offWeap.IsShield) isShield = true;
                    }

                    // CRITICAL Owlcat DLC2 engine rule: HandSlot.OnItemInserted calls ClearForShieldInOtherSet()
                    // whenever a Shield is equipped in ANY set, which WIPES OUT any 2-handed weapon in the OTHER set!
                    // Exempt units with Shield Mastery (OverrideShieldWeaponSetsPlacement), which skips ClearForShieldInOtherSet.
                    if (isShield && otherSetHas2H && !canOverrideShieldPlacement) continue;

                    bool isCur = (sSlot.MaybeItem == item);
                    if (!isCur)
                    {
                        try
                        {
                            if (!sSlot.CanInsertItem(item)) continue;
                        }
                        catch
                        {
                            continue;
                        }
                    }

                    UnitCapabilities offCaps = (capsMap != null && capsMap.ContainsKey(u)) ? capsMap[u] : null;
                    float score = ScoreOffhandItem(offCaps, prof, style, item, isShield);
                    if (score <= -100f) continue;
                    if (isCur) score += 5f;

                    offCands.Add(new WeaponCandidate
                    {
                        Unit = u,
                        Profile = prof,
                        HandSet = hs,
                        SetIndex = setIndex,
                        Item = item,
                        Score = score,
                        IsCurrentItem = isCur
                    });
                }
            }

            offCands.Sort(delegate(WeaponCandidate a, WeaponCandidate b)
            {
                int cmp = b.Score.CompareTo(a.Score);
                if (cmp != 0) return cmp;
                return b.Profile.RolePriority.CompareTo(a.Profile.RolePriority);
            });

            ReorderCandidatesByHungarian(
                offCands,
                delegate(WeaponCandidate c) { return (object)c.HandSet; },
                delegate(WeaponCandidate c) { return (object)c.Item; },
                delegate(WeaponCandidate c) { return c.Score; },
                delegate(WeaponCandidate c) { return c.Profile != null ? c.Profile.RolePriority : 0; });

            HashSet<HandsEquipmentSet> assignedOff = new HashSet<HandsEquipmentSet>();
            for (int i = 0; i < offCands.Count; i++)
            {
                WeaponCandidate c = offCands[i];
                if (assignedOff.Contains(c.HandSet) || claimedItems.Contains(c.Item)) continue;

                HandSlot sSlot = c.HandSet.SecondaryHand;
                if (sSlot.MaybeItem == c.Item)
                {
                    assignedOff.Add(c.HandSet);
                    claimedItems.Add(c.Item);
                    continue;
                }

                string label = setIndex == 0 ? "Weapon1-Off" : "Weapon2-Off";
                if (TrySafeEquip(c.Unit, sSlot, c.Item, label))
                {
                    assignedOff.Add(c.HandSet);
                    claimedItems.Add(c.Item);
                    swaps++;
                }
            }

            // Restore any temporarily cleared SecondaryHand if PrimaryHand is valid (or dual-2H), no off-hand was assigned, and orig is unclaimed
            foreach (KeyValuePair<HandsEquipmentSet, ItemEntity> kv in savedSecondaryMap)
            {
                HandsEquipmentSet hs = kv.Key;
                ItemEntity orig = kv.Value;
                if (hs == null || hs.SecondaryHand == null || hs.SecondaryHand.HasItem || orig == null || claimedItems.Contains(orig)) continue;
                if (hs.PrimaryHand == null || !hs.PrimaryHand.HasItem) continue;
                try
                {
                    if (hs.SecondaryHand.CanInsertItem(orig))
                    {
                        hs.SecondaryHand.InsertItem(orig, false);
                        claimedItems.Add(orig);
                    }
                }
                catch { }
            }

            // Sanity cleanup: NEVER leave a standard weapon set with an empty PrimaryHand + an orphaned Shield/Off-hand item
            if (!fillEmptyOnly)
            {
                for (int uIdx = 0; uIdx < group.Count; uIdx++)
                {
                    BaseUnitEntity u = group[uIdx];
                    if (u == null || u.IsPet || u.Body == null || u.Body.HandsEquipmentSets == null || u.Body.HandsEquipmentSets.Count <= setIndex) continue;
                    GearProfile prof = profiles[u];
                    string st = setIndex == 0 ? prof.PrimaryWeaponStyle : prof.SecondaryWeaponStyle;
                    if (StyleAllowsTwoHandedOffhand(st)) continue;
                    HandsEquipmentSet hs = u.Body.HandsEquipmentSets[setIndex];
                    if (hs == null || hs.PrimaryHand == null || hs.SecondaryHand == null) continue;
                    if (!hs.PrimaryHand.HasItem && hs.SecondaryHand.HasItem && hs.SecondaryHand.CanRemoveItem())
                    {
                        try { hs.SecondaryHand.RemoveItem(false, false); } catch { }
                    }
                }
            }

            return swaps;
        }

        private static bool TrySafeEquip(BaseUnitEntity unit, ItemSlot targetSlot, ItemEntity item, string slotLabel)
        {
            if (unit == null || unit.Body == null || targetSlot == null || item == null) return false;
            if (!MatchesSlotBlueprintType(unit.Body, targetSlot, item)) return false;
            try
            {
                // Detach from any previous holding slot cleanly first
                if (item.HoldingSlot != null && item.HoldingSlot != targetSlot)
                {
                    if (!item.HoldingSlot.CanRemoveItem()) return false;
                    item.HoldingSlot.RemoveItem(false, false);
                }

                if (!targetSlot.CanInsertItem(item)) return false;

                string prevName = targetSlot.MaybeItem != null ? targetSlot.MaybeItem.Name : "(Empty)";
                targetSlot.InsertItem(item, false);
                AddLog(string.Format("{0} [{1}]: {2} -> {3}", unit.CharacterName, slotLabel, prevName, item.Name));
                return true;
            }
            catch (Exception ex)
            {
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Warning(string.Format("AutoEquip skip {0} [{1}] {2}: {3}",
                        unit.CharacterName, slotLabel, item.Name, ex.Message));
                }
                return false;
            }
        }

        private static float GetBisBonus(GearProfile prof, ItemEntity item)
        {
            if (prof == null || prof.BisItems == null || item == null || item.Blueprint == null) return 0f;
            string bpName = item.Blueprint.name ?? "";
            for (int i = 0; i < prof.BisItems.Count; i++)
            {
                if (string.Equals(bpName, prof.BisItems[i], StringComparison.OrdinalIgnoreCase))
                {
                    // Rank 0 gets +2000, Rank 1 gets +1970, etc. (guarantees forum BiS order & conflict winner!)
                    return Math.Max(1200f, 2000f - i * 30f);
                }
            }
            return 0f;
        }

        private static float GetRarityBonus(ItemEntity item)
        {
            if (item == null || item.Blueprint == null) return 0f;
            switch (item.Blueprint.Rarity)
            {
                case BlueprintItem.ItemRarity.Unique: return 140f;
                case BlueprintItem.ItemRarity.Quest: return 120f;
                case BlueprintItem.ItemRarity.Pattern: return 65f;
                case BlueprintItem.ItemRarity.Common: return 20f;
                default: return 0f;
            }
        }

        private static float GetKeywordBonus(GearProfile prof, ItemEntity item)
        {
            if (prof == null || prof.StatKeywords == null || item == null || item.Blueprint == null) return 0f;
            string bpName = item.Blueprint.name ?? "";
            float bonus = 0f;
            for (int i = 0; i < prof.StatKeywords.Count; i++)
            {
                string kw = prof.StatKeywords[i];
                if (!string.IsNullOrEmpty(kw) && bpName.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    bonus += Math.Max(18f, 65f - i * 4f);
                }
            }
            return Math.Min(bonus, 220f);
        }

        private static float ScoreArmor(UnitCapabilities caps, GearProfile prof, ItemEntityArmor armor)
        {
            if (armor == null || armor.Blueprint == null) return -1000f;
            BlueprintItemArmor bp = armor.Blueprint;
            float bis = GetBisBonus(prof, armor);
            string pref = prof != null ? (prof.ArmorPreference ?? "Heavy") : "Heavy";
            WarhammerArmorCategory cat = bp.Category;

            // Dampen mismatched inherited BiS armor bonuses (e.g. Light Death Cult armors on Power-Armour Kibellah/Heinrix)
            if (string.Equals(pref, "Heavy", StringComparison.OrdinalIgnoreCase))
            {
                if (caps != null && caps.HasPowerArmourProf)
                {
                    if (cat == WarhammerArmorCategory.Light || cat == WarhammerArmorCategory.Medium) bis *= 0.1f;
                }
                else if (cat == WarhammerArmorCategory.Light)
                {
                    bis *= 0.15f;
                }
            }
            else if (string.Equals(pref, "LightDodge", StringComparison.OrdinalIgnoreCase))
            {
                if (cat == WarhammerArmorCategory.Heavy || cat == WarhammerArmorCategory.Power) bis *= 0.15f;
            }

            float score = bis + GetRarityBonus(armor) + GetKeywordBonus(prof, armor);

            // Hard semantic gate on armor (prevents Death Cult armor on Abelard & Psyker Breastplate on non-psykers!)
            // Gate ONLY: do not add reqBonus to armor score so a generic item with a keyword tag cannot jump over BiS/Power Armour.
            if (caps != null)
            {
                string tags = GetItemSemanticTags(armor);
                if (!string.IsNullOrEmpty(tags))
                {
                    float ignoredBonus;
                    if (!EvaluateHardRequirementTags(caps, tags, out ignoredBonus))
                    {
                        return -1000f;
                    }
                }
            }

            if (string.Equals(pref, "Heavy", StringComparison.OrdinalIgnoreCase))
            {
                if (cat == WarhammerArmorCategory.Power) score += (caps != null && caps.HasPowerArmourProf) ? 580f : 260f;
                else if (cat == WarhammerArmorCategory.Heavy) score += 200f;
                else if (cat == WarhammerArmorCategory.Medium) score += 90f;
                else if (cat == WarhammerArmorCategory.Light) score += 10f;

                score += bp.DamageDeflection * 35f + bp.DamageAbsorption * 4.5f;
            }
            else if (string.Equals(pref, "Psyker", StringComparison.OrdinalIgnoreCase))
            {
                if (cat == WarhammerArmorCategory.Light) score += 150f;
                else if (cat == WarhammerArmorCategory.Medium) score += 130f;
                else if (cat == WarhammerArmorCategory.Heavy) score += 30f;
                else if (cat == WarhammerArmorCategory.Power) score += 60f;

                score += bp.DamageDeflection * 20f + bp.DamageAbsorption * 3.5f;
            }
            else // LightDodge
            {
                if (cat == WarhammerArmorCategory.Light) score += 220f;
                else if (cat == WarhammerArmorCategory.Medium) score += 75f;
                else if (cat == WarhammerArmorCategory.Heavy) score -= 120f;
                else if (cat == WarhammerArmorCategory.Power) score -= 80f;

                score += bp.DamageAbsorption * 3.5f + bp.DamageDeflection * 15f;
            }

            score += bp.ProfitFactorCost * 1.5f;
            return score;
        }

        private static float ScorePetProtocol(ItemEntity item)
        {
            if (item == null || item.Blueprint == null) return -1000f;
            BlueprintItem bp = item.Blueprint;
            string n = bp.name ?? "";
            float score = 0f;

            // 1. Strict Rarity Tiering: Unique/Quest (Gold) >> Pattern (Green) >> Common
            switch (bp.Rarity)
            {
                case BlueprintItem.ItemRarity.Unique:  score += 900f; break;
                case BlueprintItem.ItemRarity.Quest:   score += 850f; break;
                case BlueprintItem.ItemRarity.Pattern: score += 250f; break;
                case BlueprintItem.ItemRarity.Common:  score += 60f;  break;
                default: break;
            }

            // 2. CargoVolumePercent is Owlcat's real item-tier indicator for Pet Protocols
            //    (Gold tier = 20%, Green tier = 15%, Starter = 5-10%): +45 per % gives Gold +225 over Green!
            score += bp.CargoVolumePercent * 45f;

            // 3. Gold icon sprite detection (e.g. Gold/Yellow/High-tier pet protocol icons)
            try
            {
                if (bp.Icon != null && !string.IsNullOrEmpty(bp.Icon.name))
                {
                    string iconName = bp.Icon.name;
                    if (iconName.IndexOf("Gold", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        iconName.IndexOf("Yellow", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        iconName.IndexOf("Orange", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        iconName.IndexOf("Keystone", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        score += 280f;
                    }
                }
            }
            catch
            {
            }

            // 4. Tie-breakers within the SAME tier (kept small so a 15% Green NEVER overtakes a 20% Gold!)
            score += bp.ProfitFactorCost * 2.5f;
            if (bp.ComponentsArray != null)
            {
                score += Math.Min(bp.ComponentsArray.Length, 8) * 8f;
            }
            if (bp.Rarity == BlueprintItem.ItemRarity.Pattern)
            {
                if (n.IndexOf("CH4", StringComparison.OrdinalIgnoreCase) >= 0) score += 60f;
                else if (n.IndexOf("CH3", StringComparison.OrdinalIgnoreCase) >= 0) score += 30f;
            }
            if (n.IndexOf("Glaito", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("KeystoneProtocol", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Dogmatic", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Iconoclast", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Hereticus", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                score += 65f;
            }
            return score;
        }

        private static UnitCapabilities BuildUnitCapabilities(BaseUnitEntity u, GearProfile prof)
        {
            UnitCapabilities c = new UnitCapabilities();
            if (u == null) return c;

            try
            {
                if (u.Progression != null)
                {
                    foreach (ValueTuple<BlueprintCareerPath, int> entry in u.Progression.AllCareerPaths)
                    {
                        BlueprintCareerPath path = entry.Item1;
                        if (path == null) continue;
                        string n = path.name ?? "";
                        if (n.IndexOf("Soldier", StringComparison.OrdinalIgnoreCase) >= 0) c.IsSoldier = true;
                        if (n.IndexOf("Fighter", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            n.IndexOf("Warrior", StringComparison.OrdinalIgnoreCase) >= 0) c.IsWarrior = true;
                        if (n.IndexOf("Leader", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            n.IndexOf("Officer", StringComparison.OrdinalIgnoreCase) >= 0) c.IsOfficer = true;
                        if (n.IndexOf("Adept", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            n.IndexOf("Operative", StringComparison.OrdinalIgnoreCase) >= 0) c.IsOperative = true;
                        if (n.IndexOf("Reaper", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            n.IndexOf("BladeDancer", StringComparison.OrdinalIgnoreCase) >= 0) c.IsBladeDancer = true;
                        if (n.IndexOf("Zealot", StringComparison.OrdinalIgnoreCase) >= 0) c.IsZealot = true;
                        if (n.IndexOf("Vanguard", StringComparison.OrdinalIgnoreCase) >= 0) c.IsVanguard = true;
                        if (n.IndexOf("Assassin", StringComparison.OrdinalIgnoreCase) >= 0) c.IsAssassin = true;
                        if (n.IndexOf("Veteran", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            n.IndexOf("ArchMilitant", StringComparison.OrdinalIgnoreCase) >= 0) c.IsArchMilitant = true;
                        if (n.IndexOf("Hunter", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            n.IndexOf("BountyHunter", StringComparison.OrdinalIgnoreCase) >= 0) c.IsBountyHunter = true;
                        if (n.IndexOf("Strategist", StringComparison.OrdinalIgnoreCase) >= 0) c.IsStrategist = true;
                        if (n.IndexOf("Tactician", StringComparison.OrdinalIgnoreCase) >= 0) c.IsTactician = true;
                        if (n.IndexOf("Executioner", StringComparison.OrdinalIgnoreCase) >= 0) c.IsExecutioner = true;
                        if (n.IndexOf("Overseer", StringComparison.OrdinalIgnoreCase) >= 0) c.IsOverseer = true;
                    }
                }

                if (u.Facts != null)
                {
                    bool requireActive = UnitHasAnyActiveNonItemFact(u);
                    foreach (EntityFact fact in u.Facts.List)
                    {
                        if (!IsRealLearnedUnitFact(fact, requireActive)) continue;
                        string fn = fact.Blueprint.name ?? "";
                        string fg = fact.Blueprint.AssetGuid ?? "";
                        if (!string.IsNullOrEmpty(fg))
                        {
                            c.LearnedFactGuids.Add(fg);
                        }

                        // Exclude DLC4 Miraculist talents & skill advancement PsykerLoreWarpAdvancement from Psyker detection!
                        // Default Stella (PsyRating1 only) stays non-Psyker, while Revan619/Psyker Stella (PsyRating2..4) unlocks Psyker relics.
                        bool isMiraculistFact = fn.IndexOf("Miraculist", StringComparison.OrdinalIgnoreCase) >= 0;
                        bool isLoreWarpSkill = fn.IndexOf("LoreWarp", StringComparison.OrdinalIgnoreCase) >= 0;
                        bool isPsyRating2to4 =
                            string.Equals(fg, "222a60a6bf4c442289378b037c186fde", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fg, "92e05f1a6eb34c44b39353f67bf56601", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fg, "d6a82ff97f524294b8323ce50c100a48", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fn, "PsyRating2", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fn, "PsyRating3", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fn, "PsyRating4", StringComparison.OrdinalIgnoreCase);
                        if ((!isMiraculistFact && !isLoreWarpSkill &&
                            (fn.IndexOf("Psyker", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             fn.IndexOf("Pyromancy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             fn.IndexOf("Sanctic", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             fn.IndexOf("Telepathy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             fn.IndexOf("Biomancy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             fn.IndexOf("Divination", StringComparison.OrdinalIgnoreCase) >= 0)) ||
                            isPsyRating2to4)
                            c.IsPsyker = true;
                        if (!isMiraculistFact && fn.IndexOf("Pyromancy", StringComparison.OrdinalIgnoreCase) >= 0)
                            c.IsPyromancer = true;
                        if (fn.IndexOf("Navigator", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("LidlessStare", StringComparison.OrdinalIgnoreCase) >= 0)
                            c.IsNavigator = true;
                        if (fn.IndexOf("DualWeapon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("TwoWeaponFighting", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            string.Equals(fg, "1b26e486d9974b9ca26d055413fb3e01", StringComparison.OrdinalIgnoreCase))
                            c.UsesDual = true;
                        if (string.Equals(fg, "5069a24051354e50a663da0125e19b02", StringComparison.OrdinalIgnoreCase) ||
                            fn.IndexOf("PowerArmour", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("PowerArmor", StringComparison.OrdinalIgnoreCase) >= 0)
                            c.HasPowerArmourProf = true;

                        // Origins & Faction Identities (verified against blueprints-pack.bbp *_Occupation GUIDs!)
                        // Strict origin-only check for Death Cult so DLC1 party buff BloodspunWebSpreads_Feature
                        // and ally buffs DeathCultAssassin_*_AllyBuff NEVER mark non-Kibellah party members as Death Cult!
                        if (string.Equals(fg, "9b090810169e4a42b22afd5995d3720d", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fg, "6d4c042a5a71482d87c6087fb0a3a245", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fn, "DeathCultAssassin_Occupation", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fn, "DeathCultAssassin_InnateAbility_Feature", StringComparison.OrdinalIgnoreCase))
                            c.IsDeathCult = true;
                        if (string.Equals(fg, "cd1baf99dad544168bbf4962b3389d94", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fg, "8ca6cc2ee71748ddab3513339cf05ad6", StringComparison.OrdinalIgnoreCase) ||
                            fn.IndexOf("ArbitratorOccupation", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("PublicSentencing", StringComparison.OrdinalIgnoreCase) >= 0)
                            c.IsArbitrator = true;
                        if (fn.IndexOf("TechPriest", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("Mechadendrite", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("MachineSpiritCommunion", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("Manipulus", StringComparison.OrdinalIgnoreCase) >= 0)
                            c.IsTechPriest = true;
                        if (string.Equals(fg, "d840a5dc947546e0b4ac939287191fd8", StringComparison.OrdinalIgnoreCase) ||
                            fn.IndexOf("MinistorumCrusader", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("MinistorumPriest", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("WarHymn", StringComparison.OrdinalIgnoreCase) >= 0)
                            c.IsMinistorumPriest = true;
                        if (string.Equals(fg, "00b183680643424abe015263aac81c5b", StringComparison.OrdinalIgnoreCase) ||
                            fn.IndexOf("Commissar_Occupation", StringComparison.OrdinalIgnoreCase) >= 0)
                            c.IsCommissar = true;
                        if (string.Equals(fg, "06180233245249eea90d222bb1c13f00", StringComparison.OrdinalIgnoreCase) ||
                            fn.IndexOf("Nobility_Occupation", StringComparison.OrdinalIgnoreCase) >= 0)
                            c.IsNoble = true;
                        if (string.Equals(fg, "962c310fd1664ae996c759e4d11a2d88", StringComparison.OrdinalIgnoreCase) ||
                            fn.IndexOf("NavyOfficer_Occupation", StringComparison.OrdinalIgnoreCase) >= 0)
                            c.IsNavyOfficer = true;
                        if (string.Equals(fg, "8fab55c9130a4ae0a745f4fa1674c5df", StringComparison.OrdinalIgnoreCase) ||
                            fn.IndexOf("Criminal_Occupation", StringComparison.OrdinalIgnoreCase) >= 0)
                            c.IsCrimeLord = true;
                        if (string.Equals(fg, "4b908491051a4f36b9703b95e048a5a3", StringComparison.OrdinalIgnoreCase) ||
                            fn.IndexOf("AstraMilitarum_Occupation", StringComparison.OrdinalIgnoreCase) >= 0)
                            c.IsAstraMilitarum = true;
                        if (fn.IndexOf("Miraculist", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("HaloFlare", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("ThunderousEcho", StringComparison.OrdinalIgnoreCase) >= 0)
                            c.IsZealot = true;

                        // Exact Owlcat Medikit_Item EquipmentRestrictionHasFacts check:
                        //   1afa19d04a904df4a76248b913421352 = MedicaeSkillsAdvancement
                        //   9aefa8d7db3349358e23b2106578353b = FieldMedic_Feature
                        //   37363b46061e46218f40e01ed81e9189 = CommonSkillTraining_MedicaeTalent
                        //   8b435fb7e4bb42d0951171f008bfd98a = ReaperTalent5Feature
                        if (string.Equals(fg, "1afa19d04a904df4a76248b913421352", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fg, "9aefa8d7db3349358e23b2106578353b", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fg, "37363b46061e46218f40e01ed81e9189", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fg, "8b435fb7e4bb42d0951171f008bfd98a", StringComparison.OrdinalIgnoreCase) ||
                            fn.IndexOf("MedicaeSkillsAdvancement", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("CommonSkillTraining_Medicae", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("FieldMedic", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            c.CanUseMedikit = true;
                        }
                    }
                }

                // Detect trained/invested Medicae specialists for S_MED skill gear prioritization
                try
                {
                    if (u.Skills != null && u.Skills.SkillMedicae != null && u.Skills.SkillMedicae.ModifiedValue >= 55)
                    {
                        c.HasHighMedicae = true;
                    }
                }
                catch
                {
                }

                // Cache permanent characteristic bonuses (item-independent) for mild accessory tie-refining
                c.PermStrBonus = GetPermanentAttrBonus(u, StatType.WarhammerStrength);
                c.PermTouBonus = GetPermanentAttrBonus(u, StatType.WarhammerToughness);
                c.PermAgiBonus = GetPermanentAttrBonus(u, StatType.WarhammerAgility);
                c.PermIntBonus = GetPermanentAttrBonus(u, StatType.WarhammerIntelligence);
                c.PermPerBonus = GetPermanentAttrBonus(u, StatType.WarhammerPerception);
                c.PermWpBonus  = GetPermanentAttrBonus(u, StatType.WarhammerWillpower);
                c.PermFelBonus = GetPermanentAttrBonus(u, StatType.WarhammerFellowship);

                // Inspect ACTUALLY EQUIPPED weapons & shields in Set 1 & Set 2!
                if (u.Body != null && u.Body.HandsEquipmentSets != null)
                {
                    int maxSets = Math.Min(2, u.Body.HandsEquipmentSets.Count);
                    for (int h = 0; h < maxSets; h++)
                    {
                        if (!IsWeaponSetUsable(u, h)) continue;
                        HandsEquipmentSet hs = u.Body.HandsEquipmentSets[h];
                        if (hs == null) continue;
                        ItemEntity pItem = hs.PrimaryHand != null ? hs.PrimaryHand.MaybeItem : null;
                        ItemEntity sItem = hs.SecondaryHand != null ? hs.SecondaryHand.MaybeItem : null;

                        InspectEquippedWeapon(c, pItem, h == 0);
                        InspectEquippedWeapon(c, sItem, h == 0);

                        ItemEntityWeapon pW = pItem as ItemEntityWeapon;
                        ItemEntityWeapon sW = sItem as ItemEntityWeapon;
                        if (pW != null && sW != null && pW.Blueprint != null && sW.Blueprint != null &&
                            !pW.HoldInTwoHands && !sW.IsShield && !pW.Blueprint.IsNatural && !sW.Blueprint.IsNatural)
                        {
                            c.UsesDual = true;
                            bool pIsStaff = IsCasterStaffBlueprint(pW.Blueprint);
                            bool sIsStaff = IsCasterStaffBlueprint(sW.Blueprint);
                            if (pW.Blueprint.IsMelee && !pIsStaff && sW.Blueprint.IsMelee && !sIsStaff)
                            {
                                c.UsesDualMelee = true;
                            }
                            if (pW.Blueprint.IsRanged && sW.Blueprint.IsRanged)
                            {
                                c.UsesDualPistol = true;
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            // Fallback from profile style if a weapon set was empty
            if (!c.PrimaryIsMelee && !c.PrimaryIsRanged && prof != null)
            {
                string st = prof.PrimaryWeaponStyle ?? "";
                if (st.IndexOf("Melee", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    st.IndexOf("Sword", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    c.PrimaryIsMelee = true;
                    c.HasAnyMelee = true;
                }
                else if (st.IndexOf("Staff", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    c.PrimaryIsRanged = true;
                    c.HasAnyRanged = true;
                }
                if (st.IndexOf("Shotgun", StringComparison.OrdinalIgnoreCase) >= 0) { c.UsesShotgun = true; c.UsesArea = true; }
                if (st.IndexOf("GrenadeLauncher", StringComparison.OrdinalIgnoreCase) >= 0) { c.UsesGrenadeLauncher = true; c.UsesArea = true; }
                if (st.IndexOf("Bolter", StringComparison.OrdinalIgnoreCase) >= 0) c.UsesBolter = true;
                if (st.IndexOf("Plasma", StringComparison.OrdinalIgnoreCase) >= 0) c.UsesPlasma = true;
                if (st.IndexOf("Flamer", StringComparison.OrdinalIgnoreCase) >= 0 || st.IndexOf("Melta", StringComparison.OrdinalIgnoreCase) >= 0) { c.UsesFlamer = true; c.UsesMelta = true; c.UsesArea = true; }
                if (st.IndexOf("Hammer", StringComparison.OrdinalIgnoreCase) >= 0) { c.PrimaryIsMelee = true; c.HasAnyMelee = true; c.UsesArea = true; }
                if (st.IndexOf("Sniper", StringComparison.OrdinalIgnoreCase) >= 0) c.UsesSniper = true;
                if (st.IndexOf("Pistol", StringComparison.OrdinalIgnoreCase) >= 0) c.UsesPistol = true;
                if (st.IndexOf("Shield", StringComparison.OrdinalIgnoreCase) >= 0) c.UsesShield = true;
                if (string.Equals(st, "DualMelee", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(st, "BluntHammer", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(st, "ForceSword", StringComparison.OrdinalIgnoreCase))
                {
                    c.UsesDual = true;
                    c.UsesDualMelee = true;
                }
                if (string.Equals(st, "DualPistol", StringComparison.OrdinalIgnoreCase))
                {
                    c.UsesDual = true;
                    c.UsesDualPistol = true;
                }
            }
            if (c.UsesGrenadeLauncher || c.UsesShotgun || c.UsesFlamer || c.UsesMelta || c.IsZealot || c.IsNavigator)
            {
                c.UsesArea = true;
            }

            return c;
        }

        private static bool IsCasterStaffBlueprint(BlueprintItemWeapon bp)
        {
            if (bp == null) return false;
            string bpName = bp.name ?? "";
            return bp.Classification == WeaponClassification.PsykerStaff ||
                   bp.Classification == WeaponClassification.NavigatorStaff ||
                   bpName.IndexOf("Staff", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void InspectEquippedWeapon(UnitCapabilities c, ItemEntity item, bool isPrimarySet)
        {
            if (item == null) return;
            if (item is ItemEntityShield)
            {
                c.UsesShield = true;
                return;
            }
            ItemEntityWeapon w = item as ItemEntityWeapon;
            if (w == null || w.Blueprint == null) return;
            if (w.IsShield)
            {
                c.UsesShield = true;
                return;
            }

            BlueprintItemWeapon bp = w.Blueprint;
            if (bp.IsNatural) return;

            // CRITICAL Owlcat engine fact: Psyker/Navigator Staves have WeaponCategory.Melee (bp.IsMelee == true)!
            // Never mark staff casters as melee or 2H weapon users, or Phase 3 scores MELEE_ONLY & S_PARRY gear highly on Cassia/Idira!
            if (IsCasterStaffBlueprint(bp))
            {
                return;
            }

            if (bp.IsMelee)
            {
                c.HasAnyMelee = true;
                if (isPrimarySet) c.PrimaryIsMelee = true;
            }
            if (bp.IsRanged)
            {
                c.HasAnyRanged = true;
                if (isPrimarySet) c.PrimaryIsRanged = true;
            }
            if (bp.IsTwoHanded || w.HoldInTwoHands) c.Uses2H = true;
            if (bp.RateOfFire >= 3 || bp.Classification == WeaponClassification.FullAuto) c.UsesBurst = true;

            if (bp.Classification == WeaponClassification.GrenadeLauncher) { c.UsesGrenadeLauncher = true; c.UsesArea = true; }
            if (bp.Classification == WeaponClassification.RangedArea ||
                bp.Classification == WeaponClassification.Shotgun ||
                bp.Family == WeaponFamily.Flame ||
                bp.Family == WeaponFamily.Melta)
                c.UsesArea = true;
            if (bp.Category == WeaponCategory.Heavy && bp.Classification != WeaponClassification.GrenadeLauncher) c.UsesHeavyWeap = true;
            if (bp.Category == WeaponCategory.Pistol || bp.Classification == WeaponClassification.Pistol) c.UsesPistol = true;
            if (bp.Classification == WeaponClassification.Shotgun) c.UsesShotgun = true;
            if (bp.Classification == WeaponClassification.SniperRifle) c.UsesSniper = true;
            if (bp.Classification == WeaponClassification.ArcRifle) c.UsesArc = true;

            if (bp.Family == WeaponFamily.Bolt) c.UsesBolter = true;
            if (bp.Family == WeaponFamily.Plasma) c.UsesPlasma = true;
            if (bp.Family == WeaponFamily.Flame) c.UsesFlamer = true;
            if (bp.Family == WeaponFamily.Melta) c.UsesMelta = true;
            if (bp.Family == WeaponFamily.Laser) c.UsesLas = true;
            if (bp.Family == WeaponFamily.Force) c.UsesForce = true;
        }

        private static string TryLookupLocalizedTags(Kingmaker.Localization.LocalizedString loc)
        {
            if (loc == null || _itemDescTags == null || _itemDescTags.Count == 0) return null;
            string tags;
            string key = loc.Key;
            if (!string.IsNullOrEmpty(key) && _itemDescTags.TryGetValue(key, out tags))
            {
                return tags;
            }
            if (loc.Shared != null && loc.Shared.String != null)
            {
                string skey = loc.Shared.String.Key;
                if (!string.IsNullOrEmpty(skey) && _itemDescTags.TryGetValue(skey, out tags))
                {
                    return tags;
                }
            }
            return null;
        }

        private static void AppendTagCsv(StringBuilder sb, string csv)
        {
            if (string.IsNullOrEmpty(csv)) return;
            if (sb.Length > 0 && sb[sb.Length - 1] != ',') sb.Append(',');
            sb.Append(csv);
        }

        private static string GetItemSemanticTags(ItemEntity item)
        {
            if (item == null || item.Blueprint == null) return "";
            try
            {
                StringBuilder combined = new StringBuilder();

                // 1. Exact Blueprint AssetGuid override (100% language-independent, catches SharedString & name-gated items!)
                if (_itemDescTags != null && !string.IsNullOrEmpty(item.Blueprint.AssetGuid))
                {
                    string bpTags;
                    if (_itemDescTags.TryGetValue("bp:" + item.Blueprint.AssetGuid, out bpTags))
                    {
                        AppendTagCsv(combined, bpTags);
                    }
                }

                // 2. Direct LocalizedDescription key lookup
                string direct = TryLookupLocalizedTags(item.Blueprint.LocalizedDescription);
                AppendTagCsv(combined, direct);

                // 3. Attached AddFactToEquipmentWielder feature descriptions
                if (item.Blueprint.ComponentsArray != null)
                {
                    for (int i = 0; i < item.Blueprint.ComponentsArray.Length; i++)
                    {
                        AddFactToEquipmentWielder af = item.Blueprint.ComponentsArray[i] as AddFactToEquipmentWielder;
                        if (af != null && af.Fact != null)
                        {
                            string factTags = TryLookupLocalizedTags(af.Fact.LocalizedDescription);
                            AppendTagCsv(combined, factTags);
                        }
                    }
                }

                if (combined.Length > 0)
                {
                    return combined.ToString();
                }

                // 4. Fallback for future patches/modded items not in item_tags.json: inspect live localized Description (EN + ZH)
                string desc = item.Description ?? "";
                if (string.IsNullOrEmpty(desc)) return "";
                StringBuilder sb = new StringBuilder();
                if (desc.IndexOf("Run and Gun", StringComparison.OrdinalIgnoreCase) >= 0 || desc.IndexOf("奔袭射击", StringComparison.Ordinal) >= 0)
                    sb.Append("REQ_SOLDIER,RANGED_ONLY,");
                if (desc.IndexOf("psychic power", StringComparison.OrdinalIgnoreCase) >= 0 || desc.IndexOf("psy rating", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    desc.IndexOf("灵能能力", StringComparison.Ordinal) >= 0 || desc.IndexOf("灵能等级", StringComparison.Ordinal) >= 0)
                    sb.Append("REQ_PSYKER,");
                if (desc.IndexOf("Navigator power", StringComparison.OrdinalIgnoreCase) >= 0 || desc.IndexOf("导航者能力", StringComparison.Ordinal) >= 0)
                    sb.Append("REQ_NAVIGATOR,");
                if (desc.IndexOf("Death Cult", StringComparison.OrdinalIgnoreCase) >= 0 || desc.IndexOf("bloodblessed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    desc.IndexOf("拜死教", StringComparison.Ordinal) >= 0 || desc.IndexOf("死亡教派", StringComparison.Ordinal) >= 0)
                    sb.Append("REQ_DEATHCULT,");
                if (desc.IndexOf("using a medikit", StringComparison.OrdinalIgnoreCase) >= 0 || desc.IndexOf("using any medikit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    desc.IndexOf("uses a medikit", StringComparison.OrdinalIgnoreCase) >= 0 || desc.IndexOf("使用医疗包", StringComparison.Ordinal) >= 0)
                    sb.Append("REQ_MEDIKIT,S_MED,");
                bool hasZhRanged = desc.IndexOf("远程攻击", StringComparison.Ordinal) >= 0 || desc.IndexOf("远程武器", StringComparison.Ordinal) >= 0 ||
                                   desc.IndexOf("后坐力", StringComparison.Ordinal) >= 0 ||
                                   desc.IndexOf("ranged attack", StringComparison.OrdinalIgnoreCase) >= 0 || desc.IndexOf("ranged weapon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                   desc.IndexOf("recoil", StringComparison.OrdinalIgnoreCase) >= 0;
                bool hasZhMelee = desc.IndexOf("近战攻击", StringComparison.Ordinal) >= 0 || desc.IndexOf("近战武器", StringComparison.Ordinal) >= 0 ||
                                  desc.IndexOf("melee attack", StringComparison.OrdinalIgnoreCase) >= 0 || desc.IndexOf("melee weapon", StringComparison.OrdinalIgnoreCase) >= 0;
                if (hasZhRanged && !hasZhMelee) sb.Append("RANGED_ONLY,");
                else if (hasZhMelee && !hasZhRanged) sb.Append("MELEE_ONLY,");
                return sb.ToString();
            }
            catch
            {
                return "";
            }
        }

        private static bool EvaluateHardRequirementTags(UnitCapabilities caps, string tags, out float bonus)
        {
            bonus = 0f;
            if (caps == null || string.IsNullOrEmpty(tags)) return true;

            // Archetype Hard Requirements
            if (HasTag(tags, "REQ_SOLDIER"))      { if (!caps.IsSoldier) return false;      bonus += 240f; }
            if (HasTag(tags, "REQ_WARRIOR"))      { if (!caps.IsWarrior) return false;      bonus += 220f; }
            if (HasTag(tags, "REQ_OFFICER"))      { if (!caps.IsOfficer) return false;      bonus += 240f; }
            if (HasTag(tags, "REQ_OPERATIVE"))    { if (!caps.IsOperative) return false;    bonus += 220f; }
            if (HasTag(tags, "REQ_BLADEDANCER"))  { if (!caps.IsBladeDancer) return false;  bonus += 240f; }
            if (HasTag(tags, "REQ_ZEALOT"))       { if (!caps.IsZealot) return false;       bonus += 260f; }
            if (HasTag(tags, "REQ_VANGUARD"))     { if (!caps.IsVanguard) return false;     bonus += 240f; }
            if (HasTag(tags, "REQ_ASSASSIN"))     { if (!caps.IsAssassin) return false;     bonus += 240f; }
            if (HasTag(tags, "REQ_ARCHMILITANT")) { if (!caps.IsArchMilitant) return false; bonus += 240f; }
            if (HasTag(tags, "REQ_BOUNTYHUNTER")) { if (!caps.IsBountyHunter) return false; bonus += 240f; }
            if (HasTag(tags, "REQ_STRATEGIST"))   { if (!caps.IsStrategist) return false;   bonus += 260f; }
            if (HasTag(tags, "REQ_TACTICIAN"))    { if (!caps.IsTactician) return false;    bonus += 240f; }
            if (HasTag(tags, "REQ_EXECUTIONER"))  { if (!caps.IsExecutioner) return false;  bonus += 240f; }
            if (HasTag(tags, "REQ_OVERSEER"))     { if (!caps.IsOverseer) return false;     bonus += 240f; }

            // Origin / Faction / Unique Capability Hard Requirements
            if (HasTag(tags, "REQ_PSYKER"))       { if (!caps.IsPsyker) return false;            bonus += 260f; }
            if (HasTag(tags, "REQ_NAVIGATOR"))    { if (!caps.IsNavigator) return false;         bonus += 300f; }
            if (HasTag(tags, "REQ_DEATHCULT"))    { if (!caps.IsDeathCult) return false;         bonus += 260f; }
            if (HasTag(tags, "REQ_MEDIKIT"))      { if (!caps.CanUseMedikit) return false;       bonus += 220f; }
            if (HasTag(tags, "REQ_ARBITRATOR"))   { if (!caps.IsArbitrator) return false;        bonus += 240f; }
            if (HasTag(tags, "REQ_TECHPRIEST"))   { if (!caps.IsTechPriest) return false;        bonus += 240f; }
            if (HasTag(tags, "REQ_PRIEST"))       { if (!caps.IsMinistorumPriest) return false;  bonus += 240f; }
            if (HasTag(tags, "REQ_COMMISSAR"))    { if (!caps.IsCommissar) return false;         bonus += 240f; }
            if (HasTag(tags, "REQ_NOBLE"))        { if (!caps.IsNoble) return false;             bonus += 240f; }
            if (HasTag(tags, "REQ_NAVY"))         { if (!caps.IsNavyOfficer) return false;       bonus += 240f; }
            if (HasTag(tags, "REQ_CRIMELORD"))    { if (!caps.IsCrimeLord) return false;         bonus += 240f; }
            if (HasTag(tags, "REQ_MILITARUM"))    { if (!caps.IsAstraMilitarum) return false;    bonus += 240f; }
            if (HasTag(tags, "REQ_SHIELD"))       { if (!caps.UsesShield) return false;          bonus += 200f; }

            // Optional specific ability/talent fact gate: REQ_FACT:guidA|guidB
            if (tags.IndexOf("REQ_FACT:", StringComparison.Ordinal) >= 0 &&
                caps.LearnedFactGuids != null && caps.LearnedFactGuids.Count > 0)
            {
                string[] parts = tags.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    string token = parts[i].Trim();
                    if (!token.StartsWith("REQ_FACT:", StringComparison.Ordinal)) continue;
                    string altsCsv = token.Substring(9);
                    if (string.IsNullOrEmpty(altsCsv)) continue;
                    string[] alts = altsCsv.Split('|');
                    bool anyMatch = false;
                    for (int a = 0; a < alts.Length; a++)
                    {
                        string g = alts[a].Trim();
                        if (!string.IsNullOrEmpty(g) && caps.LearnedFactGuids.Contains(g))
                        {
                            anyMatch = true;
                            break;
                        }
                    }
                    if (!anyMatch) return false;
                    bonus += 180f;
                }
            }

            return true;
        }

        private static bool HasTag(string tagCsv, string tag)
        {
            if (string.IsNullOrEmpty(tagCsv) || string.IsNullOrEmpty(tag)) return false;
            int idx = tagCsv.IndexOf(tag, StringComparison.Ordinal);
            if (idx < 0) return false;
            bool startOk = (idx == 0 || tagCsv[idx - 1] == ',');
            int end = idx + tag.Length;
            bool endOk = (end == tagCsv.Length || tagCsv[end] == ',');
            return startOk && endOk;
        }

        private static float ScoreAccessory(UnitCapabilities caps, GearProfile prof, ItemEntity item)
        {
            if (item == null || item.Blueprint == null) return -1000f;
            float bis = GetBisBonus(prof, item);
            float score = bis + GetRarityBonus(item) + GetKeywordBonus(prof, item);
            score += item.Blueprint.ProfitFactorCost * 2.2f;

            if (caps == null) return score;

            string tags = GetItemSemanticTags(item);
            if (string.IsNullOrEmpty(tags)) return score;

            // 1. Hard Archetype / Origin / Capability Requirements — IMMEDIATE REFUSAL if missing!
            //    (Prevents even a BiS entry from ever forcing an unusable archetype/origin/medikit item onto a unit!)
            float reqBonus;
            if (!EvaluateHardRequirementTags(caps, tags, out reqBonus))
            {
                return -1000f;
            }
            score += reqBonus;

            // 2. Combat Mode Compatibility (prevent Ranged-only gear on pure melee Abelard, or Malpian Shroud on ranged Solomorne!)
            if (HasTag(tags, "RANGED_ONLY"))
            {
                if (!caps.HasAnyRanged) score -= 650f;
                else if (!caps.PrimaryIsRanged) score -= 240f;
                else score += 130f;
            }
            if (HasTag(tags, "MELEE_ONLY"))
            {
                if (!caps.HasAnyMelee) score -= 650f;
                else if (!caps.PrimaryIsMelee) score -= 260f;
                else score += 130f;
            }

            // 3. Weapon-Family Compatibility (only reward weapon-specific items on characters actually wielding that weapon!)
            if (HasTag(tags, "W_SHOTGUN")) score += caps.UsesShotgun ? 200f : -450f;
            if (HasTag(tags, "W_BOLTER"))  score += caps.UsesBolter ? 200f : -450f;
            if (HasTag(tags, "W_PLASMA"))  score += caps.UsesPlasma ? 220f : -450f;
            if (HasTag(tags, "W_FLAMER"))  score += caps.UsesFlamer ? 200f : -450f;
            if (HasTag(tags, "W_MELTA"))   score += caps.UsesMelta ? 200f : -450f;
            if (HasTag(tags, "W_LAS"))     score += caps.UsesLas ? 180f : -400f;
            if (HasTag(tags, "W_SNIPER"))  score += caps.UsesSniper ? 200f : -450f;
            if (HasTag(tags, "W_PISTOL"))  score += caps.UsesPistol ? 200f : -450f;
            if (HasTag(tags, "W_HEAVY"))   score += caps.UsesHeavyWeap ? 200f : -450f;
            if (HasTag(tags, "W_SHIELD"))  score += caps.UsesShield ? 200f : -350f;
            if (HasTag(tags, "W_DUAL"))    score += caps.UsesDual ? 160f : -280f;
            if (HasTag(tags, "W_DUAL_MELEE"))
            {
                if (!caps.UsesDualMelee) return -1000f;
                score += 180f;
            }
            if (HasTag(tags, "W_DUAL_PISTOL"))
            {
                score += caps.UsesDualPistol ? 180f : -350f;
            }
            if (HasTag(tags, "W_2H"))      score += caps.Uses2H ? 130f : -240f;
            if (HasTag(tags, "W_BURST"))
            {
                bool pureBurst = !HasTag(tags, "W_SHIELD") &&
                                 !HasTag(tags, "S_STR") &&
                                 !HasTag(tags, "S_ARMOUR") &&
                                 !HasTag(tags, "S_PARRY");
                if (!caps.UsesBurst && pureBurst) return -1000f;
                score += caps.UsesBurst ? 180f : -520f;
            }
            if (HasTag(tags, "W_FORCE"))   score += caps.UsesForce ? 220f : -500f;
            if (HasTag(tags, "W_ARC"))     score += caps.UsesArc ? 220f : -450f;
            if (HasTag(tags, "W_AREA"))    score += caps.UsesArea ? 180f : -220f;

            // 4. Role & Stat Synergy Bonuses (with mild permanent stat-bonus refinement, max +60, never overriding BiS)
            string armorPref = prof != null ? (prof.ArmorPreference ?? "") : "";
            if (HasTag(tags, "S_PARRY"))   score += (caps.IsVanguard || caps.PrimaryIsMelee) ? 110f : -30f;
            if (HasTag(tags, "S_DODGE"))   score += ((string.Equals(armorPref, "LightDodge", StringComparison.OrdinalIgnoreCase) || caps.IsAssassin || caps.IsBladeDancer) ? 110f : 0f) + caps.PermAgiBonus * 3f;
            if (HasTag(tags, "S_ARMOUR"))  score += (string.Equals(armorPref, "Heavy", StringComparison.OrdinalIgnoreCase) || caps.IsVanguard) ? 110f : 0f;
            if (HasTag(tags, "S_TEMP_HP")) score += (caps.IsVanguard || caps.IsExecutioner || caps.PrimaryIsMelee) ? 120f : 0f;
            if (HasTag(tags, "S_DOT"))     score += (caps.IsExecutioner || caps.IsBladeDancer || caps.UsesFlamer || caps.IsPsyker) ? 120f : 15f;
            if (HasTag(tags, "S_CRIT"))    score += 45f;
            if (HasTag(tags, "S_RESOLVE")) score += ((caps.IsOfficer || caps.IsPsyker || caps.IsZealot || caps.IsStrategist || caps.IsTactician) ? 110f : 20f) + caps.PermFelBonus * 3f;
            if (HasTag(tags, "S_INIT"))    score += (caps.IsStrategist || caps.IsOfficer || caps.IsNavigator) ? 160f : 35f;
            if (HasTag(tags, "S_INT"))     score += ((caps.IsOperative || caps.UsesPlasma || caps.UsesArc) ? 90f : 0f) + caps.PermIntBonus * 4f;
            if (HasTag(tags, "S_STR"))     score += (caps.PrimaryIsMelee ? 90f : (caps.UsesHeavyWeap ? 55f : 0f)) + caps.PermStrBonus * 4f;
            if (HasTag(tags, "S_TOU"))     score += ((caps.IsVanguard || caps.PrimaryIsMelee) ? 80f : 15f) + caps.PermTouBonus * 4f;
            if (HasTag(tags, "S_WP"))      score += ((caps.IsPsyker || caps.IsNavigator || caps.IsZealot) ? 100f : 0f) + caps.PermWpBonus * 4f;
            if (HasTag(tags, "S_MED"))     score += caps.CanUseMedikit ? (caps.HasHighMedicae ? 140f : 90f) : -260f;
            if (HasTag(tags, "S_FIRE"))    score += (caps.IsPyromancer || caps.UsesFlamer || caps.UsesMelta || caps.IsExecutioner) ? 160f : -180f;

            return score;
        }

        private static float ScorePrimaryWeapon(UnitCapabilities caps, GearProfile prof, string style, ItemEntityWeapon weapon)
        {
            if (weapon == null || weapon.Blueprint == null) return -1000f;
            BlueprintItemWeapon bp = weapon.Blueprint;
            if (caps != null && bp.Family == WeaponFamily.Force && !caps.IsPsyker)
            {
                return -1000f;
            }

            // Hard semantic gate on weapons (prevents Death Cult swords on Abelard, etc.)
            // Gate ONLY: do not add reqBonus to weapon score so wording differences (e.g. Sanctified Staff mentioning "psyker"
            // vs Staff of Endless Flame saying "wielder") can NEVER override BiS priority & weapon power!
            if (caps != null)
            {
                string tags = GetItemSemanticTags(weapon);
                float ignoredBonus;
                if (!string.IsNullOrEmpty(tags) && !EvaluateHardRequirementTags(caps, tags, out ignoredBonus))
                {
                    return -1000f;
                }
            }

            float bis = GetBisBonus(prof, weapon);
            float avgDmg = (bp.WarhammerDamage + bp.WarhammerMaxDamage) * 0.5f;
            float basePower = avgDmg * 5f + bp.WarhammerPenetration * 1.6f + bp.DodgePenetration * 0.6f + bp.AdditionalHitChance * 1.0f;
            if (bp.RateOfFire > 1)
            {
                basePower += Math.Min(bp.RateOfFire, 12) * 14f;
            }
            basePower += GetRarityBonus(weapon) + GetKeywordBonus(prof, weapon) + bp.ProfitFactorCost * 1.5f;

            float fit = EvaluateWeaponStyleFit(style, bp, false);
            // Hard gate: NEVER allow high base damage / rarity to rescue a blatantly off-role weapon
            // (e.g. a 2H Sword must NEVER sneak into Cassia's NavigatorStaff slot!)
            if (fit <= -200f) return -1000f;
            return bis + basePower + fit;
        }

        private static float EvaluateWeaponStyleFit(string style, BlueprintItemWeapon bp, bool isOffhand)
        {
            WeaponFamily fam = bp.Family;
            WeaponCategory cat = bp.Category;
            WeaponClassification cls = bp.Classification;

            if (string.Equals(style, "BluntHammer", StringComparison.OrdinalIgnoreCase))
            {
                // Zealot / Stella requires bludgeoning weapons (Hammers / Mauls) to trigger Thunderous Echo & Zealous Throw!
                // Prefer 1H hammers in Set 1 so Stella can dual-wield two 1H hammers (Set 2 uses TwoHandedHammer!).
                if (!bp.IsMelee) return -600f;
                if (isOffhand && bp.IsTwoHanded) return -800f;
                bool isBluntClass = (cls == WeaponClassification.Hammer || cls == WeaponClassification.MaulOrHammer || cls == WeaponClassification.Maul);
                if (!isBluntClass)
                {
                    string bn = bp.name ?? "";
                    isBluntClass = (bn.IndexOf("Hammer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    bn.IndexOf("Maul", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    bn.IndexOf("Mace", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    bn.IndexOf("Sledge", StringComparison.OrdinalIgnoreCase) >= 0);
                }
                if (isBluntClass)
                {
                    if (isOffhand) return 400f;
                    return bp.IsTwoHanded ? 180f : 460f;
                }
                return -260f;
            }
            if (string.Equals(style, "TwoHandedHammer", StringComparison.OrdinalIgnoreCase))
            {
                if (!bp.IsMelee || !bp.IsTwoHanded || isOffhand) return -600f;
                if (cls == WeaponClassification.Hammer || cls == WeaponClassification.MaulOrHammer || cls == WeaponClassification.Maul)
                    return 450f;
                string bn = bp.name ?? "";
                if (bn.IndexOf("Hammer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    bn.IndexOf("Maul", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    bn.IndexOf("Mace", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    bn.IndexOf("Sledge", StringComparison.OrdinalIgnoreCase) >= 0)
                    return 450f;
                return -260f;
            }
            if (string.Equals(style, "GrenadeLauncher", StringComparison.OrdinalIgnoreCase))
            {
                if (!bp.IsRanged || isOffhand) return -600f;
                string bn = bp.name ?? "";
                if (cls == WeaponClassification.GrenadeLauncher ||
                    bn.IndexOf("GrenadeLauncher", StringComparison.OrdinalIgnoreCase) >= 0)
                    return 480f;
                return -600f;
            }
            if (string.Equals(style, "MeltaAndOmnissianAxe", StringComparison.OrdinalIgnoreCase))
            {
                if (!isOffhand)
                {
                    if (!bp.IsRanged) return -600f;
                    if (fam == WeaponFamily.Melta) return 380f;
                    if (cls == WeaponClassification.ArcRifle) return 260f;
                    if (fam == WeaponFamily.Plasma) return 240f;
                    return -220f;
                }
                string bn = bp.name ?? "";
                if (bn.IndexOf("OmnissiahAxe", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (bp.IsMelee && cls == WeaponClassification.Axe))
                    return 420f;
                return -500f;
            }
            if (string.Equals(style, "TwoHandedMelee", StringComparison.OrdinalIgnoreCase))
            {
                if (!bp.IsMelee) return -600f;
                float s = bp.IsTwoHanded ? 240f : 90f;
                if (fam == WeaponFamily.Power || fam == WeaponFamily.Chain || fam == WeaponFamily.Force ||
                    cls == WeaponClassification.MaulOrHammer || cls == WeaponClassification.Hammer || cls == WeaponClassification.Maul) s += 80f;
                return s;
            }
            if (string.Equals(style, "DualMelee", StringComparison.OrdinalIgnoreCase))
            {
                if (!bp.IsMelee) return -600f;
                if (bp.IsTwoHanded) return isOffhand ? -800f : 40f;
                float s = 230f;
                if (cls == WeaponClassification.Sword || fam == WeaponFamily.Blade || fam == WeaponFamily.Power || fam == WeaponFamily.Force) s += 80f;
                return s;
            }
            if (string.Equals(style, "SwordAndShield", StringComparison.OrdinalIgnoreCase))
            {
                if (!bp.IsMelee) return -600f;
                // Strictly require 1H weapon so Shield fits in off-hand (prevents 2H BiS weapons from blocking Shield Mastery builds)
                if (bp.IsTwoHanded) return -450f;
                return 240f + ((fam == WeaponFamily.Power || fam == WeaponFamily.Chain || cls == WeaponClassification.Sword || cls == WeaponClassification.MaulOrHammer) ? 80f : 0f);
            }
            if (string.Equals(style, "SwordAndPistol", StringComparison.OrdinalIgnoreCase))
            {
                if (!isOffhand)
                {
                    if (!bp.IsMelee || bp.IsTwoHanded) return -400f;
                    return 240f + ((fam == WeaponFamily.Power || fam == WeaponFamily.Chain || cls == WeaponClassification.Sword) ? 80f : 0f);
                }
                if (cat == WeaponCategory.Pistol || cls == WeaponClassification.Pistol)
                {
                    return 250f + (fam == WeaponFamily.Bolt || fam == WeaponFamily.Plasma ? 70f : 0f);
                }
                return -500f;
            }
            if (string.Equals(style, "HeavyBolter", StringComparison.OrdinalIgnoreCase))
            {
                if (!bp.IsRanged) return -600f;
                if (cat == WeaponCategory.Heavy && fam == WeaponFamily.Bolt) return 360f;
                if (cat == WeaponCategory.Heavy && cls == WeaponClassification.FullAuto) return 260f;
                if (fam == WeaponFamily.Bolt && bp.RateOfFire >= 3) return 240f;
                if (fam == WeaponFamily.Bolt) return 170f;
                if (cls == WeaponClassification.FullAuto) return 140f;
                return -200f;
            }
            if (string.Equals(style, "Bolter", StringComparison.OrdinalIgnoreCase))
            {
                if (!bp.IsRanged) return -600f;
                if (fam == WeaponFamily.Bolt) return 280f;
                if (cls == WeaponClassification.FullAuto) return 160f;
                return -180f;
            }
            if (string.Equals(style, "FlamerOrMelta", StringComparison.OrdinalIgnoreCase))
            {
                if (fam == WeaponFamily.Flame || fam == WeaponFamily.Melta) return 320f;
                if (cls == WeaponClassification.RangedArea) return 200f;
                if (bp.IsMelee && (fam == WeaponFamily.Chain || fam == WeaponFamily.Power)) return 100f;
                return -220f;
            }
            if (string.Equals(style, "Sniper", StringComparison.OrdinalIgnoreCase))
            {
                if (!bp.IsRanged) return -600f;
                if (cls == WeaponClassification.SniperRifle) return 340f;
                if (cat == WeaponCategory.Basic && bp.WarhammerMaxDistance >= 12) return 160f;
                return -260f;
            }
            if (string.Equals(style, "Plasma", StringComparison.OrdinalIgnoreCase))
            {
                if (!bp.IsRanged) return -600f;
                if (fam == WeaponFamily.Plasma) return 340f;
                if (cls == WeaponClassification.ArcRifle || fam == WeaponFamily.Melta) return 180f;
                return -220f;
            }
            if (string.Equals(style, "OmnissianAxeAndPlasma", StringComparison.OrdinalIgnoreCase))
            {
                // Pasqal (HasMechadendrites): Owlcat's HandSlot.IsItemSupported REQUIRES PrimaryHand = Melee (Omnissian Axe)
                // and SecondaryHand = Ranged (Plasma / Arc Rifle)!
                if (!isOffhand)
                {
                    string bn = bp.name ?? "";
                    if (bn.IndexOf("OmnissiahAxe", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        (bp.IsMelee && cls == WeaponClassification.Axe))
                    {
                        return 450f;
                    }
                    if (bp.IsMelee) return 120f;
                    return -600f;
                }
                if (!bp.IsRanged) return -600f;
                if (fam == WeaponFamily.Plasma) return 380f;
                if (cls == WeaponClassification.ArcRifle || fam == WeaponFamily.Melta) return 220f;
                return -220f;
            }
            if (string.Equals(style, "OmnissianAxeAndArc", StringComparison.OrdinalIgnoreCase))
            {
                // Pasqal Set 2: PrimaryHand = 2nd Omnissian Axe, SecondaryHand = Arc / Plasma Rifle!
                if (!isOffhand)
                {
                    string bn = bp.name ?? "";
                    if (bn.IndexOf("OmnissiahAxe", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        (bp.IsMelee && cls == WeaponClassification.Axe))
                    {
                        return 450f;
                    }
                    if (bp.IsMelee) return 120f;
                    return -600f;
                }
                if (!bp.IsRanged) return -600f;
                if (cls == WeaponClassification.ArcRifle) return 380f;
                if (fam == WeaponFamily.Plasma) return 330f;
                if (fam == WeaponFamily.Laser || fam == WeaponFamily.Exotic) return 160f;
                return -220f;
            }
            if (string.Equals(style, "PlasmaAndOmnissianAxe", StringComparison.OrdinalIgnoreCase))
            {
                if (!isOffhand)
                {
                    if (!bp.IsRanged) return -600f;
                    if (fam == WeaponFamily.Plasma) return 360f;
                    if (cls == WeaponClassification.ArcRifle || fam == WeaponFamily.Melta) return 190f;
                    return -220f;
                }
                string bn = bp.name ?? "";
                if (bn.IndexOf("OmnissiahAxe", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (bp.IsMelee && cls == WeaponClassification.Axe))
                {
                    return 420f;
                }
                return -500f;
            }
            if (string.Equals(style, "ArcOrPlasma", StringComparison.OrdinalIgnoreCase))
            {
                if (!bp.IsRanged) return -600f;
                if (cls == WeaponClassification.ArcRifle) return 340f;
                if (fam == WeaponFamily.Plasma) return 300f;
                if (fam == WeaponFamily.Laser || fam == WeaponFamily.Exotic) return 140f;
                return -220f;
            }
            if (string.Equals(style, "ArcAndOmnissianAxe", StringComparison.OrdinalIgnoreCase))
            {
                if (!isOffhand)
                {
                    if (!bp.IsRanged) return -600f;
                    if (cls == WeaponClassification.ArcRifle) return 360f;
                    if (fam == WeaponFamily.Plasma) return 310f;
                    if (fam == WeaponFamily.Laser || fam == WeaponFamily.Exotic) return 150f;
                    return -220f;
                }
                string bn = bp.name ?? "";
                if (bn.IndexOf("OmnissiahAxe", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (bp.IsMelee && cls == WeaponClassification.Axe))
                {
                    return 420f;
                }
                return -500f;
            }
            if (string.Equals(style, "ShotgunAndShield", StringComparison.OrdinalIgnoreCase))
            {
                if (!bp.IsRanged) return -600f;
                if (cls == WeaponClassification.Shotgun)
                {
                    // Prefer 1H Foehammer/Shotgun if shield available, or strong 2H Arbites Shotgun
                    return bp.IsTwoHanded ? 270f : 310f;
                }
                return -260f;
            }
            if (string.Equals(style, "ShotgunOrShield", StringComparison.OrdinalIgnoreCase))
            {
                // Backup set for Arbitrator / Solomorne: prefers 2nd Shotgun, else 1H Maul/Power/Shock weapon + Shield!
                if (cls == WeaponClassification.Shotgun)
                {
                    return bp.IsTwoHanded ? 260f : 300f;
                }
                if (bp.IsMelee && !bp.IsTwoHanded)
                {
                    return 180f + ((cls == WeaponClassification.MaulOrHammer || fam == WeaponFamily.Power || fam == WeaponFamily.Chain) ? 60f : 0f);
                }
                if (bp.IsRanged && (cat == WeaponCategory.Pistol || cls == WeaponClassification.Pistol || fam == WeaponFamily.Bolt))
                {
                    return 110f;
                }
                return -220f;
            }
            if (string.Equals(style, "DualPistol", StringComparison.OrdinalIgnoreCase))
            {
                if (cat == WeaponCategory.Pistol || cls == WeaponClassification.Pistol) return 300f;
                return -400f;
            }
            if (string.Equals(style, "PistolOrSniper", StringComparison.OrdinalIgnoreCase))
            {
                if (cat == WeaponCategory.Pistol || cls == WeaponClassification.Pistol) return 220f;
                if (cls == WeaponClassification.SniperRifle) return 220f;
                if (cls == WeaponClassification.PsykerStaff || cls == WeaponClassification.NavigatorStaff) return 160f;
                return bp.IsRanged ? 60f : -350f;
            }
            if (string.Equals(style, "NavigatorStaff", StringComparison.OrdinalIgnoreCase))
            {
                string bn = bp.name ?? "";
                bool isNavStaff = cls == WeaponClassification.NavigatorStaff ||
                    bn.IndexOf("Orsellio", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    bn.IndexOf("Cassia", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    bn.IndexOf("StaffOfBlood", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    bn.IndexOf("StaffOfShock", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    bn.IndexOf("Mindsight", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    bn.IndexOf("GravityControl", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    bn.IndexOf("Navigator", StringComparison.OrdinalIgnoreCase) >= 0;
                if (isNavStaff) return 850f;
                if (cls == WeaponClassification.PsykerStaff || bn.IndexOf("Staff", StringComparison.OrdinalIgnoreCase) >= 0) return 600f;
                return -600f;
            }
            if (string.Equals(style, "PsykerStaff", StringComparison.OrdinalIgnoreCase))
            {
                string bn = bp.name ?? "";
                if (cls == WeaponClassification.PsykerStaff || bn.IndexOf("Staff", StringComparison.OrdinalIgnoreCase) >= 0) return 750f;
                if (fam == WeaponFamily.Force) return 200f;
                return -600f;
            }
            if (string.Equals(style, "ForceSword", StringComparison.OrdinalIgnoreCase))
            {
                if (!bp.IsMelee) return -600f;
                if (isOffhand && bp.IsTwoHanded) return -800f;
                if (fam == WeaponFamily.Force) return isOffhand ? 360f : 420f;
                if (fam == WeaponFamily.Power || fam == WeaponFamily.Blade || cls == WeaponClassification.Sword) return isOffhand ? 200f : 180f;
                return -220f;
            }
            if (string.Equals(style, "AstartesBolterAndMelee", StringComparison.OrdinalIgnoreCase))
            {
                if (!isOffhand)
                {
                    if (!bp.IsRanged) return -600f;
                    // Owlcat CommonSpaceMarineFact: PrimaryHand = Ranged ONLY, SecondaryHand = Melee ONLY,
                    // and Space Marines CANNOT hold a 2H Bolter alongside an off-hand Chainsword/Axe
                    // (inserting a 1H melee offhand wipes out a 2H PrimaryHand via HandSlot.OnItemInserted!).
                    // Reserve 2H Astartes Bolters for Set 2 (HeavyBolter), and equip 1H Bolt Pistols in Set 1!
                    if (bp.IsTwoHanded) return -260f;
                    if (cat == WeaponCategory.Pistol || cls == WeaponClassification.Pistol)
                        return fam == WeaponFamily.Bolt ? 420f : 340f;
                    return 260f;
                }
                if (bp.IsMelee && !bp.IsTwoHanded) return 360f;
                return -400f;
            }

            return 0f;
        }

        private static bool StyleWantsOffhand(string style)
        {
            return string.Equals(style, "BluntHammer", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(style, "ForceSword", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(style, "DualMelee", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(style, "DualPistol", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(style, "SwordAndPistol", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(style, "SwordAndShield", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(style, "ShotgunAndShield", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(style, "ShotgunOrShield", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(style, "OmnissianAxeAndPlasma", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(style, "OmnissianAxeAndArc", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(style, "PlasmaAndOmnissianAxe", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(style, "ArcAndOmnissianAxe", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(style, "MeltaAndOmnissianAxe", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(style, "AstartesBolterAndMelee", StringComparison.OrdinalIgnoreCase);
        }

        private static bool StyleAllowsTwoHandedOffhand(string style)
        {
            return string.Equals(style, "OmnissianAxeAndPlasma", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(style, "OmnissianAxeAndArc", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(style, "PlasmaAndOmnissianAxe", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(style, "ArcAndOmnissianAxe", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(style, "MeltaAndOmnissianAxe", StringComparison.OrdinalIgnoreCase);
        }

        private static float ScoreOffhandItem(UnitCapabilities caps, GearProfile prof, string style, ItemEntity item, bool isShield)
        {
            // Hard semantic gate ONLY (do not add reqBonus to offhand score)
            if (caps != null && item != null)
            {
                string tags = GetItemSemanticTags(item);
                float ignoredBonus;
                if (!string.IsNullOrEmpty(tags) && !EvaluateHardRequirementTags(caps, tags, out ignoredBonus))
                {
                    return -1000f;
                }
            }

            bool wantsShield = string.Equals(style, "SwordAndShield", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(style, "ShotgunAndShield", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(style, "ShotgunOrShield", StringComparison.OrdinalIgnoreCase);

            if (wantsShield)
            {
                if (!isShield) return -500f;
                float s = GetBisBonus(prof, item) + GetRarityBonus(item) + GetKeywordBonus(prof, item) + 250f;
                ItemEntityShield sh = item as ItemEntityShield;
                if (sh != null && sh.Blueprint != null)
                {
                    BlueprintItemShield bsh = sh.Blueprint as BlueprintItemShield;
                    if (bsh != null) s += bsh.BlockChance * 6f;
                }
                return s;
            }

            if (isShield) return -400f;
            ItemEntityWeapon weap = item as ItemEntityWeapon;
            if (weap == null || weap.Blueprint == null) return -500f;
            if (caps != null && weap.Blueprint.Family == WeaponFamily.Force && !caps.IsPsyker)
            {
                return -1000f;
            }

            float bis = GetBisBonus(prof, weap);
            float avgDmg = (weap.Blueprint.WarhammerDamage + weap.Blueprint.WarhammerMaxDamage) * 0.5f;
            float basePower = avgDmg * 4.5f + weap.Blueprint.WarhammerPenetration * 1.4f + GetRarityBonus(weap) + GetKeywordBonus(prof, weap);
            float fit = EvaluateWeaponStyleFit(style, weap.Blueprint, true);
            if (fit <= -200f) return -1000f;
            return bis + basePower + fit;
        }

        // =========================================================================
        // Rectangular Maximum-Weight Assignment (Kuhn-Munkres / Hungarian Algorithm)
        // Inspired by community contributor AOIKAMI1 (GitHub) / DEATHBLUE1KAMI (Nexus)
        // Partitioned by connected components of the bipartite graph for <0.5ms solve.
        // =========================================================================
        public static int[] SolveMaxWeightAssignment(double[] w, int n, int m)
        {
            int[] p = new int[m + 1];
            int[] way = new int[m + 1];
            double[] u = new double[n + 1];
            double[] v = new double[m + 1];

            for (int i = 1; i <= n; i++)
            {
                p[0] = i;
                int j0 = 0;
                double[] minv = new double[m + 1];
                bool[] used = new bool[m + 1];
                for (int j = 1; j <= m; j++)
                {
                    minv[j] = 1e30;
                }

                do
                {
                    used[j0] = true;
                    int i0 = p[j0];
                    int j1 = 0;
                    double delta = 1e30;
                    int rowOffset = (i0 - 1) * m;

                    for (int j = 1; j <= m; j++)
                    {
                        if (used[j]) continue;
                        double cur = -w[rowOffset + j - 1] - u[i0] - v[j];
                        if (cur < minv[j])
                        {
                            minv[j] = cur;
                            way[j] = j0;
                        }
                        if (minv[j] < delta)
                        {
                            delta = minv[j];
                            j1 = j;
                        }
                    }

                    for (int j = 0; j <= m; j++)
                    {
                        if (used[j])
                        {
                            u[p[j]] += delta;
                            v[j] -= delta;
                        }
                        else
                        {
                            minv[j] -= delta;
                        }
                    }
                    j0 = j1;
                } while (p[j0] != 0);

                do
                {
                    int j1 = way[j0];
                    p[j0] = p[j1];
                    j0 = j1;
                } while (j0 != 0);
            }

            return p;
        }

        public static void ReorderCandidatesByHungarian<TCandidate>(
            List<TCandidate> candidates,
            Func<TCandidate, object> getSlotKey,
            Func<TCandidate, object> getItemKey,
            Func<TCandidate, float> getScore,
            Func<TCandidate, int> getRolePriority)
        {
            if (candidates == null || candidates.Count <= 1) return;

            try
            {
                int count = candidates.Count;
                Dictionary<object, int> slotToId = new Dictionary<object, int>();
                Dictionary<object, int> itemToId = new Dictionary<object, int>();
                List<List<int>> slotEdges = new List<List<int>>();
                List<List<int>> itemEdges = new List<List<int>>();

                int[] candSlot = new int[count];
                int[] candItem = new int[count];
                double[] candWeight = new double[count];
                bool[] candEligible = new bool[count];

                for (int i = 0; i < count; i++)
                {
                    TCandidate c = candidates[i];
                    float sc = getScore(c);
                    if (float.IsNaN(sc) || float.IsInfinity(sc) || sc <= 0f) continue;

                    object sk = getSlotKey(c);
                    object ik = getItemKey(c);
                    if (sk == null || ik == null) continue;

                    int sid;
                    if (!slotToId.TryGetValue(sk, out sid))
                    {
                        sid = slotToId.Count;
                        slotToId[sk] = sid;
                        slotEdges.Add(new List<int>());
                    }

                    int iid;
                    if (!itemToId.TryGetValue(ik, out iid))
                    {
                        iid = itemToId.Count;
                        itemToId[ik] = iid;
                        itemEdges.Add(new List<int>());
                    }

                    candSlot[i] = sid;
                    candItem[i] = iid;
                    candWeight[i] = (double)sc + getRolePriority(c) * 0.001;
                    candEligible[i] = true;
                    slotEdges[sid].Add(i);
                    itemEdges[iid].Add(i);
                }

                int totalSlots = slotToId.Count;
                int totalItems = itemToId.Count;
                if (totalSlots <= 1 || totalItems == 0) return;

                bool[] visitedSlot = new bool[totalSlots];
                bool[] visitedItem = new bool[totalItems];
                bool[] isOptimalPick = new bool[count];
                int optimalCount = 0;

                int[] localSlotMap = new int[totalSlots];
                int[] localItemMap = new int[totalItems];

                for (int startSlot = 0; startSlot < totalSlots; startSlot++)
                {
                    if (visitedSlot[startSlot]) continue;

                    List<int> compSlots = new List<int>();
                    List<int> compItems = new List<int>();
                    List<int> compCands = new List<int>();

                    Queue<int> qSlots = new Queue<int>();
                    Queue<int> qItems = new Queue<int>();
                    visitedSlot[startSlot] = true;
                    qSlots.Enqueue(startSlot);

                    while (qSlots.Count > 0 || qItems.Count > 0)
                    {
                        while (qSlots.Count > 0)
                        {
                            int s = qSlots.Dequeue();
                            localSlotMap[s] = compSlots.Count;
                            compSlots.Add(s);
                            List<int> edges = slotEdges[s];
                            for (int e = 0; e < edges.Count; e++)
                            {
                                int ci = edges[e];
                                compCands.Add(ci);
                                int it = candItem[ci];
                                if (!visitedItem[it])
                                {
                                    visitedItem[it] = true;
                                    qItems.Enqueue(it);
                                }
                            }
                        }
                        while (qItems.Count > 0)
                        {
                            int it = qItems.Dequeue();
                            localItemMap[it] = compItems.Count;
                            compItems.Add(it);
                            List<int> edges = itemEdges[it];
                            for (int e = 0; e < edges.Count; e++)
                            {
                                int ci = edges[e];
                                int s = candSlot[ci];
                                if (!visitedSlot[s])
                                {
                                    visitedSlot[s] = true;
                                    qSlots.Enqueue(s);
                                }
                            }
                        }
                    }

                    int n = compSlots.Count;
                    int k = compItems.Count;
                    if (n == 0 || k == 0) continue;

                    if (n == 1)
                    {
                        int bestCi = -1;
                        double bestW = -1.0;
                        for (int e = 0; e < compCands.Count; e++)
                        {
                            int ci = compCands[e];
                            if (candWeight[ci] > bestW)
                            {
                                bestW = candWeight[ci];
                                bestCi = ci;
                            }
                        }
                        if (bestCi >= 0)
                        {
                            isOptimalPick[bestCi] = true;
                            optimalCount++;
                        }
                        continue;
                    }

                    int m = k + n; // k real items + n zero-weight dummy columns
                    if (n > 256 || m > 4096) continue;

                    double[] w = new double[n * m];
                    int[] pick = new int[n * m];
                    // Mark all non-existent real-item edges as forbidden (-1e9), while dummy columns remain 0.0
                    for (int r = 0; r < n; r++)
                    {
                        int rowBase = r * m;
                        for (int cIdx = 0; cIdx < k; cIdx++)
                        {
                            w[rowBase + cIdx] = -1e9;
                        }
                    }

                    for (int e = 0; e < compCands.Count; e++)
                    {
                        int ci = compCands[e];
                        int r = localSlotMap[candSlot[ci]];
                        int cIdx = localItemMap[candItem[ci]];
                        int cell = r * m + cIdx;
                        if (candWeight[ci] > w[cell])
                        {
                            w[cell] = candWeight[ci];
                            pick[cell] = ci + 1;
                        }
                    }

                    int[] match = SolveMaxWeightAssignment(w, n, m);
                    for (int j = 1; j <= k; j++)
                    {
                        int matchedRow = match[j];
                        if (matchedRow <= 0) continue;
                        int ci = pick[(matchedRow - 1) * m + (j - 1)] - 1;
                        if (ci >= 0 && candEligible[ci])
                        {
                            isOptimalPick[ci] = true;
                            optimalCount++;
                        }
                    }
                }

                if (optimalCount == 0) return;

                List<TCandidate> reordered = new List<TCandidate>(count);
                for (int i = 0; i < count; i++)
                {
                    if (isOptimalPick[i]) reordered.Add(candidates[i]);
                }
                for (int i = 0; i < count; i++)
                {
                    if (!isOptimalPick[i]) reordered.Add(candidates[i]);
                }
                candidates.Clear();
                candidates.AddRange(reordered);
            }
            catch (Exception ex)
            {
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Warning("[AutoEquip] Hungarian solver fallback: " + ex.Message);
                }
            }
        }

        // Read-only diagnostic dump for troubleshooting user saves & bug reports (never mutates gear or inventory!)
        public static bool ExportDiagnosticReport(out string summaryEn, out string summaryZh)
        {
            summaryEn = "";
            summaryZh = "";
            try
            {
                if (!Game.HasInstance || Game.Instance.Player == null)
                {
                    summaryEn = "Load a save game first to export diagnostics.";
                    summaryZh = "请先读取存档后再导出诊断报告。";
                    return false;
                }

                string dir = !string.IsNullOrEmpty(_gearJsonPath) ? Path.GetDirectoryName(_gearJsonPath) : "";
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                {
                    summaryEn = "Builds directory not found.";
                    summaryZh = "未找到 Builds 目录。";
                    return false;
                }

                string outPath = Path.Combine(dir, "AutoLevelUpPro_Diagnostics.txt");
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("=== AutoLevelUpPro Read-Only Diagnostic Report ===");
                sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine("Version: " + (Main.ModEntry != null && Main.ModEntry.Info != null ? Main.ModEntry.Info.Version : "unknown"));
                if (Main.Settings != null)
                {
                    sb.AppendLine(string.Format("Settings: AutoLevelCompanions={0}, AutoLevelPC={1}, AutoLevelPets={2}, EquipBench={3}, FillEmptyOnly={4}, SelectedPcBuild={5}, CompAltCount={6}",
                        Main.Settings.AutoLevelCompanionsInBackground,
                        Main.Settings.AutoLevelPlayerInBackground,
                        Main.Settings.AutoLevelPetsInBackground,
                        Main.Settings.EquipIncludeBench,
                        Main.Settings.EquipFillEmptyOnly,
                        Main.Settings.SelectedPcBuildId ?? "(none)",
                        Main.Settings.SelectedCompanionBuildIds != null ? Main.Settings.SelectedCompanionBuildIds.Count : 0));
                }
                sb.AppendLine(string.Format("GearDB: {0}", LastLoadStatus ?? "(unloaded)"));
                sb.AppendLine();

                List<BaseUnitEntity> roster = LevelUpEngine.GetAllManageableUnits();
                sb.AppendLine(string.Format("=== Manageable Roster ({0} units) ===", roster.Count));
                for (int i = 0; i < roster.Count; i++)
                {
                    BaseUnitEntity u = roster[i];
                    if (u == null) continue;
                    BuildProfile bp = u.IsPet ? null : BuildMatcher.ResolveProfileForUnit(u);
                    GearProfile gp = ResolveGearProfile(u);
                    UnitCapabilities caps = BuildUnitCapabilities(u, gp);
                    string bpName = u.Blueprint != null ? u.Blueprint.name : "(null)";
                    int curLv = u.Progression != null ? u.Progression.CharacterLevel : 0;
                    int maxLv = u.Progression != null ? u.Progression.ExperienceLevel : 0;
                    int pending = Math.Max(0, maxLv - curLv);

                    sb.AppendLine(string.Format("[{0}] {1} (BP={2}, IsPC={3}, IsPet={4}, Lv={5}, Pending={6})",
                        i + 1, u.CharacterName, bpName, u.IsMainCharacter, u.IsPet, curLv, pending));
                    sb.AppendLine(string.Format("    Build={0} | GearPref={1}, Set1={2}, Set2={3}, Prio={4}",
                        bp != null ? bp.NameEn : "(none)",
                        gp != null ? gp.ArmorPreference : "",
                        gp != null ? gp.PrimaryWeaponStyle : "",
                        gp != null ? gp.SecondaryWeaponStyle : "",
                        gp != null ? gp.RolePriority : 0));
                    sb.AppendLine(string.Format("    Caps: Psyker={0}, Pyro={1}, Nav={2}, Medikit={3}, DeathCult={4}, Shield={5}, Area={6}, GL={7}, PowerArm={8}, PriMelee={9}, PriRanged={10}, DualMelee={11}, LearnedFacts={12}",
                        caps.IsPsyker, caps.IsPyromancer, caps.IsNavigator, caps.CanUseMedikit, caps.IsDeathCult,
                        caps.UsesShield, caps.UsesArea, caps.UsesGrenadeLauncher, caps.HasPowerArmourProf,
                        caps.PrimaryIsMelee, caps.PrimaryIsRanged, caps.UsesDualMelee,
                        caps.LearnedFactGuids != null ? caps.LearnedFactGuids.Count : 0));
                    sb.AppendLine(string.Format("    PermBonus: STR={0} TOU={1} AGI={2} INT={3} PER={4} WP={5} FEL={6}",
                        caps.PermStrBonus, caps.PermTouBonus, caps.PermAgiBonus, caps.PermIntBonus,
                        caps.PermPerBonus, caps.PermWpBonus, caps.PermFelBonus));

                    if (u.Body != null)
                    {
                        List<string> eqList = new List<string>();
                        if (!u.IsPet && u.Body.HandsEquipmentSets != null)
                        {
                            int maxSets = Math.Min(2, u.Body.HandsEquipmentSets.Count);
                            for (int h = 0; h < maxSets; h++)
                            {
                                HandsEquipmentSet hs = u.Body.HandsEquipmentSets[h];
                                if (hs == null) continue;
                                string setPrefix = IsWeaponSetUsable(u, h) ? "W" : "HiddenW";
                                if (hs.PrimaryHand != null && hs.PrimaryHand.HasItem && hs.PrimaryHand.MaybeItem.Blueprint != null)
                                    eqList.Add(string.Format("{0}{1}P={2}", setPrefix, h + 1, hs.PrimaryHand.MaybeItem.Blueprint.name));
                                if (hs.SecondaryHand != null && hs.SecondaryHand.HasItem && hs.SecondaryHand.MaybeItem.Blueprint != null)
                                    eqList.Add(string.Format("{0}{1}S={2}", setPrefix, h + 1, hs.SecondaryHand.MaybeItem.Blueprint.name));
                            }
                        }
                        List<ItemSlot> slots = GetManagedNonWeaponSlots(u, u.Body);
                        for (int s = 0; s < slots.Count; s++)
                        {
                            ItemSlot sl = slots[s];
                            if (sl != null && sl.HasItem && sl.MaybeItem.Blueprint != null)
                            {
                                eqList.Add(string.Format("{0}={1}", GetSlotLabel(u.Body, sl), sl.MaybeItem.Blueprint.name));
                            }
                        }
                        if (!u.IsPet)
                        {
                            ItemSlot[] hiddenLegacy = new ItemSlot[] { u.Body.Glasses, u.Body.Wrist, u.Body.Belt, u.Body.Shirt };
                            for (int hl = 0; hl < hiddenLegacy.Length; hl++)
                            {
                                ItemSlot hsl = hiddenLegacy[hl];
                                if (hsl != null && hsl.HasItem && hsl.MaybeItem.Blueprint != null)
                                {
                                    eqList.Add(string.Format("HiddenLegacy_{0}={1}", GetSlotLabel(u.Body, hsl), hsl.MaybeItem.Blueprint.name));
                                }
                            }
                        }
                        sb.AppendLine("    Equipped: " + (eqList.Count > 0 ? string.Join(", ", eqList.ToArray()) : "(none)"));
                    }
                }

                sb.AppendLine();
                sb.AppendLine(string.Format("=== Recent Auto-Equip Logs ({0}) ===", _recentLogs.Count));
                for (int i = 0; i < _recentLogs.Count; i++)
                {
                    sb.AppendLine("  " + _recentLogs[i]);
                }

                sb.AppendLine();
                sb.AppendLine(string.Format("=== Recent Auto-Level Logs ({0}) ===", LevelUpEngine.RecentLogs.Count));
                for (int i = 0; i < LevelUpEngine.RecentLogs.Count; i++)
                {
                    sb.AppendLine("  " + LevelUpEngine.RecentLogs[i]);
                }

                File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false));
                summaryEn = "Saved read-only diagnostics to Builds/AutoLevelUpPro_Diagnostics.txt";
                summaryZh = "已导出只读诊断报告至 Builds/AutoLevelUpPro_Diagnostics.txt";
                return true;
            }
            catch (Exception ex)
            {
                summaryEn = "Diagnostic export failed: " + ex.Message;
                summaryZh = "诊断报告导出失败：" + ex.Message;
                return false;
            }
        }
    }
}
