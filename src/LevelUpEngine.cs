using System;
using System.Collections.Generic;
using System.Reflection;
using Kingmaker;
using Kingmaker.Code.UI.MVVM;
using Kingmaker.Code.UI.MVVM.VM.Party;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.GameModes;
using Kingmaker.PubSubSystem;
using Kingmaker.PubSubSystem.Core;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Levelup;
using Kingmaker.UnitLogic.Levelup.Selections;
using Kingmaker.UnitLogic.Levelup.Selections.Feature;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.UnitLogic.Progression.Paths;
using UnityEngine;

namespace AutoLevelUpPro
{
    public static class LevelUpEngine
    {
        private const int MaxLogEntries = 40;
        private static readonly List<string> _recentLogs = new List<string>();
        private static bool _backgroundSweepRequested;
        private static float _nextAllowedSweepTime;
        private static bool _isLevelingNow;
        private static MethodInfo _updateLevelUpFieldMethod;
        private static bool _updateLevelUpFieldSearched;

        public static List<string> RecentLogs
        {
            get { return _recentLogs; }
        }

        public static void RequestBackgroundSweep(float delaySeconds = 1.2f)
        {
            _backgroundSweepRequested = true;
            float target = Time.unscaledTime + delaySeconds;
            if (target > _nextAllowedSweepTime)
            {
                _nextAllowedSweepTime = target;
            }
        }

        public static void ClearLogs()
        {
            _recentLogs.Clear();
        }

        private static void AddLog(string message)
        {
            string stamped = string.Format("[{0:HH:mm:ss}] {1}", DateTime.Now, message);
            _recentLogs.Insert(0, stamped);
            while (_recentLogs.Count > MaxLogEntries)
            {
                _recentLogs.RemoveAt(_recentLogs.Count - 1);
            }
            if (Main.ModEntry != null)
            {
                Main.ModEntry.Logger.Log(message);
            }
        }

        public static bool IsSafeForBackgroundLevelUp()
        {
            if (!Game.HasInstance) return false;
            Game game = Game.Instance;
            if (game.Player == null) return false;
            if (game.Player.IsInCombat) return false;

            try
            {
                if (LoadingProcess.Instance != null &&
                    (LoadingProcess.Instance.IsLoadingInProcess || LoadingProcess.Instance.IsAnyLoadingScreenActive))
                {
                    return false;
                }
                if (game.RootUiContext != null && game.RootUiContext.IsCharInfoLevelProgression)
                {
                    return false;
                }
            }
            catch
            {
            }

            GameModeType mode = game.CurrentMode;
            return mode == GameModeType.Default ||
                   mode == GameModeType.GlobalMap ||
                   mode == GameModeType.StarSystem ||
                   mode == GameModeType.ProcessionalMap;
        }

        public static void OnUpdate()
        {
            if (!Main.Enabled || _isLevelingNow)
            {
                return;
            }

            bool anyBackgroundEnabled = Main.Settings.AutoLevelCompanionsInBackground ||
                                        Main.Settings.AutoLevelPlayerInBackground ||
                                        Main.Settings.AutoLevelPetsInBackground;
            if (!anyBackgroundEnabled)
            {
                _backgroundSweepRequested = false;
                return;
            }

            if (Time.unscaledTime < _nextAllowedSweepTime)
            {
                return;
            }

            if (!IsSafeForBackgroundLevelUp())
            {
                _nextAllowedSweepTime = Time.unscaledTime + 1.5f;
                return;
            }

            // Periodic fallback check every 4s even if an XP source bypassed GainExperience
            if (!_backgroundSweepRequested)
            {
                _nextAllowedSweepTime = Time.unscaledTime + 4.0f;
            }

            try
            {
                // Level at most 1 level per tick to avoid any frame hitch
                List<BaseUnitEntity> units = GetAllManageableUnits();
                bool didWork = false;
                for (int i = 0; i < units.Count; i++)
                {
                    BaseUnitEntity unit = units[i];
                    if (!ShouldAutoLevelInBackground(unit)) continue;
                    if (!CanUnitLevelUp(unit)) continue;

                    if (LevelUpSingleStep(unit, false))
                    {
                        didWork = true;
                        break;
                    }
                }

                if (didWork)
                {
                    _backgroundSweepRequested = true;
                    _nextAllowedSweepTime = Time.unscaledTime + 0.12f;
                }
                else
                {
                    _backgroundSweepRequested = false;
                    _nextAllowedSweepTime = Time.unscaledTime + 3.0f;
                }
            }
            catch (Exception ex)
            {
                _backgroundSweepRequested = false;
                _nextAllowedSweepTime = Time.unscaledTime + 5.0f;
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Error("Background sweep error: " + ex);
                }
            }
        }

        public static bool IsRealManageableUnit(BaseUnitEntity u)
        {
            return IsRealManageableUnitInternal(u, 0);
        }

        private static bool IsRealManageableUnitInternal(BaseUnitEntity u, int depth)
        {
            if (u == null || depth > 3) return false;
            try
            {
                if (u.IsDisposed || u.IsDisposingNow) return false;
                if (u.IsPreview || u.IsPreviewUnit) return false;

                // CRITICAL Owlcat engine gotcha: BaseUnitEntity.IsCloneOfMainCharacter checks
                // (m_IsCloneOfManeCharacter || Game.Instance.Player.MainCharacterEntity?.Blueprint == this.Blueprint)
                // WITHOUT checking (this != MainCharacterEntity), so it returns TRUE for the real MainCharacter itself!
                // Always handle IsMainCharacter BEFORE IsCloneOfMainCharacter, verifying ReferenceEquals against MainCharacterEntity.
                if (u.IsMainCharacter)
                {
                    BaseUnitEntity realMc = (Game.HasInstance && Game.Instance.Player != null)
                        ? Game.Instance.Player.MainCharacterEntity
                        : null;
                    if (realMc != null && !object.ReferenceEquals(u, realMc))
                    {
                        return false;
                    }
                    return true;
                }

                if (u.IsCloneOfMainCharacter) return false;
                if (u.IsExtra || u.IsUncontrollableRemoteCompanion) return false;

                // Exclude temporary guest/quest NPCs (e.g. DLC2 Maive & temporary Arbitrators)
                if (u.Facts != null && u.Facts.HasComponent<TransientPartyMemberFlag>())
                {
                    return false;
                }

                if (u.IsPet)
                {
                    BaseUnitEntity master = u.Master;
                    if (master == null || !IsRealManageableUnitInternal(master, depth + 1))
                    {
                        return false;
                    }
                    // NOTE: Do NOT reject PetIsDeactivated! Pets are deactivated while on the Voidship Bridge
                    // or when their master is on the Bench, yet players still want them leveled & equipped!
                    return true;
                }

                CompanionState? cs = u.GetCompanionState();
                if (!cs.HasValue)
                {
                    return false;
                }
                if (cs.Value != CompanionState.InParty &&
                    cs.Value != CompanionState.Remote &&
                    cs.Value != CompanionState.InPartyDetached)
                {
                    return false;
                }

                // Real playable companions always share the player inventory; ExCompanions/NPCs own a separate inventory
                if (u.Inventory != null && u.Inventory.HasOwnInventory && !u.Inventory.IsPlayerInventory)
                {
                    return false;
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        public static List<BaseUnitEntity> GetAllManageableUnits()
        {
            List<BaseUnitEntity> result = new List<BaseUnitEntity>();
            if (!Game.HasInstance || Game.Instance.Player == null)
            {
                return result;
            }

            HashSet<string> seen = new HashSet<string>();
            Player player = Game.Instance.Player;

            // Always include the real MainCharacterEntity first, then official active party + pets + Voidship RemoteCompanions
            // (NEVER raw AllCharacters, which retains ExCompanions and temporary quest NPCs like Maive / Arbitrators!)
            try
            {
                BaseUnitEntity mc = player.MainCharacterEntity;
                if (mc != null)
                {
                    AddUnitsToList(new BaseUnitEntity[] { mc }, result, seen);
                }
            }
            catch { }
            try { AddUnitsToList(player.Party, result, seen); } catch { }
            try { AddUnitsToList(player.PartyAndPets, result, seen); } catch { }
            try { AddUnitsToList(player.RemoteCompanions, result, seen); } catch { }

            return result;
        }

        public static BaseUnitEntity GetMasterPet(BaseUnitEntity master)
        {
            if (master == null || master.IsPet) return null;
            try
            {
                if (master.Pet != null) return master.Pet;
                UnitPartPetOwner po = master.GetOptional<UnitPartPetOwner>();
                if (po != null && po.PetUnit != null) return po.PetUnit;
            }
            catch
            {
            }
            return null;
        }

        private static void AddUnitsToList(IEnumerable<BaseUnitEntity> source, List<BaseUnitEntity> dest, HashSet<string> seen)
        {
            if (source == null) return;
            foreach (BaseUnitEntity u in source)
            {
                if (u == null || u.Progression == null) continue;
                if (!IsRealManageableUnit(u)) continue;
                string uid = u.UniqueId ?? (u.CharacterName + "_" + u.GetHashCode());
                if (seen.Add(uid))
                {
                    dest.Add(u);
                }

                // Ensure any pet belonging to a valid master (including Bridge / Bench pets!) is always listed
                BaseUnitEntity pet = GetMasterPet(u);
                if (pet != null && pet.Progression != null && IsRealManageableUnit(pet))
                {
                    string puid = pet.UniqueId ?? (pet.CharacterName + "_" + pet.GetHashCode());
                    if (seen.Add(puid))
                    {
                        dest.Add(pet);
                    }
                }
            }
        }

        public static bool CanUnitLevelUp(BaseUnitEntity unit)
        {
            if (unit == null || unit.Progression == null) return false;
            try
            {
                return unit.Progression.CanLevelUp &&
                       unit.Progression.CharacterLevel < unit.Progression.ExperienceLevel;
            }
            catch
            {
                return false;
            }
        }

        private static bool ShouldAutoLevelInBackground(BaseUnitEntity unit)
        {
            if (unit == null || unit.Progression == null) return false;

            string guid = GetUnitIdentifierGuid(unit);
            if (Main.Settings.IsUnitExcluded(guid)) return false;

            if (unit.IsMainCharacter)
            {
                return Main.Settings.AutoLevelPlayerInBackground;
            }
            if (unit.IsPet)
            {
                return Main.Settings.AutoLevelPetsInBackground;
            }
            return Main.Settings.AutoLevelCompanionsInBackground;
        }

        public static string GetUnitIdentifierGuid(BaseUnitEntity unit)
        {
            if (unit == null) return "";
            if (unit.OriginalBlueprint != null && !string.IsNullOrEmpty(unit.OriginalBlueprint.AssetGuid))
                return unit.OriginalBlueprint.AssetGuid;
            if (unit.Blueprint != null && !string.IsNullOrEmpty(unit.Blueprint.AssetGuid))
                return unit.Blueprint.AssetGuid;
            return unit.UniqueId ?? "";
        }

        public static bool RespecUnit(BaseUnitEntity unit)
        {
            if (_isLevelingNow || unit == null || unit.Progression == null)
            {
                return false;
            }
            if (unit.IsPet)
            {
                AddLog(string.Format("{0}: Pets are automatically respecced when their master is respecced.", unit.CharacterName));
                return false;
            }
            _isLevelingNow = true;
            try
            {
                // Preserve unit's current Tier-1 career in case ToyBox's "Respec From Level 0" wipes it
                BuildMatcher.RememberUnitTier1Career(unit);

                int before = unit.Progression.CharacterLevel;
                unit.Progression.Respec();
                int after = unit.Progression.CharacterLevel;
                RefreshPartyHudAfterLevelChange(unit);
                // Give player 5 seconds after manual Respec to switch PC Build before background sweep runs
                _nextAllowedSweepTime = Time.unscaledTime + 5.0f;
                AddLog(string.Format("{0}: Respec complete (Lv.{1} -> Lv.{2}).", unit.CharacterName, before, after));
                return true;
            }
            catch (Exception ex)
            {
                AddLog(string.Format("Error respeccing {0}: {1}", unit.CharacterName, ex.Message));
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Error("RespecUnit exception: " + ex);
                }
                return false;
            }
            finally
            {
                _isLevelingNow = false;
            }
        }

        public static int LevelUpUnitFully(BaseUnitEntity unit, bool forceManual)
        {
            int gained = 0;
            int guard = 0;
            while (CanUnitLevelUp(unit) && guard < 60)
            {
                guard++;
                if (!LevelUpSingleStep(unit, forceManual))
                {
                    break;
                }
                gained++;
            }
            return gained;
        }

        public static int LevelUpAllEligibleUnits(bool includeMainCharacter, bool includePets)
        {
            int totalLevels = 0;
            List<BaseUnitEntity> units = GetAllManageableUnits();
            for (int i = 0; i < units.Count; i++)
            {
                BaseUnitEntity u = units[i];
                if (u.IsMainCharacter && !includeMainCharacter) continue;
                if (u.IsPet && !includePets) continue;
                if (!u.IsMainCharacter && Main.Settings.IsUnitExcluded(GetUnitIdentifierGuid(u))) continue;

                totalLevels += LevelUpUnitFully(u, true);
            }
            return totalLevels;
        }

        public static bool LevelUpSingleStep(BaseUnitEntity unit, bool forceManual)
        {
            if (_isLevelingNow || !CanUnitLevelUp(unit))
            {
                return false;
            }

            _isLevelingNow = true;
            LevelUpManager manager = null;

            try
            {
                int currentLevel = unit.Progression.CharacterLevel;
                BuildProfile profile = BuildMatcher.ResolveProfileForUnit(unit);
                BlueprintCareerPath careerPath = BuildMatcher.ResolveNextCareerPath(unit, profile);

                if (careerPath == null)
                {
                    AddLog(string.Format("{0}: No available career path at Lv.{1} (skipped).", unit.CharacterName, currentLevel));
                    return false;
                }

                // CRITICAL: Pass targetCharacterLevel = 0 so LevelUpManager generates ALL SelectionStates
                // for every unlocked rank in this careerPath (up to unit.Progression.ExperienceLevel).
                // Passing currentLevel + 1 would cause Owlcat's ApplySelection to advance PathRank to
                // careerPath.Ranks after the single selection, leaving intermediate ranks unpopulated!
                manager = new LevelUpManager(unit, careerPath, false, 0);

                List<string> pickedNames = new List<string>();
                int skippedDeadlocks = 0;

                // Walk sequentially through every generated selection in this careerPath.
                // Each Select() call rebuilds PreviewUnit and updates Items/prerequisites for subsequent ranks.
                for (int pass = 0; pass < 2; pass++)
                {
                    if (manager.Selections.Count == 0) break;

                    for (int i = 0; i < manager.Selections.Count; i++)
                    {
                        SelectionState state = manager.Selections[i];
                        SelectionStateFeature featureSel = state as SelectionStateFeature;
                        if (featureSel == null) continue;

                        if (featureSel.SelectionItem.HasValue && featureSel.IsValid)
                        {
                            continue;
                        }

                        if (!featureSel.CanSelectAny)
                        {
                            if (pass == 0 && featureSel.Items.Count > 0) skippedDeadlocks++;
                            continue;
                        }

                        FeatureSelectionItem? chosen = BuildMatcher.ChooseBestFeature(unit, featureSel, profile);
                        if (chosen.HasValue)
                        {
                            if (featureSel.Select(chosen.Value))
                            {
                                string label = chosen.Value.Feature != null
                                    ? (!string.IsNullOrEmpty(chosen.Value.Feature.Name) ? chosen.Value.Feature.Name : chosen.Value.Feature.name)
                                    : "?";
                                pickedNames.Add(label);
                            }
                        }
                    }

                    if (manager.IsAllSelectionsMadeAndValid)
                    {
                        break;
                    }
                }

                if (!manager.IsAllSelectionsMadeAndValid)
                {
                    AddLog(string.Format(
                        "{0} Lv.{1} [{2}]: Some selections remained invalid (total={3}, picked={4}, AntiSoftlock={5}). Aborted safely.",
                        unit.CharacterName, currentLevel, careerPath.Name, manager.Selections.Count, pickedNames.Count, Main.Settings.AntiSoftlockDeadlockBreaker));
                    return false;
                }

                manager.Commit();
                RefreshPartyHudAfterLevelChange(unit);

                int afterLevel = unit.Progression.CharacterLevel;
                if (afterLevel <= currentLevel)
                {
                    AddLog(string.Format("{0}: Commit completed but level remained {1}.", unit.CharacterName, afterLevel));
                    return false;
                }

                string summary = pickedNames.Count > 0
                    ? string.Format("{0} picks ({1})", pickedNames.Count, string.Join(", ", pickedNames.ToArray()))
                    : "(Auto-granted rank)";
                if (skippedDeadlocks > 0)
                {
                    summary += string.Format(" [Anti-Softlock bypassed {0} maxed slot(s)]", skippedDeadlocks);
                }

                AddLog(string.Format("{0} Lv.{1} -> Lv.{2} [{3}]: {4}",
                    unit.CharacterName, currentLevel, afterLevel, careerPath.Name, summary));
                return true;
            }
            catch (Exception ex)
            {
                AddLog(string.Format("Error leveling {0}: {1}", unit != null ? unit.CharacterName : "?", ex.Message));
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Error("LevelUpSingleStep exception: " + ex);
                }
                return false;
            }
            finally
            {
                if (manager != null)
                {
                    try
                    {
                        if (!manager.IsCommitted)
                        {
                            manager.Dispose();
                        }
                    }
                    catch
                    {
                    }
                }
                _isLevelingNow = false;
            }
        }

        private static void RefreshPartyHudAfterLevelChange(BaseUnitEntity unit)
        {
            if (unit == null || !Game.HasInstance) return;

            try
            {
                // 1. Directly update PartyCharacterVM level-up arrow badges in both Surface & Space HUDs
                //    (avoids raising global ILevelUpCompleteUIHandler which would call ServiceWindowsVM.HandleCloseAll!)
                RootUIContext rootUi = Game.Instance.RootUiContext;
                if (rootUi != null)
                {
                    if (rootUi.SurfaceVM != null &&
                        rootUi.SurfaceVM.StaticPartVM != null &&
                        rootUi.SurfaceVM.StaticPartVM.SurfaceHUDVM != null)
                    {
                        RefreshPartyVmBadges(rootUi.SurfaceVM.StaticPartVM.SurfaceHUDVM.PartyVM, unit);
                        if (rootUi.SurfaceVM.StaticPartVM.SurfaceHUDVM.ActionBarVM != null)
                        {
                            try
                            {
                                rootUi.SurfaceVM.StaticPartVM.SurfaceHUDVM.ActionBarVM.HandleLevelUpComplete(false);
                            }
                            catch
                            {
                            }
                        }
                    }

                    if (rootUi.SpaceVM != null &&
                        rootUi.SpaceVM.StaticPartVM != null)
                    {
                        RefreshPartyVmBadges(rootUi.SpaceVM.StaticPartVM.PartyVM, unit);
                    }
                }
            }
            catch
            {
            }

            try
            {
                // 2. Notify PartyFormationManager safely (only implementer of IUnitCompleteLevelUpHandler)
                EventBus.RaiseEvent<IUnitCompleteLevelUpHandler>(
                    (IBaseUnitEntity)unit,
                    delegate(IUnitCompleteLevelUpHandler h) { h.HandleUnitCompleteLevelup(); },
                    true);
            }
            catch
            {
            }
        }

        private static void RefreshPartyVmBadges(PartyVM partyVm, BaseUnitEntity unit)
        {
            if (partyVm == null || unit == null) return;

            if (!_updateLevelUpFieldSearched)
            {
                _updateLevelUpFieldSearched = true;
                _updateLevelUpFieldMethod = typeof(PartyCharacterVM).GetMethod(
                    "UpdateLevelUpField",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            }
            if (_updateLevelUpFieldMethod == null) return;

            InvokeBadgeRefreshOnList(partyVm.CharactersVM, unit);
            InvokeBadgeRefreshOnList(partyVm.SelectorCharactersVM, unit);
        }

        private static void InvokeBadgeRefreshOnList(List<PartyCharacterVM> list, BaseUnitEntity unit)
        {
            if (list == null) return;
            object[] args = new object[] { unit, false };
            for (int i = 0; i < list.Count; i++)
            {
                PartyCharacterVM vm = list[i];
                if (vm == null) continue;
                try
                {
                    _updateLevelUpFieldMethod.Invoke(vm, args);
                }
                catch
                {
                }
            }
        }
    }
}
