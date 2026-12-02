using System;
using System.Collections.Generic;

namespace LittleGluttonAnt.Map
{
    /// <summary>
    /// 世界的基本单位
    /// </summary>
    public struct WorldNode
    {
        public int XPos{ get; }
        public int YPos{ get; }
        public float hight{ get; }
        public NodeType type{ get; }
        public WorldNode(int XPos, int YPos, float hight, NodeType type)
        {
            this.XPos = XPos;
            this.YPos = YPos;
            this.hight = hight;
            this.type = type;
        }
    }

    /// <summary>
    /// 放置食物的结果。
    /// 用枚举而不是 bool，是因为界面需要知道"为什么放不下"，好给玩家不同的提示
    /// （放满了 / 这格已经有一个了 / 点到地图外面了）。
    /// </summary>
    public enum FoodPlaceResult
    {
        Placed,          // 放置成功
        AlreadyHasFood,  // 这一格已经有食物（同一格不能放两个）
        Full,            // 10 个名额用完了
        OutOfWorld       // 坐标不在 128x128 范围内
    }

    /// <summary>
    /// 世界类，包含世界的基本信息和操作
    /// </summary>
    public class World
    {
        /// <summary>一局最多能放多少个食物（同时也是获胜所需的个数）</summary>
        public const int MAX_FOOD = 10;

        public int seed { get; private set; }
        private readonly WorldNode[,] map;
        public (int X, int Y) spawnPos { get; private set; }
        private readonly Random random;

        // ==================================================================
        //  食物索引：这里用【两个】数据结构，它们负责两件不同的事
        // ==================================================================
        //
        //  (1) foods —— 最多 10 个元素的小列表
        //      职责：把所有食物"列出来"。蚂蚁要找"离我最近的那个食物"，
        //      就必须能遍历全部食物，这个需求只有能枚举的结构才能满足。
        //      遍历 O(n)，n <= 10，无所谓。
        //
        //  (2) foodGrid —— 128x128 的 bool 网格，约 16 KB
        //      职责：回答"这一格有没有食物""这一格旁边有没有食物"。
        //      这两个问题在 A* 里是【热路径】：每扩展一个节点、每看一个邻居，
        //      都要问一次"这格是不是紧挨着食物"（见 WayComparer.isNearFood）。
        //      用列表回答，每次都要扫 10 个元素、算 10 次曼哈顿距离；
        //      一次寻路是几万个节点 x 4 个邻居 x 10 次比较，全是白费的。
        //      用网格回答，则只是一次数组下标访问，O(1)。
        //
        //  —— 这就是"用空间换时间"：多花 16 KB，把热路径上的查询从 O(n) 降到 O(1)。
        //     代价是两个结构必须【严格同步】：加/删食物时列表和网格都要同时改
        //     （见 TryAddFood / TryRemoveFood）。漏掉任何一边，就会出现
        //     "列表里有、网格里没有"的不一致，表现为"蚂蚁看不见食物"或"吃到空气"。
        private readonly List<(int X, int Y)> foods = new List<(int X, int Y)>(MAX_FOOD);
        private readonly bool[,] foodGrid = new bool[WorldGenerator.WORLD_SIZE, WorldGenerator.WORLD_SIZE];

        /// <summary>只读的食物列表（给蚂蚁遍历用），外部拿不到可写引用</summary>
        public IReadOnlyList<(int X, int Y)> Foods => foods;

        /// <summary>场上还剩几个没被吃掉的食物</summary>
        public int FoodCount => foods.Count;

        /// <summary>
        /// 食物集合每变一次就 +1。
        /// 蚂蚁靠它判断"要不要重新规划路线"，避免每个 tick 都白做一次全量寻路。
        /// </summary>
        public int FoodVersion { get; private set; }

        public World(int seed)
        {
            this.seed = seed;
            this.random = new Random(seed);
            this.map = WorldGenerator.GenerateWorld(seed);
            initializeWorld();
        }
        public WorldNode getWorldNode(int XPos,int YPos)
        {
            if(!isPosInWorld((XPos, YPos)))
            {
                throw new ArgumentOutOfRangeException("The position (" + XPos + ", " + YPos + ") is not in the world.");
            }
            return map[XPos,YPos];
        }
        public WorldNode getWorldNode((int X, int Y) pos)
        {
            if (!isPosInWorld(pos))
            {
                throw new ArgumentOutOfRangeException("The position (" + pos.X + ", " + pos.Y + ") is not in the world.");
            }
            return map[pos.X, pos.Y];
        }

        /// <summary>
        /// 不抛异常的查询版本（A5）。
        /// 越界时返回 false，调用方自己决定怎么处理 —— 例如蚂蚁越界就该"当场去世"，
        /// 而不是让一个异常把整个游戏 tick 打断。
        /// </summary>
        public bool TryGetWorldNode((int X, int Y) pos, out WorldNode node)
        {
            if (!isPosInWorld(pos))
            {
                node = default;
                return false;
            }
            node = map[pos.X, pos.Y];
            return true;
        }

        public int getManhattanDistance((int X, int Y) pos1, (int X, int Y) pos2)
        {
            return Math.Abs(pos1.X - pos2.X) + Math.Abs(pos1.Y - pos2.Y);
        }// 计算曼哈顿距离，曼哈顿距离是指在一个网格状的路径中，从一个点到另一个点所需的最少步数。它是通过计算两个点在水平和垂直方向上的距离之和来得到的
        private void initializeWorld()
        {
            // 出生点用"白名单"挑：只接受地面和草地。
            // 这样天然排除了水面（一开局就溺水）、荷叶（站不住）、陷阱（起步即死）。
            // 加上最大重试次数，避免极端种子下（整张图没有一块陆地）死循环。
            int maxTries = WorldGenerator.WORLD_SIZE * WorldGenerator.WORLD_SIZE;
            int tries = 0;
            do
            {
                this.spawnPos = (random.Next(WorldGenerator.WORLD_SIZE), random.Next(WorldGenerator.WORLD_SIZE));
                tries++;
            } while (!isSuitableSpawnPos(spawnPos) && tries < maxTries);
            //初始化出生点
        }

        private bool isSuitableSpawnPos((int X, int Y) pos)
        {
            NodeType t = map[pos.X, pos.Y].type;
            return t == NodeType.GROUND || t == NodeType.GRASS;
        }

        // ------------------------------------------------------------------
        //  食物：放置 / 移除 / 查询
        // ------------------------------------------------------------------

        /// <summary>
        /// 尝试在指定格放置一个食物（玩家"右键放食物"最终调到这里）。
        ///
        /// 注意：这里【故意不限制地形】—— 水面、荷叶、甚至陷阱上都允许放。
        /// 在陷阱上放食物是玩家自己选的"自杀陷阱"（配合 WayComparer 里
        /// "紧挨食物代价归零"，蚂蚁会心甘情愿地走过去踩死）。
        /// </summary>
        public FoodPlaceResult TryAddFood((int X, int Y) pos)
        {
            // ① 最便宜的检查放最前面：坐标是否在地图内
            if (!isPosInWorld(pos)) return FoodPlaceResult.OutOfWorld;

            // ② 名额检查
            if (foods.Count >= MAX_FOOD) return FoodPlaceResult.Full;

            // ③ 查重：网格 O(1) 就能判断这一格是不是已经有食物了。
            //    不加这一步的话，同一格点两次会往列表里塞两个相同坐标；
            //    蚂蚁吃掉时只删掉一个，剩下的那个下一 tick 又会被吃一次，
            //    食物计数就会凭空 +1（曾经是个真 bug：放 5 个就能凑满 10 个获胜）。
            if (foodGrid[pos.X, pos.Y]) return FoodPlaceResult.AlreadyHasFood;

            // ④ 两个结构必须同时更新，否则就是数据不一致
            foods.Add(pos);
            foodGrid[pos.X, pos.Y] = true;
            FoodVersion++;
            return FoodPlaceResult.Placed;
        }

        /// <summary>把某一格的食物拿走（蚂蚁吃掉时调用，也供玩家撤销误放）</summary>
        public bool TryRemoveFood((int X, int Y) pos)
        {
            if (!isPosInWorld(pos)) return false;
            if (!foodGrid[pos.X, pos.Y]) return false;   // 网格先判，O(1) 快速失败

            foods.Remove(pos);                            // 列表是 O(n)，n <= 10，可忽略
            foodGrid[pos.X, pos.Y] = false;
            FoodVersion++;
            return true;
        }

        /// <summary>这一格有没有食物（O(1)）</summary>
        public bool HasFoodAt((int X, int Y) pos)
        {
            return isPosInWorld(pos) && foodGrid[pos.X, pos.Y];
        }

        /// <summary>
        /// 这一格的"自己 + 上下左右四格"里有没有食物（O(1)）。
        /// 等价于原来的"曼哈顿距离 <= 1"，注意包含自己这一格。
        /// </summary>
        public bool IsFoodNear((int X, int Y) pos)
        {
            if (!isPosInWorld(pos)) return false;

            if (foodGrid[pos.X, pos.Y]) return true;                                               // 自己
            if (pos.X > 0 && foodGrid[pos.X - 1, pos.Y]) return true;                              // 左
            if (pos.X < WorldGenerator.WORLD_SIZE - 1 && foodGrid[pos.X + 1, pos.Y]) return true;  // 右
            if (pos.Y > 0 && foodGrid[pos.X, pos.Y - 1]) return true;                              // 下
            if (pos.Y < WorldGenerator.WORLD_SIZE - 1 && foodGrid[pos.X, pos.Y + 1]) return true;  // 上
            return false;
        }

        public bool isPosInWorld((int X, int Y) pos)
        {
            if (pos.X < 0 || pos.X >= WorldGenerator.WORLD_SIZE || pos.Y < 0 || pos.Y >= WorldGenerator.WORLD_SIZE)
            {
                return false;
            }
            return true;
        }
        public bool isNodeInThisWorld(WorldNode node)
        {
            (int X,int Y) nodePos= (node.XPos, node.YPos);
            if (isPosInWorld(nodePos) && getWorldNode(nodePos).hight == node.hight && getWorldNode(nodePos).type == node.type)
            {
                return true;
            }
            return false;
        }
    }

    public enum NodeType
    {
        GROUND,
        GRASS,
        WATER,
        LILYPAD,
        TRAP
    }
}
