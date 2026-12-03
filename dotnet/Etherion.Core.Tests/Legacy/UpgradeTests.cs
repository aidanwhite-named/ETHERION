using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using Xunit;
using static Etherion.Core.Tests.Legacy.LegacyKit;

namespace Etherion.Core.Tests.Legacy
{
    // tools/upgrade/test.js — 업그레이드(강화) 카드 시험 (v3.28) — 화면 없이.
    // 데이터(50장 — v3.29 6레벨 결과 13장 없앰 · 레벨 +1 · 유지비 최대(v3.30) · 5레벨 이하 원래 카드) · 등급 · 덱 1장 · 아무 아이템 장착 · 합치기(덱 보호 · 3장 소모) · 사고팔기 막힘 · 실제 대전
    // 합치기 · 저장 덱 · 사고팔기 · 돌려받기는 Store(js/store.js) 일이라 economy로 건너뛴다.
    public class UpgradeTests
    {
        const string EconomyReason = "economy: Store(js/store.js)";

        [Fact]
        public void Run_Upgrade()
        {
            LegacyKit.Run("upgrade", () =>
            {
                var ups = D.CARD_LIST.Where(c => !string.IsNullOrEmpty(c.@base)).ToList();
                // v3.50 카드 풀: 강화 카드는 깃발마다 5장까지 — 50장 중 10장은 레거시(CARDS에만 남음), 게임에는 40장
                Ok(ups.Count == 40, "게임의 강화 카드 40장: " + ups.Count);
                {
                    var all = AllCards.Where(c => !string.IsNullOrEmpty(c.@base)).ToList();
                    Ok(all.Count == 50 && all.Count(c => c.retired) == 10, "강화 카드 전체 50장 · 레거시 10장: " + all.Count + " · " + all.Count(c => c.retired));
                    Ok(new[] { "B1", "B2", "B3", "G1", "G2", "G3", "A1", "A2", "A3" }.All(g => ups.Count(u => u.group == g) <= 5), "깃발마다 강화 카드 5장까지");
                }
                Ok(ups.All(u => u.lv <= 5), "v3.29 강화 결과는 5레벨까지");
                Skip("v3.29 없앤 13장은 CARDS에 없고 원래 카드는 있음", "not-in-core: UPGRADE_RETIRED(js/upgrades.js 표)");
                foreach (var u in ups)
                {
                    var b = Card(u.@base); var gr = Grade(b);
                    Ok(b.type == "unit" && b.lv <= 5 && b.up >= 1 && (gr == "common" || gr == "uncommon"), u.id + " 원래 카드 조건(5레벨 이하 · 유지비 · 일반/고급)");
                    Ok(u.lv == b.lv + 1 && u.up == u.lv - 1 && u.group == b.group, u.id + " 레벨 +1 · 유지비는 늘 최대(레벨 − 1, v3.30) · 같은 깃발");
                    Ok(u.limit == 1 && u.anyItem && u.cl == "" && Grade(u) == "upgrade", u.id + " 덱 1장 · 클래스 없음 · 강화 등급");
                    Ok(u.up <= u.lv - 1, u.id + " 유지비 상한");
                    Skip(u.id + " 원래 → 강화 연결", "not-in-core: UPGRADE_OF(js/upgrades.js 표)");
                }
                {
                    var names = D.CARD_LIST.Select(c => c.name).ToList(); var upn = ups.Select(c => c.name).ToList();
                    Ok(upn.All(x => names.Count(y => y == x) == 1), "강화 카드 이름이 다른 카드와 겹치지 않음");
                }
                Ok(D.T.GRADES["upgrade"].name == "강화" && D.T.DECK_GRADE_PT["upgrade"] == 18 && D.T.GRADES["rare"].rank < D.T.GRADES["upgrade"].rank && D.T.GRADES["upgrade"].rank < D.T.GRADES["epic"].rank, "등급 강화 · 18점 · 레어와 에픽 사이");
                Ok(Grades.CardScore(D, Card("UP-B1-12")) == 18 + 3, "덱 점수 18 + 레벨");
                // 아이템: 전용 아이템도 장착
                var only = D.CARD_LIST.Where(c => c.type == "item" && !CardFns.IsAllClass(D, c)).Select(c => c.id).ToList();
                Ok(only.Count > 10 && only.All(id => CardFns.CanEquip(D, Card(id), Card("UP-A3-12"))), "클래스 전용 아이템 " + only.Count + "장 모두 장착");
                Ok(only.Any(id => !CardFns.CanEquip(D, Card(id), Card("A3-12"))), "원래 카드는 클래스 제한 그대로");
                // 새 모험가 시작 카드 · 기본 덱에는 없다
                Skip("시작 카드에 강화 카드 없음", EconomyReason + " 새 모험가 시작 보관함(Store.register · Store.user().collection)");
                Ok(D.Manifest.groups.All(g => D.STARTER_DECKS[g].All(kv => string.IsNullOrEmpty(Card(kv.Key).@base))), "기본 덱에 강화 카드 없음");
                // 합치기
                Skip("2장이면 안 됨", EconomyReason + " upgradeCard(합치기)");
                Skip("덱에 원래 카드 2장 저장", EconomyReason + " saveDeck");
                Skip("덱에 든 2장은 재료로 못 씀 (4장 중 2장만 자유)", EconomyReason + " upgradeCard(합치기 · 덱 보호)");
                Skip("v3.54 순례의 인장 2개면 안 됨", EconomyReason + " 인장 · upgradeCard");
                Skip("자유 3장 + 인장 3 → 원래 1장 남고 강화 1장 · 인장 1 남음", EconomyReason + " upgradeCard(합치기 · 3장 소모)");
                Skip("저장한 덱은 그대로 쓸 수 있음", EconomyReason + " deck · validateDeck");
                Skip("강화 카드는 1장까지", EconomyReason + " upgradeCard");
                Skip("강화 카드는 사고팔 수 없음", EconomyReason + " buyCard · sellCard · sellable");
                // 덱에 1장
                Skip("덱에 2장 넣으면 거절", EconomyReason + " validateDeck");
                Skip("덱에 1장은 됨", EconomyReason + " validateDeck");
                Skip("없는 깃발의 강화 카드는 안 됨", EconomyReason + " upgradeCard");
                // v3.29 없앤 강화 카드 돌려받기: 강화 1장 → 원래 카드 3장, 덱 · 초안의 강화 카드는 원래 카드로
                Skip("없앤 강화 카드 1장 → 원래 카드 3장", EconomyReason + " refundAllRetiredUpgrades");
                Skip("덱 · 초안의 강화 카드는 원래 카드로", EconomyReason + " refundAllRetiredUpgrades");
                Skip("두 번째에는 할 일 없음", EconomyReason + " refundAllRetiredUpgrades");
                // v3.29.1 아주 뺀 8레벨 카드: 보유 · 덱에서 빠지고 상점 값을 돌려받음, 덱 자리는 같은 깃발 7레벨 카드로
                Ok(D.CARD_LIST.All(c => c.lv < 8 || Grade(c) == "special"), "8레벨은 스페셜만(상점 · 보관함 목록)");
                Ok(D.Manifest.groups.All(g => D.STARTER_DECKS[g].All(kv => !D.T.GONE_CARDS.ContainsKey(kv.Key)) && (!D.HARD_DECKS.ContainsKey(g) || D.HARD_DECKS[g].All(kv => !D.T.GONE_CARDS.ContainsKey(kv.Key)))), "기본 덱 · 정예 덱에 뺀 카드 없음");
                Ok(D.Manifest.groups.All(g => D.STARTER_DECKS[g].Sum(kv => kv.Value) == D.RULES.deckSize), "기본 덱 RULES.deckSize장");
                Skip("뺀 카드 2장 → 상점 값 돌려받음", EconomyReason + " refundGoneCards · shopPrice · gold");
                Skip("덱의 뺀 카드 자리는 가진 7레벨 카드로", EconomyReason + " refundGoneCards");
                Skip("두 번째에는 할 일 없음", EconomyReason + " refundGoneCards");
            });
        }

        // 실제 대전은 오래 걸려 따로 뗀다(Category=Slow) — 검사 · 판 수는 그대로
        [Fact]
        [Trait("Category", "Slow")]
        public void Run_Upgrade_Games()
        {
            LegacyKit.Run("upgrade-games", () =>
            {
                var ups = D.CARD_LIST.Where(c => !string.IsNullOrEmpty(c.@base)).ToList();
                // 실제 대전: 강화 카드를 넣은 덱(전용 아이템도 장착하게) — 고정 시드(500 + s + 깃발 글자 코드)로 Headless.Play
                int errs = 0, games = 0;
                foreach (var g in new[] { "B1", "A3", "G2" })
                {
                    var deck = new OrderedMap<string, int>(); foreach (var kv in D.STARTER_DECKS[g]) deck[kv.Key] = kv.Value;
                    var upIds = ups.Where(u => u.group == g).Select(u => u.id).Take(3).ToList();
                    foreach (var id in upIds)
                    {
                        var v = deck.Select(kv => kv.Key).Where(x => Card(x).type == "unit" && Card(x).limit == 0).OrderByDescending(x => deck[x]).First();   // OrderBy는 안정 정렬(JS sort와 같다)
                        deck[v]--; if (deck[v] == 0) deck.Remove(v); deck[id] = 1;
                    }
                    for (int s = 0; s < 6; s++)
                    {
                        try
                        {
                            var opp = new[] { "G1", "B2", "A1" }[s % 3];
                            var gm = Headless.Play(D, new MatchCfg
                            {
                                mode = "ai", speed = 0, headless = true, seed = 500 + s + g[0],
                                p0 = new SideCfg { name = "A", group = g, cards = deck, isAI = true, ai = JsNullable<string>.Of("normal") },
                                p1 = new SideCfg { name = "B", group = opp, cards = D.STARTER_DECKS[opp], isAI = true, ai = JsNullable<string>.Of("normal") },
                            }, new AiNormal(), new AiNormal());
                            games++; if (gm.winner == null) errs++;
                        }
                        catch (Exception e) { errs++; Console.WriteLine("   대전 오류 " + g + " " + e.Message); }
                    }
                }
                Ok(errs == 0 && games == 18, $"강화 카드 덱으로 실제 대전 {games}판 오류 없음");
            });
        }
    }
}
