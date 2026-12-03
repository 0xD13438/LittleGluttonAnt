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
    public enum FoodPlaceResult
    {
        Placed,          // 放置成功
        AlreadyHasFood,  // 这一格已经有食物
        Full,            // 10个名额用完了
        OutOfWorld       // 坐标不在 128x128 范围内
    }

    /// <summary>
    /// 世界类，包含世界的基本信息和操作
    /// </summary>
    public class World
    {
        /// <summary>一局最多能放多少个食物</summary>
        public const int MAX_FOOD = 10;

        public int seed { get; private set; }
        private readonly WorldNode[,] map;
        public (int X, int Y) spawnPos { get; private set; }
        private readonly Random random;
        private readonly List<(int X, int Y)> foods = new List<(int X, int Y)>(MAX_FOOD);
        private readonly bool[,] foodGrid = new bool[WorldGenerator.WORLD_SIZE, WorldGenerator.WORLD_SIZE];

        /// <summary>只读的食物列表（给蚂蚁遍历用的）</summary>
        public IReadOnlyList<(int X, int Y)> Foods => foods;

        /// <summary>场上还剩几个没被吃掉的食物</summary>
        public int FoodCount => foods.Count;

        /// <summary>
        /// 食物每变一次就+1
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
        /// 不抛异常的查询版本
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
            //只接受地面和草地作为出生点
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
        /// <summary>
        /// 尝试在指定格放置一个食物
        /// </summary>
        public FoodPlaceResult TryAddFood((int X, int Y) pos)
        {
            //坐标是否在地图内
            if (!isPosInWorld(pos)) return FoodPlaceResult.OutOfWorld;
            if (foods.Count >= MAX_FOOD) return FoodPlaceResult.Full;
            if (foodGrid[pos.X, pos.Y]) return FoodPlaceResult.AlreadyHasFood;

            foods.Add(pos);
            foodGrid[pos.X, pos.Y] = true;
            FoodVersion++;
            return FoodPlaceResult.Placed;
        }

        /// <summary>把某一格的食物拿走</summary>
        public bool TryRemoveFood((int X, int Y) pos)
        {
            if (!isPosInWorld(pos)) return false;
            if (!foodGrid[pos.X, pos.Y]) return false;

            foods.Remove(pos);
            foodGrid[pos.X, pos.Y] = false;
            FoodVersion++;
            return true;
        }

        /// <summary>这一格有没有食物</summary>
        public bool HasFoodAt((int X, int Y) pos)
        {
            return isPosInWorld(pos) && foodGrid[pos.X, pos.Y];
        }

        /// <summary>
        /// 这一格的自己 + 上下左右四格里有没有食物
        /// </summary>
        public bool IsFoodNear((int X, int Y) pos)
        {
            if (!isPosInWorld(pos)) return false;

            if (foodGrid[pos.X, pos.Y]) return true;
            if (pos.X > 0 && foodGrid[pos.X - 1, pos.Y]) return true;
            if (pos.X < WorldGenerator.WORLD_SIZE - 1 && foodGrid[pos.X + 1, pos.Y]) return true;
            if (pos.Y > 0 && foodGrid[pos.X, pos.Y - 1]) return true;
            if (pos.Y < WorldGenerator.WORLD_SIZE - 1 && foodGrid[pos.X, pos.Y + 1]) return true;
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
