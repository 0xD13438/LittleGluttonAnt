using System;
using System.Collections.Generic;
using System.Text;

using Godot;

namespace LittleGluttonAnt.Map
{
    public class WorldGenerator
    {
        public const int WORLD_SIZE = 128;
        public const float MIN_HEIGHT = -12f;
        public const float MAX_HEIGHT = 24f;
        public const float WATER_LEVEL = 0f;
        public const float GRASS_THRESHOLD = 0.58f;
        public const int TRAP_MIN = 10, TRAP_MAX = 20;
        /// <summary>
        /// 地形生成算法，用了Godot库
        /// 很显然这个和课程内容没什么关系，而且我也不太熟悉Godot所以这部分是AI帮我写的
        /// 大概是这样子：高度在 -12 到 24 之间，然后高度小于 0 的全部换成水（水面高度是 0），其它的是地面，草地作为比较大的斑块放在地面上
        /// 接下来随机选取10-20个grass或者ground作为陷阱
        /// 最后返回128*128的WorldNode数组
        /// </summary>
        /// <param name="seed"></param>
        /// <returns></returns>
        public static WorldNode[,] GenerateWorld(int seed)
        {
            var heightNoise = new FastNoiseLite
            {
                Seed = seed,
                NoiseType = FastNoiseLite.NoiseTypeEnum.Perlin,
                Frequency = 0.045f,
                FractalType = FastNoiseLite.FractalTypeEnum.Fbm,
                FractalOctaves = 4,
            };
            var moistureNoise = new FastNoiseLite
            {
                Seed = seed + 10000,
                NoiseType = FastNoiseLite.NoiseTypeEnum.Perlin,
                Frequency = 0.035f,
                FractalType = FastNoiseLite.FractalTypeEnum.Fbm,
                FractalOctaves = 2,
            };

            var rng = new Random(seed);
            var map = new WorldNode[WORLD_SIZE, WORLD_SIZE];

            for (int x = 0; x < WORLD_SIZE; x++)
                for (int y = 0; y < WORLD_SIZE; y++)
                {
                    float raw = Math.Clamp(heightNoise.GetNoise2D(x, y), -1f, 1f);
                    float h = MIN_HEIGHT + (raw + 1f) * 0.5f * (MAX_HEIGHT - MIN_HEIGHT);
                    map[x, y] = h < WATER_LEVEL
                        ? new WorldNode(x, y, WATER_LEVEL, NodeType.WATER)
                        : new WorldNode(x, y, h, NodeType.GROUND);
                }

            for (int x = 0; x < WORLD_SIZE; x++)
                for (int y = 0; y < WORLD_SIZE; y++)
                {
                    if (map[x, y].type != NodeType.GROUND) continue;
                    float m = (moistureNoise.GetNoise2D(x, y) + 1f) * 0.5f;
                    if (m > GRASS_THRESHOLD)
                        map[x, y] = new WorldNode(x, y, map[x, y].hight, NodeType.GRASS);
                }

            // 陷阱
            var candidates = new List<(int X, int Y)>();
            for (int x = 0; x < WORLD_SIZE; x++)
                for (int y = 0; y < WORLD_SIZE; y++)
                {
                    var t = map[x, y].type;
                    if (t == NodeType.GROUND || t == NodeType.GRASS) candidates.Add((x, y));
                }
            int k = Math.Min(rng.Next(TRAP_MIN, TRAP_MAX + 1), candidates.Count);
            for (int i = 0; i < k; i++)
            {
                int j = rng.Next(i, candidates.Count);
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
                var p = candidates[i];
                map[p.X, p.Y] = new WorldNode(p.X, p.Y, map[p.X, p.Y].hight, NodeType.TRAP);
            }
            for(int x = 0; x < WORLD_SIZE; x++)
                for (int y = 0; y < WORLD_SIZE; y++)
                {
                    if (map[x, y].type == NodeType.WATER)
                    {
                        // 水面上放荷叶
                        if (rng.NextDouble() < 0.05)
                        {
                            map[x, y] = new WorldNode(x, y, WATER_LEVEL + 0.1f, NodeType.LILYPAD);
                        }
                    }
                }
            return map;
        }
    }
}
