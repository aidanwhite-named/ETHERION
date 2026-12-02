using System;
using System.Collections.Generic;

namespace Etherion.Core.Js
{
    public static class JsSort
    {
        // JS Array.prototype.sort 처럼 안정 정렬(병합). 비교값 0이면 같음(JS의 NaN은 부르는 쪽이 0으로), 양수면 b가 앞.
        public static void Stable<T>(List<T> list, Comparison<T> cmp)
        {
            int n = list.Count;
            if (n < 2) return;
            var a = list.ToArray();
            var tmp = new T[n];
            Sort(a, tmp, 0, n, cmp);
            for (int i = 0; i < n; i++) list[i] = a[i];
        }

        static void Sort<T>(T[] a, T[] tmp, int lo, int hi, Comparison<T> cmp)
        {
            if (hi - lo < 2) return;
            int mid = (lo + hi) / 2;
            Sort(a, tmp, lo, mid, cmp);
            Sort(a, tmp, mid, hi, cmp);
            int i = lo, j = mid, k = lo;
            while (i < mid && j < hi)
                tmp[k++] = cmp(a[j], a[i]) < 0 ? a[j++] : a[i++];   // 같으면 앞쪽(i) 먼저
            while (i < mid) tmp[k++] = a[i++];
            while (j < hi) tmp[k++] = a[j++];
            Array.Copy(tmp, lo, a, lo, hi - lo);
        }
    }
}
