using System;
using System.Collections.Generic;
using System.Text;

using LittleGluttonAnt.Util;

namespace LittleGluttonAnt.Map
{
    public class PathFinder
    {
        public static readonly float CONST_H = 1.2f;
        private static readonly PriorityQueue<WayNode> priQuene = new();
        private static readonly WayNode[,] cache = new WayNode[WorldGenerator.WORLD_SIZE, WorldGenerator.WORLD_SIZE];
        private static readonly (int dx, int dy)[] directions = { (0, 1), (1, 0), (0, -1), (-1, 0) };
        public enum FindMode
        {
            Normal,
            Dijkstra
        }
        public static List<WorldNode> findPath(World world, (int X, int Y) startPos, (int X, int Y) endPos, FindMode mode = FindMode.Normal)
        {
            if (!world.isPosInWorld(startPos) || !world.isPosInWorld(endPos))
            {
                throw new ArgumentOutOfRangeException("The start or end position is not in the world.");
            }
            priQuene.clear();
            initializeCache(world);

            WayNode start = cache[startPos.X, startPos.Y];
            start.reset(world.getWorldNode(startPos.X, startPos.Y));
            start.expCost = 0.0f;
            start.estiCost = (mode == FindMode.Dijkstra) ? 0.0f : CONST_H * world.getManhattanDistance(startPos, endPos);
            start.parent = null;
            start.closed = false;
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
                    WayNode nextNode = cache[nextX, nextY];
                    if(nextNode.closed)
                    {
                        continue;
                    }
                    float newExpCost = WayComparer.getPathCost(world, current.node, nextNode.node);
                    if(float.IsPositiveInfinity(newExpCost))
                    {
                        continue;
                    }
                    newExpCost += current.expCost;
                    /*
                    if (newNode.expCost == float.PositiveInfinity)
                    {
                        newNode.reset(world.getWorldNode(nextX, nextY));
                    }
                    */
                    if (newExpCost < nextNode.expCost)
                    {
                        nextNode.expCost = newExpCost;
                        nextNode.estiCost = (mode == FindMode.Dijkstra) ? 0.0f : CONST_H * world.getManhattanDistance((nextX, nextY), endPos);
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
        private static void initializeCache(World world)
        {
            for (int x = 0; x < WorldGenerator.WORLD_SIZE; x++)
            {
                for (int y = 0; y < WorldGenerator.WORLD_SIZE; y++)
                {
                    if(cache[x, y] == null)
                    {
                        cache[x, y] = new WayNode();
                    }
                    cache[x, y].reset(world.getWorldNode(x, y));
                }
            }
        }
    }
}
