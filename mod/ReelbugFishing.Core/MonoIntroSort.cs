namespace ReelbugFishing.Core
{
    /// <summary>Exact port of Mono's ArraySortHelper IntrospectiveSort as used by List.Sort(Comparison) in
    /// Probability.GetRandomItemRootByProbability (ported in tools/pool_odds.py mono_sort). The sort is
    /// unstable; which tied entry ends last decides who receives the zero-weight slack.</summary>
    public static class MonoIntroSort
    {
        public static int LastSortedIndex(float[] weights)
        {
            var keys = new (float Weight, int Index)[weights.Length];
            for (int i = 0; i < weights.Length; i++) keys[i] = (weights[i], i);
            Sort(keys);
            return keys[keys.Length - 1].Index;
        }

        public static void Sort((float Weight, int Index)[] keys)
        {
            int n = keys.Length;
            if (n < 2) return;
            int depth = 0;
            for (int m = n; m >= 1; m /= 2) depth++;  // FloorLog2PlusOne(n)
            IntroSort(keys, 0, n - 1, 2 * depth);
        }

        private static void Swap((float Weight, int Index)[] k, int a, int b)
        {
            var t = k[a];
            k[a] = k[b];
            k[b] = t;
        }

        private static void SwapIfGreater((float Weight, int Index)[] k, int a, int b)
        {
            if (a != b && k[a].Weight > k[b].Weight) Swap(k, a, b);
        }

        private static void IntroSort((float Weight, int Index)[] k, int lo, int hi, int depth)
        {
            while (hi > lo)
            {
                int n = hi - lo + 1;
                if (n <= 16)
                {
                    if (n == 2)
                    {
                        SwapIfGreater(k, lo, hi);
                    }
                    else if (n == 3)
                    {
                        SwapIfGreater(k, lo, hi - 1);
                        SwapIfGreater(k, lo, hi);
                        SwapIfGreater(k, hi - 1, hi);
                    }
                    else
                    {
                        InsertionSort(k, lo, hi);
                    }
                    return;
                }
                if (depth == 0)
                {
                    HeapSort(k, lo, hi);
                    return;
                }
                depth--;
                int p = Partition(k, lo, hi);
                IntroSort(k, p + 1, hi, depth);
                hi = p - 1;
            }
        }

        private static int Partition((float Weight, int Index)[] k, int lo, int hi)
        {
            int mid = lo + (hi - lo) / 2;
            SwapIfGreater(k, lo, mid);
            SwapIfGreater(k, lo, hi);
            SwapIfGreater(k, mid, hi);
            var pivot = k[mid];
            Swap(k, mid, hi - 1);
            int left = lo, right = hi - 1;
            while (left < right)
            {
                while (k[++left].Weight < pivot.Weight) { }
                while (pivot.Weight < k[--right].Weight) { }
                if (left >= right) break;
                Swap(k, left, right);
            }
            Swap(k, left, hi - 1);
            return left;
        }

        private static void InsertionSort((float Weight, int Index)[] k, int lo, int hi)
        {
            for (int i = lo; i < hi; i++)
            {
                int j = i;
                var t = k[i + 1];
                while (j >= lo && t.Weight < k[j].Weight)
                {
                    k[j + 1] = k[j];
                    j--;
                }
                k[j + 1] = t;
            }
        }

        private static void HeapSort((float Weight, int Index)[] k, int lo, int hi)
        {
            int n = hi - lo + 1;
            for (int i = n / 2; i >= 1; i--) DownHeap(k, i, n, lo);
            for (int i = n; i > 1; i--)
            {
                Swap(k, lo, lo + i - 1);
                DownHeap(k, 1, i - 1, lo);
            }
        }

        private static void DownHeap((float Weight, int Index)[] k, int i, int n, int lo)
        {
            var d = k[lo + i - 1];
            while (i <= n / 2)
            {
                int child = 2 * i;
                if (child < n && k[lo + child - 1].Weight < k[lo + child].Weight) child++;
                if (!(d.Weight < k[lo + child - 1].Weight)) break;
                k[lo + i - 1] = k[lo + child - 1];
                i = child;
            }
            k[lo + i - 1] = d;
        }
    }
}
