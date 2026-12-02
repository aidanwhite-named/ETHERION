using System;
using System.Collections.Generic;

namespace Etherion.Core.Combat
{
    // 엔진 절 파일들이 함께 쓰는 도우미(JS 함수가 아님): 아직 옮기지 않은 갈래의 예외 · 참조로 견주는 열쇠.
    public static partial class Engine
    {
        // 아직 옮기지 않은 갈래에 들어섰다: "engine.js:<줄> <이름> — Task N"
        static Exception Todo(int line, string name, int task) { return new NotImplementedException("engine.js:" + line + " " + name + " — Task " + task); }
    }

    // Dictionary 열쇠를 참조로 견준다(JS Map의 객체 열쇠)
    sealed class ReferenceEqualityComparer<T> : IEqualityComparer<T> where T : class
    {
        public static readonly ReferenceEqualityComparer<T> Instance = new ReferenceEqualityComparer<T>();
        public bool Equals(T a, T b) { return ReferenceEquals(a, b); }
        public int GetHashCode(T o) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o); }
    }
}
