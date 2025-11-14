using System;
using Verse;
using RimWorld;
using UnityEngine;

namespace HydroponicsExpanded
{
    public class HydroponicsSettings : ModSettings
    {
        // 所有设置字段（与之前一致，无变化）
        public float growthRateMultiplier = 1.0f;
        public bool drawCropIcon = false;
        public float powerConsumptionMultiplier = 1.0f;
        public bool disablePlantDormancy = false;

        // 序列化（参考MAP，简洁原生写法）
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref growthRateMultiplier, "GrowthRateMultiplier", 1.0f);
            Scribe_Values.Look(ref drawCropIcon, "DrawCropIcon", false);
            Scribe_Values.Look(ref powerConsumptionMultiplier, "PowerConsumptionMultiplier", 1.0f);
            Scribe_Values.Look(ref disablePlantDormancy, "DisablePlantDormancy", false);

            // 范围限制（保留）
            growthRateMultiplier = (float)Math.Clamp(growthRateMultiplier, 0.5f, 3.0f);
            powerConsumptionMultiplier = (float)Math.Clamp(powerConsumptionMultiplier, 0.5f, 2.0f);
        }

        // 绘制设置窗口（参考MAP的DoWindowContents，保持原界面逻辑）
        public void DoWindowContents(Rect inRect)
        {
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(inRect);

            // 1. 生长速率设置
            listing.Label("=== 生长速率设置 ===");
            listing.Label($"当前倍率：{growthRateMultiplier:F1}x");
            listing.Label("（拖动滑块调整，范围：0.5x ~ 3.0x，默认1.0x）");
            listing.Gap(4f);
            growthRateMultiplier = listing.Slider(growthRateMultiplier, 0.5f, 3.0f);
            growthRateMultiplier = (float)Math.Round(growthRateMultiplier * 10f) / 10f;
            listing.Gap(15f);

            // 2. 显示设置
            listing.Label("=== 显示设置 ===");
            bool drawIcon = drawCropIcon;
            listing.CheckboxLabeled(
                label: "生长阶段绘制作物图标",
                checkOn: ref drawIcon,
                tooltip: "勾选后，水培盆生长阶段会在进度条中间显示作物图标（默认关闭）"
            );
            drawCropIcon = drawIcon;
            listing.Gap(15f);

            // 3. 功能设置
            listing.Label("=== 功能设置 ===");
            bool disableDormancy = disablePlantDormancy;
            listing.CheckboxLabeled(
                label: "禁用水栽培植物休眠",
                checkOn: ref disableDormancy,
                tooltip: "勾选后，水培盆内植物无视光照/夜间/低温，持续生长（不休眠）；默认关闭"
            );
            disablePlantDormancy = disableDormancy;
            listing.Gap(15f);

            // 4. 耗电量设置
            listing.Label("=== 耗电量设置 ===");
            listing.Label($"当前耗电量倍率：{powerConsumptionMultiplier:F1}x");
            listing.Label("（拖动滑块调整，范围：0.5x ~ 2.0x，默认1.0x）");
            listing.Gap(4f);
            powerConsumptionMultiplier = listing.Slider(powerConsumptionMultiplier, 0.5f, 2.0f);
            powerConsumptionMultiplier = (float)Math.Round(powerConsumptionMultiplier * 10f) / 10f;
            listing.Gap(15f);

            // 保存按钮（调用原生Write方法）
            if (listing.ButtonText("保存所有设置"))
            {
                Write(); // ModSettings原生方法，保存设置
                Messages.Message("水培盆所有设置已保存！", MessageTypeDefOf.SilentInput);
            }

            listing.End();
        }

        // 空实现的ApplySettings（配合Mod主类的延迟事件，参考MAP）
        // 后续如果需要在设置生效时执行逻辑（如刷新建筑状态），可在这里添加
        public void ApplySettings()
        {
            // 目前无需额外逻辑，占位即可
        }
    }
}