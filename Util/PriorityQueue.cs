using System;
using System.Collections.Generic;
using System.Text;

namespace LittleGluttonAnt.Util
{
    public class PriorityQueue<T> where T : IComparable<T>
    {
        private T[] heap;
        private int count;
        private readonly Dictionary<T, int> itemIndexMap = new Dictionary<T, int>();

        public PriorityQueue(int capacity)
        {
            heap = new T[Math.Max(capacity, 1) + 1];
            count = 0;
        }
        public PriorityQueue() : this(256) { }

        public int getCount()
        {
            return count;
        }
        public bool isEmpty()
        {
            return count == 0;
        }

        public void insert(T item)
        {
            // 如果字典里已经有这个元素，在寻路里通常意味着你需要更新它的优先级，而不是重复插入
            // （updatePriority 现在返回 bool；这里元素必然在堆里，所以忽略返回值是安全的）
            if (itemIndexMap.ContainsKey(item))
            {
                updatePriority(item);
                return;
            }

            if (count + 1 >= heap.Length)
            {
                Array.Resize(ref heap, heap.Length * 2);
            }

            count++;
            heap[count] = item;
            itemIndexMap[item] = count; // 记录初始位置

            SiftUp(count); // 上浮
        }

        public T pop()
        {
            if (count == 0) return default(T);

            T minItem = heap[1];
            itemIndexMap.Remove(minItem);

            if (count > 1)
            {
                heap[1] = heap[count];      // 将尾部元素移到堆顶
                itemIndexMap[heap[1]] = 1;  // 更新字典
                count--;
                SiftDown(1);                // 下沉
            }
            else
            {
                count = 0;
            }

            return minItem;
        }

        public T top()
        {
            return count > 0 ? heap[1] : default(T);
        }

        /// <summary>
        /// 尝试把"已经在堆里"的元素按新优先级重新排位（decrease-key）。
        /// </summary>
        /// <returns>
        /// true  = 元素在堆里，已按新值调好位置；
        /// false = 元素不在堆里（已经被 pop 掉，或从来没 insert 过）——
        ///         调用方必须自己决定怎么处理，不要假设它一定成功。
        /// </returns>
        public bool updatePriority(T item)
        {
            // 【B2 修正】原来这里直接 return，调用方无法感知"这次更新没生效"。
            // 在 A* 里，这意味着"对已关闭节点发现的更优代价被静默丢弃"，
            // 一旦路径不是最优，根本查不到原因。现在把结果返回给调用方。
            if (!itemIndexMap.TryGetValue(item, out int index)) return false;

            // 如果 T 是值类型，必须把新值覆盖进数组
            heap[index] = item;

            // 优先级变高 → 往上浮；没动过说明可能变低了 → 再试着往下沉
            int newIndex = SiftUp(index);
            if (newIndex == index)
            {
                SiftDown(index);
            }
            return true;
        }

        public void Remove(T item)
        {
            if (!itemIndexMap.TryGetValue(item, out int index)) return;

            itemIndexMap.Remove(item);

            if (index == count) // 如果要删的正好是最后一个元素，直接删
            {
                count--;
                return;
            }

            T lastItem = heap[count];
            count--;

            heap[index] = lastItem;
            itemIndexMap[lastItem] = index;

            int newIndex = SiftUp(index);
            if (newIndex == index)
            {
                SiftDown(index);
            }
        }

        public bool Contains(T item)
        {
            return itemIndexMap.ContainsKey(item); // O(1) 极速查询
        }

        public void clear()
        {
            count = 0;
            itemIndexMap.Clear(); // 【关键修复】清空字典
            Array.Clear(heap, 1, heap.Length - 1); // 阻断引用，利于GC
        }

        // 上浮：返回最终停下的位置
        private int SiftUp(int hole)
        {
            T item = heap[hole];
            while (hole > 1 && item.CompareTo(heap[hole / 2]) < 0)
            {
                heap[hole] = heap[hole / 2];
                itemIndexMap[heap[hole]] = hole; // 父节点下移，同步更新位置
                hole /= 2;
            }
            heap[hole] = item;
            itemIndexMap[item] = hole; // 更新目标元素的最终位置
            return hole;
        }

        // 下沉：返回最终停下的位置
        private int SiftDown(int hole)
        {
            T item = heap[hole];
            while (hole * 2 <= count)
            {
                int child = hole * 2;
                // 取左右孩子中较小的一个
                if (child != count && heap[child + 1].CompareTo(heap[child]) < 0)
                {
                    child++;
                }

                if (heap[child].CompareTo(item) < 0)
                {
                    heap[hole] = heap[child];
                    itemIndexMap[heap[hole]] = hole; // 孩子上移，同步更新位置
                    hole = child;
                }
                else
                {
                    break;
                }
            }
            heap[hole] = item;
            itemIndexMap[item] = hole; // 更新目标元素的最终位置
            return hole;
        }
    }
}