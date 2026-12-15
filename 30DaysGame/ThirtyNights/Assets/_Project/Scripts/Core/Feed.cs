using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace ThirtyNights
{
    /// <summary>
    /// 手机热搜和动态。每次刷都不一样：按「从笑话到真的」的阶段抽不同的贴文，
    /// 再加上会跟着你的处境变化的贴文（广播的区、估值、你打过的架、领的钱、被拍到的样子）。
    /// </summary>
    public partial class GameManager
    {
        // 阶段：0 = 第 1 夜笑话，1 = 第 2–3 夜删不掉，2 = 第 4 夜开始信，3 = 第 5–6 夜抓鬼，4 = 第 7 夜起官方承认
        int Stage => S.admitted ? 4 : S.night <= 1 ? 0 : S.night <= 3 ? 1 : S.night == 4 ? 2 : S.night <= 6 ? 3 : 4;

        static readonly string[] Handles =
        {
            "kopi_o_kosong", "ah_boy_99", "makcik_bawang", "jb_runner", "teh_tarik_lover", "klcc_nightowl",
            "uncle_lim_88", "petaling_street_kid", "durian_season", "grab_driver_ali", "cikgu_rina", "mamak_till_4am",
            "pj_auntie", "bangsar_brunch", "lrt_sleeper", "chowkit_chronicles", "nasi_lemak_daily", "tarik_tarik",
        };

        static readonly string[][] StagePosts =
        {
            new[] { // 0 笑话
                "月圆变鬼？我月底就变穷鬼了 lah",
                "哪一间公司的营销这么狠，全世界的屏幕都敢黑",
                "我阿嫲看到通告，马上去拜拜。我跟她说是 prank，她不信",
                "马影彬是谁？查了一下，是个程序员。程序员变厉鬼，以后 bug 都会自己修咯",
                "老板叫我们明天照常上班。看来厉鬼也要打卡",
                "有没有人截图到原版？我的手机划不掉，好烦",
                "公司群组已经有人在开赌盘：「他活不过第五夜」，赔率一赔三",
                "我同事说认识他，说他人很好，加班到最晚的就是他",
                "如果这是营销，那产品是什么？我好奇死了",
                "我把通告做成了 meme，已经有一万个人转发",
            },
            new[] { // 1 删不掉
                "恢复出厂设置了，通告还在。我开始有点怕了",
                "我的旧手机没插 SIM 卡，也出现了这个通告。这不是黑客能做到的吧？",
                "政府只说「正在调查」。调查什么？调查了两天了",
                "电视台也被黑了？我家那台十年前的电视都有",
                "IT 朋友说：这个推送没有来源，没有服务器。他说他不想再查了",
                "我妈叫我今晚不要出门。我说是 prank。她说：「那你为什么不敢删？」",
                "警方：「我们不会因为一条恶作剧通告去找任何人。」好，那谁在找？",
                "我家对面的庙今天好多人。平时只有阿伯去的",
                "有人发现通告只在晚上零点会闪一下。像在呼吸",
                "我叔叔说七月十五出这种事，不吉利。他平时不信这些的",
            },
            new[] { // 2 开始信
                "#倒影慢半秒 我看了那段影片十次，不是剪辑",
                "有人真的收到了钱？我不信……可是截图看起来好真",
                "我开始想：如果是真的，那个人现在在哪里？",
                "群组里有人在问马影彬住哪一区。大家都在开玩笑吧？……对吧？",
                "我朋友说他昨晚在街上看到一个很像他的人，低着头，走很快",
                "通告的字体，跟我爷爷墓碑上的一模一样",
                "我把那个少年收到钱的影片放慢看，转账人那一栏真的是空白的",
                "今天下班坐 LRT，整节车厢的人都在看同一张照片",
                "如果我在街上遇到他，我会怎样？我想了一整晚",
                "银行说那笔 RM 500 查不到来源。可是钱是真的，已经提出来了",
            },
            new[] { // 3 抓鬼
                "今晚谁要组队？装备我有，电击棒两支",
                "送货员被误认打死那件事，大家能不能冷静一点？",
                "有人在卖「抓鬼套装」，RM 199，含手电筒和红线。这是什么世界",
                "我不想杀人。我只想拍到他，拍到就有钱啊",
                "拾骨人的悬赏又涨了。我老公说今晚要出去走走",
                "我只是长得有一点像他，今天被三个人跟踪回家",
                "格子衬衫卖光了。大家都说他穿格子衬衫",
                "我老板说今晚加班的人可以早点走，去「找人」。他是认真的",
                "直播间里有人在算：杀了他，每个人能分多少",
                "有没有人觉得，我们比他更像鬼？",
            },
            new[] { // 4 官方承认
                "特别事务署说「民众请勿私自行动」。可是估值每小时都在涨",
                "没有人再发 meme 了",
                "我以前觉得他很可怜。现在我只觉得他很值钱",
                "我儿子问我：厉鬼是不是坏人？我答不出来",
                "如果他真的变成厉鬼，第一个找的会是谁？",
                "今晚月亮好圆。还有几天？",
                "特别事务署的车今天在茨厂街停了一整天",
                "我妈把他的照片贴在门上。她说是避邪，我觉得是悬赏",
                "我开始怀疑，通告选他，是不是有原因的",
                "如果他活到月圆，那这笔钱会去哪里？",
            },
        };

        static readonly string[] Comments =
        {
            "笑死", "真的假的 meh", "Walao", "我也收到了", "不要乱讲 lah", "有图有真相", "删了吧，看了很不舒服",
            "+1", "他好可怜", "可怜？他会变鬼啊", "sien，又是这个", "Aiyo 别吓我", "楼上你住哪一区", "confirm 是真的",
        };

        readonly List<string> recentPosts = new List<string>();

        static string Big(double v) => v >= 10000 ? $"{v / 10000:0.#} 万" : $"{v:0}";

        List<(string tag, double talk)> TrendTags()
        {
            var list = new List<(string, double)>();
            double baseTalk = 20000 * (1 + S.night) + S.pool / 50;
            string[] fixedTags = Stage switch
            {
                0 => new[] { "#终夜通告 prank", "#哪家公司的营销这么狠", "#黑客攻击全球屏幕" },
                1 => new[] { "#终夜通告 删不掉", "#恢复出厂设置也没用", "#政府：正在调查" },
                2 => new[] { S.hour >= 14 ? "#拍他就有钱" : "#倒影慢半秒", "#这个是真的吗", "#马影彬在哪" },
                3 => new[] { "#今晚抓鬼", "#送货员被误认打死", "#抓鬼套装" },
                _ => new[] { "#特别事务署接管", "#通告是真的", "#还有几夜" },
            };
            for (int i = 0; i < fixedTags.Length; i++) list.Add((fixedTags[i], baseTalk * (1.6 - i * 0.3) * (0.85 + rng.NextDouble() * 0.3)));

            // 跟着你的处境变的热搜
            list.Add(($"#继承物估值 {S.PoolText}", baseTalk * 0.9));
            if (!string.IsNullOrEmpty(S.lastBroadcast)) list.Add(($"#{S.lastBroadcast} 有鬼", baseTalk * (0.4 + S.GetHeat(S.lastBroadcast) / 100.0)));
            if (S.abilityNotices > 0) list.Add(($"#他的第 {S.abilityNotices} 个权柄是什么", baseTalk * 0.7));
            if (S.payouts > 0 && S.night >= 3) list.Add(("#活一晚领几千", baseTalk * 0.6));
            if (S.log.Any(l => l.StartsWith("对峙结束：win"))) list.Add((S.sin > 0 ? "#候选人当街打人" : "#候选人打退猎人", baseTalk * 0.8));
            if (S.exposure >= 40) list.Add(("#他今天穿什么", baseTalk * 0.5));
            return list.OrderByDescending(x => x.Item2).Take(6).ToList();
        }

        /// <summary>手机分页用的热搜榜。</summary>
        public string TrendBoard()
        {
            if (S == null) return "";
            var sb = new StringBuilder();
            int i = 1;
            foreach (var (tag, talk) in TrendTags())
                sb.Append($"<color={(i <= 3 ? "#FF3B4E" : "#8B93A3")}><b>{i++}</b></color>  {tag}　<color=#8B93A3>讨论 {Big(talk)}</color>\n");
            return sb.ToString().TrimEnd();
        }

        /// <summary>刷一次热搜：榜单 + 几则动态贴文，每次都不一样。</summary>
        // ---------------- 热搜的用处：线索、爆料、带风向 ----------------

        static readonly (string flag, string post, string change)[] CluePosts =
        {
            ("热搜:阿嫲", "@茨厂街老街坊：「香烛店那个阿嫲，三十年前每个月十五都坐夜班巴士去北边，天亮才回来。问她去哪，她只说『还账』。」", "获得【阿嫲每月去还账】线索"),
            ("热搜:降头", "@kampung_boy：「我外公说，以前有人找降头师求子，不是用钱付的。是用『以后的人』付。」", "获得【用以后的人付账】线索 理智 -5"),
            ("热搜:规约屋", "@夜班 Grab 司机：「凌晨三点载过一个客人去一间店，地图上找不到。第二天再去，那里是一块空地。」", "获得【深夜才出现的店】线索"),
            ("热搜:阿七", "@匿名：「通告不是第一次。二十几年前也有过一个名字，后来那个人不见了，通告也不见了。」", "获得【上一个候选人】线索 理智 -5"),
            ("热搜:陈砚", "@前同事：「特别事务署那个陈组长，以前在警队查过一宗失踪案，案子没破就调走了。她到现在还每年去拜一次。」", "获得【陈砚的旧案】线索"),
            ("热搜:苏棠", "@楼下 Aunty：「那个女生每天早上都帮隔壁的老人家买早餐。这样的人，警察也要抓？」", "理智 +5"),
            ("热搜:父亲", "@老照片：「有人上传了一张八十年代的照片：香烛店门口，一个男人抱着婴儿，脸被烧掉了一半。」", "获得【父亲的旧照片】线索 理智 -5"),
        };
        static readonly (string kind, string foe, string text)[] DangerTips =
        {
            ("拾骨人", "bounty", "@懂的都懂：「拾骨人刚刚在{0}的停车场集合，三辆车，后座都有麻袋。」"),
            ("看热闹的人", "crowd", "@{0}街坊群：「好多人在{0}开直播找他，有人还带了晾衣竿。」"),
            ("赏金猎人", "bounty", "@Telegram 截图：「{0}，今晚有人出价 RM 5 万，只要位置。」"),
        };

        bool TipActive(string d) => S.tipDistrict == d && S.AbsHour < S.tipUntil;

        string TipLine()
        {
            if (string.IsNullOrEmpty(S.tipDistrict) || S.AbsHour >= S.tipUntil) return "";
            int left = Mathf.CeilToInt((S.tipUntil - S.AbsHour) * 60f);
            string time = left >= 60 ? $"{left / 60} 小时 {left % 60} 分" : $"{left} 分钟";
            if (S.tipKind == "danger")
                return S.tipDistrict == S.district
                    ? $"<color=#FF5A6A><b>热搜爆料：{S.tipFoe switch { "bounty" => "拾骨人", "agent" => "特别事务署便衣", _ => "一群拿手机的人" }}就在这一区（还有 {time}）。搜查变快。</b></color>"
                    : $"<color=#FFC857>热搜爆料：{S.tipDistrict} 有人在找你（还有 {time}）。</color>";
            return $"<color=#5EE3A1>热搜爆料：{S.tipDistrict} 今晚很安静（还有 {time}）。搜查变慢。</color>";
        }

        /// <summary>刷一次热搜：今夜第一次刷必出一条主线线索（还有的话）；否则 50% 追兵爆料、20% 安静的区、30% 只是热闹。</summary>
        string TrendExtra(List<string> ch)
        {
            if (S.clueNight != S.night)
            {
                var c = CluePosts.FirstOrDefault(x => !S.flags.Contains(x.flag));
                if (c.flag != null)
                {
                    S.clueNight = S.night; S.flags.Add(c.flag);
                    var o = Rules.ApplyMarkers(c.change, S); ch.AddRange(o.Changes); ch.AddRange(Rules.ApplyText(c.change, S, c.flag).Changes);
                    return "\n\n<color=#FF5A6A><b>◆ 重要 · 线索</b></color>\n" + c.post;
                }
            }
            double r = rng.NextDouble();
            var near = GameData.Districts.Where(d => !GameData.IsFar(d)).ToList();
            if (r < 0.5)
            {
                string d = rng.NextDouble() < 0.5 ? S.district : near[rng.Next(near.Count)];
                var t = DangerTips[rng.Next(DangerTips.Length)];
                string foe = S.admitted && rng.NextDouble() < 0.4 ? "agent" : t.foe;
                string text = foe == "agent" ? $"@路人：「{d}路口停了两辆没有标志的黑色 Vellfire，下来的人都戴着耳机。」" : string.Format(t.text, d);
                S.tipDistrict = d; S.tipKind = "danger"; S.tipFoe = foe; S.tipUntil = S.AbsHour + 2.5f;
                return "\n\n<color=#FF5A6A><b>◆ 重要 · 爆料</b></color>\n" + text + $"\n<color=#FF5A6A>接下来 2.5 小时，{d} 比较危险。</color>";
            }
            if (r < 0.7)
            {
                var others = near.Where(x => x != S.lastBroadcast).ToList();
                string d = others[rng.Next(others.Count)];
                S.tipDistrict = d; S.tipKind = "safe"; S.tipFoe = ""; S.tipUntil = S.AbsHour + 2.5f;
                S.AddHeat(d, -10);
                return "\n\n<color=#5EE3A1><b>◆ 重要 · 爆料</b></color>\n" + $"@{d}居民：「{d}今晚封路修水管，街上一个人都没有，连 Grab 都叫不到。」" + $"\n<color=#5EE3A1>接下来 2.5 小时，{d} 比较安全。{d} 热度 -10</color>";
            }
            return "";
        }

        Page TrendResultPage()
        {
            var ch = new List<string> { "15 分钟" };
            string pinned = "";
            var intel = IntelTonight();
            if (intel != null && !S.seenEvents.Contains(intel.Id))
            {
                string where = intel.Region == "任意" ? "任何一区的街上" : intel.Region + " 的街上";
                bool fresh = !S.flags.Contains("知道情报:" + intel.Id);
                S.flags.Add("知道情报:" + intel.Id);
                pinned = $"<color=#FF5A6A><b>◆ 置顶 · 重要</b></color>\n<color=#FFD27A>{IntelTeaser(intel.Id)}</color>\n<color=#C9CED8>时间：{intel.Time}　地点：{where}</color>" +
                         (fresh ? "\n<color=#C39BFF>已记下这条情报。到了那里，会出现「今晚情报」选项。</color>" : "") + "\n\n";
            }
            string body = pinned + PhoneTrend() + TrendExtra(ch);
            S.Save();
            var p = new Page { Title = "热搜", Blocking = true, Body = body + "\n\n" + ChangesLine(ch) };
            int wait = CooldownLeft("rumor", 180);
            int chance = Mathf.Clamp(60 - S.exposure / 2, 10, 60);
            p.Choices.Add(new Choice("用小号回帖，说你看到他在别区", Rumor,
                wait > 0 ? $"刚带过风向，太频繁会被发现（{wait} 分钟后）" : $"花 15 分钟 · 成功率 {chance}% · 失败会被扒出来") { Enabled = wait == 0 });
            p.Choices.Add(new Choice("继续", Next));
            return p;
        }

        void Rumor()
        {
            Advance(0.25f); MarkUsed("rumor");
            int chance = Mathf.Clamp(60 - S.exposure / 2, 10, 60);
            bool ok = rng.Next(100) < chance;
            nextRoll = new RollInfo { chance = chance, ok = ok, what = "带风向" };
            var near = GameData.Districts.Where(d => d != S.district && !GameData.IsFar(d)).ToList();
            string other = near[rng.Next(near.Count)];
            var ch = new List<string>();
            string body;
            if (ok)
            {
                S.AddHeat(S.district, -15); S.search = Mathf.Max(0f, S.search - 10f); S.AddHeat(other, 10);
                ch.Add("热度 -15"); ch.Add("搜查 -10"); ch.Add($"{other} 热度 +10");
                body = $"你发了一张模糊的照片，配一句：「刚刚在{other}看到他，戴黑色帽子。」\n转发很快过了一千。底下有人说：「我也看到了！」你根本没去过{other}。";
            }
            else
            {
                S.exposure = Mathf.Min(100, S.exposure + 10); ch.Add("暴露 +10");
                body = "帖子发出去不到十分钟，就有人回：「这个号昨天才注册，IP 在" + S.district + "。」\n有人截了图，标题是：「他自己在带风向。」";
            }
            Done("带风向", body, ch);
        }

        string PhoneTrend()
        {
            var sb = new StringBuilder();
            sb.Append("<b>热搜</b>\n").Append(TrendBoard()).Append("\n\n<b>动态</b>\n");
            var posts = new List<string>();
            // 刚看过的贴文先不重复，全部看过才会再出现
            var fresh = StagePosts[Stage].Where(t => !recentPosts.Contains(t)).ToList();
            if (fresh.Count < 2) { recentPosts.RemoveAll(t => StagePosts[Stage].Contains(t)); fresh = StagePosts[Stage].ToList(); }
            var pool = fresh.OrderBy(_ => rng.Next()).Take(2).ToList();
            recentPosts.AddRange(pool);
            posts.AddRange(pool);

            // 会跟着你变的贴文
            var dyn = new List<string>();
            if (!string.IsNullOrEmpty(S.lastBroadcast))
                dyn.Add(S.lastBroadcast == S.district
                    ? $"刚刚广播说他在{S.lastBroadcast}。我就住这里，现在把门锁了三道"
                    : $"广播说他在{S.lastBroadcast}，大家都往那边去了。{S.district}这边今晚好安静");
            if (S.GetHeat(S.district) >= 50) dyn.Add($"{S.district}现在到处都是举着手机的人。连 Mamak 档的老板都在看每一个进来的客人");
            if (S.payouts > 0) dyn.Add($"他昨晚又领了一笔。我上班一个月都没有这么多");
            if (S.abilityNotices > 0) dyn.Add(S.abilityNotices == 1 ? "他拿到权柄了。我不知道那是什么，可是我今晚不想出门" : $"第 {S.abilityNotices} 个权柄了。越拖越难杀，你们懂吗？");
            if (S.log.Any(l => l.StartsWith("对峙结束：win")))
                dyn.Add(S.sin > 0 ? "有人上传了他打人的影片。打的是普通人。还有人说他可怜？" : "那个拾骨人被他打退了。拾骨人欸。");
            if (S.log.Any(l => l.StartsWith("对峙结束：escape"))) dyn.Add("差一点就抓到了！他钻进后巷就不见了");
            if (S.exposure >= 40) dyn.Add("有人拍到他了，侧脸，戴着帽子。放大看，真的是他");
            if (S.lamps < 3) dyn.Add("有人说他死过一次，又站起来了。这是真的吗？");
            if (S.night <= 3 && S.hour >= 18) dyn.Add("今晚月亮有点红。是我的错觉吗？");
            posts.AddRange(dyn.OrderBy(_ => rng.Next()).Take(2));

            foreach (var text in posts.OrderBy(_ => rng.Next()))
            {
                string who = Handles[rng.Next(Handles.Length)];
                int mins = rng.Next(1, 59);
                int likes = (int)((300 + rng.Next(3000)) * (1 + S.night * 0.6));
                var cs = Comments.OrderBy(_ => rng.Next()).Take(2).ToArray(); string c1 = cs[0], c2 = cs[1];
                sb.Append($"<color=#8B93A3>@{who} · {mins} 分钟前</color>\n{text}\n<color=#8B93A3>赞 {Big(likes)} · 留言：「{c1}」「{c2}」</color>\n\n");
            }
            return sb.ToString().TrimEnd();
        }
    }
}
