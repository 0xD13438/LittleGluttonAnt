using System;
using System.Collections.Generic;

using LittleGluttonAnt.Util;

namespace LittleGluttonAnt.Map
{
    /// <summary>
    /// A* 寻路算法（其实就是Dijkstra的改良版，把"估算还要走多远"的启发函数算进排序代价里）
    /// 以及纯 Dijkstra 模式的实现类
    ///
    ///   教材写法是邻接矩阵存图 + 每轮用 for 循环找 dist 最小的点，总复杂度 O(V^2)
    ///   这里用隐式图（网格本身就是图）+ 二叉堆优先队列（我写的PriorityQueue），总复杂度 O(E log V)
    ///
    ///   顶点 V = 地图上的一格（WorldNode），共 128 x 128 = 16384 个
    ///   边 E = 相邻格子之间的通路，四邻接，每格最多 4 条边
    ///   边权 w = WayComparer.getPathCost 现算（地形代价 + 高度代价 + 1）
    ///
    ///   至于为什么不用邻接矩阵呢……
    ///     16384x16384的矩阵会不会有点太雷霆了（）对内存不太友好，而且绝大部分都是不可通行，有亿点浪费
    ///   课本里面数组的对应如下：
    ///   dist[]->WayNode.expCost   从起点走到这一格已经花掉的实际代价 g
    ///   visited[](就是那个S)->WayNode.closed    这一格是否已毕业（最短路已确定）
    ///   prev[](课本里面貌似没有)->WayNode.parent    前驱节点，最后顺着它往回走就得到路径
    ///   额外多一个WayNode.estiCost是启发值h（估算到终点还剩多少代价），只在A*用，Dijkstra没啥用
    ///
    /// </summary>
    public class PathFinder
    {
        /// <summary>
        /// 启发函数的权重系数（A* 里的 W）。
        /// 这里取1.0f保证最短路（其实调到1.2f也差不多XD）
        /// </summary>
        public const float HEURISTIC_WEIGHT = 1.0f;

        /// <summary>
        /// 优先队列
        /// </summary>
        private static readonly PriorityQueue<WayNode> priQuene = new();

        /// <summary>
        /// 相当于把教材里的 dist[]、visited[]、prev[] 三个数组合并
        /// </summary>
        private static readonly WayNode[,] cache = new WayNode[WorldGenerator.WORLD_SIZE, WorldGenerator.WORLD_SIZE];

        /// <summary>
        /// 上下左右四个方向的坐标偏移量（四邻接图）
        /// </summary>
        private static readonly (int dx, int dy)[] directions = { (0, 1), (1, 0), (0, -1), (-1, 0) };

        //  给每个格子记一个 int 时间戳：
        //  每次搜索开始 currentStamp++
        //  访问某格时，若 nodeStamp[x,y] != currentStamp，
        //  说明是"本次搜索第一次碰它" → 这时才重置
        //  于是只重置真正访问到的节点
        private static readonly int[,] nodeStamp = new int[WorldGenerator.WORLD_SIZE, WorldGenerator.WORLD_SIZE];
        private static int currentStamp = 0;

        /// <summary>
        /// 怎么搜索
        /// </summary>
        public enum FindMode
        {
            Normal,   // A*
            Dijkstra  // Dijkstra
        }

        /// <summary>
        /// 寻路主函数：求从 startPos 到 endPos 的一条路径。
        ///
        /// 返回：从起点到终点按顺序排列的 List&lt;WorldNode&gt;（含起点和终点）；
        ///       找不到路时返回 null（例如终点被陷阱完全围死）。
        /// </summary>
        public static List<WorldNode> findPath(World world, (int X, int Y) startPos, (int X, int Y) endPos, FindMode mode = FindMode.Normal)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            // 参数合法性校验
            if (!world.isPosInWorld(startPos) || !world.isPosInWorld(endPos)) return null;

            // 开始新一次搜索
            // 相当于教材里的dist[] 全变 ∞、visited[] 全变 false、prev[] 全变 null

            beginSearch();

            // 初始化起点
            WayNode start = getNode(world, startPos.X, startPos.Y);

            start.expCost = 0.0f;
            start.estiCost = estimateCost(world, mode, startPos, endPos);
            start.parent = null;
            priQuene.insert(start);

            WayNode target = null;   // 记录最终找到的终点节点

            //  主循环：只要堆里还有节点，就一直找
            while (!priQuene.isEmpty())
            {
                // 拿出最小的节点
                // 教材里这一步是一个 O(V) 的 for 循环"扫描找最小值"；
                // 但是这里堆顶就是最小值（）
                WayNode current = priQuene.pop();

                // 已毕业的节点或者空值直接跳过
                if (current == null || current.closed) continue;

                // 标记为已确定最短路（visited[current] = true）
                current.closed = true;

                // 到终点搜索结束
                if (current.node.XPos == endPos.X && current.node.YPos == endPos.Y)
                {
                    target = current;
                    break;
                }

                //遍历四个邻居
                foreach (var dir in directions)
                {
                    int nextX = current.node.XPos + dir.dx;
                    int nextY = current.node.YPos + dir.dy;

                    // 边界检查
                    if (!world.isPosInWorld((nextX, nextY))) continue;

                    // 取出邻居节点（本轮第一次碰它时会被重置成"未访问"）
                    WayNode nextNode = getNode(world, nextX, nextY);

                    // 已经毕业的节点不再更新
                    if (nextNode.closed) continue;

                    // 动态计算边权，代替邻接矩阵里的 w[i][j]。
                    // 权重 = 目标格地形代价 + 高度差代价 + 1.0（每步的基础代价）（见WayComparer.getPathCost）
                    float edgeWeight = WayComparer.getPathCost(world, current.node, nextNode.node);

                    // 正无穷表示陷阱，这条边一般走不了（除非蚂蚁真的很馋）
                    if (float.IsPositiveInfinity(edgeWeight)) continue;

                    // 看看走这条边会不会更划算
                    // 相当于if (dist[cur] + w(cur,next) < dist[next])
                    float newExpCost = current.expCost + edgeWeight;

                    if (newExpCost < nextNode.expCost)
                    {
                        nextNode.expCost = newExpCost;                                            // 更新 dist / g
                        nextNode.parent = current;                                                // 更新 prev
                        nextNode.estiCost = estimateCost(world, mode, (nextX, nextY), endPos);    // 更新 h

                        // 塞进堆里
                        // 我们这里只管塞就行了，PriorityQueue要考虑的就多了
                        // 队列自己会排序
                        priQuene.insert(nextNode);
                    }
                }
            }

            // target 还是 null，说明从起点根本走不到终点（被陷阱完全封死）
            if (target == null) return null;

            // 顺着 parent从终点一路往回走，最后反转。。
            List<WorldNode> path = new List<WorldNode>();
            for (WayNode node = target; node != null; node = node.parent)
            {
                path.Add(node.node);
            }
            path.Reverse();   // 因为是从终点往回找的，所以要反转

            return path;
        }

        /// <summary>
        /// 启发函数h，估算"从from到to还剩下多少代价"。
        /// </summary>
        private static float estimateCost(World world, FindMode mode, (int X, int Y) from, (int X, int Y) to)
        {
            if (mode == FindMode.Dijkstra) return 0.0f;
            return HEURISTIC_WEIGHT * world.getManhattanDistance(from, to);
        }

        /// <summary>
        /// 开始一次新的搜索
        /// </summary>
        private static void beginSearch()
        {
            currentStamp++;

            // int 溢出兜底：真要跑满21亿次搜索才会触发
            // 真到了就把时间戳表整体清空从1重新开始
            // （你干了什么跑这么多次搜索）
            // （难道你没有更重要的事情要做？）
            if (currentStamp == int.MaxValue)
            {
                Array.Clear(nodeStamp, 0, nodeStamp.Length);
                currentStamp = 1;
            }

            priQuene.clear();
        }

        /// <summary>
        /// 取出某一格的 WayNode，并保证它在本轮搜索里是"崭新"的状态。
        ///
        /// nodeStamp[x,y] != currentStamp，本轮第一次访问，重置成"未访问"
        ///（g = ∞、parent = null、closed = false，等价于 dist[]/prev[]/visited[] 的初始化）
        /// 否则直接用原来的
        ///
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
