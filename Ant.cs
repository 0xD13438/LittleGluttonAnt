using System;
using System.Collections.Generic;
using LittleGluttonAnt.Map;

namespace LittleGluttonAnt
{
    public class Ant
    {
        public static readonly int MAX_HEALTH = 10;
        public float health { get; private set; } = 10.0f;
        public (int X, int Y) pos { get; private set; }
        public World world { get; private set; }

        // 核心状态
        public AntState state { get; private set; } = AntState.Idle;
        public int foodEaten { get; private set; } = 0;

        // 移动与计时
        private List<WorldNode> path;
        private int pathIndex;
        private int moveCooldown = 0; // 0 表示可移动，1表示要等1个tick
        private int waterTicks = 0;   // 泡水时间

        public enum AntState { Idle, Moving, Dead, Full }
        public enum DamageType { Fall, Trap, Drown, OutOfWorld }

        public Ant(World world)
        {
            this.world = world;
            this.pos = world.spawnPos;
        }

        // 这里就是每次 250ms 触发的 Tick
        public void runTick()
        {
            if (state == AntState.Dead || state == AntState.Full) return;
            if (health <= 0) { Die(DamageType.Trap); return; }

            // 1. 处理冷却（比如水里走了一步要等）
            if (moveCooldown > 0)
            {
                moveCooldown--;
                return; // 还没冷却完，这回合原地不动
            }

            // 2. 处理地形伤害
            HandleEnvironmentDamage();

            // 3. 检查食物 (如果当前位置有食物)
            if (CheckAndEatFood())
            {
                // 吃完重置路径，下个 tick 会重新找新食物
                path = null;
                return;
            }

            // 4. 状态机流转
            if (state == AntState.Idle || path == null || pathIndex >= path.Count)
            {
                TryFindPathToFood();
            }

            if (state == AntState.Moving && path != null && pathIndex < path.Count)
            {
                MoveAlongPath();
            }
        }

        private void HandleEnvironmentDamage()
        {
            var currentNode = getCurrentNode();

            // 泡水逻辑
            if (currentNode.type == NodeType.WATER)
            {
                waterTicks++;
                if (waterTicks > 4) // 待了4个tick开始掉血
                {
                    hurt(1.0f, DamageType.Drown);
                }
            }
            else
            {
                waterTicks = 0; // 上岸了重置
            }

            // 陷阱逻辑
            if (currentNode.type == NodeType.TRAP)
            {
                hurt(float.MaxValue, DamageType.Trap);
                Die(DamageType.Trap);
            }
        }

        private void MoveAlongPath()
        {
            WorldNode nextNode = path[pathIndex];

            // 摔落伤害（走下一步之前，判断高度差）
            float heightDiff = getCurrentNode().hight - nextNode.hight;
            if (heightDiff > 2.5f)
            {
                hurt(heightDiff * 0.8f, DamageType.Fall);
                if (health <= 0) { Die(DamageType.Fall); return; }
            }

            // 真正移动
            this.pos = (nextNode.XPos, nextNode.YPos);
            pathIndex++;

            // 水地形的移速惩罚
            if (nextNode.type == NodeType.WATER)
            {
                moveCooldown = 1; // 水里走一格需要 2 tick (当前 tick 走完，下个 tick 会减冷却，下下个 tick 才能走)
            }
        }

        private bool CheckAndEatFood()
        {
            for (int i = 0; i < world.foodPos.Length; i++)
            {
                if (world.foodPos[i] == pos)
                {
                    world.removeFoodPos(pos);
                    foodEaten++;
                    if (foodEaten >= 10) state = AntState.Full; // 吃满10个赢了
                    return true;
                }
            }
            return false;
        }

        private void TryFindPathToFood()
        {
            state = AntState.Idle;
            path = null;

            // 获取所有现存食物，按曼哈顿距离排序
            List<(int X, int Y)> foods = new List<(int X, int Y)>();
            foreach (var f in world.foodPos) if (f != (-1, -1)) foods.Add(f);
            foods.Sort((a, b) => world.getManhattanDistance(pos, a).CompareTo(world.getManhattanDistance(pos, b)));

            // 依次尝试寻路，直到找到一条能走通的路
            foreach (var food in foods)
            {
                var newPath = PathFinder.findPath(world, pos, food, PathFinder.FindMode.Normal);
                if (newPath != null && newPath.Count > 0)
                {
                    path = newPath;
                    pathIndex = 1; // 第0个是起点，下一步走 1
                    state = AntState.Moving;
                    return;
                }
            }
            // 如果所有食物都被水/陷阱包围走不通，就只能 Idle 了
        }

        public void hurt(float damage, DamageType type)
        {
            if (damage < 0) damage = 0;
            health -= damage;
            if (health <= 0) { health = 0; Die(type); }
        }

        private void Die(DamageType type)
        {
            state = AntState.Dead;
            // 处理死亡动画或UI提示
        }

        public WorldNode getCurrentNode() => world.getWorldNode(pos);
    }
}