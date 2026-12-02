using System;
using System.Collections.Generic;

using LittleGluttonAnt.Util;

namespace LittleGluttonAnt.Map
{
    public class PathFinder
    {
        /// <summary>
        /// 启发函数的权重（A* 里的 W）。
        /// 1.0 = 标准 A*，保证找到代价最小的路径；
        /// >1.0 = weighted A*，更快，但可能不是最短路。
        /// 之所以单独命名，是因为它乘的是"每格基础代价 1.0"，
        /// 很容易被误读成"每格代价"。
        /// </summary>
        public const float HEURISTIC_WEIGHT = 1.0f;

        private static readonly PriorityQueue<WayNode> priQuene = new();
        private static readonly WayNode[,] cache = new WayNode[WorldGenerator.WORLD_SIZE, WorldGenerator.WORLD_SIZE];
        private static readonly (int dx, int dy)[] directions = { (0, 1), (1, 0), (0, -1), (-1, 0) };

        // ==================================================================
        //  B4：代次标记（generation stamp）
        //
        //  A* 每次搜索都要把节点状态（g 值、父节点、closed）归零。
        //  原来的做法是每次调用 findPath 都把 128x128 = 16384 个节点全部 reset 一遍，
        //  于是每次寻路都有一个 O(V) 的固定开销 —— 而 A* 实际可能只扩展几百个节点。
        //  而且蚂蚁一次重规划最多要试 10 个食物，就是 10 次全量重置。
        //
        //  现在改用"代次"：
        //    · 每个格子记一个 int，表示它最后一次被重置属于第几次搜索；
        //    · 每次搜索开始 currentStamp++；
        //    · 访问某格时，若它的 stamp != currentStamp，说明是本次搜索第一次碰它 → 才重置。
        //  这样只重置"本次真正访问到"的节点，总开销退回到 O(访问节点数)。
        // ==================================================================
        private static readonly int[,] nodeStamp = new int[WorldGenerator.WORLD_SIZE, WorldGenerator.WORLD_SIZE];
        private static int currentStamp = 0;

        public enum FindMode
        {
            Normal,
            Dijkstra
        }

        public static List<WorldNode> findPath(World world, (int X, int Y) startPos, (int X, int Y) endPos, FindMode mode = FindMode.Normal)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));

            // A5：起点/终点越界直接返回 null（"不可达"）。
            //     寻路失败是正常业务分支，不该用异常把整个游戏 tick 打断。
            if (!world.isPosInWorld(startPos) || !world.isPosInWorld(endPos)) return null;

            beginSearch();

            WayNode start = getNode(world, startPos.X, startPos.Y);
            start.expCost = 0.0f;
            start.estiCost = estimateCost(world, mode, startPos, endPos);
            start.parent = null;
            priQuene.insert(start);

            WayNode target = null;

            while(!priQuene.isEmpty())
            {
                WayNode current = priQuene.pop();
                if (current == null || current.closed) continue;
                current.closed = true;
                if(current.node.XPos == endPos.X && current.node.YPos == endPos.Y)
                {
                    target = current;
                    break;
                }
                foreach(var dir in directions)
                {
                    int nextX = current.node.XPos + dir.dx;
                    int nextY = current.node.YPos + dir.dy;
                    if(!world.isPosInWorld((nextX, nextY)))
                    {
                        continue;
                    }

                    WayNode nextNode = getNode(world, nextX, nextY);
                    if(nextNode.closed)
                    {
                        continue;
                    }

                    float stepCost = WayComparer.getPathCost(world, current.node, nextNode.node);
                    if(float.IsPositiveInfinity(stepCost))
                    {
                        continue;
                    }

                    float newExpCost = current.expCost + stepCost;
                    if (newExpCost < nextNode.expCost)
                    {
                        nextNode.expCost = newExpCost;
                        nextNode.estiCost = estimateCost(world, mode, (nextX, nextY), endPos);
                        nextNode.parent = current;
                        priQuene.insert(nextNode);
                    }
                }
            }
            if (target == null)
            {
                return null;
            }

            List<WorldNode> path = new List<WorldNode>();
            for(WayNode node = target; node != null; node = node.parent)
            {
                path.Add(node.node);
            }
            path.Reverse();
            
            return path;
        }

        /// <summary>
        /// 启发函数：估算"从 from 到 to 还剩多少代价"。
        /// 四方向移动 + 每步基础代价 1.0，所以用曼哈顿距离 x 权重。
        /// Dijkstra 模式下恒为 0，退化成"只按已走代价排序"（保证最短路但更慢）。
        /// </summary>
        private static float estimateCost(World world, FindMode mode, (int X, int Y) from, (int X, int Y) to)
        {
            if (mode == FindMode.Dijkstra) return 0.0f;
            return HEURISTIC_WEIGHT * world.getManhattanDistance(from, to);
        }

        /// <summary>
        /// 开始一次新的搜索：推进代次、清空堆。
        /// 注意顺序 —— 先推进代次，之后 getNode 才会把节点当成"本次没碰过"而重置。
        /// </summary>
        private static void beginSearch()
        {
            currentStamp++;
            // int 溢出兜底：真要跑满 21 亿次就把标记表整体清空重来（实际不可能发生）
            if (currentStamp == int.MaxValue)
            {
                Array.Clear(nodeStamp, 0, nodeStamp.Length);
                currentStamp = 1;
            }
            priQuene.clear();
        }

        /// <summary>
        /// 取某一格的 WayNode（B4 的核心）。
        /// 如果这一格在本次搜索里还没被碰过（stamp 不等于当前代次），
        /// 就把它重置成"未访问"状态：g=无穷、父节点空、未关闭。
        /// 否则直接复用上一次留下的状态 —— 这正是省掉全量重置的关键。
        /// </summary>
        private static WayNode getNode(World world, int x, int y)
        {
            if (nodeStamp[x, y] != currentStamp)
            {
                if (cache[x, y] == null)
                {
                    cache[x, y] = new WayNode();
                }
                cache[x, y].reset(world.getWorldNode(x, y));
                nodeStamp[x, y] = currentStamp;
            }
            return cache[x, y];
        }
    }
}
