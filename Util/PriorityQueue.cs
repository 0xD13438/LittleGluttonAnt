using System;
using System.Collections.Generic;

namespace LittleGluttonAnt.Util
{
    /// <summary>
    /// 优先队列，底层是一个二叉堆（其实就是用数组存的二叉树）
    ///
    /// 根节点就是最小元素
    ///
    /// T[] heap：二叉树（下标 1 是根，0 号位空着不用）
    /// 下标 i 的：左孩子 = 2i，右孩子 = 2i+1，父节点 = i/2（是整除）（为什么这么安排看最后面）
    /// 因为是完全二叉树，数组中间不会出现空洞，所以数组就能表示树结构。
    /// Dictionary是哈希表，记录元素在数组里的下标
    /// 没有它的话，每次改优先级都得先线性扫一遍数组找到元素，就是 O(n)了
    ///（哈希表可以看教材第八章）
    ///
    /// 堆性质：
    ///   父节点的值 ≤ 两个孩子的值。所以最小值一定在根（heap[1]）。
    /// </summary>
    /// <typeparam name="T">泛型，队列里装的元素类型。要求实现 IComparable<T>，即能互相比较大小</typeparam>
    public class PriorityQueue<T> where T : IComparable<T>
    {
        // 数组模拟的完全二叉树
        // 注意：heap[0] 永远不用（空着），根节点放在 heap[1]。
        // 千万别用0号位 —— 会破坏 i/2 找父节点的公式（1/2 = 0 会跑到数组外），并且空指针警告（）
        //（不过除了我有谁用到这个private数组吗？）
        private T[] heap;

        // 当前堆里有多少个元素（数组容量一般比实际元素多）
        private int count;

        // 元素就是它在heap数组里的下标
        private readonly Dictionary<T, int> itemIndexMap = new Dictionary<T, int>();
        public PriorityQueue(int capacity)
        {
            // heap[0] 空着不用，实际从 1 开始，所以容量要 +1。
            // Math.Max(...,1) 防止传 0 或负数导致数组长度非法
            heap = new T[Math.Max(capacity, 1) + 1];
            count = 0;
        }

        /// <summary>
        /// 默认构造：初始容量 256
        /// </summary>
        public PriorityQueue() : this(256) { }

        public int getCount() => count;

        public bool isEmpty() => count == 0;

        /// <summary>
        /// 插入新元素。
        /// 做法：先塞到数组末尾，再让它上浮
        /// </summary>
        public void insert(T item)
        {
            // 如果字典里已经有这个元素，说明它已经在堆里了
            // 在 A* 里这意味着：我们找到了一条更短的到它的路，需要更新它的优先级
            // 这种情况不能重复插入（会让同一个节点在堆里出现两次），而是原地调整位置
            if (itemIndexMap.ContainsKey(item))
            {
                updatePriority(item);
                return;
            }

            // 容量不够就扩容（这个Resize其实就是new一个新数组再把旧数据拷过去）
            if (count + 1 >= heap.Length)
            {
                Array.Resize(ref heap, heap.Length * 2);
            }

            // 放到数组末尾
            count++;
            heap[count] = item;

            // 在字典里登记它的位置
            itemIndexMap[item] = count;

            // 新元素可能比父节点还小，让它上浮
            SiftUp(count);
        }

        /// <summary>
        /// 弹出并删除最小值（堆顶元素）。
        /// 做法：记下堆顶，把数组末尾元素搬到堆顶，让它下沉
        /// </summary>
        public T pop()
        {
            if (count == 0) return default(T); // 空队列

            // 堆顶就是最小值，先记下来
            T minItem = heap[1];

            // 它要离开队列了，从字典里踢出去
            itemIndexMap.Remove(minItem);

            if (count > 1)
            {
                // 把最后一个元素搬到堆顶来填坑
                heap[1] = heap[count];
                itemIndexMap[heap[1]] = 1;   // 更新它的位置记录，现在它在 1 号位
                count--;                     // 元素总数减一
                SiftDown(1);                 // 堆顶大概率偏大，让它沉下去
            }
            else
            {
                // 原本就只剩一个元素，直接清空
                count = 0;
            }

            return minItem;
        }

        /// <summary>
        /// 查看当前最小值，但不弹出
        /// </summary>
        public T top() => count > 0 ? heap[1] : default(T);

        /// <summary>
        /// 更新指定元素的优先级并恢复堆序。
        ///
        /// 比如说发现了一条更短的路径，节点的g变小了，
        /// 那么它在堆里的位置也应该往上挪
        /// </summary>
        /// <returns>
        /// true  = 元素在堆里，已按新值调好位置；
        /// false = 元素不在堆里（已经被 pop 掉，或从来没 insert 过）
        /// </returns>
        public bool updatePriority(T item)
        {
            // 从字典里找它在哪。找不到说明它已经不在堆里了。
            if (!itemIndexMap.TryGetValue(item, out int index)) return false;

            // 如果 T 是值类型（比如结构体），字典里存的可能是旧值，
            // 必须把新值覆盖进数组里；如果是引用类型，这里只是重写同一个引用，写了也没啥事
            heap[index] = item;

            // 优先级变高往上浮
            // 如果它没变小，SiftUp会原地不动并返回原下标，那说明可能是变大了，再往下沉
            int newIndex = SiftUp(index);
            if (newIndex == index)
            {
                SiftDown(index);
            }
            return true;
        }

        /// <summary>
        /// 从堆中删除任意位置的元素
        /// </summary>
        public void Remove(T item)
        {
            if (!itemIndexMap.TryGetValue(item, out int index)) return;

            itemIndexMap.Remove(item); // 从字典除名

            if (index == count) // 正好是数组最后一个元素，直接删
            {
                count--;
                return;
            }

            // 否则把最后一个元素搬过来填坑
            T lastItem = heap[count];
            count--;

            heap[index] = lastItem;
            itemIndexMap[lastItem] = index; // 更新被搬过来的元素的位置记录

            // 搬过来的元素可能偏小（需要上浮）也可能偏大（需要下沉），都试一下
            int newIndex = SiftUp(index);
            if (newIndex == index)
            {
                SiftDown(index);
            }
        }

        /// <summary>
        /// 查询某元素是否还在队列里
        /// </summary>
        public bool Contains(T item) => itemIndexMap.ContainsKey(item);

        /// <summary>
        /// 清空整个队列
        /// </summary>
        public void clear()
        {
            count = 0;
            itemIndexMap.Clear();
            Array.Clear(heap, 1, heap.Length - 1);
        }

        /// <summary>
        /// 上浮，让 hole 位置的元素往上浮，直到父节点比它小为止。
        ///
        /// 先把目标元素取出来暂存，数组里留一个空洞，
        /// 然后把比自己大的父节点逐个往下拉来填坑，最后把元素放进最终的洞里
        ///
        /// </summary>
        /// <returns>元素最终停下的下标</returns>
        private int SiftUp(int hole)
        {
            T item = heap[hole]; // 先提出来，位置留空

            // hole > 1 ，还没到根（根节点没有父节点）
            // item < 父节点，当前元素优先级更高（值更小），必须往上走
            while (hole > 1 && item.CompareTo(heap[hole / 2]) < 0)
            {
                heap[hole] = heap[hole / 2];      // 父节点下移填坑
                itemIndexMap[heap[hole]] = hole;  // 父节点的位置变了，同步更新字典
                hole /= 2;                        // 洞往上移到父节点原来的位置
            }

            // 找到了最终位置，把元素放进去
            heap[hole] = item;
            itemIndexMap[item] = hole;            // 更新目标元素的最终位置
            return hole;
        }

        /// <summary>
        /// 下沉：让 hole 位置的元素往下沉，直到两个子节点都比它大为止
        /// </summary>
        /// <returns>元素最终停下的下标</returns>
        private int SiftDown(int hole)
        {
            T item = heap[hole]; // 先提出来，位置留空

            // hole*2 <= count：说明至少还有左孩子；没有孩子就不用沉了
            while (hole * 2 <= count)
            {
                int child = hole * 2; // 先假设较小的孩子是左孩子

                // child != count：说明右孩子存在。
                // 如果右孩子比左孩子还小，就把 child 指向右孩子，选出两个孩子里较小的那个
                if (child != count && heap[child + 1].CompareTo(heap[child]) < 0)
                {
                    child++;
                }

                // 较小的孩子比当前元素还小，该换位置了
                if (heap[child].CompareTo(item) < 0)
                {
                    heap[hole] = heap[child];         // 孩子上移填坑
                    itemIndexMap[heap[hole]] = hole;  // 同步更新孩子的位置记录
                    hole = child;                     // 洞下沉到孩子原来的位置
                }
                else
                {
                    // 两个孩子都比自己大，位置已经正确
                    break;
                }
            }

            heap[hole] = item;
            itemIndexMap[item] = hole;
            return hole;
        }
    }
}

// PS：数组下标和树的对应关系（画个图就懂了……吧？）
//   完全二叉树按层序填进数组，下标从 1 开始：
//        1
//       / \
//      2   3
//     / \ / \
//    4  5 6  7        →  heap = [_, ①, ②, ③, ④, ⑤, ⑥, ⑦]
//                       下标:    1   2   3   4   5   6   7
//
//   对于下标 i（i 从 1 开始）：
//     左孩子 = 2i      右孩子 = 2i + 1      父节点 = i / 2（整除）
//   注意 i = 1 时 i/2 = 0，所以循环条件必须写 hole > 1，不能让根节点去找父节点
