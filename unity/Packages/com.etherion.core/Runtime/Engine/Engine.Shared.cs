using System.Collections.Generic;

namespace Etherion.Core.Combat
{
    // 엔진 절 파일들이 함께 쓰는 도우미(JS 함수가 아님): Dictionary 열쇠를 참조로 견준다(JS Map의 객체 열쇠)
    sealed class ReferenceEqualityComparer<T> : IEqualityComparer<T> where T : class
    {
        public static readonly ReferenceEqualityComparer<T> Instance = new ReferenceEqualityComparer<T>();
        public bool Equals(T a, T b) { return ReferenceEquals(a, b); }
        public int GetHashCode(T o) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o); }
    }
}
