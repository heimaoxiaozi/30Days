using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ThirtyNights
{
    /// <summary>
    /// 天气，以及每个权柄平时用的效果和使用条件（弱点会真的生效）。
    /// </summary>
    public partial class GameManager
    {
        // ---------------- 天气 ----------------
        // 吉隆坡：下午常有雷阵雨，清晨有时起雾，其他时候闷热或晴。每 2–4 小时变一次。

        void TickWeather(float step)
        {
            S.rainAgo = S.Raining ? 0f : S.rainAgo + step;
            S.weatherLeft -= step;
            if (S.weatherLeft > 0) return;
            S.weatherLeft = 2f + rng.Next(3);
            int h = (int)S.hour; double r = rng.NextDouble();
            string w;
            if (h >= 14 && h < 20) w = r < 0.30 ? "雷雨" : r < 0.55 ? "阵雨" : r < 0.8 ? "闷热" : "晴";
            else if (h >= 4 && h < 8) w = r < 0.25 ? "雾" : r < 0.4 ? "阵雨" : r < 0.75 ? "闷热" : "晴";
            else if (h >= 8 && h < 14) w = r < 0.15 ? "阵雨" : r < 0.55 ? "晴" : "闷热";
            else w = r < 0.2 ? "阵雨" : r < 0.3 ? "雷雨" : "闷热";
            if (w != S.weather && (w == "雷雨" || w == "阵雨") && !S.Raining) Toast = w == "雷雨" ? "开始下雷雨了。" : "开始下雨了。";
            S.weather = w;
        }

        public string WeatherLine()
        {
            string w = S.weather switch
            {
                "雷雨" => "雷雨：街上的人少了，摄像头也拍不清。",
                "阵雨" => "阵雨：大家都低着头赶路。",
                "雾" => "雾：十米外就看不清人脸。",
                "晴" => S.hour >= 7 && S.hour < 19 ? "晴：太阳很大，影子很短。" : "晴：天上没有云，月亮很亮，照得街上的人影很清楚。",
                _ => "闷热：空气黏在皮肤上，街上的人都很烦躁。",
            };
            return w;
        }

        /// <summary>权柄留下的、还在生效的效果，给地点页显示。</summary>
        public string BuffLine()
        {
            var l = new List<string>();
            float now = S.AbsHour;
            if (now < S.scoutUntil) l.Add($"看穿（{S.scoutUntil - now:0.#} 小时）");
            if (now < S.shieldUntil) l.Add($"暴露不会上升（{S.shieldUntil - now:0.#} 小时）");
            if (now < S.noFatigueUntil) l.Add("不会因为没睡而扣体力理智");
            if (now < S.invincibleUntil) l.Add($"厉鬼形态（{S.invincibleUntil - now:0.#} 小时）");
            if (now < S.fakeBroadcastUntil) l.Add("广播报的是假位置");
            if (S.chaseBonus > 0) l.Add($"下次被找上门逃、藏 +{S.chaseBonus}%");
            if (S.broadcastShift > 0) l.Add("下次广播会报错区");
            if (S.skipBroadcasts > 0) l.Add("下次广播不会出现");
            if (S.safeSleep) l.Add("下一次睡觉不会被找到");
            if (S.cheatDeath > 0) l.Add("多一条命");
            return l.Count == 0 ? "" : "<color=#B36BFF>生效中：" + string.Join("、", l) + "</color>";
        }

        // ---------------- 使用条件（弱点） ----------------

        static readonly HashSet<string> OldShophouse = new HashSet<string> { "茨厂街", "秋杰路" };
        static readonly HashSet<string> OutOfTown = new HashSet<string> { "巴生港", "甲洞森林" };

        /// <summary>现在不能用的原因；能用就回传 null。</summary>
        public string AbilityBlock(AbilityDef a)
        {
            int h = (int)S.hour; string pl = S.place ?? ""; string d = S.district;
            bool night = h >= 22 || h < 6;
            switch (a.Name)
            {
                case "Mamak 夜聊": if (!night) return "只在深夜（22:00–6:00）有效"; if (!(pl.Contains("Mamak") || pl == "茶室")) return "要坐在 Mamak 档或茶室"; break;
                case "茶室眼": if (pl != "茶室") return "要在茶室（kopitiam）坐着"; break;
                case "老收音机": if (!(pl == "茶室" || pl == "自己的房间" || pl == "阿嫲的香烛店")) return "要先找到老式收音机（茶室、自己的房间或阿嫲的店里有）"; break;
                case "巴刹耳": if (!(pl == "湿巴刹" || pl == "SS2 夜市")) return "只在人多的市场有效（湿巴刹、夜市）"; break;
                case "腥味掩盖": if (pl != "湿巴刹") return "要在湿巴刹"; break;
                case "算命佬一言": if (d != "茨厂街") return "算命先生在茨厂街"; break;
                case "香炉问路": case "拿督公庇护": if (pl != "拿督公神龛") return "要在拿督公神龛"; break;
                case "店屋影": case "五脚基藏身": if (!OldShophouse.Contains(d)) return "只在老店屋街区有效（茨厂街、秋杰路）"; if (a.Name == "五脚基藏身" && h >= 8 && h < 20) return "白天人多时无效"; break;
                case "高楼倒影": if (d != "KLCC·武吉免登") return "只在 KLCC、Bukit Bintang 一带有效"; break;
                case "甘榜夜路": case "甘榜迷途": if (!OutOfTown.Contains(d)) return "只在城外有效（巴生港、甲洞森林）"; break;
                case "港口雾笛": case "走私水路": if (d != "巴生港") return "只在巴生港有效"; break;
                case "雨林气": if (!(d == "甲洞森林" || d == "八打灵再也")) return "要在有树的地方（甲洞森林、八打灵再也）"; break;
                case "锡矿湖": case "锡矿亡魂": if (!(d == "八打灵再也" || d == "甲洞森林")) return "附近要有旧锡矿湖"; break;
                case "雨夜行": if (!S.Raining) return $"不下雨就没用（现在：{S.weather}）"; break;
                case "雨夜狂奔": if (S.weather != "雷雨") return $"要下暴雨才能用（现在：{S.weather}）"; break;
                case "积水倒影": if (!S.Wet) return $"附近要有积水（下过雨才有，现在：{S.weather}）"; break;
                case "冥途": if (h >= 6) return "只能在 0:00–6:00 用"; break;
                case "影遁": if (h >= 11 && h < 14 && S.weather == "晴") return "正午太阳太大，没有影子"; break;
                case "夜市人潮": if (!(h >= 18 || h < 2)) return "夜市只在晚上开（18:00–2:00）"; break;
                case "夜眼": if (!night) return "只在黑暗中有用（22:00–6:00）"; break;
                case "鸡啼": if (!(h >= 4 && h < 7)) return "只能在黎明前（4:00–7:00）用"; break;
                case "黑市接单": if (d != "秋杰路") return "要在 Chow Kit（秋杰路）接单"; break;
                case "老街坊": if (d != "茨厂街") return "老街坊在茨厂街"; break;
                case "符水": if (S.ghost >= 60) return "鬼化 60% 以上喝不下去"; break;
                case "中元人潮": if (S.night > 14) return "只在农历七月有效"; break;
                case "三宝山问祖": return "只能在马六甲用（第二幕开放远行）";
                case "鬼单网约车": case "鬼门": break;
            }
            return null;
        }

        // ---------------- 平时使用的效果 ----------------

        /// <summary>按权柄类型和名字，产生平时使用的效果。回传多出来的说明文字，并把数值变化加进 ch。</summary>
        string ApplyAbility(AbilityDef a, List<string> ch, out bool openMove)
        {
            openMove = false;
            float now = S.AbsHour;
            string extra = "";
            switch (a.Name)
            {
                // ----- 叙事 -----
                case "止血": S.wounds = Mathf.Max(0, S.wounds - 1); ch.Add("伤势 -1"); return "";
                case "不眠": S.noFatigueUntil = Mathf.Max(S.noFatigueUntil, (S.night) * 24f + 6f); ch.Add("今晚到 6:00 不会因为没睡扣体力理智"); return "第二天早上，你会付出代价。";
                case "不食": S.stamina = Mathf.Min(100, S.stamina + 30); ch.Add("体力 +30"); return "";
                case "符水": S.sanity = Mathf.Min(100, S.sanity + 10); ch.Add("理智 +10"); return "";
                case "鸡啼": S.sanity = Mathf.Min(100, S.sanity + 5); S.AddHeat(S.district, -10); ch.Add("理智 +5"); ch.Add("热度 -10"); return "附近的鸡全部叫了起来。缠着这一带的东西，退走了。";
                case "冥钱": S.ringgit += 500; S.AddHeat(S.district, 10); ch.Add("令吉 +500"); ch.Add("热度 +10"); return "天亮以后，那些钱会变回冥纸。收钱的人会记得你的脸。";
                case "黑市接单": S.ringgit += 3000; S.sin += 10; ch.Add("令吉 +3000"); return "你接了一单。你不想知道那个降头会落在谁身上。";
                case "祖母账本": S.AddHeat(S.district, -20); S.chaseBonus += 20; ch.Add("热度 -20"); ch.Add("下次被找上门逃、藏 +20%"); return "账本上有一个名字，住在附近。他看了一眼账本，什么都没问，就让你进门。";
                case "老街坊": S.safeSleep = true; ch.Add("今晚睡觉不会被找到"); return "Aunty 把后房的门打开：「睡吧，我帮你看着。」";
                case "假广播": S.broadcastShift = Mathf.Max(S.broadcastShift, 1); ch.Add("下次广播会报错区"); return "";
                case "改写通告": S.fakeBroadcastUntil = now + 24f; ch.Add("24 小时内广播都报假位置"); return "通告上的字扭了一下。之后三天，它会更用力地找你。";
                case "月蚀": S.skipBroadcasts = Mathf.Max(S.skipBroadcasts, 3); ch.Add("接下来 3 次广播不会出现"); return "整个城市看不见月亮。通告第一次，什么都没说。";
                case "抹痕": S.exposure = Mathf.Max(0, S.exposure - 20); S.sin += 5; ch.Add("暴露 -20"); return "";
                case "换命": case "替死": case "回魂": S.cheatDeath++; if (a.Name == "替死") S.sin += 30; if (a.Name == "换命") S.sin += 20; ch.Add("多一条命：下次倒下不熄魂灯"); return "";
                case "降临": S.invincibleUntil = now + 4f; S.ghost = Mathf.Min(100, S.ghost + 20); ch.Add("4 小时内对峙不会受伤"); ch.Add("鬼化 +20%"); return "你的影子比你先站了起来。";
                case "祖母之名": S.invincibleUntil = now + 2f; S.AddHeat(S.district, -15); ch.Add("2 小时内对峙不会受伤"); ch.Add("热度 -15"); return "";
                case "血契反转": S.ghost = Mathf.Max(0, S.ghost - 10); ch.Add("鬼化 -10%"); return "远处有人惨叫了一声。降头师会知道是你。";

                // ----- 特别的位移 -----
                case "鬼单网约车": case "鬼门": case "冥途": case "雨夜狂奔": case "飞头之夜":
                    openMove = true; return "";
                case "亡者指路": S.AddHeat(S.district, -15); Advance(1f); ch.Add("热度 -15"); ch.Add("多花 1 小时"); return "";

                // ----- 特别的隐匿 -----
                case "雨夜行": S.shieldUntil = Mathf.Max(S.shieldUntil, now + 2f); ch.Add("2 小时内暴露不会上升"); return "";
                case "替身纸人": S.broadcastShift = Mathf.Max(S.broadcastShift, 1); ch.Add("下次广播偏到隔壁区"); return "";
                case "拿督公庇护": S.safeSleep = true; ch.Add("今晚睡在这里不会被找到"); return "";
                case "浓雾": S.weather = "雾"; S.weatherLeft = 4f; S.shieldUntil = Mathf.Max(S.shieldUntil, now + 4f); ch.Add("整区起雾 4 小时，暴露不会上升"); return "";
            }

            switch (a.Type)
            {
                case "侦察":
                    S.scoutUntil = Mathf.Max(S.scoutUntil, now + 3f);
                    S.chaseBonus = Mathf.Max(S.chaseBonus, 20);
                    ch.Add("3 小时内不会被突然吓到"); ch.Add("下次被找上门逃、藏 +20%");
                    extra = ScoutReport(a);
                    break;
                case "隐匿":
                    S.exposure = Mathf.Max(0, S.exposure - 10); S.shieldUntil = Mathf.Max(S.shieldUntil, now + 2f); AddSearch(-20f);
                    ch.Add("暴露 -10"); ch.Add("2 小时内暴露不会上升"); ch.Add("搜查 -20%");
                    break;
                case "位移":
                    S.AddHeat(S.district, -15); S.chaseBonus = Mathf.Max(S.chaseBonus, 15); AddSearch(-20f);
                    ch.Add("热度 -15"); ch.Add("下次被找上门逃、藏 +15%"); ch.Add("搜查 -20%");
                    break;
                case "干扰控制":
                    S.AddHeat(S.district, -8); S.chaseBonus = Mathf.Max(S.chaseBonus, 20); AddSearch(-20f);
                    ch.Add("热度 -8"); ch.Add("下次被找上门逃、藏 +20%"); ch.Add("搜查 -20%");
                    break;
                default: // 其他叙事
                    S.AddHeat(S.district, -10); S.sanity = Mathf.Min(100, S.sanity + 3);
                    ch.Add("热度 -10"); ch.Add("理智 +3");
                    break;
            }
            return extra;
        }

        /// <summary>侦察类：看得到每一区真正的热度、最安全的区，加一句专属的情报。</summary>
        string ScoutReport(AbilityDef a)
        {
            var heats = GameData.Districts.Select(d => (d, h: S.GetHeat(d))).OrderBy(x => x.h).ToList();
            var safest = heats.First(x => x.d != S.district);
            string list = string.Join("　", heats.Select(x => $"{x.d} {x.h}"));
            int people = 2 + rng.Next(8) + S.GetHeat(S.district) / 10;
            string hunter = GameData.Districts.Where(d => d != S.district).OrderByDescending(d => S.GetHeat(d) + rng.Next(20)).First();
            string tip = a.Name switch
            {
                "Mamak 夜聊" => $"隔壁桌的夜班 Grab 司机在讲：「今晚有一班人在{hunter}找他，车都叫不到。」",
                "嗅生" => $"附近有 {people} 个活人。其中 {Mathf.Max(1, people / 4)} 个，一直没有动。",
                "阴视" => $"附近 {people} 个人里，有 {Mathf.Max(1, people / 3)} 个身上是深灰色的。浓黑的，现在还没有。",
                "预感" => $"下一次有人来，会从{(rng.Next(2) == 0 ? "后巷" : "大街")}那边过来。",
                "巴刹耳" => $"卖菜的 Aunty 在说：「听讲他昨晚在{S.lastBroadcast}，今天应该跑了咯。」",
                "茶室眼" => "你看见今天早上，有两个穿便衣的人在这条街问过三间店。",
                "算命佬一言" => "算命先生只说了一句：「你阿嫲欠的，不是钱。」",
                "老收音机" => $"收音机里传来对讲：「……{hunter}这边没有，转去下一区……」",
                _ => $"你感觉到{hunter}那边，聚着很多人。",
            };
            return $"{tip}\n\n<color=#B36BFF>各区热度：{list}\n现在最安全的是：{safest.d}</color>";
        }

        /// <summary>移动类权柄：选一个区，一下子就到。</summary>
        Page AbilityMovePage(AbilityDef a)
        {
            var p = new Page { Title = $"【{a.Name}】", Blocking = true, Body = a.Effect + "\n\n要去哪里？" };
            foreach (var d in GameData.Districts.Where(x => x != S.district))
            {
                string dd = d;
                p.Choices.Add(new Choice(d, () =>
                {
                    Advance(a.Name == "雨夜狂奔" ? 1f : 0.25f);
                    S.district = dd; S.place = ""; S.hideStreak = 0;
                    var ch = new List<string> { $"到了 {dd}" };
                    if (a.Name == "雨夜狂奔") { S.stamina = 0; ch.Add("体力归零"); }
                    if (a.Name == "鬼单网约车") { S.sanity = Mathf.Max(0, S.sanity - 5); ch.Add("理智 -5"); }
                    S.Log($"用【{a.Name}】到了 {dd}");
                    Done(a.Name, a.Name == "鬼单网约车" ? "司机一路一句话也没说。下车的时候，你回头看，车里没有人。" : $"你到了{dd}。", ch);
                }, "热度 " + S.GetHeat(d)));
            }
            p.Choices.Add(new Choice("算了", Hub));
            return p;
        }
    }
}
