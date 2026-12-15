using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace ThirtyNights
{
    /// <summary>对峙里的对手。数据在 Resources/Data/foes_kl.json。</summary>
    [Serializable] public class FoeDef
    {
        public string id, name, desc;
        public int will;            // 气势：打到 0 对方就退
        public bool innocent;       // 普通人：打赢了也会加罪孽
        public bool witnessed = true; // 有没有旁人拍到
        public string onWin;        // 打赢后的标记（地点等）
        public string[] items;      // 这个场景身边能抓的东西（不填就按街上 / 室内）
        public string sets;         // 会在哪些场景出现：H 住处、V 店里、S 街上、W 荒郊；空 = 只在剧情里出现
        public int talk;            // 说服加成（负数 = 很难说服）
        public string[] intents;    // 会做的动作，随机抽
        public string win, lose;    // 打赢 / 被说服时的文字
    }
    [Serializable] class FoeFile { public FoeDef[] foes; }

    /// <summary>
    /// 对峙（回合制战斗）。每回合：先看对方的动作预兆，可以先发动一个权柄（每场最多 2 次），
    /// 再选攻击、防守、逃、说服或抓身边的东西。之后对方行动，然后理智因为压力下降。
    /// </summary>
    public partial class GameManager
    {
        class Fight
        {
            public FoeDef foe; public int will, maxWill, round = 1;
            public string intent;            // 对方这一回合要做的事
            public bool scouted;             // 侦察：看得见对方的动作
            public bool nullified;           // 隐匿 / 干扰：对方这回合扑空
            public int escapeBonus;          // 位移
            public int abilitiesUsed;
            public bool stopBloodUsed;
            public List<string> items = new List<string>();
            public List<string> log = new List<string>();
            public int startWounds;
            public bool desperate, talkTried;
            public bool sealedNext, sealedNow, dogNext, phase2, ghostFaceUsed, fakeHint, counterReady; public string shownIntent;
            public int viewWill = -1, viewWounds = -1;
        }
        Fight F;

        public const int MaxFightAbilities = 2;

        /// <summary>
        /// 权柄的发动时机：平时（只能在自由行动用）、对峙（只能在战斗中用）、随时（两边都能用）。
        /// 叙事类改变的是剧情，平时用；稀有以上的干扰控制太强，只在对峙里用；止血两边都能用。
        /// </summary>
        public static string Timing(AbilityDef a)
        {
            if (a.Name == "止血") return "随时";
            if (a.Type == "叙事") return "平时";
            if (a.Type == "干扰控制" && (a.Rarity == "稀有" || a.Rarity == "传说")) return "对峙";
            return "随时";
        }

        static readonly Dictionary<string, string> IntentHint = new Dictionary<string, string>
        {
            { "攻击", "他往前逼了一步，肩膀绷紧了。" },
            { "重击", "他把手里的东西高高举了起来。" },
            { "叫人", "他回头看了一眼巷口，嘴巴张开。" },
            { "拍摄", "他把手机举高，镜头对着你的脸。" },
            { "抓人", "他张开手，想扑过来抓住你。" },
            { "犹豫", "他的手在抖，眼睛没有看你。" },
            { "铜钱阵", "他从腰间扯出一串铜钱，往地上一撒。" },
            { "放狗", "他弯下腰，解开了狗绳上的扣子。" },
            { "打赏刷屏", "他的手机一直在震，直播间的礼物特效刷满了屏幕。" },
            { "麻袋", "他背后的人拿出一个麻袋，慢慢张开。" },
        };

        readonly List<string> recentFoes = new List<string>();

        /// <summary>按场景挑对手：住处、店里、街上、荒郊各有不同的人；刚打过的先不重复。</summary>
        public FoeDef PickFoe()
        {
            if (GameData.Foes.Count == 0) return null;
            int heat = S.GetHeat(S.district);
            string set = Setting;
            if (TipActive(S.district) && S.tipKind == "danger" && !string.IsNullOrEmpty(S.tipFoe) && rng.NextDouble() < 0.5 && GameData.Foe(S.tipFoe) != null)
                return GameData.Foe(S.tipFoe);
            if ((S.Desperate || heat >= 70) && rng.NextDouble() < (S.admitted ? 0.25 : 0.4)) return GameData.Foe("bounty");
            // 官方承认后：特别事务署便衣出现（城里约三成）
            if (S.admitted && set != "W" && !recentFoes.Contains("agent") && rng.NextDouble() < 0.3 && GameData.Foe("agent") != null)
            { recentFoes.Add("agent"); if (recentFoes.Count > 3) recentFoes.RemoveAt(0); return GameData.Foe("agent"); }
            var pool = GameData.Foes.Where(f => !string.IsNullOrEmpty(f.sets) && f.sets.Contains(set) && f.id != "bounty").ToList();
            if (S.place == "商场" || S.place == "特别事务署大楼") pool = pool.Where(f => f.id != "aunty").ToList();
            pool = pool.Where(f => (f.id != "pozhazu" || S.night >= 16) && (f.id != "foreign" || S.night >= 24)).ToList();
            if (set == "W") pool = pool.Where(f => (f.id == "docker") == (S.district == "巴生港")).ToList();
            if (pool.Count == 0) pool = GameData.Foes.Where(f => f.id == "crowd").ToList();
            if (S.admitted && pool.Count > 1 && rng.NextDouble() < 0.4) pool = pool.Where(f => !f.innocent).DefaultIfEmpty(pool[0]).ToList(); // 民众被叫回家，普通人少了
            var fresh = pool.Where(f => !recentFoes.Contains(f.id)).ToList();
            if (fresh.Count == 0) { recentFoes.Clear(); fresh = pool; }
            var pick = fresh[rng.Next(fresh.Count)];
            recentFoes.Add(pick.id); if (recentFoes.Count > 3) recentFoes.RemoveAt(0);
            return pick;
        }

        void StartFight(FoeDef foe) => Show(StartFightPage(foe));

        Page StartFightPage(FoeDef foe)
        {
            F = new Fight { foe = foe, will = foe.will, maxWill = foe.will, startWounds = S.wounds };
            // 估值过了 RM 300 万：普通人也会拼命（气势 +2，第一次说服一定没用）
            if (S.Desperate && foe.innocent) { F.desperate = true; F.will += 2; F.maxWill += 2; }
            int actBonus = S.Act >= 4 ? 2 : S.Act >= 3 ? 1 : 0; // 越到后面，来的人越狠
            F.will += actBonus; F.maxWill += actBonus;
            var pool = foe.items != null && foe.items.Length > 0 ? foe.items.ToList()
                : Setting == "W" ? (S.district == "巴生港" ? new List<string> { "一根铁钩", "一截生锈的钢管", "一桶机油", "一卷缆绳" } : new List<string> { "一根粗树枝", "一块石头", "一把泥沙", "一截烂木头" })
                : string.IsNullOrEmpty(S.place)
                ? new List<string> { "塑料椅", "垃圾桶盖", "水桶", "摩托头盔", "一把伞" }
                : new List<string> { "椅子", "电风扇", "热水壶", "扫把", "门边的鞋柜" };
            F.items = pool.OrderBy(_ => rng.Next()).Take(2).ToList();
            NextIntent();
            S.Log($"对峙：{foe.name}");
            return FightPage();
        }

        static readonly HashSet<string> FoeImages = new HashSet<string> { "crowd", "drunk", "bounty", "rider", "aunty", "loanshark", "guard", "hunter", "docker", "agent", "pozhazu", "foreign" };

        void NextIntent()
        {
            var a = F.foe.intents; F.intent = a[rng.Next(a.Length)]; F.nullified = false;
            F.sealedNow = F.sealedNext; F.sealedNext = false;
            // 专属招式
            switch (F.foe.id)
            {
                case "pozhazu": if (rng.NextDouble() < 0.3) F.intent = "铜钱阵"; break;
                case "foreign": if (rng.NextDouble() < 0.3) F.intent = "放狗"; break;
                case "crowd": case "livehunt": if (rng.NextDouble() < 0.25) F.intent = "打赏刷屏"; break;
                case "bounty": if (rng.NextDouble() < 0.15) F.intent = "麻袋"; break;
                case "laogui": if (F.phase2) F.intent = rng.NextDouble() < 0.5 ? "重击" : "攻击"; break;
            }
            // 理智太低：你看到的，不一定是真的
            F.shownIntent = F.intent; F.fakeHint = false;
            if (S.sanity < 25 && rng.NextDouble() < 0.2)
            {
                var all = new[] { "攻击", "重击", "犹豫", "抓人", "拍摄" }.Where(x => x != F.intent).ToArray();
                F.shownIntent = all[rng.Next(all.Length)]; F.fakeHint = true;
            }
        }

        static string Bar(int v, int max) => new string('■', Mathf.Max(0, v)) + new string('□', Mathf.Max(0, max - v));
        static string Pct(int p) { string c = p >= 70 ? "#8BC34A" : p >= 40 ? "#E8C07D" : "#E57373"; return $"<color={c}>成功率 {p}%</color>"; }

        int AttackChance() => Mathf.Clamp((S.awakeHours > 24 ? 45 : 55) + (S.stamina - 50) / 4 - S.wounds * 8 + (F.intent == "犹豫" || F.intent == "拍摄" ? 15 : 0), 5, 95);
        int EscapeChance()
        {
            int heat = S.GetHeat(S.district);
            float p = S.chaseBonus + (S.awakeHours > 24 ? 40 : 50) + (S.stamina - 50) * 0.3f - S.wounds * 10 - heat * 0.15f + F.escapeBonus + (F.intent == "抓人" && !F.nullified ? -25 : 0) + (F.dogNext ? -30 : 0);
            return Mathf.Clamp(Mathf.RoundToInt(p), 5, 95);
        }
        int TalkChance() => Mathf.Clamp((S.awakeHours > 24 ? 35 : 45) + F.foe.talk + (S.sanity - 50) * 3 / 10 - S.sin * 3 + (F.intent == "犹豫" ? 20 : 0), 5, 95);

        Page FightPage()
        {
            var sb = new StringBuilder();
            sb.Append(F.round == 1 ? F.foe.desc + "\n\n" : "");
            if (F.round == 1 && F.desperate) sb.Append($"<color=#FFB84D>继承物估值已经过了 RM 300 万。他的眼神告诉你：他会拼命。（气势 +2，第一次说服没用）</color>\n\n");
            if (F.log.Count > 0) { sb.Append(string.Join("\n", F.log)).Append("\n\n"); F.log.Clear(); }
            string shown = F.shownIntent ?? F.intent;
            string hintText = F.nullified ? "这一回合，他找不到你。"
                : F.scouted ? $"【看穿】他下一步：{F.intent}。" + (IntentHint.TryGetValue(F.intent, out var h0) ? h0 : "")
                : (IntentHint.TryGetValue(shown, out var h) ? h : "他盯着你。");
            var view = new FightView { foe = F.foe.name, will = Mathf.Max(0, F.will), maxWill = F.maxWill, prevWill = F.viewWill < 0 ? F.will : F.viewWill,
                round = F.round, wounds = S.wounds, prevWounds = F.viewWounds < 0 ? S.wounds : F.viewWounds, stamina = S.stamina, sanity = S.sanity,
                intentText = hintText, intentKind = F.nullified ? "空" : F.scouted ? F.intent : shown,
                fake = S.sanity < 25 && !F.scouted && !F.nullified, scouted = F.scouted, nullified = F.nullified, sealedNow = F.sealedNow, phase2 = F.phase2, counter = F.counterReady };
            F.viewWill = F.will; F.viewWounds = S.wounds;

            var p = new Page { Title = $"对峙 · {F.foe.name} · 第 {F.round} 回合", Blocking = true, Body = sb.ToString().TrimEnd('\n'), Fight = view };
            if (F.round == 1)
            {
                string fimg = F.foe.id switch
                {
                    "chen" => "char_uncle_chen", "laogui" => "char_laogui", "livehunt" => null,
                    _ => "foe_" + F.foe.id,
                };
                if (fimg != null && (fimg.StartsWith("char_") || FoeImages.Contains(F.foe.id))) { p.Image = fimg; p.Portrait = true; }
            }

            // 先放权柄（不算这一回合的动作）
            if (F.abilitiesUsed < MaxFightAbilities && !F.sealedNow)
                foreach (var id in S.abilities)
                {
                    var a = GameData.Ability(id); if (a == null || Timing(a) == "平时") continue;
                    int left = UsesLeft(a); string aid = id;
                    string blk = AbilityBlock(a);
                    if (blk != null) { p.Choices.Add(new Choice($"发动【{a.Name}】", null, "现在用不了：" + blk) { Enabled = false, Style = "ability" }); continue; }
                    p.Choices.Add(new Choice($"发动【{a.Name}】", () => FightAbility(aid),
                        $"权柄 · {FightAbilityHint(a)} · 鬼化 +{FightCost(a):0.#}% · 今天还剩 {left} 次 · 本场还能发动 {MaxFightAbilities - F.abilitiesUsed} 次")
                        { Enabled = left > 0, Style = "ability" });
                }

            p.Choices.Add(new Choice(F.counterReady ? "反击" : "攻击", () => FightAct("攻击"),
                F.counterReady ? "<color=#5EE3A1>看破了他的破绽：必中，气势 -4</color>" : $"体力 -8 · 气势 -3 · {Pct(AttackChance())}") { Style = "grid" });
            p.Choices.Add(new Choice("防守", () => FightAct("防守"), "挡下攻击就能看破他，下回合反击必中") { Style = "grid" });
            p.Choices.Add(new Choice("逃", () => FightAct("逃"), $"结束对峙 · {Pct(EscapeChance())}") { Style = "grid" });
            if (F.phase2) p.Choices.Add(new Choice("说服", null, "他听不进任何话了") { Enabled = false, Style = "grid" });
            else p.Choices.Add(new Choice("说服", () => FightAct("说服"), $"气势 -3 · {Pct(F.desperate && !F.talkTried ? 0 : TalkChance())}") { Style = "grid" });
            bool finish = F.will <= Mathf.Max(2, Mathf.CeilToInt(F.maxWill * 0.3f)) && F.foe.id != "laogui";
            if (S.ghost >= 10 && !F.ghostFaceUsed && finish)
                p.Choices.Add(new Choice("显露鬼相 · 了结", () => FightAct("终结"), "他已经撑不住了：直接结束这场对峙 · 鬼化 +5% · 理智 -10" + (F.foe.innocent ? " · 罪孽 +1" : "")) { Style = "ability" });
            else if (S.ghost >= 10 && !F.ghostFaceUsed)
                p.Choices.Add(new Choice("显露鬼相", () => FightAct("鬼相"),
                    "气势 -6" + (F.foe.innocent ? "，普通人一半会直接吓跑" : "") + " · 鬼化 +5% · 理智 -10" + (F.foe.innocent ? " · 罪孽 +1" : "") + " · 每场一次") { Style = "ability" });
            foreach (var it in F.items.ToList())
            {
                string item = it;
                p.Choices.Add(new Choice($"抓起{item}", () => FightAct("物品:" + item), "身边的东西，用一次就没了 · 一定打中，气势 -2，他这回合动作被打断"));
            }
            return p;
        }

        float FightCost(AbilityDef a)
        {
            float cost = 2f;
            var m = System.Text.RegularExpressions.Regex.Match(a.GhostCost ?? "", @"(\d+)");
            if (m.Success) cost = float.Parse(m.Groups[1].Value);
            cost += 2f;                         // 被逼急了，代价更高
            if (S.sanity < 30) cost *= 1.5f;    // 理智低：副作用变大
            return cost;
        }

        static string FightAbilityHint(AbilityDef a) => a.Name == "止血" ? "伤势 -1" : a.Type switch
        {
            "侦察" => "看穿他每一回合的动作",
            "隐匿" => "他这回合扑空",
            "位移" => "逃跑成功率 +40%",
            "干扰控制" => "打断他，他这回合什么都做不了",
            _ => "改变局面",
        };

        void FightAbility(string id)
        {
            var a = GameData.Ability(id); if (a == null || F == null) return;
            S.SetUse(UseKey(a), S.GetUse(UseKey(a)) < 0 ? 1 : S.GetUse(UseKey(a)) + 1);
            float cost = FightCost(a);
            S.ghost = Mathf.Min(100, S.ghost + cost);
            F.abilitiesUsed++;
            nextCast = new CastInfo { name = a.Name, type = a.Type, rarity = a.Rarity, effect = FightAbilityHint(a), fast = true, lowSanity = S.sanity < 30 };
            string line;
            if (a.Name == "止血") { S.wounds = Mathf.Max(0, S.wounds - 1); line = "伤口自己合上了。伤势 -1"; }
            else switch (a.Type)
            {
                case "侦察": F.scouted = true; line = "你看穿了他。他接下来每一步，你都看得见。"; break;
                case "隐匿": F.nullified = true; line = "你的身影在他眼里糊掉了。他扑了个空。"; break;
                case "位移": F.escapeBonus += 40; line = "你和他之间的距离，突然多了好几步。逃跑成功率 +40%"; break;
                case "干扰控制": F.nullified = true; line = "他手一松，东西掉在地上。手机也没了信号。"; break;
                default:
                    int r = rng.Next(3);
                    if (r == 0) { F.will -= 3; line = "远处响起警笛。他犹豫了。气势 -3"; }
                    else if (r == 1) { F.nullified = true; line = "一群放学的学生刚好经过，挡在你们中间。"; }
                    else { F.will -= F.foe.innocent ? 4 : 1; line = F.foe.innocent ? "他的手机响了，是他女儿。他盯着屏幕，愣住了。气势 -4" : "他愣了一下，又马上回过神来。气势 -1"; }
                    break;
            }
            F.log.Add($"<color=#B36BFF>【{a.Name}】{line}　鬼化 +{cost:0.#}%</color>");
            S.Log($"对峙中使用 {a.Name}");
            if (F.will <= 0) { EndFight("win"); return; }
            Show(FightPage());
        }

        void FightAct(string act)
        {
            if (F == null) return;
            bool guard = false, stun = false;
            if (act == "攻击")
            {
                S.stamina = Mathf.Max(0, S.stamina - 8);
                int pa = AttackChance(); bool okA = rng.Next(100) < pa;
                nextRoll = new RollInfo { chance = pa, ok = okA, what = "攻击", fast = true };
                if (F.counterReady) { okA = true; nextRoll = null; F.counterReady = false; F.will -= 4; F.log.Add("你早就看穿了他的动作，一拳打在他的破绽上。气势 -4"); }
                else if (okA) { F.will -= 3; F.log.Add("你一拳打中他。他的气势 -3"); }
                else F.log.Add("你扑了个空，差点摔倒。");
            }
            else if (act == "防守") { guard = true; F.log.Add("你护住头，往后退了半步。"); }
            else if (act == "逃")
            {
                int pe = EscapeChance(); bool okE = rng.Next(100) < pe;
                nextRoll = new RollInfo { chance = pe, ok = okE, what = "逃", fast = true };
                S.chaseBonus = 0;
                if (okE) { EndFight("escape"); return; }
                F.log.Add("你转身想跑，被他堵住了去路。");
            }
            else if (act == "说服")
            {
                bool first = !F.talkTried; F.talkTried = true;
                if (F.desperate && first) F.log.Add("「几百万啊兄弟，你叫我冷静？」他根本听不进去。");
                else if (RollTalk()) { F.will -= 3; F.log.Add("「你看清楚，我也只是一个人。」他的眼神松动了。气势 -3"); }
                else F.log.Add("他根本没在听。");
            }
            else if (act == "终结")
            {
                F.ghostFaceUsed = true;
                S.ghost = Mathf.Min(100, S.ghost + 5); S.sanity = Mathf.Max(0, S.sanity - 10);
                if (F.foe.innocent) S.sin++;
                F.log.Add("<color=#B36BFF>你慢慢抬起头。路灯一盏一盏暗下去。他看着你的脸，整个人软在地上。鬼化 +5%　理智 -10</color>");
                F.will = 0; EndFight("win"); return;
            }
            else if (act == "鬼相")
            {
                F.ghostFaceUsed = true;
                S.ghost = Mathf.Min(100, S.ghost + 5); S.sanity = Mathf.Max(0, S.sanity - 10);
                if (F.foe.innocent) S.sin++;
                F.log.Add("<color=#B36BFF>你不再忍着。你的脸在路灯下慢了半秒，眼睛里一点光都没有。鬼化 +5%　理智 -10</color>");
                if (F.foe.innocent && rng.NextDouble() < 0.5)
                {
                    F.log.Add("他尖叫一声，连手机都不要了，转身就跑。");
                    EndFight("win"); return;
                }
                F.will -= 6; stun = true;
                F.log.Add("他整个人僵住了，往后退了好几步。气势 -6");
            }
            else if (act.StartsWith("物品:"))
            {
                string item = act.Substring(3); F.items.Remove(item);
                F.will -= 2; stun = true;
                F.log.Add($"你抓起{item}砸过去。他被打得往后一退。气势 -2");
            }

            if (F.will <= 0) { EndFight("win"); return; }

            // 对方行动
            int woundsBefore = S.wounds;
            if (F.nullified || stun) { if (!stun) F.log.Add("他找不到你，原地转了一圈。"); }
            else switch (F.intent)
            {
                case "攻击":
                    if (guard) { F.will -= 2; F.counterReady = true; F.log.Add("他打过来，被你挡住了。你顺势把他推开。气势 -2　<color=#5EE3A1>你看破了他的动作</color>"); }
                    else { S.wounds++; F.log.Add("他一拳打在你身上。伤势 +1"); }
                    break;
                case "重击":
                    if (guard) { S.stamina = Mathf.Max(0, S.stamina - 15); F.counterReady = true; F.log.Add("你硬挡下他的重击，手臂发麻。体力 -15　<color=#5EE3A1>可是他露出了破绽</color>"); }
                    else { S.wounds += 2; F.log.Add("他用尽全力砸下来。伤势 +2"); }
                    break;
                case "叫人":
                    F.will += 2; F.maxWill += 2; S.AddHeat(S.district, 5);
                    F.log.Add("他大喊：「这里！他在这里！」巷口又跑来两个人。气势 +2　热度 +5");
                    break;
                case "拍摄":
                    S.GainExposure(8);
                    F.log.Add("他一直在拍。你的脸会出现在今晚的热搜上。暴露 +8");
                    break;
                case "铜钱阵":
                    F.sealedNext = true; F.log.Add("铜钱落地，在你脚边排成一个圈。你身上的东西一下子沉了下去。下一回合不能发动权柄。");
                    break;
                case "放狗":
                    F.dogNext = true; F.log.Add("狼狗冲过来咬住你的裤脚，死不放口。下一回合逃跑 -30%");
                    break;
                case "打赏刷屏":
                    F.will += 1; S.GainExposure(5); S.AddHeat(S.district, 3);
                    F.log.Add("「兄弟们，刷起来！」礼物一个接一个，他越喊越兴奋。气势 +1　暴露 +5　热度 +3");
                    break;
                case "麻袋":
                    if (guard) F.log.Add("麻袋罩过来，你一矮身躲开了。");
                    else { S.wounds++; S.stamina = Mathf.Max(0, S.stamina - 10); F.log.Add("麻袋罩住了你的头。你在黑暗里挨了好几下才挣脱。伤势 +1　体力 -10"); }
                    break;
                case "抓人":
                    if (guard) { F.counterReady = true; F.log.Add("他想抓你，被你甩开了。<color=#5EE3A1>你看破了他的动作</color>"); }
                    else { S.stamina = Mathf.Max(0, S.stamina - 10); F.log.Add("他抓住你的衣领，你挣扎了好久才甩开。体力 -10"); }
                    break;
                default: F.log.Add("他站在原地，没有动。"); break;
            }

            if (S.AbsHour < S.invincibleUntil && S.wounds > woundsBefore) { S.wounds = woundsBefore; F.log.Add("<color=#B36BFF>厉鬼形态：伤口一下子就合上了。</color>"); }
            // 止血（叙事）这类权柄：第一次受伤时自己发动
            if (S.wounds > woundsBefore && !F.stopBloodUsed)
            {
                var sb = S.abilities.Select(GameData.Ability).FirstOrDefault(x => x != null && x.Name == "止血" && UsesLeft(x) > 0);
                if (sb != null)
                {
                    F.stopBloodUsed = true;
                    S.SetUse(UseKey(sb), S.GetUse(UseKey(sb)) < 0 ? 1 : S.GetUse(UseKey(sb)) + 1);
                    S.wounds = Mathf.Max(0, S.wounds - 1); S.ghost = Mathf.Min(100, S.ghost + 4);
                    F.log.Add("<color=#B36BFF>【止血】自己发动了。伤口合上，伤势 -1　鬼化 +4%</color>");
                }
            }

            // 对峙压力
            int stress = S.wounds > woundsBefore ? 4 : 1;
            S.sanity = Mathf.Max(0, S.sanity - stress);
            F.log.Add($"<color=#9AA5B1>对峙压力：理智 -{stress}</color>");

            if (S.wounds >= 4) { F = null; Advance(0.25f); LoseLamp("你倒在地上，再也站不起来。"); return; }
            if (S.sanity <= 0) { F = null; Advance(0.25f); SanityBreak("理智归零。你在对峙中崩溃，什么都不记得了。"); return; }

            if (F.dogNext && F.intent != "放狗") F.dogNext = false;
            if (F.foe.id == "laogui" && !F.phase2 && F.will <= F.maxWill / 2)
            {
                F.phase2 = true; F.log.Add("<color=#FF5A6A>老鬼把铜钱缠在手上，笑了：「好。那就不用客气了。」他的影子，也慢了半秒。</color>");
            }
            if (F.round >= 6) { S.AddHeat(S.district, 3); F.log.Add("<color=#FFC857>拖太久了。远处的警笛越来越近。热度 +3</color>"); }
            F.round++;
            if (F.round > 10) { EndFight("draw"); return; }
            NextIntent();
            Show(FightPage());
        }

        /// <summary>打赢之后：放他走、逼问、还是搜他的东西。</summary>
        Page AfterWinPage(string title, string body, List<string> ch, FoeDef foe)
        {
            S.Save();
            var p = new Page { Title = title, Blocking = true, Body = body + (ch.Count > 0 ? "\n\n" + ChangesLine(ch) : "") + "\n\n他倒在地上，喘着气，看着你。" };
            p.Choices.Add(new Choice("放他走", () =>
            {
                S.sanity = Mathf.Min(100, S.sanity + 3);
                Done("放他走", foe.innocent ? "你退开一步。他爬起来，回头看了你一眼，跑了。你不知道他回家以后会怎样说你。" : "你退开一步。他吐了一口血，扶着墙走了。", new List<string> { "理智 +3" });
            }, "理智 +3"));
            p.Choices.Add(new Choice("逼问他", () =>
            {
                Advance(0.25f); S.stamina = Mathf.Max(0, S.stamina - 4);
                var c = new List<string> { "15 分钟", "体力 -4" };
                string txt;
                if (foe.innocent) { S.search = Mathf.Max(0f, S.search - 10f); c.Add("搜查 -10%"); txt = "「我只是看到群组在讲……他们说你在这一区。」他把手机给你看。群组里有三百多个人，都在等下一个定位。"; }
                else
                {
                    var near = GameData.Districts.Where(d => d != S.district && !GameData.IsFar(d)).ToList();
                    string d2 = near[rng.Next(near.Count)];
                    S.search = Mathf.Max(0f, S.search - 25f); c.Add("搜查 -25%");
                    S.tipDistrict = d2; S.tipKind = "danger"; S.tipFoe = foe.id; S.tipUntil = S.AbsHour + 3f; c.Add($"{d2} 接下来 3 小时比较危险");
                    txt = $"他咬着牙不肯说。你把他的手机拿过来，翻到最新的一条信息：「下一组人，去 {d2} 守着。」";
                }
                Done("逼问", txt, c);
            }, foe.innocent ? "花 15 分钟 · 体力 -4 · 知道他们怎么找到你" : "花 15 分钟 · 体力 -4 · 拿到追兵的部署"));
            p.Choices.Add(new Choice("搜他的东西", () =>
            {
                int money = 50 + rng.Next(151);
                S.ringgit += money; S.sin += foe.innocent ? 2 : 1;
                Done("搜身", foe.innocent ? $"他的钱包里有 RM {money}，还有一张小孩的照片。你把钱拿走，把照片塞回去。" : $"你从他口袋里翻出 RM {money}，和一张写着你名字的收据。",
                    new List<string> { $"令吉 +{money}", $"罪孽 +{(foe.innocent ? 2 : 1)}" });
            }, $"令吉 +50–200 · 罪孽 +{(foe.innocent ? 2 : 1)}"));
            return p;
        }

        bool RollTalk()
        {
            int pt = TalkChance(); bool ok = rng.Next(100) < pt;
            nextRoll = new RollInfo { chance = pt, ok = ok, what = "说服", fast = true };
            return ok;
        }

        void EndFight(string how)
        {
            var f = F; F = null;
            Advance(0.25f * Mathf.Max(1, (f.round + 1) / 2));
            var ch = new List<string>();
            string body = f.log.Count > 0 ? string.Join("\n", f.log) + "\n\n" : "";
            string title;
            if (how == "win")
            {
                title = "对峙 · 赢了";
                body += f.foe.win;
                if (f.foe.innocent && f.foe.witnessed)
                {
                    S.sin++; S.publicHarm++; S.GainExposure(10); S.AddHeat(S.district, 5);
                    ch.Add("暴露 +10"); ch.Add("热度 +5");
                    body += "\n\n<color=#E57373>他只是普通人。有人拍下了你打人的画面。</color>";
                }
                else if (f.foe.innocent)
                {
                    S.sin++;
                    body += "\n\n<color=#E57373>他只是普通人。没有人看见，可是你知道自己做了什么。</color>";
                }
                else { S.AddHeat(S.district, -10); ch.Add("热度 -10"); }
            }
            else if (how == "escape")
            {
                title = "对峙 · 逃脱";
                body += "你找到空隙，钻进后巷，跑到听不见脚步声为止。";
                S.AddHeat(S.district, -10); ch.Add("热度 -10");
                if (!string.IsNullOrEmpty(S.place)) { S.place = ""; ch.Add("回到街上"); }
            }
            else
            {
                title = "对峙 · 僵持";
                body += "你们都累了。他退开几步，你也趁机离开。这件事还没完。";
                if (!string.IsNullOrEmpty(S.place)) S.place = "";
            }
            if (how == "win" && !string.IsNullOrEmpty(f.foe.onWin))
            {
                var o = Rules.ApplyMarkers(f.foe.onWin, S);
                if (!string.IsNullOrEmpty(o.EnterPlace)) S.place = o.EnterPlace;
                if (o.LeavePlace) S.place = "";
                if (!string.IsNullOrEmpty(o.MoveTo))
                {
                    string to = o.MoveTo;
                    if (to == "别区") { if (GameData.IsOutstation(S.district)) to = S.district; else { var near = GameData.Districts.Where(d => d != S.district && !GameData.IsFar(d)).ToList(); to = near[rng.Next(near.Count)]; } }
                    S.district = to; S.place = ""; ch.Add("到了 " + to);
                }
            }
            if (f.abilitiesUsed > 0 && f.foe.witnessed && (f.foe.id == "crowd" || f.foe.id == "livehunt" || how != "win")) S.filmedAbility = true;
            S.Log($"对峙结束：{how}");
            if (how == "win" && f.foe.id != "laogui" && f.foe.id != "chen" && f.foe.id != "livehunt") { Show(AfterWinPage(title, body, ch, f.foe)); return; }
            Done(title, body, ch);
        }
    }
}
