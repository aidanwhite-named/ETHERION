namespace Etherion.Core.Canonical
{
    // 정규 JSON으로 자기를 쓰는 상태 객체. WriteCanon은 값 하나(보통 BeginObject … EndObject)를 쓴다.
    // 열쇠 차례는 상관없다 — CanonWriter가 EndObject에서 UTF-16 순으로 정렬한다. 없는(JS undefined) 필드는 쓰지 않는다.
    // (폴더는 Canon/이지만 이름공간은 Canonical — 정적 클래스 Canon과 이름이 겹치지 않게)
    public interface ICanon
    {
        void WriteCanon(CanonWriter w);
    }
}
