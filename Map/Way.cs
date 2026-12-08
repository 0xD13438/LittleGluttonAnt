using System;

namespace LittleGluttonAnt.Map
{
    public class WayComparer
    {
        /// <summary>
        /// 根据节点类型计算节点代价
        /// </summary>
        /// <param name="world"></param>
        /// <param name="node"></param>
        /// <returns>节点固有代价</returns>
        /// <exception cref="ArgumentException"></exception>
        public static float getNodeCost(World world, WorldNode node)
        {
            if (!world.isNodeInThisWorld(node))
            {
                throw new ArgumentException("The node is not in the world.");
            }//检查节点是否在世界中

            if (isNearFood(world, node))
            {
                return 0.0f;
            }
            //小馋蚂蚁碰到旁边有食物就不管下面是什么东西了（即使是陷阱），直接走过去，所以代价是0
            //太馋了不看路可不行哦，不然给自己馋死了（怎么死的你别管）（

            float cost = 0.0f;
            switch (node.type)
            {
                case NodeType.GROUND:
                    cost += 0.0f;
                    break;
                case NodeType.GRASS:
                    cost += 1.0f;
                    break;
                case NodeType.WATER:
                    cost += 8.0f;
                    break;
                case NodeType.LILYPAD:
                    cost += 0.0f;
                    break;
                case NodeType.TRAP:
                    cost += float.PositiveInfinity;
                    break;
            }
            //不同节点代价：
            //地面0.0f，草地1.0f（因为草地走得慢），水面8.0f（水里 2 tick 才走一格，还要提防溺水），
            //荷叶0.0f（和地面一样），陷阱默认不可走
            if (isNodeNearType(world, NodeType.TRAP, node.XPos, node.YPos)) { cost += 4.0f; }
            //陷阱周围加4.0f代价，蚂蚁会趋向于避开陷阱
            if (isNodeNearType(world, NodeType.WATER, node.XPos, node.YPos) &&
                node.type != NodeType.WATER && node.type != NodeType.LILYPAD)
            {
                cost += 0.5f;
            }
            //水边加0.5f代价，蚂蚁会趋向于避开水边（虽然水边是可以走的，但小蚂蚁不想碰水）
            //排除水面和荷叶
            return cost;
        }
        /// <summary>
        /// 计算两个相邻节点之间的代价（包括节点本身的代价和高度差，和固有的1.0f（使得路径尽可能短））
        /// </summary>
        /// <param name="world"></param>
        /// <param name="from">起点</param>
        /// <param name="next">终点（只能和起点相邻，否则返回float.PositiveInfinitely）</param>
        /// <returns></returns>
        /// <exception cref="ArgumentException"></exception>
        public static float getPathCost(World world, WorldNode from, WorldNode next)
        {
            if(!world.isNodeInThisWorld(from) || !world.isNodeInThisWorld(next))
            {
                throw new ArgumentException("The node is not in the world.");
            }
            if(world.getManhattanDistance((from.XPos, from.YPos), (next.XPos, next.YPos)) > 1)
            {
                return float.PositiveInfinity;
            }
            return getNodeCost(world, next) + getHightCost(from, next) + 1.0f;
        }
        /// <summary>
        /// 检查某个节点是否在某种节点旁边
        /// </summary>
        /// <param name="world"></param>
        /// <param name="type"></param>
        /// <param name="XPos"></param>
        /// <param name="YPos"></param>
        /// <returns></returns>
        private static bool isNodeNearType(World world, NodeType type, int XPos, int YPos)
        {
            bool isXNearby = false;
            bool isYNearby = false;
            if (XPos == 0) { isXNearby = world.getWorldNode(XPos + 1, YPos).type == type; }
            else if (XPos == WorldGenerator.WORLD_SIZE - 1) { isXNearby = world.getWorldNode(XPos - 1, YPos).type == type; }
            else
            {
                isXNearby = world.getWorldNode(XPos + 1, YPos).type == type ||
                              world.getWorldNode(XPos - 1, YPos).type == type;
            }


            if (YPos == 0) { isYNearby = world.getWorldNode(XPos, YPos + 1).type == type; }
            else if (YPos == WorldGenerator.WORLD_SIZE - 1) { isYNearby = world.getWorldNode(XPos, YPos - 1).type == type; }
            else
            {
                isYNearby = world.getWorldNode(XPos, YPos + 1).type == type ||
                               world.getWorldNode(XPos, YPos - 1).type == type;
            }

            return isXNearby || isYNearby;
        }

        /// <summary>
        /// 相邻两格之间的高度代价：上坡按 1.0 倍，下坡按 1.5 倍
        /// </summary>
        private static float getHightCost(WorldNode from, WorldNode next)
        {
            float cost = next.hight - from.hight;

            // 上坡：cost>=0，按1.0倍
            // 下坡：cost<0，按1.5倍
            return cost >= 0.0f ? cost * 3.0f : -cost * 3.6f;
        }

        /// <summary>
        /// 这一格是否"紧挨着食物"（含自己这一格）
        /// </summary>
        private static bool isNearFood(World world, WorldNode node)
        {
            return world.IsFoodNear((node.XPos, node.YPos));
        }
    }
    /// <summary>
    /// 寻路用到的节点，存储世界节点，经过的总代价，是不是毕业了，估计代价，以及可以和其他节点比较
    /// </summary>
    public class WayNode : IComparable<WayNode>, IEquatable<WayNode>
    {
        public WorldNode node { get; private set; }
        public float expCost { get; set; }
        public float estiCost { get; set; }
        public WayNode parent { get; set; }
        public bool closed { get; set; }
        public float fCost => expCost + estiCost;
        public WayNode()
        {
            reset(default);
        }
        public void reset(WorldNode worldNode)
        {
            node = worldNode;
            expCost = float.PositiveInfinity;
            estiCost = 0.0f;
            parent = null;
            closed = false;
        }
        /// <summary>
        /// 和其他节点比较，比对面大返回1，小返回-1，一样返回0
        /// </summary>
        /// <param name="other"></param>
        /// <returns></returns>
        public int CompareTo(WayNode other)
        {
            if (other is null) return 1;
            int c = fCost.CompareTo(other.fCost);
            return c != 0 ? c : estiCost.CompareTo(other.estiCost);
        }
        public bool Equals(WayNode other) => ReferenceEquals(this, other);
        public override bool Equals(object obj) => Equals(obj as WayNode);
        public override int GetHashCode()
            => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    }

}
