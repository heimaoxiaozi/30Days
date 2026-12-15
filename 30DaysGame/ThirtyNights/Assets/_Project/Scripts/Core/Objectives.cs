using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ThirtyNights
{
    /// <summary>
    /// 每夜的主线目标，和「搜查进度」：你待在一区越久，追兵越接近，满了就有人找上门。
    /// </summary>
    public partial class GameManager
    {
        class Objective
        {
            public int night; public string title, hint, doneText, failText;
            public Func<GameState, bool> done;
            public Action<GameState, List<string>> reward, fail;
        }

        static readonly Objective[] Objectives =
        {
            new Objective { night = 1, title = "活到天亮", hint = "撑到 6:00。地点：任何地方都可以，找一个能睡的地方（例如茨厂街的苏棠家），或者一直走。",
                done = s => s.night > 1 || s.hour >= 6,
                doneText = "天亮了。你活过了第一夜。\n街上的人开始上班，好像什么都没发生。可是每一部手机的最上面，通告还在。",
                reward = (s, ch) => { s.sanity = Mathf.Min(100, s.sanity + 10); ch.Add("理智 +10"); } },
            new Objective { night = 2, title = "回阿嫲的香烛店，弄清那通来电", hint = "地点：茨厂街 →「阿嫲的香烛店」。铁闸锁着，进去后选「从后巷撬开后门」。",
                done = s => s.flags.Contains("来电真相"),
                doneText = "你知道了那通电话是从哪里打来的。阿嫲的账本在你手上，撕掉的那几页，写着一个你没听过的名字。",
                reward = (s, ch) => { s.sanity = Mathf.Min(100, s.sanity + 10); ch.Add("理智 +10"); ch.Add("得到阿嫲的账本"); },
                failText = "你没有回香烛店。整晚，你的手机每隔一小时就响一次，来电显示：阿嫲香烛店。",
                fail = (s, ch) => { s.sanity = Mathf.Max(0, s.sanity - 10); ch.Add("理智 -10"); } },
            new Objective { night = 3, title = "拿回你的手提电脑", hint = "今晚 18:00 阿慧会发消息约你，答应她就行。地点：Bangsar South 的公司（十九楼），22:00 见面。",
                done = s => s.gear.Contains("旧手提电脑"),
                doneText = "电脑回到你手上了。里面有你自己写的工具，可以查转账、追踪推送，也可以把网上你的照片一张张举报下架。",
                reward = (s, ch) => { foreach (var d in GameData.Districts) s.AddHeat(d, -10); ch.Add("所有区热度 -10"); },
                failText = "IT 收走了你的电脑。你写过的那些工具，现在在别人手上。",
                fail = (s, ch) => { s.exposure = Mathf.Min(100, s.exposure + 10); ch.Add("暴露 +10"); } },
            new Objective { night = 4, title = "查出是谁收买了你身边的人", hint = "地点：茨厂街 →「茶室」，问 Uncle 最近有谁在打听你（6:00–23:00）。有旧电脑的话，也可以在「自己的房间」查转账。",
                done = s => s.flags.Contains("便衣线索"),
                doneText = "收买阿慧的，不是黑道，也不是拾骨人。是一个没挂名牌的女人，开一辆黑色的车。她要的不是你的命。她要你活着。",
                reward = (s, ch) => { s.exposure = Mathf.Max(0, s.exposure - 15); ch.Add("暴露 -15"); },
                failText = "你一直不知道是谁在背后看着你。第二天，又有一个认识的人，突然不回你消息了。",
                fail = (s, ch) => { s.exposure = Mathf.Min(100, s.exposure + 10); ch.Add("暴露 +10"); } },
            new Objective { night = 5, title = "躲过直播围猎，不熄一盏魂灯", hint = "今晚 20:00，猎鬼阿杰会带几百个人去 18:00 广播报出的那一区。地点：20:00 前离开那一区，或者躲在屋里。",
                done = s => s.night > 5 && s.lamps >= s.objLamps,
                doneText = "直播结束了。你还活着，魂灯一盏都没熄。支持者网友在留言区刷屏，有人偷偷给你转了钱。",
                reward = (s, ch) => { s.ringgit += 1000; ch.Add("令吉 +1000"); },
                failText = "你熬过了今晚，可是付出了代价。",
                fail = (s, ch) => { } },
            new Objective { night = 6, title = "找到降头师，问清血契", hint = "地点：秋杰路（Chow Kit）→「降头小店」，问老板关于血契的事。",
                done = s => s.flags.Contains("找到降头师"),
                doneText = "老板说的话，你一个字都忘不了：「三代的约，到期就要收。你阿嫲押的，不是钱。」他塞给你一串红线：「戴着，鬼化会慢一点。」",
                reward = (s, ch) => { s.ghost = Mathf.Max(0, s.ghost - 5); ch.Add("鬼化 -5%"); },
                failText = "你没有找到降头师。夜里，你的手指尖开始发冷，指甲变成了灰色。",
                fail = (s, ch) => { s.ghost = Mathf.Min(100, s.ghost + 5); ch.Add("鬼化 +5%"); } },
            new Objective { night = 7, title = "把苏棠救出来", hint = "地点：KLCC·武吉免登 →「特别事务署大楼」。20:00 后可以从后门闯；拿到今晚情报的线索会有更好的办法。第一章在今晚 24:00 结束。",
                done = s => s.flags.Contains("救出苏棠"),
                doneText = "苏棠坐在你旁边，一直没说话。过了很久，她才把头靠在你肩上。",
                reward = (s, ch) => { s.AddIntimacy("苏棠", 20); ch.Add("苏棠亲密度 +20"); },
                failText = "24:00 到了。苏棠还在那栋灰色大楼里。",
                fail = (s, ch) => { s.sanity = Mathf.Max(0, s.sanity - 10); ch.Add("理智 -10"); } },
        };

        Objective CurrentObjective => Objectives.FirstOrDefault(o => o.night == S.night);

        public string ObjectiveLine()
        {
            var o = CurrentObjective; if (o == null) return "";
            bool ok = S.flags.Contains("目标完成:" + o.night);
            return ok ? $"<color=#5EE3A1>今晚目标（已完成）：{o.title}</color>"
                      : $"<color=#FF6A6A><b>今晚目标：{o.title}</b></color>\n<color=#C9CED8>{o.hint}</color>";
        }

        /// <summary>每次回到流程时检查：目标完成就给奖励；过了零点没完成就算失败。</summary>
        void CheckObjectives()
        {
            foreach (var o in Objectives)
            {
                string key = "目标完成:" + o.night, failKey = "目标失败:" + o.night;
                if (S.flags.Contains(key) || S.flags.Contains(failKey)) continue;
                if (o.night > S.night) continue;
                if (o.done(S))
                {
                    S.flags.Add(key);
                    var ch = new List<string>(); o.reward?.Invoke(S, ch);
                    S.Log($"目标完成：{o.title}");
                    var oo = o;
                    pending.Enqueue(() =>
                    {
                        var p = new Page { Title = $"目标完成 · {oo.title}", Blocking = true, Body = oo.doneText + "\n\n" + ChangesLine(ch) };
                        p.Choices.Add(new Choice("继续", Next)); return p;
                    });
                }
                else if (S.night > o.night)
                {
                    S.flags.Add(failKey);
                    var ch = new List<string>(); o.fail?.Invoke(S, ch);
                    S.Log($"目标失败：{o.title}");
                    if (string.IsNullOrEmpty(o.failText)) continue;
                    var oo = o;
                    pending.Enqueue(() =>
                    {
                        var p = new Page { Title = $"没有做到 · {oo.title}", Blocking = true, Body = oo.failText + (ch.Count > 0 ? "\n\n" + ChangesLine(ch) : "") };
                        p.Choices.Add(new Choice("继续", Next)); return p;
                    });
                }
            }
            if (S.objNight != S.night) { S.objNight = S.night; S.objLamps = S.lamps; }
        }

        // ---------------- 今晚情报 ----------------
        bool waiting;
        static readonly Dictionary<string, string> IntelTeasers = new Dictionary<string, string>
        {
            { "I01", "茨厂街后巷，有一间糖水档还没收" }, { "I02", "秋杰路有人开盘赌你活几夜" },
            { "I03", "公司楼下的夜班保安认得你" }, { "I04", "八打灵再也的洗衣店，墙上有一张寻人启事" },
            { "I05", "有人想私信提醒你今晚的直播围猎" }, { "I06", "降头小店对面，有人坐了一整晚" },
            { "I07", "特别事务署大楼后门，有人送外卖给「陈组长」" },
        };
        string IntelTeaser(string id) => IntelTeasers.TryGetValue(id, out var t) ? t : "";
        EventDef IntelTonight() => GameData.Events.FirstOrDefault(e => e.Pool == "情报" && S.night >= e.NightMin && S.night <= e.NightMax);
        EventDef IntelNow()
        {
            var e = IntelTonight();
            return e != null && string.IsNullOrEmpty(S.place) && Rules.EventAvailable(e, S) ? e : null;
        }
        public string IntelLine()
        {
            var e = IntelTonight();
            if (e == null || S.seenEvents.Contains(e.Id)) return "";
            string where = e.Region == "任意" ? "任何一区的街上" : e.Region + " 的街上";
            return $"<color=#B39DDB>今晚情报 · {e.Time} · {where}：{IntelTeaser(e.Id)}</color>";
        }

        // ---------------- 官方提早承认 ----------------

        /// <summary>第 3 夜起，满足任一条件：暴露 100 累计 3 小时、当众打普通人 2 次、估值过 RM 300 万、用权柄被拍到。下一次广播变成特别事务署公告。</summary>
        void TickAdmit(float step)
        {
            if (S.exposure >= 100) S.exposedHours += step;
            if (S.admitted || S.admitPending || S.night < 3 || S.night >= 7) return;
            string why = S.exposedHours >= 3f ? "你的脸被转发了一整夜，删不掉。"
                : S.publicHarm >= 2 ? "你当众打人的视频已经有两段了。"
                : S.Desperate ? "继承物估值过了 RM 300 万，开始有人为了钱出人命。"
                : S.filmedAbility ? "有人拍到你用了权柄。那段视频没办法解释成特效。"
                : null;
            if (why == null) return;
            S.admitPending = true; S.Log("官方准备提早承认：" + why);
            Toast = "网上开始传：政府今天会出来讲话。";
            admitWhy = why;
        }
        string admitWhy = "";

        Page AdmitPage(int hourMark, string d, int add)
        {
            S.admitPending = false; S.admitted = true; S.admitNight = S.night;
            S.flags.Add("官方承认");
            S.Log($"第 {S.night} 夜 {hourMark}:00：特别事务署提早承认通告。");
            return new Page { Title = $"{hourMark}:00 特别事务署公告", Blocking = true,
                Body = "所有手机同时震动。这一次，画面上多了一个政府徽章。\n\n" +
                    "【特别事务署公告】经核实，「终夜通告」所述内容属实。候选人马影彬目前位于：" + d + "。\n本署已介入处理。民众请留在室内，切勿私自行动。\n\n" +
                    (string.IsNullOrEmpty(admitWhy) ? "" : $"<color=#9AA5B1>{admitWhy}</color>\n\n") +
                    "这是政府第一次承认，通告是真的。\n\n" +
                    $"<color=#FF5A6A><b>{d} 热度 +{add}</b></color>\n" +
                    "<color=#E8C07D>从现在起：街上拿手机追你的人会少一点，但特别事务署的便衣会出来找你。搜查会变快，所有区的热度降不到以前那么低。</color>",
                Choices = { new Choice("继续", Next) } };
        }

        // ---------------- 搜查进度 ----------------

        /// <summary>每过 15 分钟：你待着的这一区，追兵离你更近一点。</summary>
        void TickSearch(float step)
        {
            if (S.AbsHour < S.scoutUntil) return; // 看穿期间，你总是先一步避开
            float rate = 2f + S.GetHeat(S.district) / 8f;          // 每小时
            if (!string.IsNullOrEmpty(S.place)) rate *= 0.6f;       // 在屋里比较难找
            if (S.AbsHour < S.fortifiedUntil) rate *= 0.4f;         // 锁了门、设了绊线
            if (S.night == 1) rate *= 0.6f;                         // 第一夜大家还在笑
            if (S.hour < 6) rate *= 0.7f;                           // 静默期
            if (S.admitted) rate *= 1.15f;
            if (waiting) rate *= 1.15f;
            if (TipActive(S.district)) rate *= S.tipKind == "danger" ? 1.5f : 0.8f; // 热搜爆料                             // 干等：拉网的人一点一点靠近                          // 官方承认后，特别事务署也在找
            S.search = Mathf.Min(100f, S.search + rate * step);
            if (S.search >= 100f && (!S.searchTriggered || pending.Count == 0)) // 读档后排队的事丢了也会重新触发
            {
                S.searchTriggered = true;
                Toast = "有人找到这里来了。";
                pending.Enqueue(() => { S.search = 35f; S.searchTriggered = false; return ChasePage(); });
            }
        }

        public void AddSearch(float v) => S.search = Mathf.Clamp(S.search + v, 0f, 100f);

        public string SearchShort()
        {
            int v = Mathf.RoundToInt(S.search);
            string col = v >= 75 ? "#FF3B4E" : v >= 45 ? "#FFC857" : "#8BC34A";
            return $"<color={col}>搜查 {v}%</color>";
        }

        public string SearchBar()
        {
            int v = Mathf.RoundToInt(S.search);
            int filled = Mathf.Clamp(v / 10, 0, 10);
            string col = v >= 75 ? "#FF3B4E" : v >= 45 ? "#FFC857" : "#8BC34A";
            return $"<color={col}>搜查 {new string('■', filled)}{new string('□', 10 - filled)} {v}%</color>";
        }
    }
}
