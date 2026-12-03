using System;
using System.Collections.Generic;
using LittleGluttonAnt.Map;

namespace LittleGluttonAnt
{
    public class Ant
    {
        public const float MAX_HEALTH = 10f;

        public float health { get; private set; } = MAX_HEALTH;
        public (int X, int Y) pos { get; private set; }
        public World world { get; private set; }

        // 核心状态
        public AntState state { get; private set; } = AntState.Idle;
        public int foodEaten { get; private set; } = 0;

        /// <summary>
        /// 死因（A4）。只在第一次死亡时写入，之后不再改动。
        /// 结束画面靠它显示"你是淹死的 / 摔死的 / 踩陷阱死的"。
        /// </summary>
        public DamageType? deathCause { get; private set; }

        // 移动与计时
        private List<WorldNode> path;
        private int pathIndex;
        private (int X, int Y) pathTarget;   // 当前路径的终点（哪一格食物）
        private int moveCooldown = 0;        // >0 表示本 tick 只能原地等（水里走太慢）
        private int waterTicks = 0;          // 连续泡在普通水里的 tick 数
        private int repathWait = 0;          // 寻路失败后的冷却，避免每 tick 都做全量 A*
        private int lastFoodVersion = -1;    // 上一次寻路时玩家放了几个食物（用于判断要不要重规划）

        // ---- 规则常量：全部集中在这里，方便调参 ----
        private const int WATER_MOVE_TICKS = 2;          // 在水里走一格要几个 tick
        private const int DROWN_GRACE_TICKS = 12;        // 泡水多少 tick 后开始掉血
        private const float DROWN_DAMAGE_PER_TICK = 0.5f;// 溺水每 tick 掉多少血
        private const float FALL_HEIGHT_THRESHOLD = 2.5f;// 往下走超过这个落差就算"摔"
        private const float FALL_DAMAGE_RATE = 0.8f;     // 摔落伤害 = 落差 x 这个系数
        private const int REPATH_INTERVAL_TICKS = 4;     // 寻路失败后隔几个 tick 再试

        public enum AntState { Idle, Moving, Dead, Full }
        public enum DamageType { Fall, Trap, Drown, OutOfWorld }

        public Ant(World world)
        {
            this.world = world ?? throw new ArgumentNullException(nameof(world));
            this.pos = world.spawnPos;
        }

        // ==================================================================
        //  这里就是每次 250ms 触发的 Tick
        //
        //  【顺序很重要】(A3)
        //    "结算当前所站格子" 和 "能不能移动" 是两件独立的事。
        //    原来把移动冷却放在最前面，冷却期间直接 return，
        //    结果在水里等待的那些 tick 既不算溺水、也吃不到脚下的食物。
        // ==================================================================
        public void runTick()
        {
            // ① 已经结束的局（死了 / 吃饱了），什么都不做
            if (state == AntState.Dead || state == AntState.Full) return;

            // ② 防御性检查（A5）：坐标跑到地图外 → 直接判死。
            //    原来这里会让 world.getWorldNode 抛异常，把整个 tick 打崩。
            if (!world.TryGetWorldNode(pos, out WorldNode here))
            {
                Die(DamageType.OutOfWorld);
                return;
            }

            if (repathWait > 0) repathWait--;

            // ③ 结算"当前所站格子"的环境伤害（溺水 / 陷阱）。
            //    与移动无关，所以必须在冷却判断【之前】。
            HandleEnvironmentDamage(here);
            if (state == AntState.Dead) return;   // 踩到陷阱：当场去世，本 tick 不再做任何事（A2）

            // ④ 吃脚下的食物（同样与移动无关）
            if (CheckAndEatFood()) return;

            // ⑤ 目标食物已经没了（被玩家撤销，或被自己吃掉）→ 立刻丢弃旧路径，
            //    否则蚂蚁会沿着旧路线走到一块空地上再发呆
            if (path != null && !world.HasFoodAt(pathTarget)) path = null;

            // ⑥ 玩家刚放/刚删了食物 → 允许马上重新规划，不必等寻路冷却
            if (world.FoodVersion != lastFoodVersion)
            {
                lastFoodVersion = world.FoodVersion;
                repathWait = 0;
                path = null;
            }

            // ⑦ 移动冷却：只挡住下面"移动"这一步，不影响上面任何一步
            if (moveCooldown > 0) { moveCooldown--; return; }

            // ⑧ 没有路径（或已走完）→ 重新找一条
            if (path == null || pathIndex >= path.Count) TryFindPathToFood();

            // ⑨ 沿路径走一格
            if (state == AntState.Moving && path != null && pathIndex < path.Count) MoveAlongPath();
        }

        private void HandleEnvironmentDamage(WorldNode currentNode)
        {
            // 泡水逻辑
            if (currentNode.type == NodeType.WATER)
            {
                waterTicks++;
                if (waterTicks >= DROWN_GRACE_TICKS)
                {
                    hurt(DROWN_DAMAGE_PER_TICK, DamageType.Drown);
                }
            }
            else
            {
                // 上岸、或踩到荷叶 → 换气，计时清零。
                // 这使荷叶天然成了"踏脚石"：在大湖里踩一片荷叶就能重新憋气。
                waterTicks = 0;
            }

            // 陷阱逻辑：一次性扣到 0，必死。Die 内部会记录死因（A4）。
            if (currentNode.type == NodeType.TRAP)
            {
                hurt(float.MaxValue, DamageType.Trap);
            }
        }

        private void MoveAlongPath()
        {
            WorldNode nextNode = path[pathIndex];

            // 防御（A5）：路径里出现地图外坐标（理论上不会发生）
            if (!world.isPosInWorld((nextNode.XPos, nextNode.YPos)))
            {
                Die(DamageType.OutOfWorld);
                return;
            }

            if (!TryGetCurrentNode(out WorldNode currentNode))
            {
                Die(DamageType.OutOfWorld);
                return;
            }

            // 摔落伤害：走下一步之前，判断高度差
            float heightDiff = currentNode.hight - nextNode.hight;
            if (heightDiff > FALL_HEIGHT_THRESHOLD)
            {
                hurt(heightDiff * FALL_DAMAGE_RATE, DamageType.Fall);
                if (state == AntState.Dead) return;   // 摔死了就别继续动了
            }

            // 减速：按【离开的格子】判定（D1）——
            //   只要此刻站在水里，这一步就要 2 tick。
            //   所以"跳进水里"是正常速度，"从水里爬出来"才是慢的。
            bool leavingWater = currentNode.type == NodeType.WATER;

            // 真正移动
            this.pos = (nextNode.XPos, nextNode.YPos);
            pathIndex++;

            if (leavingWater) moveCooldown = WATER_MOVE_TICKS - 1;
        }

        private bool CheckAndEatFood()
        {
            // B8：O(1) 查世界的食物网格，不再遍历 10 个槽位
            if (!world.HasFoodAt(pos)) return false;

            world.TryRemoveFood(pos);
            foodEaten++;
            if (foodEaten >= World.MAX_FOOD) setState(AntState.Full);   // 吃满 10 个，赢了
            return true;
        }

        private void TryFindPathToFood()
        {
            setState(AntState.Idle);
            path = null;

            // 没有食物 = 真正的空闲，连排序都不用做（A7）
            if (world.FoodCount == 0) return;

            // 上次规划全部失败，还没到重试时间 → 本 tick 不做（A7）
            if (repathWait > 0) return;

            // 按曼哈顿距离从近到远排序
            List<(int X, int Y)> candidates = new List<(int X, int Y)>(world.Foods);
            candidates.Sort((a, b) =>
                world.getManhattanDistance(pos, a).CompareTo(world.getManhattanDistance(pos, b)));

            // 依次尝试寻路，取第一条能走通的路
            foreach (var food in candidates)
            {
                var newPath = PathFinder.findPath(world, pos, food, PathFinder.FindMode.Normal);
                if (newPath != null && newPath.Count > 0)
                {
                    path = newPath;
                    pathIndex = 1;      // 第 0 个是起点，下一步走 1
                    pathTarget = food;
                    setState(AntState.Moving);
                    return;
                }
            }

            // 所有食物都走不通（例如全被陷阱围死）→ 等几个 tick 再试，
            // 否则每 250ms 都要做 10 次全量 A*，帧率会掉
            repathWait = REPATH_INTERVAL_TICKS;
        }

        public void hurt(float damage, DamageType type)
        {
            // 终态（Dead / Full）不再结算伤害，和 Die 里的守卫保持一致
            if (state == AntState.Dead || state == AntState.Full) return;
            if (damage < 0) damage = 0;
            health -= damage;
            if (health <= 0) Die(type);
        }

        /// <summary>
        /// 统一的死亡入口（A2 + A4）：记录死因、清零血量、置状态。
        /// 只认第一次死因，重复调用无效。
        /// </summary>
        private void Die(DamageType type)
        {
            if (state == AntState.Dead || state == AntState.Full) return;
            deathCause = type;
            health = 0;
            setState(AntState.Dead);
        }

        /// <summary>
        /// 唯一的状态迁移入口。
        /// 把"终态不可离开"这条规则集中在这里保证，
        /// 而不是靠每个调用点自己记得写 if 判断。
        /// </summary>
        private void setState(AntState next)
        {
            if (state == AntState.Dead || state == AntState.Full) return;
            state = next;
        }

        public bool TryGetCurrentNode(out WorldNode node) => world.TryGetWorldNode(pos, out node);

        public WorldNode getCurrentNode() => world.getWorldNode(pos);
    }
}
