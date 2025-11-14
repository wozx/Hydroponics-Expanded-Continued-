using System;
using System.Collections.Generic;
using System.Linq;
using HydroponicsExpanded.Enums;    // 引入水培扩展模组的枚举类（如生长阶段枚举）
using HydroponicsExpanded.ModExtension;    // 引入水培扩展模组的模组扩展类（如容量扩展）
using HydroponicsExpanded.Utility;    // 引入水培扩展模组的工具类
using RimWorld;    // 引入RimWorld核心游戏类（如建筑、植物、地图相关）
using UnityEngine;    // 引入Unity引擎类（如向量、材质相关）
using Verse;    // 引入RimWorld通用工具类（如坐标、物品操作）
using Verse.AI;    // 引入RimWorldAI相关类（如任务、 pawn 行为）
using Verse.Sound;    // 引入RimWorld音效类


// 密集水培盆建筑类
// 继承植物种植建筑基类，实现物品持有者接口（管理内部植物存储）和可设置种植植物接口（支持选择种植作物）
// 标记[StaticConstructorOnStartup]：模组启动时自动执行静态成员初始化
namespace HydroponicsExpanded
{
    [StaticConstructorOnStartup]
    public class BuildingDenseHydroponicsBasin : Building_PlantGrower, IThingHolder, IPlantToGrowSettable
    {
        // 内部物品容器：用于存储水培盆中的植物（非可视化阶段）
        private ThingOwner _innerContainer;

        // 水培盆容量：最多可容纳的植物数量，默认4株
        // 可通过CapacityExtension（容量扩展）模组扩展来修改该值
        private int _capacity = 4; // Modified by CapacityExtension DefModExtension 由容量扩展定义模块扩展修改

        // 最高生长进度：跟踪内部植物的最高生长百分比（用于绘制进度条）
        private float _highestGrowth = 0f;

        // 电力交易组件：管理水培盆的电力消耗/输出（如开机/待机功耗）
        private CompPowerTrader _compPowerTrader;

        // 水培盆当前阶段：默认初始为播种阶段
        private HydroponicsStage _stage = HydroponicsStage.Sowing;

        // 水培盆阶段属性（只读外部访问，内部修改）
        // 设置阶段时自动调整电力消耗：播种/收获阶段用待机功耗，生长阶段用正常功耗
        public HydroponicsStage Stage
        {
            get => _stage;
            private set
            {
                if (_compPowerTrader == null)
                {
                    Log.ErrorOnce($"HE_Quantum_Hydroponics at {Position} has null _compPowerTrader!", GetHashCode());
                    _stage = value;
                    return;
                }

                // 新增：获取耗电量倍率（默认1.0x）
                //float powerMultiplier = HydroponicsMod.settings.powerConsumptionMultiplier;
                float powerMultiplier = HydroponicsMod.settings?.powerConsumptionMultiplier ?? 1.0f;

                switch (value)
                {
                    // 播种阶段：植物未达到容量，处于待种植状态
                    case HydroponicsStage.Sowing:
                    // 收获阶段：植物成熟，等待放置到地表
                    case HydroponicsStage.Harvest:
                        // 待机功耗 = 基础待机功耗 × 倍率（负数表示消耗）
                        float idlePower = _compPowerTrader.Props.idlePowerDraw * powerMultiplier;
                        _compPowerTrader.PowerOutput = -idlePower;
                        break;
                    // 生长阶段：植物在内部生长，需满负荷供电
                    case HydroponicsStage.Grow:
                        // 正常功耗 = 基础正常功耗 × 倍率（负数表示消耗）
                        float activePower = _compPowerTrader.Props.PowerConsumption * powerMultiplier;
                        _compPowerTrader.PowerOutput = -activePower;
                        break;
                    // 异常阶段：抛出参数错误（防止无效阶段值）
                    default:
                        throw new ArgumentOutOfRangeException();
                }
                // 更新当前阶段
                _stage = value;
            }
        }

        // 构造函数：初始化内部物品容器
        // 容器绑定当前水培盆实例，不允许自动吸收物品（需手动添加）
        public BuildingDenseHydroponicsBasin()
        {
            // 显式传递三个参数：持有者、是否仅允许一个堆叠、序列化方式
            _innerContainer = new ThingOwner<Thing>(this, false, LookMode.Deep);
        }

        // 实现IPlantToGrowSettable接口：返回水培盆占据的所有坐标（用于种植范围判断）
        IEnumerable<IntVec3> IPlantToGrowSettable.Cells
        {
            get { return this.OccupiedRect().Cells; }
        }

        // 播种阶段逻辑（每TickRare执行一次）
        // 处理地表植物的筛选、存储，达到容量后切换到生长阶段
        private void SowTick()
        {
            // 判断是否达到容量上限（内部容器植物数量 >= 设定容量）
            bool capacityReached = _innerContainer.Count >= _capacity;

            // TODO: 此处逻辑存疑，需确认为何遍历当前水培盆上的植物
            foreach (Plant plant in PlantsOnMe)
            {
                // 枯萎的植物会被销毁，不会被添加到内部容器中。
                // 一旦达到容量，所有植物都将被忽略。
                if (capacityReached || plant.Blighted)
                {
                    plant.Destroy();
                    continue;
                }

                // 当植物正在播种时，它们是看不见的，但我们希望等到它们播种后再将其添加到内部容器中。
                // 当植物被收获时，它们会被放在顶部，但我们不想取这些。因此，我们只需要处于“生长”阶段的植物。
                if (plant.LifeStage != PlantLifeStage.Growing)
                    continue;

                // 否则，我们就把这株植物移到地下（从地表移除，添加到内部容器）
                plant.DeSpawn();
                TryAcceptThing(plant);

                // 如果容量已达到，请重新计算（防止添加后超出容量）
                capacityReached = _innerContainer.Count >= _capacity;
            }

            // 如果达到最大容量，那么我们就应该进入增长阶段（生长阶段）
            if (capacityReached)
            {
                Stage = HydroponicsStage.Grow;

                // 有些植物可能被漏掉了，所以回去把仍然在上面的任何东西都除掉（确保地表无残留植物）
                foreach (Plant plant in PlantsOnMe)
                    plant.Destroy();

                // 播放音效，提示已切换到生长阶段（使用低温休眠舱接收的音效）
                SoundDefOf.CryptosleepCasket_Accept.PlayOneShot(new TargetInfo(Position, Map));

                // 将最高生长进度设为跟踪植物的生长进度，确保进度条显示准确
                _highestGrowth = ((Plant)_innerContainer[0]).Growth;

                // 路径规划中可能存在未完成的播种任务，这些任务可能在阶段切换后仍会播种植物
                // 这会导致极少数情况下出现异常的随机植物
                // 为修复此问题，我们只需取消所有与当前水培盆相关的待处理播种任务
                CancelActiveJobs();
            }
        }


        // 生长阶段逻辑（每TickRare执行一次）
        // 处理内部植物的生长计算，成熟后切换到收获阶段；无植物时返回播种阶段
        private void GrowTick()
        {
            // 如果内部容器中没有植物，重置生长百分比并返回播种阶段
            if (_innerContainer.Count == 0)
            {
                Stage = HydroponicsStage.Sowing;
                _highestGrowth = 0f;
                return;
            }

            // 尽管方法名是“CanAcceptSowNow”，但此处实际是电力检查：无电力时不允许植物生长  11.5：是否替换 base.CanAcceptSowNow() 为 _compPowerTrader.PowerOn
            if (!base.CanAcceptSowNow()) return;

            // 容器中的第一株植物作为“跟踪植物”（用于统一计算生长进度） growthTrackingPlant 水培盆内部容器中第一株植物的实例
            // 确保跟踪植物有效且有 Map 引用 检查容器中第一株植物是否有效
            // 此类型检查是为了防止空引用警告：前面的.Count检查已确保容器非空，但编译器无法识别
            if (!(_innerContainer[0] is Plant growthTrackingPlant))
            {
                Log.Warning("[HydroponicsExpanded] 密集水培盆 容器中存在无效植物");
                return;
            }

            if (growthTrackingPlant.Destroyed)
            {
                Log.Warning("[HydroponicsExpanded] 密集水培盆 容器毁坏");
                return;
            }

            // 已通过TickLongPrefix完成 growthTrackingPlant.Map为null时跳过TickLong逻辑（避免空引用崩溃）


            // 温度和时间段检查：判断当前环境是否适合植物生长
            if (IsResting() == false)
            {
                // 20251107 新增
                // 直接通过 ThingDef.plant 获取作物的植物属性（无 PlantDef 类）
                PlantProperties plantProps = growthTrackingPlant.def.plant;
                if (plantProps == null)
                {
                    Log.Warning($"[HydroponicsExpanded] 作物 {growthTrackingPlant.def.label} 缺少植物属性配置");
                    return;

                    // 计算单次生长增量：基于植物生长周期（天）转换为TickRare周期的增量
                    //60000f = 1游戏天的Tick数，250f = TickRare的执行间隔（每250Tick执行一次）
                    //float growthAmount = 1f / (60_000f * growthTrackingPlant.def.plant.growDays) * 250f;
                    // 调试控件可能将生长进度设为100%，因此此处用Math.Min限制最大值为1（即100%）
                    //growthTrackingPlant.Growth = Math.Min(1f, growthTrackingPlant.Growth + def.fertility * growthAmount);
                }

                // 计算单次生长增量：基于植物生长周期（天）转换为TickRare周期的增量 60000f = 1游戏天的Tick数，250f = TickRare的执行间隔（每250Tick执行一次）
                float growthAmount = 1f / (60_000f * plantProps.growDays) * 250f;

                // 关键：乘以Mod设置的生长速率倍率（从单例中获取）
                //float rateMultiplier = HydroponicsMod.settings.growthRateMultiplier;
                float rateMultiplier = HydroponicsMod.settings?.growthRateMultiplier ?? 1.0f;

                growthAmount *= rateMultiplier; // 应用倍率

                // 最终生长进度 = 当前进度 + 倍率调整后的增量
                float finalGrowth = growthTrackingPlant.Growth + def.fertility * plantProps.fertilitySensitivity * growthAmount;

                // Growth是植物的「生长进度条核心变量」0-1的浮点数
                // 计算单次生长增量： 基础速率 × def.fertility 是「水培盆提供的肥力加成」 × 作物肥力敏感性
                //float finalGrowth = growthTrackingPlant.Growth + def.fertility * plantProps.fertilitySensitivity * growthAmount;

                // 限制生长进度不超过100%
                growthTrackingPlant.Growth = Math.Min(1f, finalGrowth);

                // 更新最高生长进度（与跟踪植物同步）
                _highestGrowth = growthTrackingPlant.Growth;
            }

            // 当植物生长完成（进入成熟阶段），切换到收获阶段
            // 即使当前不满足生长条件（如夜间/低温），调试控件也可能将植物设为成熟，因此此处仍需检查
            if (growthTrackingPlant.LifeStage == PlantLifeStage.Mature)
                Stage = HydroponicsStage.Harvest;
        }

        /// <summary>
        /// 判断水培盆是否处于“休息状态”（不适合植物生长的环境）
        /// </summary>
        /// <returns>如果水培盆处于休息状态则返回<c>true</c>，否则返回<c>false</c></returns>
        private bool IsResting()
        {
            // 1107新增逻辑：如果用户勾选了禁用休眠，则强制允许生长（忽略休息状态）
            bool aaa = HydroponicsMod.settings?.disablePlantDormancy ?? false;

            if (aaa)
            {
                return false;
            }
            else
            {
                // 获取水培盆当前位置的温度
                float temperature = Position.GetTemperature(Map);
                // 休息条件：温度不在10℃~42℃范围内，或当前时间不在白天（游戏内时间占比0.25~0.8，约6点~19点）
                return !(temperature.Between(10f, 42f) && GenLocalDate.DayPercent(this).Between(0.25f, 0.8f));
            }
        }

        // 收获阶段逻辑（每TickRare执行一次）
        // 将内部成熟植物放置到地表，处理可重复收获植物，无植物时返回播种阶段
        private void HarvestTick()
        {
            // 尝试将容器中的每株植物放置到水培盆占据的任意坐标
            foreach (Thing nextInnerThing in _innerContainer)
            {
                var nextPlant = (Plant)nextInnerThing;

                // 已占用的坐标数量（用于判断是否无空位放置）
                int occupiedCells = 0;

                // 遍历水培盆占据的所有坐标
                foreach (IntVec3 currentCell in this.OccupiedRect())
                {
                    // 获取当前坐标的所有物品
                    List<Thing> cellThings = Map.thingGrid.ThingsListAt(currentCell);

                    // 如果坐标已被其他植物占用，跳过该坐标并计数
                    if (cellThings.OfType<Plant>().Any())
                    {
                        occupiedCells++;
                        continue;
                    }

                    // 将植物生长进度设为100%（确保成熟可收获）
                    nextPlant.Growth = 1f;
                    // 将植物从内部容器放置到当前坐标（直接放置，不触发额外逻辑）
                    _innerContainer.TryDrop(nextPlant, currentCell, Map, ThingPlaceMode.Direct, out _);
                    break; // 放置成功后，处理下一株植物
                }

                // 如果所有坐标都被占用，停止放置（防止无限循环）
                if (occupiedCells >= this.OccupiedRect().Area)
                    break;
            }

            // 对于可重复收获的植物（收获后不销毁的植物），如果判断其近期已收获，則销毁（避免重复叠加）
            foreach (Plant plant in PlantsOnMe)
            {
                // 跳过一次性收获植物（收获后自动销毁的类型）
                if (plant.def.plant.HarvestDestroys) continue;

                // 仅当可重复收获植物的生长进度在“收获阈值~收获阈值+20%”且不超过90%时，才判定为“近期已收获”
                // （若存在生长进度达90%才收获的植物，此数值可能需要调整）
                var minGrowth = plant.def.plant.harvestAfterGrowth;
                if (plant.Growth.Between(minGrowth, Math.Min(0.9f, minGrowth + 0.2f), inclusive: true))
                    plant.Destroy();
            }

            // 所有植物都已收获（内部容器为空），切换回播种阶段
            if (_innerContainer.Count == 0)
                Stage = HydroponicsStage.Sowing;
        }





        // 阶段逻辑分发方法：根据当前阶段执行对应阶段的逻辑
        private void TickStage(HydroponicsStage stage)
        {
            switch (stage)
            {
                case HydroponicsStage.Sowing:
                    SowTick();
                    break;
                case HydroponicsStage.Grow:
                    GrowTick();
                    break;
                case HydroponicsStage.Harvest:
                    HarvestTick();
                    break;
                // 异常阶段：抛出错误，提示无法识别的阶段
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(stage), "密集水培盆TickRare方法中无法识别当前阶段");
            }
        }

        // 重写基类TickRare方法：每250Tick执行一次（游戏内约5秒）
        // 处理阶段逻辑、阶段切换后的二次执行、无电力时的植物腐烂
        public override void TickRare()
        {
            // 在开始时检查是否所有需要的对象都已经初始化
            if (_compPowerTrader == null || _innerContainer == null || PlantsOnMe == null)
            {
                Log.Error("一个或多个所需的对象未正确初始化。");  // One or more required objects are not initialized properly.
                return;
            }

            // 确保当前对象有效
            if (this.Destroyed)
            {
                Log.Error("一个正在建设中的水盆已经被摧毁。"); // BuildingDenseHydroponicsBasin has been destroyed.
                return;
            }

            // 核心检查：建筑已销毁或Map为空时，不执行任何逻辑
            if (Destroyed || Map == null)
                return;

            // 记录初始阶段（用于判断阶段是否变更）
            HydroponicsStage initialStage = Stage;
            // 执行当前阶段的逻辑
            TickStage(Stage);

            // 如果阶段发生变更（如从生长→收获），再次执行新阶段的逻辑
            // （支持阶段即时切换，避免等待下一个TickRare）
            if (_stage != initialStage)
                TickStage(Stage);

            // 无电力时（无法播种/生长），对所有植物施加腐烂伤害

            // 11.5：是否替换 base.CanAcceptSowNow() 为 _compPowerTrader.PowerOn
            if (!base.CanAcceptSowNow())
            {
                // 对内部容器中的植物施加腐烂伤害
                foreach (Thing thing in _innerContainer)
                    ((Plant)thing).TakeDamage(new DamageInfo(DamageDefOf.Rotting, 1f));
                // 对地表的植物施加腐烂伤害
                foreach (Plant plant in PlantsOnMe)
                    plant.TakeDamage(new DamageInfo(DamageDefOf.Rotting, 1f));
            }
        }


        /**
         * 取消所有与当前水培盆种植区域相关的活跃播种任务
         * （用于阶段切换到生长阶段时，清理未完成的播种任务，避免异常植物生成）
         */
        private void CancelActiveJobs()
        {
            // 获取当前水培盆占据的坐标区域
            CellRect region = this.OccupiedRect();
            // 遍历地图上所有已生成的pawn（殖民者、动物等）
            foreach (Pawn pawn in Map.mapPawns.AllPawnsSpawned)
            {
                // 囚犯无法执行播种任务（奴隶可以），跳过囚犯
                if (pawn.IsPrisoner) continue;

                //11.5新增： 先校验 pawn.jobs 是否为 null（避免调用 AllJobs() 时崩溃）
                if (pawn.jobs == null) continue;

                // 遍历pawn的所有任务（当前任务和排队任务）
                foreach (Job job in pawn.jobs.AllJobs())
                {
                    if (job == null) continue; // 11.5新增：先判断 job 不为 null

                    // 11.5新增：处理“当前正在执行的播种任务”（1.6 中 AllJobs() 可能不包含当前任务）
                    Job currentJob = pawn.jobs.curJob;
                    if (currentJob != null && currentJob.def == JobDefOf.Sow && region.Contains(currentJob.targetA.Cell))
                    {
                        //Log.Message($"{pawn.NameFullColored} 已取消位于坐标 {currentJob.targetA.Cell} 的当前播种任务 ");
                        pawn.jobs.EndCurrentJob(JobCondition.Incompletable, false);
                    }

                    // 仅处理播种任务（忽略其他类型任务）
                    if (job.def != JobDefOf.Sow) continue;
                    // 仅处理当前水培盆区域内的播种任务
                    if (!region.Contains(job.targetA.Cell)) continue;

                    // 日志提示：取消了某个pawn的播种任务
                    Log.Message($"取消了pawn {pawn.NameFullColored} 在坐标 {job.targetA.Cell} 的播种任务");

                    // 取消该任务，且不允许重新生成（标记为“无法完成”）
                    pawn.jobs.EndCurrentOrQueuedJob(job, JobCondition.Incompletable, false);
                }
            }
        }


        /**
        * 取消所有与当前水培盆种植区域相关的活跃播种任务
        * （用于阶段切换到生长阶段时，清理未完成的播种任务，避免异常植物生成）
        */
        //private void CancelActiveJobs()
        //{
        //    // 获取当前水培盆占据的坐标区域
        //    CellRect region = this.OccupiedRect();
        //    // 遍历地图上所有已生成的pawn（排除动物、囚犯、已死亡的pawn  先校验 pawn.jobs 为 null（避免调用 AllJobs() 时崩溃））
        //    foreach (Pawn pawn in Map.mapPawns.AllPawnsSpawned.Where(p => !p.IsPrisoner && p.jobs != null && !p.Dead && !p.RaceProps.Animal))
        //    {

        //        // 遍历pawn的所有任务（当前任务和排队任务）
        //        foreach (Job job in pawn.jobs.AllJobs())
        //        {
        //            if (job == null) continue; // 11.5新增：先判断 job 不为 null

        //            // 11.5新增：处理“当前正在执行的播种任务”（1.6 中 AllJobs() 可能不包含当前任务）
        //            Job currentJob = pawn.jobs.curJob;
        //            if (currentJob != null && currentJob.def == JobDefOf.Sow && region.Contains(currentJob.targetA.Cell))
        //            {
        //                //Log.Message($"{pawn.NameFullColored} 已取消位于坐标 {currentJob.targetA.Cell} 的当前播种任务 ");
        //                pawn.jobs.EndCurrentJob(JobCondition.Incompletable, false);
        //            }
        //            // 仅处理播种任务（忽略其他类型任务）
        //            if (job.def != JobDefOf.Sow) continue;
        //            // 仅处理当前水培盆区域内的播种任务
        //            if (!region.Contains(job.targetA.Cell)) continue;

        //            // 优化4：仅在开发者模式下输出日志（减少日志IO开销）
        //            if (DebugSettings.ShowDevGizmos)
        //                Log.Message($"取消了pawn {pawn.NameFullColored} 在坐标 {job.targetA.Cell} 的播种任务");

        //            // 取消该任务，且不允许重新生成（标记为“无法完成”）
        //            pawn.jobs.EndCurrentOrQueuedJob(job, JobCondition.Incompletable, false);
        //        }
        //    }
        //}



        // 静态材质：水培盆生长进度条（有电力时）- 绿色（RGB：0.2, 0.85, 0.2）
        private static readonly Material HydroponicPoweredFillMaterial =
            SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.2f, 0.85f, 0.2f));

        // 静态材质：水培盆生长进度条（无电力时）- 红色（RGB：0.82, 0, 0）
        private static readonly Material HydroponicUnpoweredFillMaterial =
            SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.82f, 0f, 0f));

        // 静态材质：水培盆生长进度条（空白部分）- 深灰色（RGB：0.3, 0.3, 0.3）
        private static readonly Material HydroponicUnfilledMaterial =
            SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.3f, 0.3f, 0.3f));


        // 重写基类绘制方法：绘制水培盆模型及生长进度条（含作物图标）
        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            // 先执行基类绘制（绘制水培盆本身的模型）
            base.DrawAt(drawLoc, flip);

            // 仅在生长阶段绘制生长进度条和作物图标（其他阶段无需显示）
            if (_stage == HydroponicsStage.Grow)
            {
                // 构建进度条参数
                var bar = new GenDraw.FillableBarRequest
                {
                    center = drawLoc + Vector3.up * 0.1f, // 进度条中心点（在水培盆模型上方0.1单位）
                    size = new Vector2(DrawSize.y - 0.4f, DrawSize.x - 0.4f), // 进度条尺寸（比水培盆小0.4单位）
                    margin = 0.15f, // 进度条边距（与模型边缘的距离）
                    fillPercent = _highestGrowth, // 填充比例（等于最高生长进度）
                    // 有电力时用绿色材质，无电力时用红色材质
                    filledMat = base.CanAcceptSowNow()
                        ? HydroponicPoweredFillMaterial
                        : HydroponicUnpoweredFillMaterial,
                    unfilledMat = HydroponicUnfilledMaterial // 空白部分材质
                };

                // 旋转进度条：将当前水培盆的旋转方向顺时针旋转90度（确保进度条方向正确）
                Rot4 rotation = Rotation;
                rotation.Rotate(RotationDirection.Clockwise);
                bar.rotation = rotation;

                // 绘制进度条
                GenDraw.DrawFillableBar(bar);

                // -------------------------- 新增：绘制作物图标（20251107） --------------------------
                if (_innerContainer.Count > 0 && _innerContainer[0] is Plant targetPlant && targetPlant.def != null)
                {
                    Graphic cropGraphic = targetPlant.Graphic;
                    if (cropGraphic != null)
                    {
                        // 1. 缩放设置（1.25f，保留不变）
                        float iconScale = 1.1f;
                        // 2. 位置设置（进度条上方0.03f，保留不变）
                        Vector3 iconPosition = bar.center + Vector3.up * 0.03f;

                        // 核心修改：强制使用图标默认方向（Rot4.North = 北方，RimWorld 图标准默认朝向）
                        // 不管水培盆、进度条朝哪个方向，图标都保持原始默认方向，不做任何旋转
                        Rot4 iconRot = Rot4.North;
                        Quaternion iconRotation = iconRot.AsQuat;

                        // 3. 用Matrix4x4实现缩放（保留你的逻辑，无修改）
                        Matrix4x4 matrix = Matrix4x4.TRS(
                            iconPosition,           // 位置
                            iconRotation,           // 旋转（固定默认方向）
                            Vector3.one * iconScale // 缩放（x/y/z轴统一，避免变形）
                        );

                        // 4. 原生绘制（参数用固定的默认旋转，确保图标/材质方向一致）
                        GenDraw.DrawMeshNowOrLater(
                            cropGraphic.MeshAt(iconRot), // 用默认旋转获取网格（图标原始形状）
                            matrix,
                            cropGraphic.MatAt(iconRot, targetPlant), // 用默认旋转获取材质（无任何方向反转）
                            false // 立即绘制，保留你的逻辑
                        );
                    }
                }
                // -------------------------------------------------------------

            }
        }



        // 重写基类检查面板文本方法：添加水培盆当前阶段、容量占用、生长进度等信息
        public override string GetInspectString()
        {
            // 先获取基类的检查文本（如种植的植物类型、 fertility 等）
            string inspectString = base.GetInspectString();

            // 添加当前阶段信息（换行分隔）
            inspectString += "\n";
            switch (_stage)
            {
                case HydroponicsStage.Sowing:
                    inspectString += "HydroponicsExpanded.SowingStage".Translate(); // 翻译“播种阶段”（多语言支持）
                    break;
                case HydroponicsStage.Grow:
                    inspectString += "HydroponicsExpanded.GrowStage".Translate(); // 翻译“生长阶段”
                    break;
                case HydroponicsStage.Harvest:
                    inspectString += "HydroponicsExpanded.HarvestStage".Translate(); // 翻译“收获阶段”
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }

            // 添加容量占用信息（已用容量/总容量）
            inspectString += "\n";
            inspectString += "HydroponicsExpanded.OccupiedBays".Translate() +
                             $": {_innerContainer.Count()} / {_capacity}";

            // 如果内部有植物，添加生长进度信息（百分比）
            if (_innerContainer.Count > 0)
            {
                inspectString += "\n";
                inspectString += "HydroponicsExpanded.Growth".Translate() + $": {_highestGrowth * 100f:#0}%";

                // 如果当前处于休息状态，添加“休息中”标记
                if (IsResting())
                {
                    inspectString += " (" + "HydroponicsExpanded.Resting".Translate() + ")";
                }
            }

            return inspectString;
        }

        // 尝试接收物品（植物）到内部容器
        // 返回值：true=接收成功，false=接收失败
        protected virtual bool TryAcceptThing(Thing thing)
        {
            // 先检查容器是否能接收该物品（如物品类型是否为植物）
            if (!_innerContainer.CanAcceptAnyOf(thing))
                return false;

            // 如果物品没有持有者（如刚生成的植物），直接添加到容器
            if (thing.holdingOwner == null) return _innerContainer.TryAdd(thing);

            // 如果物品有持有者，通过“转移到容器”方法添加（确保所有权正确转移）
            thing.holdingOwner.TryTransferToContainer(thing, _innerContainer, thing.stackCount);
            return true;
        }





        /**
         * 重写基类方法：仅允许在“播种阶段”进行播种
         * 生长/收获阶段时，水培盆处于“密封”状态，不接受新的播种
         */
        public new bool CanAcceptSowNow()
        {
            return base.CanAcceptSowNow() && _stage == HydroponicsStage.Sowing;
            // 11.5：是否替换 base.CanAcceptSowNow() 为 _compPowerTrader.PowerOn
        }

        // 重写基类生成时初始化方法：在地图上生成水培盆时执行
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);

            // 获取当前水培盆的电力交易组件（初始化电力管理） 确保电力组件存在
            _compPowerTrader = GetComp<CompPowerTrader>();
            if (_compPowerTrader == null)
            {
                Log.Error($"BuildingDenseHydroponicsBasin at {Position} is missing CompPowerTrader!");
                return;
            }

            // 尝试获取容量扩展模组扩展：如果存在，用扩展值覆盖默认容量
            var modExtension = def.GetModExtension<CapacityExtension>();
            if (modExtension != null)
            {
                _capacity = modExtension.capacity;
            }

            //  如果不是从存档重新加载（新生成的水培盆），销毁其占据坐标上的所有植物（避免初始植物干扰）
            if (!respawningAfterLoad)
            {
                foreach (Plant plant in PlantsOnMe)
                {
                    plant.Destroy();
                }
            }

        }

        // 实现IThingHolder接口：获取子物品持有者（用于 RimWorld 内部物品管理）
        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, GetDirectlyHeldThings());
        }

        // 实现IThingHolder接口：获取当前直接持有的物品容器（返回内部植物容器）
        public ThingOwner GetDirectlyHeldThings()
        {
            // TODO: 原模组此处为何返回null？这是否是预期用法？需进一步研究
            return _innerContainer;
        }

        // 重写基类存档方法：保存/加载水培盆数据（支持存档功能）
        public override void ExposeData()
        {
            base.ExposeData();

            // 确保 _innerContainer 不为 null
            if (Scribe.mode == LoadSaveMode.LoadingVars && _innerContainer == null)
            {
                _innerContainer = new ThingOwner<Thing>(this);
            }

            // 深度保存内部容器（包含其中的植物数据）
            Scribe_Deep.Look(ref _innerContainer, "innerContainer", this);
            // 保存当前阶段（默认值为生长阶段，防止加载时阶段异常）
            Scribe_Values.Look(ref _stage, "growingStage", HydroponicsStage.Grow);
            // 保存最高生长进度
            Scribe_Values.Look(ref _highestGrowth, "highestGrowth");
        }

        // 重写基类销毁方法：销毁水培盆时清理内部植物
        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            // 清空内部容器并销毁所有植物（避免内存泄漏）
            _innerContainer.ClearAndDestroyContents();
            base.Destroy(mode);
        }

        // 重写基类移除方法：将水培盆从地图移除时清理内部植物和地表植物
        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            // 清空内部容器并销毁所有植物
            _innerContainer.ClearAndDestroyContents();
            // 销毁水培盆占据坐标上的所有地表植物
            foreach (Plant item in PlantsOnMe)
                item.Destroy();
            base.DeSpawn(mode);
        }

        // 重写基类设置种植植物方法：切换种植的植物类型时清理现有植物
        public new void SetPlantDefToGrow(ThingDef plantDef)
        {
            base.SetPlantDefToGrow(plantDef);
            // 仅在播种阶段执行清理（生长/收获阶段不允许切换植物类型）
            if (_stage != HydroponicsStage.Sowing) return;

            // 清空内部容器并销毁所有植物
            _innerContainer.ClearAndDestroyContents();
            // 销毁地表所有植物
            foreach (Plant item in PlantsOnMe) item.Destroy();
        }

        // 重写基类获取交互控件方法：添加开发者模式下的调试控件
        public override IEnumerable<Gizmo> GetGizmos()
        {
            // 先返回基类的交互控件（如“设置种植植物”控件）
            // 注：原注释标记“Literally useless”，但实际基类控件可能有用，保留逻辑
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            // 仅在开发者模式下显示调试控件（普通玩家不可见）
            if (!DebugSettings.ShowDevGizmos)
            {
                yield break;
            }

            // 调试控件1：将内部跟踪植物的生长进度设为100%（快速测试收获阶段）
            if (_innerContainer.Count > 0)
            {
                var growTrackedAction = new Command_Action
                {
                    defaultLabel = "DEV: Grow tracked plant", // 控件名称（开发者可见）
                    action = delegate {
                        // 获取第一株跟踪植物，将生长进度设为100%
                        var trackedPlant = (Plant)_innerContainer[0];
                        trackedPlant.Growth = 1f;
                    }
                };
                yield return growTrackedAction;
            }

            // 调试控件2：清空内部容器中的所有植物（快速重置水培盆状态）
            var clearContainedPlants = new Command_Action
            {
                defaultLabel = "DEV: Clear contained plants", // 控件名称（开发者可见）
                action = delegate {
                    // 计数销毁的植物数量
                    var i = 0;

                    // 循环销毁所有内部植物（容器为空时停止）
                    while (_innerContainer.Count > 0)
                    {
                        var plant = (Plant)_innerContainer[0];
                        plant.Destroy();
                        i++;
                    }

                    // 显示提示消息：销毁了多少株植物（无声消息，不打断游戏）
                    Messages.Message(new Message($"{i} plants destroyed.", MessageTypeDefOf.SilentInput, this));
                }
            };
            yield return clearContainedPlants;
        }
    }
}