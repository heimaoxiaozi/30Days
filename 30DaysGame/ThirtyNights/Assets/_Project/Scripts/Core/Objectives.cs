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
            new Objective { night = 7, title = "把苏棠救出来", hint = "地点：KLCC·武吉免登 →「特别事务署大楼」。20:00 后可以从后门闯；拿到今晚情报的线索会有更好的办法。24:00 之前要把她救出来。",
                done = s => s.flags.Contains("救出苏棠"),
                doneText = "苏棠坐在你旁边，一直没说话。过了很久，她才把头靠在你肩上。",
                reward = (s, ch) => { s.AddIntimacy("苏棠", 20); ch.Add("苏棠亲密度 +20"); },
                failText = "24:00 到了。苏棠还在那栋灰色大楼里。",
                fail = (s, ch) => { s.sanity = Mathf.Max(0, s.sanity - 10); ch.Add("理智 -10"); } },

            // ---------------- 第二幕「围城」 ----------------
            new Objective { night = 8, title = "找一个新的落脚点", hint = "你的房间被特别事务署贴了封条。地点：秋杰路「廉价旅社」、八打灵再也「同学的空屋」或巴生港「黑诊所」，选「在这里落脚」。",
                done = s => s.flags.Contains("新落脚点"),
                doneText = "你把背包放下，第一次觉得这三十夜，可能真的要一夜一夜地过。",
                reward = (s, ch) => { s.sanity = Mathf.Min(100, s.sanity + 10); ch.Add("理智 +10"); },
                failText = "你没有找到地方。你在一个巴士站坐到天亮，每一个经过的人都像在看你。",
                fail = (s, ch) => { s.exposure = Mathf.Min(100, s.exposure + 10); ch.Add("暴露 +10"); } },
            new Objective { night = 9, title = "找到守夜会的林知微", hint = "地点：八打灵再也 →「SS2 夜市」（18:00–24:00），找那个戴口罩的糖葫芦老板。",
                done = s => s.flags.Contains("见到林知微"),
                doneText = "林知微给了你一个号码：「有不对劲的东西，打给我。不管几点。」",
                reward = (s, ch) => { s.sanity = Mathf.Min(100, s.sanity + 5); ch.Add("理智 +5"); },
                failText = "你没有去夜市。那个戴口罩的老板收摊以前，一直在看人群。" },
            new Objective { night = 10, title = "回香烛店，找阿嫲藏起来的东西", hint = "地点：茨厂街 →「阿嫲的香烛店」，选「推开神台，撬起底下的地砖」。",
                done = s => s.flags.Contains("降头契纸"),
                doneText = "半张契纸。阿嫲的名字，你的名字，还有一个小小的血手印。",
                reward = (s, ch) => { ch.Add("线索：降头契纸"); },
                failText = "那一夜你梦见香烛店的神台在流血。",
                fail = (s, ch) => { s.sanity = Mathf.Max(0, s.sanity - 10); ch.Add("理智 -10"); } },
            new Objective { night = 11, title = "去医院看苏棠的弟弟", hint = "地点：秋杰路 →「吉隆坡中央医院」，选「去儿科病房找苏棠」。",
                done = s => s.flags.Contains("见过苏棠弟弟"),
                doneText = "缴费单上的数字，你一直忘不掉。",
                reward = (s, ch) => { },
                failText = "苏棠给你发了一条消息：「你今天有来吗？」你没有回。",
                fail = (s, ch) => { s.AddIntimacy("苏棠", -10); ch.Add("苏棠亲密度 -10"); } },
            new Objective { night = 12, title = "今晚 24:00 前去巴生港救陈伯", hint = "老鬼抓了陈伯。地点：巴生港 →「货柜场」，24:00 以前。",
                done = s => s.flags.Contains("巴生港之夜"),
                doneText = "巴生港的风很咸。你知道，这只是老鬼的第一步。",
                reward = (s, ch) => { },
                failText = "你没有去。第二天，新闻说巴生港发现一具浮尸。是陈伯。",
                fail = (s, ch) => { s.flags.Add("陈伯死了"); s.sanity = Mathf.Max(0, s.sanity - 20); ch.Add("理智 -20"); } },
            new Objective { night = 13, title = "拿契纸去问降头小店的老板", hint = "地点：秋杰路 →「降头小店」，选「把那半张契纸拿给老板看」。（要先从香烛店拿到契纸）",
                done = s => s.flags.Contains("黄师傅"),
                doneText = "马六甲，三宝山，黄师傅。你阿嫲五十多年前，去过那里。",
                reward = (s, ch) => { },
                failText = "你没有去问。契纸在你口袋里，越来越重。" },
            new Objective { night = 14, title = "查清陈砚十二年前的旧案", hint = "地点：茨厂街 →「茶室」，20:00 以后等打烊，请 Uncle 讲他以前当警察的事。",
                done = s => s.flags.Contains("听过旧案"),
                doneText = "2014 年，林知远。原来你真的不是第一个。",
                reward = (s, ch) => { s.AddIntimacy("林知微", 5); ch.Add("林知微信任 +5"); },
                failText = "你没有去查。陈砚是谁，你还是不知道。" },
            new Objective { night = 15, title = "活过鬼门关前的最后一夜", hint = "七月廿九，鬼门关前夜。23:00 会有人来找你。哪里都可以，活到天亮。",
                done = s => s.night > 15,
                doneText = "天亮了。七月过去了。鬼门关了，可是通告还在。",
                reward = (s, ch) => { s.sanity = Mathf.Min(100, s.sanity + 5); ch.Add("理智 +5"); } },
            // ---------------- 第三幕「候选人」 ----------------
            new Objective { night = 16, title = "去见老鬼", hint = "地点：秋杰路 →「湿巴刹」，清晨 4:00–8:00。",
                done = s => s.flags.Contains("见过老鬼"),
                doneText = "老鬼要的，是你变成鬼之前的那一下。",
                reward = (s, ch) => { },
                failText = "你没有赴约。第二天，你的门缝下面多了一张名片，背面写着：「可惜。」",
                fail = (s, ch) => { s.flags.Add("拒绝老鬼"); s.search = Mathf.Min(100f, s.search + 20f); ch.Add("搜查 +20%"); } },
            new Objective { night = 17, title = "去码头见另一个候选人", hint = "地点：巴生港 →「渔船码头」，选「去码头尽头那艘旧渔船」。",
                done = s => s.flags.Contains("认识阿七"),
                doneText = "阿七。和你一样，被一个没有来源的系统选中。",
                reward = (s, ch) => { } },
            new Objective { night = 18, title = "去马六甲找黄师傅", hint = "地点：茨厂街 →「富都车站」（6:00–16:00），搭巴士或长途 Grab 去马六甲。来回要 7–8 小时。",
                done = s => s.flags.Contains("马六甲账簿"),
                doneText = "第三代的命，抵前两代的福。你终于知道自己欠的是什么。",
                reward = (s, ch) => { },
                failText = "你没有去马六甲。那本账簿，还在一个老太太手里。" },
            new Objective { night = 19, title = "弄清特别事务署要怎样处置你", hint = "陈砚约你。地点：Bangsar South →「24 小时 Mamak 档」，20:00–2:00。",
                done = s => s.flags.Contains("处决令"),
                doneText = "白纸黑字。月圆前，由陈砚执行。",
                reward = (s, ch) => { } },
            new Objective { night = 20, title = "找到规约屋", hint = "凌晨 2:00–4:00，带着白蜡烛去茨厂街 →「阿嫲的香烛店」后巷那扇门。（蜡烛在香烛店神台底下的抽屉里，或者问马六甲的老太太。今晚错过了，明天凌晨还可以去。）",
                done = s => s.flags.Contains("进过规约屋"),
                doneText = "一整面墙的抽屉，每一个都是一笔账。",
                reward = (s, ch) => { },
                failText = "规约屋的门今晚没有开给你。" },
            new Objective { night = 21, title = "去见苏棠", hint = "地点：茨厂街 →「苏棠家」。",
                done = s => s.flags.Contains("见过苏棠21"),
                doneText = "你不知道她有没有对你说实话。你只知道，你也有很多话没有对她说。",
                reward = (s, ch) => { } },
            new Objective { night = 22, title = "查八打灵再也的废弃实验楼", hint = "地点：八打灵再也 →「废弃实验楼」，选「上三楼看看」。",
                done = s => s.flags.Contains("守夜会的阵"),
                doneText = "知远，第三十夜。替换。",
                reward = (s, ch) => { } },
            new Objective { night = 23, title = "活过今晚", hint = "有人会在今晚出卖你。21:00 以后要小心。",
                done = s => s.night > 23,
                doneText = "天亮了。你还活着。可是有些东西，回不去了。",
                reward = (s, ch) => { } },
            // ---------------- 第四幕「月圆」 ----------------
            new Objective { night = 24, title = "找一个撑到月圆的据点", hint = "最后一周。去黑诊所、同学的空屋，或者打给还信得过的人。",
                done = s => s.flags.Contains("最后的据点"),
                doneText = "还有六夜。",
                reward = (s, ch) => { s.sanity = Mathf.Min(100, s.sanity + 10); ch.Add("理智 +10"); },
                failText = "你没有固定的地方了。你一直在走。",
                fail = (s, ch) => { s.stamina = Mathf.Max(0, s.stamina - 15); ch.Add("体力 -15"); } },
            new Objective { night = 25, title = "去码头，救回被老鬼抓走的人", hint = "地点：巴生港 →「渔船码头」，21:00–24:00。",
                done = s => s.flags.Contains("老鬼了结"),
                doneText = "老鬼不会再来了。",
                reward = (s, ch) => { s.sanity = Mathf.Min(100, s.sanity + 10); ch.Add("理智 +10"); },
                failText = "你没有去码头。天亮的时候，海上漂着一件外套。",
                fail = (s, ch) => { s.flags.Add("人质死了"); s.sanity = Mathf.Max(0, s.sanity - 25); ch.Add("理智 -25"); } },
            new Objective { night = 26, title = "去甲洞森林的废弃工寮", hint = "那张「1998 · 甲洞」的旧照片。地点：甲洞森林 →「废弃工寮」。",
                done = s => s.flags.Contains("见到父亲"),
                doneText = "他的影子，和你的一样，慢了半秒。",
                reward = (s, ch) => { },
                failText = "你没有去甲洞。那天晚上，你梦见一个白头发的男人坐在铁皮屋里，一直在等。" },
            new Objective { night = 27, title = "面对阿七", hint = "阿七的倒计时和你一样，只剩三夜。20:00 以后，他会来找你。",
                done = s => s.night > 27,
                doneText = "还有三夜。",
                reward = (s, ch) => { } },
            new Objective { night = 28, title = "活过封城的第一夜", hint = "全城封锁，MRT 停运，路上有路障。尽量少移动。",
                done = s => s.night > 28,
                doneText = "还有两夜。",
                reward = (s, ch) => { } },
            new Objective { night = 29, title = "为月圆做好准备", hint = "明晚 19:00 月亮升起。想清楚你要怎样过最后一刻：规约屋、码头的船、甲洞的父亲、身边的人，或者一个人撑下去。",
                done = s => s.night > 29,
                doneText = "中秋。最后一夜。",
                reward = (s, ch) => { } },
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
            { "I08", "茶室的 Uncle 有话要跟你说" },
            { "I09", "渔船码头有人在问「想不想出去」" },
            { "I10", "拿督公神龛的老庙祝认得你" },
            { "I11", "黑诊所的医生听到了一些风声" },
            { "I12", "有人发了一张照片给你" },
            { "I13", "商场外墙在播特别事务署的记者会" },
            { "I14", "林知微约你在 SS2 见面" },
            { "I15", "鬼门关前的最后一天，街上有人在烧纸钱" },
            { "I16", "热搜：特别事务署成立新的小组" },
            { "I17", "网上有人开投票：谁先死？" },
            { "I18", "阿七发来一条语音" },
            { "I19", "特别事务署十四楼的灯还亮着" },
            { "I20", "后巷有一扇门的门槛上放着白蜡烛" },
            { "I21", "中央医院门口，有人认得你" },
            { "I22", "大学生说守夜会在实验楼画了一个圈" },
            { "I23", "有人提醒你今晚的事" },
            { "I24", "外国的赏金猎人来了" },
            { "I25", "老鬼打来电话" },
            { "I26", "甲洞森林入口，有人说你很像一个人" },
            { "I27", "阿七在巴生港被围" },
            { "I28", "中秋前两天，城里在卖月饼" },
            { "I29", "热搜在整理你这三十夜去过的地方" },
        };
        string IntelTeaser(string id) => IntelTeasers.TryGetValue(id, out var t) ? t : "";
        EventDef IntelTonight() => GameData.Events.FirstOrDefault(e => e.Pool == "情报" && S.night >= e.NightMin && S.night <= e.NightMax);
        EventDef IntelNow()
        {
            var e = IntelTonight();
            return e != null && S.flags.Contains("知道情报:" + e.Id) && string.IsNullOrEmpty(S.place) && Rules.EventAvailable(e, S) ? e : null;
        }
        public string IntelLine()
        {
            var e = IntelTonight();
            if (e == null || S.seenEvents.Contains(e.Id)) return "";
            if (!S.flags.Contains("知道情报:" + e.Id)) return "<color=#8B93A3>手机：热搜有一条新的置顶帖。</color>";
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
