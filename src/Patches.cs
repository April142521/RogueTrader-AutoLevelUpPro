using System;
using System.Reflection;
using HarmonyLib;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Levelup.Selections;
using Kingmaker.UnitLogic.Levelup.Selections.Feature;

namespace AutoLevelUpPro
{
    public static class Patches
    {
        public static int PatchedCount { get; private set; }

        public static void ApplyAll(Harmony harmony)
        {
            PatchedCount = 0;

            // 1. Anti-Softlock Deadlock Breaker: SelectionState.get_IsMade
            MethodInfo isMadeGetter = typeof(SelectionState).GetMethod(
                "get_IsMade",
                BindingFlags.Public | BindingFlags.Instance);
            if (isMadeGetter != null)
            {
                MethodInfo postfix = typeof(Patches).GetMethod("SelectionState_IsMade_Postfix", BindingFlags.Public | BindingFlags.Static);
                harmony.Patch(isMadeGetter, postfix: new HarmonyMethod(postfix));
                PatchedCount++;
            }

            // 2. Anti-Softlock Deadlock Breaker: SelectionState.get_IsValid
            MethodInfo isValidGetter = typeof(SelectionState).GetMethod(
                "get_IsValid",
                BindingFlags.Public | BindingFlags.Instance);
            if (isValidGetter != null)
            {
                MethodInfo postfix = typeof(Patches).GetMethod("SelectionState_IsValid_Postfix", BindingFlags.Public | BindingFlags.Static);
                harmony.Patch(isValidGetter, postfix: new HarmonyMethod(postfix));
                PatchedCount++;
            }

            // 3. Anti-Softlock Safe Skip: SelectionStateFeature.ApplyInternal(BaseUnitEntity)
            MethodInfo applyInternal = typeof(SelectionStateFeature).GetMethod(
                "ApplyInternal",
                BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                new Type[] { typeof(BaseUnitEntity) },
                null);
            if (applyInternal != null)
            {
                MethodInfo prefix = typeof(Patches).GetMethod("SelectionStateFeature_ApplyInternal_Prefix", BindingFlags.Public | BindingFlags.Static);
                harmony.Patch(applyInternal, prefix: new HarmonyMethod(prefix));
                PatchedCount++;
            }

            // 4. Background Auto-Level Trigger: PartUnitProgression.GainExperience
            MethodInfo gainXp = typeof(PartUnitProgression).GetMethod(
                "GainExperience",
                BindingFlags.Public | BindingFlags.Instance,
                null,
                new Type[] { typeof(int), typeof(bool), typeof(bool) },
                null);
            if (gainXp != null)
            {
                MethodInfo postfix = typeof(Patches).GetMethod("Progression_GainExperience_Postfix", BindingFlags.Public | BindingFlags.Static);
                harmony.Patch(gainXp, postfix: new HarmonyMethod(postfix));
                PatchedCount++;
            }

            // 5. Background Auto-Level Trigger: PartUnitProgression.AdvanceExperienceTo
            MethodInfo advXp = typeof(PartUnitProgression).GetMethod(
                "AdvanceExperienceTo",
                BindingFlags.Public | BindingFlags.Instance,
                null,
                new Type[] { typeof(int), typeof(bool), typeof(bool) },
                null);
            if (advXp != null)
            {
                MethodInfo postfix = typeof(Patches).GetMethod("Progression_GainExperience_Postfix", BindingFlags.Public | BindingFlags.Static);
                harmony.Patch(advXp, postfix: new HarmonyMethod(postfix));
                PatchedCount++;
            }
        }

        private static bool IsGenuineDeadlockedFeatureSlot(SelectionState state)
        {
            SelectionStateFeature ssf = state as SelectionStateFeature;
            if (ssf == null)
            {
                return false;
            }

            // Must be a populated slot where every option is genuinely unselectable
            if (ssf.Items.Count == 0 || ssf.CanSelectAny)
            {
                return false;
            }

            // CRITICAL: Only treat this slot as deadlocked once all preceding selections in the
            // same LevelUpManager have already been made (or are themselves deadlocked).
            // Otherwise RebuildPreviewUnit()'s FindLastIndex(s => s.IsMade) would skip unreached future ranks!
            if (ssf.Manager != null)
            {
                for (int i = 0; i < ssf.Manager.Selections.Count; i++)
                {
                    SelectionState prev = ssf.Manager.Selections[i];
                    if (object.ReferenceEquals(prev, ssf))
                    {
                        break;
                    }
                    SelectionStateFeature prevFeat = prev as SelectionStateFeature;
                    if (prevFeat != null)
                    {
                        bool prevDone = prevFeat.SelectionItem.HasValue || (prevFeat.Items.Count > 0 && !prevFeat.CanSelectAny);
                        if (!prevDone)
                        {
                            return false;
                        }
                    }
                }
            }

            return true;
        }

        public static void SelectionState_IsMade_Postfix(SelectionState __instance, ref bool __result)
        {
            if (__result || !Main.Enabled || Main.Settings == null || !Main.Settings.AntiSoftlockDeadlockBreaker)
            {
                return;
            }

            if (IsGenuineDeadlockedFeatureSlot(__instance))
            {
                __result = true;
            }
        }

        public static void SelectionState_IsValid_Postfix(SelectionState __instance, ref bool __result)
        {
            if (__result || !Main.Enabled || Main.Settings == null || !Main.Settings.AntiSoftlockDeadlockBreaker)
            {
                return;
            }

            if (IsGenuineDeadlockedFeatureSlot(__instance))
            {
                __result = true;
            }
        }

        public static bool SelectionStateFeature_ApplyInternal_Prefix(SelectionStateFeature __instance)
        {
            if (__instance == null || !Main.Enabled || Main.Settings == null || !Main.Settings.AntiSoftlockDeadlockBreaker)
            {
                return true;
            }

            // If this slot was allowed through by the deadlock breaker with no selectable item, skip applying null cleanly
            if (!__instance.SelectionItem.HasValue && !__instance.CanSelectAny)
            {
                return false;
            }

            return true;
        }

        public static void Progression_GainExperience_Postfix(PartUnitProgression __instance)
        {
            if (!Main.Enabled || Main.Settings == null)
            {
                return;
            }

            if (Main.Settings.AutoLevelCompanionsInBackground ||
                Main.Settings.AutoLevelPlayerInBackground ||
                Main.Settings.AutoLevelPetsInBackground)
            {
                LevelUpEngine.RequestBackgroundSweep(1.2f);
            }
        }
    }
}
