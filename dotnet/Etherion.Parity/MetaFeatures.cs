using System;
using System.Collections.Generic;
using System.IO;
using Etherion.Core.Meta;

namespace Etherion.Parity
{
    // 메타 정답의 fn을 Task별로(서버 계획 Task 7~11). 시험이 "이 Task의 줄만 견줌"에 쓴다. 옮긴 전체는 MetaApi.Functions.
    public static class MetaFeatures
    {
        public static readonly IReadOnlyList<string> Store7 = Array.AsReadOnly(new[]
        {
            "Store.register", "Store.login", "Store.saveDeck", "Store.setDraft", "Store.clearDraft", "Store.draftAdd",
            "Store.grantCard", "Store.grantGroup", "Store.revokeGroup", "Store.grantAllCards"
        });

        public static readonly IReadOnlyList<string> Economy8 = Array.AsReadOnly(new[]
        {
            "Store.addGold", "Store.buyCard", "Store.sellCard", "Store.restock", "Store.shopSet", "Store.shopStock", "Store.refundAllRetiredUpgrades"
        });

        public static readonly IReadOnlyList<string> Trade9 = Array.AsReadOnly(new[]
        {
            "TradeLocal.sweep", "TradeLocal.board", "TradeLocal.get", "TradeLocal.mine", "TradeLocal.held", "TradeLocal.notices", "TradeLocal.readAll",
            "TradeLocal.create", "TradeLocal.offer", "TradeLocal.withdraw", "TradeLocal.accept", "TradeLocal.cancel", "TradeLocal.forceEnd",
            "TradeLocal.liveSettle", "TradeLocal.liveResult"
        });

        // Task 10: rewards.js · pilgrim-rules.js · fusion.js · expedition.js 판 규칙(wheelSpin · pilgrimClaim · fuseRare는 quests.js가 감싼 뜻)
        public static readonly IReadOnlyList<string> Rewards10 = Array.AsReadOnly(new[]
        {
            "Store.matchStart", "Store.matchArcade", "Store.matchEnd", "Store.matchSettle", "Store.matchSrvEnd", "Store.matchSweep",
            "Store.wheelSpin", "Store.pilgrimClaim", "Store.fuseRare"
        });

        // Task 11: quests.js(수첩 · 등급 · 초대 — upgradeCard는 quests.js가 감싼 뜻)
        public static readonly IReadOnlyList<string> Quests11 = Array.AsReadOnly(new[]
        {
            "Store.upgradeCard", "Store.questSync", "Store.questClaim", "Store.questReroll", "Store.starClaim", "Store.achClaim", "Store.bookClaim",
            "Store.titleSet", "Store.rankClaim", "Store.inviteApply", "inviteParse"
        });

        // 옮겼지만 기록기가 따로 부르지 않는 것(다른 함수 안에서만 돈다 — TradeLocal.prune은 sweep이 부름)
        public static readonly IReadOnlyList<string> NotCalledByRecorder = Array.AsReadOnly(new[] { "TradeLocal.prune" });

        // 정답 파일: ETHERION_GOLDEN(있으면, 그 폴더의 meta.jsonl.gz) → 없으면 smoke
        public static string GoldenFile { get { return GoldenReader.PathOf("meta.jsonl.gz"); } }

        public static string SmokeFile { get { return Path.Combine(RepoPaths.Root, "tools", "oracle", "golden", "smoke", "meta.jsonl.gz"); } }

        public static IEnumerable<string> Lines(string file)
        {
            foreach (var (n, text) in GoldenReader.Lines(file)) yield return text;
        }

        // set에 든 fn만 견주고(옮겼어야 함), 나머지는 건너뜀
        public static Func<string, bool> Only(IEnumerable<string> set)
        {
            var h = new HashSet<string>(set, StringComparer.Ordinal);
            return fn => h.Contains(fn) && MetaApi.Has(fn);
        }
    }
}
