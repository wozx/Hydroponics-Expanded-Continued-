using Verse;
using UnityEngine;
using HarmonyLib; // 如果你用了Harmony，保留；否则删除

namespace HydroponicsExpanded
{
    public class HydroponicsMod : Mod
    {
        // 静态设置实例（全局访问入口，参考MAP的写法）
        public static HydroponicsSettings settings;

        public HydroponicsMod(ModContentPack content) : base(content)
        {
            // 1. 如果你用了Harmony（比如有补丁），保留这行；否则删除
            new Harmony("ER.HydroponicsExpandedContinued").PatchAll();

            // 2. 原生GetSettings初始化设置（MAP核心写法，避免单例冲突）
            settings = GetSettings<HydroponicsSettings>();

            // 3. 延迟应用设置（关键！确保游戏核心系统初始化完成后再执行，避免地图生成冲突）
            LongEventHandler.QueueLongEvent(() =>
            {
                settings.ApplySettings(); // 空实现，仅占位，后续可扩展
            }, "InitializingHydroponicsSettings", false, null);
        }

        // 绘制设置界面（直接调用设置类的绘制方法，参考MAP）
        public override void DoSettingsWindowContents(Rect inRect)
        {
            base.DoSettingsWindowContents(inRect);
            settings.DoWindowContents(inRect);
        }

        // 设置分类名称（游戏内显示）
        public override string SettingsCategory()
        {
            return "Hydroponics Expanded Continued（密集水培续作）";
        }
    }
}