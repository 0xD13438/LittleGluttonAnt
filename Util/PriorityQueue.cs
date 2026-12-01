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

        public void updatePriority(T item)
        {
            if (!itemIndexMap.TryGetValue(item, out int index)) return;

            // 【关键修复】如果 T 是值类型，必须把新值覆盖进数组
            heap[index] = item;

            // 尝试上浮，如果没动过，再尝试下沉
            int newIndex = SiftUp(index);
            if (newIndex == index)
            {
                SiftDown(index);
            }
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