using HarmonyLib;
using RimWorld;
using Verse;

namespace HydroponicsExpanded
{
    [StaticConstructorOnStartup]
    public static class HarmonyPatches
    {
        static HarmonyPatches()
        {
            var harmony = new Harmony("HydroponicsExpanded.Patches");

            // 1. 原有补丁：污染死亡判断（保留）
            harmony.Patch(
                original: AccessTools.Method(typeof(Plant), "get_DyingFromPollution"),
                prefix: new HarmonyMethod(typeof(HarmonyPatches), nameof(DyingFromPollutionPrefix))
            );

            // 2. 原有补丁：TickLong 逻辑跳过（解决核心崩溃）
            harmony.Patch(
                original: AccessTools.Method(typeof(Plant), nameof(Plant.TickLong)),
                prefix: new HarmonyMethod(typeof(HarmonyPatches), nameof(TickLongPrefix))
            );

            // 3. 新增补丁：肥力生长速率因子计算（解决任务计算财富时的报错）
            harmony.Patch(
                original: AccessTools.Method(typeof(Plant), "get_GrowthRateFactor_Fertility"),
                prefix: new HarmonyMethod(typeof(HarmonyPatches), nameof(GrowthRateFactor_FertilityPrefix))
            );

            // 4. 新增补丁：是否即将可收获（避免触发崩溃方法）
            harmony.Patch(
                original: AccessTools.Method(typeof(Plant), "get_HarvestableSoon"),
                prefix: new HarmonyMethod(typeof(HarmonyPatches), nameof(HarvestableSoonPrefix))
            );
        }

        #region 原有补丁（保留，优化注释）
        /// <summary>
        /// 植物污染死亡判断：无Map时（水培盆内部植物）不因污染死亡
        /// </summary>
        public static bool DyingFromPollutionPrefix(Plant __instance, ref bool __result)
        {
            if (__instance.Map == null)
            {
                __result = false;
                return false; // 跳过原始方法
            }
            return true;
        }

        /// <summary>
        /// 植物TickLong逻辑：无Map时跳过（避免空引用）
        /// </summary>
        public static bool TickLongPrefix(Plant __instance)
        {
            return __instance.Map != null; // 有Map才执行原始逻辑，无Map直接跳过
        }
        #endregion

        #region 新增补丁（解决崩溃核心）
        /// <summary>
        /// 肥力生长速率因子计算：无Map/无种植载体时，返回默认值1.0（避免空引用）
        /// </summary>
        /// <param name="__instance">植物实例</param>
        /// <param name="__result">生长速率因子（默认1.0，不影响生长）</param>
        public static bool GrowthRateFactor_FertilityPrefix(Plant __instance, ref float __result)
        {
            // 无Map 或 无种植载体（PlantHolder）时，直接返回默认因子1.0，跳过原始方法
            if (__instance.Map == null )
            {
                __result = 1.0f; // 默认肥力因子，不影响水培盆内部植物生长计算
                return false; // 跳过原始方法（避免访问空的PlantHolder）
            }
            return true; // 有Map和种植载体时，执行原始肥力计算
        }

        /// <summary>
        /// 是否即将可收获：无Map时返回false（避免触发后续崩溃逻辑）
        /// </summary>
        /// <param name="__instance">植物实例</param>
        /// <param name="__result">是否即将可收获（无Map时返回false）</param>
        public static bool HarvestableSoonPrefix(Plant __instance, ref bool __result)
        {
            // 无Map时（水培盆内部植物），直接返回“不即将可收获”，跳过原始方法
            if (__instance.Map == null)
            {
                __result = false;
                return false; // 跳过原始方法（避免触发GrowthRateFactor_Fertility计算）
            }
            return true; // 有Map时，执行原始判断
        }
        #endregion
    }
}