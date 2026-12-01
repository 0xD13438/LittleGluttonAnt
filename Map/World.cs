using System;
using System.Collections.Generic;
using System.Text;

namespace LittleGluttonAnt.Map
{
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

    public class World
    {
        public int seed { get; set; }
        private readonly WorldNode[,] map;
        public (int X,int Y)[] foodPos { get; private set; } = new (int X, int Y)[10];
        public (int X, int Y) spawnPos { get; private set; }
        private readonly Random random;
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
        public int getManhattanDistance((int X, int Y) pos1, (int X, int Y) pos2)
        {
            return Math.Abs(pos1.X - pos2.X) + Math.Abs(pos1.Y - pos2.Y);
        }
        private void initializeWorld()
        {
            bool isSuitableSpawnPos = false;
            this.spawnPos = (random.Next(WorldGenerator.WORLD_SIZE), random.Next(WorldGenerator.WORLD_SIZE));
            do
            {
                if (map[spawnPos.X, spawnPos.Y].type == NodeType.GROUND || map[spawnPos.X, spawnPos.Y].type == NodeType.GRASS)
                {
                    isSuitableSpawnPos = true;
                }
                else
                {
                    this.spawnPos = (random.Next(WorldGenerator.WORLD_SIZE), random.Next(WorldGenerator.WORLD_SIZE));
                }
            } while (!isSuitableSpawnPos);
            for(int i=0; i<foodPos.Length; i++)
            {
                foodPos[i] = (-1, -1);
            }
        }
        public void addFoodPos((int X, int Y) pos)
        {
            if(pos.X < 0 || pos.X >= WorldGenerator.WORLD_SIZE || pos.Y < 0 || pos.Y >= WorldGenerator.WORLD_SIZE)
            {
                return;
            }
            for (int i = 0; i < foodPos.Length; i++)
            {
                if (foodPos[i] == (-1, -1))
                {
                    foodPos[i] = pos;
                    return;
                }
            }
        }
        public void removeFoodPos((int X, int Y) pos)
        {
            if (pos.X < 0 || pos.X >= WorldGenerator.WORLD_SIZE || pos.Y < 0 || pos.Y >= WorldGenerator.WORLD_SIZE)
            {
                return;
            }
            for (int i = 0; i < foodPos.Length; i++)
            {
                if (foodPos[i] == pos)
                {
                    foodPos[i] = (-1, -1);
                    return;
                }
            }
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
