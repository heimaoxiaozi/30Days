using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace ThirtyNights
{
    public class Choice
    {
        public string Label; public string Sub; public Action Act; public bool Enabled = true;
        public string Style; // "ability"：对峙里的权柄按钮
        public AbilityDef Card; // 有值时画成权柄卡，不是普通剧情按钮
        public Choice(string label, Action act, string sub = null) { Label = label; Act = act; Sub = sub; }
    }

    public class Page
    {
        public string Title; public string Body; public List<Choice> Choices = new List<Choice>();
        public bool Blocking; // 必须先处理（剧情、事件、广播、抽权柄）
        public RollInfo Roll;  // 有判定：先播「命运条」动画再显示结果
        public CastInfo Cast;  // 发动了权柄：先播发动演出
        public string Status;  // 地点页的状态栏（目标、搜查、热度、天气），画成独立的框
        public string Image;   // 页面顶部的图（Resources/Images 里的文件名）
        public bool Portrait;  // true = 人物立绘，显示得高一点
        public FightView Fight; // 对峙中：画成专用的战斗面板
    }

    /// <summary>对峙面板要显示的东西。</summary>
    public class FightView
    {
        public string foe, intentText, intentKind; public int will, maxWill, prevWill, round, wounds, prevWounds, stamina, sanity;
        public bool fake, scouted, nullified, sealedNow, phase2, counter;
    }

    /// <summary>一次判定的结果，给画面播动画用。</summary>
    public class RollInfo { public int chance; public bool ok; public string what; public bool fast; }

    /// <summary>发动权柄的演出用。</summary>
    public class CastInfo { public string name, type, rarity, effect; public bool fast, lowSanity; }

    public enum Tab { Story, Map, Phone, Ability, Bag }

    /// <summary>游戏流程：时间、广播、抽权柄、固定剧情、随机事件、死亡。</summary>
    public partial class GameManager
    {
        public GameState S;
        public Page Current;
        public Tab CurrentTab = Tab.Story;
        public event Action Changed;
        readonly System.Random rng = new System.Random();
        readonly Queue<Func<Page>> pending = new Queue<Func<Page>>();

        public void Boot()
        {
            GameData.Load();
            var saved = GameState.LoadOrNull();
            var p = new Page { Title = "三十夜", Blocking = true,
                Body = "终夜通告 · 吉隆坡\n\n第一章：第 1 到第 30 夜，月圆为止。（第 8 夜之后的剧情会陆续加入）\n\n每个选择都会花掉游戏里的时间。一天 24 小时，6:00、12:00、18:00 会广播你在哪个区；不睡觉太久会掉体力和理智。\n\n每次选择后自动存档，不能回档。" };
            if (saved != null && !saved.ended)
                p.Choices.Add(new Choice("继续", () => { S = saved; Hub(); }, $"第 {saved.night} 夜 {saved.Clock} · {saved.district}{(string.IsNullOrEmpty(saved.place) ? "" : " · " + saved.place)}"));
            p.Choices.Add(new Choice("新的一局", NewGame));
            Show(p);
        }

        void NewGame()
        {
            GameState.DeleteSave();
            S = new GameState();
            foreach (var d in GameData.Districts) S.AddHeat(d, 0);
            S.AddHeat("茨厂街", 20); // 陈伯和邻居都知道你住哪
            S.Log("通告出现。");
            Show(ScenePage(GameData.Scenes.FirstOrDefault(x => x.id == "pro1")));
        }

        // ---------------- 页面 ----------------

        RollInfo nextRoll; // 下一个显示的页面要先播判定动画
        CastInfo nextCast; // 下一个显示的页面要先播权柄发动演出
        void Show(Page p)
        {
            if (nextRoll != null && p != null) { p.Roll = nextRoll; nextRoll = null; }
            if (nextCast != null && p != null) { p.Cast = nextCast; nextCast = null; }
            Current = p; CurrentTab = Tab.Story; Changed?.Invoke();
        }

        public void SelectTab(Tab t)
        {
            if (S == null) return;
            if (Current != null && Current.Blocking && t != Tab.Story) { Toast = "先处理眼前的事。"; Changed?.Invoke(); return; }
            CurrentTab = t;
            if (t == Tab.Story && (Current == null || !Current.Blocking)) Current = HubPage();
            Changed?.Invoke();
        }

        public string Toast;

        // 结果里的数值变化：对你不利的红色，有利的绿色，其他（时间、地点）灰色
        static readonly System.Text.RegularExpressions.Regex ChangeRx = new System.Text.RegularExpressions.Regex(@"^(苏棠亲密度|支持者信任|亲密度|理智|体力|鬼化|暴露|罪孽|伤势|令吉|热度|搜查|信任|所有区热度)\s*([+\-－])");
        static readonly HashSet<string> BadWhenUp = new HashSet<string> { "鬼化", "暴露", "罪孽", "伤势", "热度", "搜查", "所有区热度" };

        public static string ChangesLine(List<string> changes)
        {
            var parts = new List<string>();
            foreach (var c in changes)
            {
                var m = ChangeRx.Match(c);
                string col = "#9AA5B1";
                if (m.Success)
                {
                    bool up = m.Groups[2].Value == "+";
                    bool bad = BadWhenUp.Contains(m.Groups[1].Value) ? up : !up;
                    col = bad ? "#FF5A6A" : "#5EE3A1";
                }
                else if (c.StartsWith("线索：")) { parts.Add($"<color=#C39BFF><b>{c}</b></color>"); continue; }
                else if (c.StartsWith("获得 ")) { parts.Add($"<color=#FFC857><b>{c}</b></color>"); continue; }
                else if (c.Contains("不会上升") || c.Contains("+20%") || c.Contains("+15%") || c.Contains("多一条命") || c.Contains("不会被找到")) col = "#5EE3A1";
                parts.Add($"<color={col}><b>{c}</b></color>");
            }
            return string.Join("　", parts);
        }

        // ---------------- 图片 ----------------
        // 每个地点一张、每个人物一张，不拿同一张图到处用；还没有图的地方就不放图。

        static readonly Dictionary<string, string> PlaceImages = new Dictionary<string, string>
        {
            { "拿督公神龛", "loc_datuk_shrine" }, { "茶室", "loc_kopitiam" }, { "商场", "loc_mall" }, { "特别事务署大楼", "loc_sid_building" },
            { "夜店", "loc_nightclub" }, { "湿巴刹", "loc_wet_market" }, { "廉价旅社", "loc_cheap_hostel" }, { "降头小店", "loc_bomoh_shop" },
            { "黑诊所", "loc_black_clinic" }, { "货柜场", "loc_container_yard" }, { "渔船码头", "loc_fishing_pier" }, { "SS2 夜市", "loc_ss2_night_market" },
            { "大学宿舍", "loc_university_hostel" }, { "废弃实验楼", "loc_abandoned_lab" }, { "旧锡矿湖", "loc_tin_mine_lake" }, { "废弃工寮", "loc_abandoned_hut" },
            { "同学的空屋", "loc_friend_flat" }, { "吉隆坡中央医院", "loc_hospital" }, { "富都车站", "loc_pudu_sentral" }, { "三宝山", "scene_melaka_grave" },
        };
        static readonly Dictionary<string, string> EventImages = new Dictionary<string, string>
        {
            { "S10", "scene_ghost_jar" }, { "S12", "scene_port_hostage" }, { "S13", "char_bomoh_owner" }, { "S16", "char_laogui" },
            { "S17", "char_aqi" }, { "S18", "char_nyonya_keeper" }, { "S20", "scene_ledger_house" }, { "S20B", "char_ghost_boy" },
            { "S26", "char_father" }, { "I14", "char_lin_zhiwei" }, { "B23", "scene_lantern" },
        };
        static readonly HashSet<string> PortraitImages = new HashSet<string> { "char_bomoh_owner", "char_laogui", "char_aqi", "char_nyonya_keeper", "char_ghost_boy", "char_father", "char_lin_zhiwei" };

        (string, bool) HubImage()
        {
            if (!string.IsNullOrEmpty(S.place) && PlaceImages.TryGetValue(S.place, out var pimg)) return (pimg, false);
            switch (S.place)
            {
                case "公司": return ("loc_office", false);
                case "阿嫲的香烛店": return ("loc_grandma_shop", false);
                case "自己的房间": return ("loc_my_room", false);
                case "24 小时 Mamak 档": return ("loc_mamak", false);
                case "苏棠家": return PlaceCond("苏棠在家") ? ("char_sutang", true) : ("loc_sutang_home", false);
                case "": case null:
                    return S.district switch
                    {
                        "茨厂街" => ("loc_chinatown", false),
                        "秋杰路" => ("loc_chowkit", false),
                        "KLCC·武吉免登" => ("loc_klcc", false),
                        "Bangsar South" => ("loc_bangsar_south", false),
                        "八打灵再也" => ("loc_pj", false),
                        "巴生港" => ("loc_port_klang", false),
                        "甲洞森林" => ("loc_kepong_forest", false),
                        _ => (null, false),
                    };
            }
            return (null, false);
        }

        static (string, bool) SceneImage(string id) => id switch
        {
            "pro1" => ("loc_office", false),
            "n1_home" => ("char_uncle_chen", true),
            "n1_knock" => (null, false),
            "n7_takeover" => ("char_chenyan", true),
            "n17_second" => ("scene_second_notice", false),
            "n28_lock" => ("scene_lockdown", false),
            _ => (null, false),
        };

        /// <summary>估值越高，广播带来的热度越多：每 RM 500 万 +100%。</summary>
        public float PoolHeatMultiplier => 1f + (float)(S.pool / 5000000.0);

        /// <summary>活过一夜：系统把估值的 0.2% 转进你的户口。是脏钱，每次花都会留下转账记录。</summary>
        void QueueSurvivalPayout()
        {
            int pay = Mathf.RoundToInt((float)(S.pool * 0.002)); // 估值的 0.2%：第 2 夜约 RM 1,500，后期几千
            int survived = S.night - 1;
            S.payouts++;
            pending.Enqueue(() =>
            {
                S.ringgit += pay;
                S.Log($"存活奖励 RM {pay:N0}");
                string crowd = S.night <= 3 ? "热搜里的人在笑：「假的啦，P 图的转账记录。」可是有人私讯你：「兄弟，真的有进账吗？截图来看看。」"
                             : S.night <= 6 ? "留言区炸了：「他活一晚就领几千？」「杀了他，那几百万就是我的。」"
                             : "已经没有人在笑了。每天早上这条通告出来，就有更多人出门找你。";
                var p = new Page { Title = $"第 {S.night} 夜 · 存活奖励", Blocking = true,
                    Body = $"零点。手机震了一下。银行 App 自己打开了。\n【终夜通告】候选人马影彬，存活第 {survived} 夜。存活奖励 RM {pay:N0} 已发放。继承物估值：{S.PoolText}。\n转账人那一栏，是空白的。\n\n{crowd}\n\n<color=#5EE3A1>令吉 +{pay:N0}</color>\n<color=#9AA5B1>这是脏钱：每次花 RM 50 以上都会留下转账记录（暴露 +3）。花 RM 1,000 以上，大额转账会被全城盯上（暴露 +5，所有区热度 +3）。</color>" };
                p.Choices.Add(new Choice("继续", Next));
                return p;
            });
        }

        string SleepDebtLine()
        {
            float h = S.awakeHours;
            string now = h > 24 ? "每 30 分钟体力、理智各 -3，所有判定 -10%。" : h > 16 ? "每 30 分钟体力、理智各 -2。" : h > 12 ? "每 30 分钟体力、理智各 -1。" : "";
            int next = (Mathf.FloorToInt(h / 8f) + 1) * 8;
            return now + $"再过 {next - h:0.#} 小时，理智 -{5 * (next / 8)}" + (next <= 24 ? "，之后扣得更快。" : "。") + "要睡满 6 小时才会清零。";
        }

        void Done(string title, string body, List<string> changes = null)
        {
            S.Save();
            body = System.Text.RegularExpressions.Regex.Replace(body ?? "", @"获得【([^】]+)】线索", "<color=#C39BFF><b>获得线索【$1】</b></color>");
            var p = new Page { Title = title, Blocking = true, Body = body };
            if (changes != null && changes.Count > 0) p.Body += "\n\n" + ChangesLine(changes);
            p.Choices.Add(new Choice("继续", Next));
            Show(p);
        }

        /// <summary>处理完一件事之后：按顺序检查有没有必须先发生的事。</summary>
        void Next()
        {
            if (S.ended) return;
            if (S.wounds >= 4) { LoseLamp("伤得太重，你倒在地上。"); return; }
            if (S.sanity <= 0) { SanityBreak("理智归零。你在街上大笑，然后什么都不记得了。"); return; }
            CheckObjectives();
            if (S.night >= 8 && pending.Count == 0 && !S.flags.Contains("第七夜过去")) { Show(AfterNight7Page()); return; }
            if (S.ghost >= 100f && pending.Count == 0) { Show(EndingPage("厉鬼降世")); return; }
            if (S.night == 23 && S.hour >= 21f && pending.Count == 0 && !S.flags.Contains("背叛之夜")) { Show(BetrayalPage()); return; }
            if (MoonUp && pending.Count == 0) { ChapterEnd(); return; }
            if (pending.Count > 0) { Show(pending.Dequeue()()); return; }

            if (NeedDraw()) { Show(DrawPage()); return; }

            var due = GameData.Scenes.FirstOrDefault(sc => !S.doneScenes.Contains(sc.id) &&
                        (S.night > sc.night || (S.night == sc.night && S.hour >= sc.hour)));
            if (due != null)
            {
                // 有时效的小事件：错过太久（例如睡过头）就不再发生
                float late = (S.night - due.night) * 24f + S.hour - due.hour;
                if (due.window > 0 && late > due.window) { S.doneScenes.Add(due.id); Next(); return; }
                // 条件不满足（例如没有赴约）就跳过这一场
                if (!string.IsNullOrEmpty(due.requires) && !S.flags.Contains(due.requires)) { S.doneScenes.Add(due.id); Next(); return; }
                // 固定发生的事件
                if (!string.IsNullOrEmpty(due.eventId))
                {
                    S.doneScenes.Add(due.id);
                    var ev = GameData.Event(due.eventId);
                    if (ev != null && !S.seenEvents.Contains(ev.Id)) { Show(EventPage(ev)); return; }
                    Next(); return;
                }
                Show(ScenePage(due)); return;
            }

            // 打扰：不管在街上还是屋里，热度越高越容易被打扰（每 2 小时最多一次）
            if (S.AbsHour >= S.scoutUntil && CooldownLeft("interrupt", 120) == 0 && rng.NextDouble() < 0.08 + S.GetHeat(S.district) / 300.0)
            {
                MarkUsed("interrupt");
                Show(InterruptPage()); return;
            }

            Hub();
        }

        void Hub() { S.Save(); Show(HubPage()); }

        // ---------------- 时间 ----------------

        public const float Tick = 0.25f; // 最小时间单位：15 分钟

        void Advance(float hours, bool sleeping = false)
        {
            // 对齐到 15 分钟
            float left = Mathf.Round(hours / Tick) * Tick;
            while (left > 0.001f)
            {
                float step = Tick;
                float before = S.hour;
                S.hour += step; left -= step;
                if (!sleeping)
                {
                    float awakeBefore = S.awakeHours;
                    S.awakeHours += step;
                    // 不睡觉：超过 12 小时每 30 分钟体力、理智各 -1；超过 16 小时各 -2；超过 24 小时各 -3（而且所有判定 -10%）
                    bool noFatigue = S.AbsHour < S.noFatigueUntil;
                    float tier = noFatigue ? 0f : S.awakeHours > 24 ? 3f : S.awakeHours > 16 ? 2f : S.awakeHours > 12 ? 1f : 0f;
                    if (tier > 0)
                    {
                        S.stamina = Mathf.Max(0, S.stamina - Drain(ref S.staminaAcc, step * 2f * tier));
                        S.sanity = Mathf.Max(0, S.sanity - Drain(ref S.sanityAcc, step * 2f * tier));
                    }
                    // 每醒着满 8 小时扣一次理智，越久不睡扣越多：8 小时 -5、16 小时 -10、24 小时 -15……
                    int k = Mathf.FloorToInt(S.awakeHours / 8f);
                    if (!noFatigue && k > Mathf.FloorToInt(awakeBefore / 8f))
                    {
                        int loss = 5 * k;
                        S.sanity = Mathf.Max(0, S.sanity - loss);
                        Toast = $"你已经 {k * 8} 小时没睡了。理智 -{loss}";
                        S.Log(Toast);
                    }
                }
                // 继承物估值：每小时约 +RM 1 万，鬼化越高涨越快
                S.pool += 10000.0 * step * (1.0 + S.ghost / 50.0);
                TickWeather(step);
                TickSearch(step);
                TickAdmit(step);
                foreach (int b in BroadcastHours())
                    if (before < b && S.hour >= b) QueueBroadcast(b);
                if (S.hour >= 24f)
                {
                    S.hour -= 24f; S.night++;
                    // 新的热搜盖过了你：暴露淡一点（今天又被拍到很多次就淡得少）
                    int fade = S.exposureGainToday >= 10 ? 3 : 8;
                    if (S.exposure > 0) { S.exposure = Mathf.Max(0, S.exposure - fade); S.Log($"新的一天，网上的注意力转走了一点。暴露 -{fade}"); }
                    S.exposureGainToday = 0;
                    QueueSurvivalPayout();
                    if (S.night >= 4) S.flags.Remove("公司门禁"); // HR 第 3 夜后停卡
                    S.Log($"第 {S.night} 夜开始。");
                }
                // 热度：你离开的区每小时降 3；你待着的区只在静默期（0:00–6:00）每小时降 1
                int cool = Drain(ref S.heatAcc, step);
                if (cool > 0) foreach (var h in S.heat)
                {
                    int c = h.key == S.district ? (S.hour < 6 ? cool : 0) : cool * 3;
                    h.value = Mathf.Max(S.HeatFloor, h.value - c);
                }
            }
        }

        /// <summary>把小数累积起来，满 1 才扣，避免 15 分钟一格时被四舍五入放大。</summary>
        static int Drain(ref float acc, float amount)
        {
            acc += amount;
            int whole = Mathf.FloorToInt(acc);
            acc -= whole;
            return whole;
        }

        void QueueBroadcast(int hourMark)
        {
            if (S.night == 7 && hourMark == 6) return; // 第 7 夜 6:00 由接管剧情代替
            if (S.skipBroadcasts > 0) { S.skipBroadcasts--; S.Log("这次广播没有出现。"); return; }
            string d = S.district; int night = S.night;
            if (S.broadcastShift > 0 || S.AbsHour < S.fakeBroadcastUntil)
            {
                if (S.broadcastShift > 0) S.broadcastShift--;
                var others = GameData.Districts.Where(x => x != S.district && !GameData.IsFar(x)).ToList();
                d = others[rng.Next(others.Count)];
            }
            pending.Enqueue(() =>
            {
                S.broadcastStreak = S.lastBroadcast == d ? S.broadcastStreak + 1 : 0;
                S.lastBroadcast = d;
                // 一直待在同一区：每多一次连续广播，多 +5（大家开始确定你就在这里）
                int add = 10 + S.exposure / 4 + S.broadcastStreak * 5;
                add = Mathf.RoundToInt(add * PoolHeatMultiplier); // 估值越高，热度涨得越快
                if (d == "云顶高原") add /= 2;                   // 山上起雾，广播不准
                else if (GameData.IsOutstation(d)) add = add * 3 / 4; // 外州：只报到州，大家找不准
                S.AddHeat(d, add);
                if (d == S.district) AddSearch(15f + S.GetHeat(d) / 4f);
                bool first = !S.flags.Contains("第一次广播");
                if (first) S.flags.Add("第一次广播");
                S.SetUse("trend", -1); S.SetUse("look", -1);
                S.Log($"{hourMark}:00 广播：{d}");
                if (S.admitPending) return AdmitPage(hourMark, d, add);
                bool fog = d == "云顶高原";
                string where = GameData.IsOutstation(d) ? GameData.StateOf(d) + (fog ? "（信号不稳）" : "") : d;
                var p = new Page { Title = $"{hourMark}:00 广播", Blocking = true,
                    Body = $"所有手机同时震动。\n\n【终夜通告】候选人马影彬目前位于：{where}。\n\n<color=#FF5A6A><b>{d} 热度 +{add}</b></color><color=#9AA5B1>（现在 {S.GetHeat(d)}）</color>" +
                        (S.broadcastStreak > 0 ? $"\n<color=#FFC857>你已经连续 {S.broadcastStreak + 1} 次被广播在 {d}。越来越多人确定你就在这一区。</color>" : "") };
                if (first) p.Body += "\n\n<color=#E8C07D>每天 6:00、12:00、18:00 会公开你所在的区。0:00 到 6:00 通告会暗下来，像在休息，没有人知道为什么。\n摄像头和人脸识别认不出你的脸，追你的人只能靠眼睛和手机。</color>";
                var a115 = GameData.Event("A115");
                if (first && a115 != null && !S.seenEvents.Contains("A115"))
                    p.Choices.Add(new Choice("继续", () => Show(EventPage(a115))));
                // 被找上门统一由「搜查进度」决定：广播在你这一区，搜查会大涨
                else p.Choices.Add(new Choice("继续", Next));
                return p;
            });
        }

        // ---------------- 自由行动 ----------------

        Page HubPage()
        {
            int heat = S.GetHeat(S.district);
            string hc = heat >= 67 ? "#FF3B4E" : heat >= 34 ? "#FFC857" : "#8BC34A";
            // 状态框只放「现在要知道的事」：夜数、时间、搜查已经在顶栏，不重复
            var o = CurrentObjective; bool objDone = o != null && S.flags.Contains("目标完成:" + o.night);
            string sleep = S.awakeHours >= 6
                ? $"<color=#E57373>{S.awakeHours:0.#} 小时没睡" + (S.awakeHours > 24 ? " · 每 30 分钟体力、理智 -3，判定 -10%" : S.awakeHours > 16 ? " · 每 30 分钟体力、理智 -2" : S.awakeHours > 12 ? " · 每 30 分钟体力、理智 -1" : "") + "</color>\n" : "";
            string silent = S.night >= 30 ? "　<color=#FF5A6A>没有静默期</color>" : S.hour < 6 ? "　<color=#7F9CC9>静默期</color>" : "";
            string status = (o != null && !objDone ? ObjectiveLine() + "\n\n" : "") +
                            $"<color=#8B93A3>热度</color> <color={hc}><b>{HeatWord(heat)} {heat}</b></color>　<color=#7FC8E8>{S.weather}</color>{silent}\n" +
                            sleep +
                            (S.sanity <= 20 ? "<color=#FF3B4E><b>理智快崩溃了。</b>睡觉、在安全的室内休息、找信得过的人说话，都可以回复。</color>\n" : "") +
                            (IntelLine().Length > 0 ? IntelLine() + "\n" : "") +
                            (TipLine().Length > 0 ? TipLine() + "\n" : "") +
                            (BuffLine().Length > 0 ? BuffLine() + "\n" : "");
            var place = string.IsNullOrEmpty(S.place) ? null : GameData.Place(S.place);
            if (!string.IsNullOrEmpty(S.place) && place == null) S.place = "";
            var page = place != null ? PlacePage(place, "") : StreetPage("");
            page.Status = status.TrimEnd('\n');
            (page.Image, page.Portrait) = HubImage();
            if (Hallucinating) AddHallucination(page, place != null);
            return page;
        }

        // ---------------- 幻觉 ----------------
        // 超过 24 小时没睡、理智低于 20：选项里会混进一个看起来很安全的假选项。

        public bool Hallucinating => S != null && S.awakeHours > 24 && S.sanity < 20;

        static readonly (string label, string sub, string truth)[] FakeIndoor =
        {
            ("苏棠在门外叫你，说外面已经安全了", "花 15 分钟", "你打开门。走廊空无一人，只有楼梯上一串湿脚印，一直通到你脚下。\n刚才那个声音，是从门缝底下传进来的。"),
            ("手机通知：「终夜通告已撤销」", "花 15 分钟", "你点开通知。屏幕一黑，映出你的脸，还有站在你身后的另一张脸。\n通知栏里什么都没有。终夜通告还钉在最上面。"),
            ("窗外有一条没人走的后巷，可以安全离开", "花 15 分钟 · <color=#8BC34A>不出事 90%</color>", "你翻出窗口才发现，那条后巷根本不存在。你挂在三楼的冷气机上，楼下已经有人举起了手机。"),
        };
        static readonly (string label, string sub, string truth)[] FakeStreet =
        {
            ("跟着阿嫲走，她在前面的路口向你招手", "花 15 分钟", "你跟着她转进一条巷子。她回过头，没有脸。\n等你回过神，自己站在一条陌生的街上，四周的人都在看你。"),
            ("前面有一间亮着灯的庙，可以躲到天亮", "花 15 分钟 · <color=#8BC34A>不出事 95%</color>", "你推开门。里面没有神像，只有一面墙的屏幕，每一块都在播你的照片。\n你逃出来的时候，已经过了很久。"),
            ("一辆空的 Grab 停在路边，门开着", "花 15 分钟", "你坐进车里。司机慢慢转过头，是你自己的脸。\n你尖叫着推门跑出去。路边好几个人拍下了这一幕。"),
        };

        void AddHallucination(Page p, bool indoor)
        {
            var pool = indoor ? FakeIndoor : FakeStreet;
            var f = pool[rng.Next(pool.Length)];
            var fake = new Choice(f.label, () =>
            {
                Advance(1f);
                S.sanity = Mathf.Max(0, S.sanity - 5);
                S.GainExposure(10);
                S.AddHeat(S.district, 5);
                S.Log("幻觉：" + f.label);
                Done("幻觉", f.truth + "\n\n<color=#9AA5B1>你太久没睡了。你看到的东西，不一定是真的。</color>",
                     new List<string> { "花了 1 小时", "理智 -5", "暴露 +10", "热度 +5" });
            }, f.sub);
            int at = rng.Next(0, Mathf.Max(1, p.Choices.Count));
            p.Choices.Insert(at, fake);
            p.Body += "\n<color=#7A6A8A>四周的颜色有点不对。墙上的影子好像慢了半拍。</color>";
        }

        Page StreetPage(string status)
        {
            var p = new Page { Title = $"{S.district} · 街上", Body = status };
            var intel = IntelNow();
            if (intel != null) p.Choices.Add(new Choice("【今晚情报】" + IntelTeaser(intel.Id), () => Show(EventPage(intel)), "花 15 分钟以上 · 只有今晚") { Style = "ability" });
            AddLookAndTrend(p, "停下来看一眼四周");
            p.Choices.Add(new Choice("在这一区四处走动", Wander, "花 1 小时 · 可能遇到事情"));
            int[] hideGain = { 5, 3, 1, 0 };
            int gain = hideGain[Mathf.Min(S.hideStreak, hideGain.Length - 1)];
            p.Choices.Add(new Choice("找个角落躲起来", Hide,
                gain > 0 ? "花 30 分钟" : "花 30 分钟 · 躲太久了，已经没有用"));

            // 这一区可以去的地方
            foreach (var pl in GameData.Places.Where(x => x.district == S.district))
            {
                var target = pl;
                bool known = string.IsNullOrEmpty(pl.requires) || S.flags.Contains(pl.requires);
                if (!known) continue;
                if (pl.id == "苏棠家" && PlaceCond("苏棠上班") && !S.flags.Contains("苏棠钥匙"))
                { p.Choices.Add(new Choice($"去「{pl.id}」", null, "苏棠不在家，门锁着") { Enabled = false }); continue; }
                p.Choices.Add(new Choice($"去「{pl.id}」", () => EnterPlace(target), WalkLabel()));
            }
            p.Choices.Add(new Choice("搭 Grab 去别的区", () => SelectTab(Tab.Map), "打开地图"));
            p.Choices.Add(new Choice("等一阵……", () => Show(WaitMenu()), "一次跳过一段时间，路上有事会停下来"));
            p.Choices.Add(new Choice("在街边找个地方睡", () => Show(SleepMenu(0.35f, "街边")), "很危险，容易被人发现"));
            return p;
        }

        Page PlacePage(PlaceDef pl, string status)
        {
            var p = new Page { Title = $"{pl.id} · {S.district}", Body = pl.desc + PlaceNow(pl) + "\n\n" + status };
            for (int i = 0; i < pl.actions.Length; i++)
            {
                var a = pl.actions[i];
                if (!PlaceCond(a.cond)) continue; // 例如苏棠不在家时，不会出现「和她聊天」
                string key = $"pl:{pl.id}:{i}";
                string opt = a.text;
                if (!Rules.Requirement(ref opt, S)) continue;
                var (label, hours) = Rules.Preview(opt);
                var (action, cost) = Rules.SplitLabel(label, hours, S, opt);
                if (!InWindow(a.time)) { p.Choices.Add(new Choice(action, null, $"现在不行（{a.time}）") { Enabled = false }); continue; }
                int wait = a.cooldown > 0 ? CooldownLeft(key, Mathf.RoundToInt(a.cooldown * 60)) : 0;
                if (a.cooldown >= 999 && S.GetUse(key) >= 0) continue; // 只能做一次的，做过就不再显示
                if (wait > 0) { p.Choices.Add(new Choice(action, null, $"刚做过（{FormatWait(wait)}后再来）") { Enabled = false }); continue; }
                int price = Rules.Price(opt);
                if (price > S.ringgit) { p.Choices.Add(new Choice(action, null, cost + " · 钱不够") { Enabled = false }); continue; }
                p.Choices.Add(new Choice(action, () =>
                {
                    MarkUsed(key);
                    Resolve(opt, pl.id, action);
                }, cost));
            }
            if (S.gear.Contains("旧手提电脑"))
            {
                int lw = CooldownLeft("takedown", 24 * 60); int amt = GameData.StateOf(S.district) == "槟城州" ? 20 : 12;
                p.Choices.Add(new Choice("用旧电脑举报下架你的照片", () =>
                {
                    Advance(1f); MarkUsed("takedown"); S.exposure = Mathf.Max(0, S.exposure - amt);
                    Done("举报下架", "你写了一个小脚本，把网上有你正脸的帖子一条一条举报成「侵犯隐私」。平台删得很慢，可是删了。" + (amt > 12 ? "\n槟城这间网吧的网络快很多，旁边的人也在做差不多的事。" : ""), new List<string> { "1 小时", $"暴露 -{amt}" });
                }, lw > 0 ? $"刚做过（{FormatWait(lw)}后再来）" : $"花 1 小时 · 暴露 -{amt} · 每天一次") { Enabled = lw == 0 });
            }
            bool fuseShop = pl.id == "降头小店" && S.flags.Contains("找到降头师") && (S.hour >= 20 || S.hour < 4);
            bool fuseHouse = pl.id == "阿嫲的香烛店" && S.flags.Contains("进过规约屋") && S.hour >= 2 && S.hour < 4;
            if (fuseShop || fuseHouse)
                p.Choices.Add(new Choice(fuseShop ? "请老板帮你融合权柄" : "在规约屋的柜台上融合权柄", () => Show(FusionPage()), "把两个权柄合成一个，腾出一个栏位") { Style = "ability" });
            AddLookAndTrend(p, "从这里看一眼外面");
            if (pl.sleepRisk >= 0)
            {
                // 据点防守
                int lockWait = CooldownLeft("lock:" + pl.id, 180);
                p.Choices.Add(new Choice("锁门、拉上窗帘", () =>
                {
                    Advance(0.25f); MarkUsed("lock:" + pl.id); AddSearch(-15f);
                    Done("锁门", "你把门锁上，拉好窗帘，关掉不需要的灯。从外面看，这里像没有人住。", new List<string> { "搜查 -15%" });
                }, lockWait > 0 ? $"刚锁过（{FormatWait(lockWait)}后再来）" : "花 15 分钟") { Enabled = lockWait == 0 });
                bool trapped = S.AbsHour < S.fortifiedUntil;
                p.Choices.Add(new Choice("在门后设一条绊线", () =>
                {
                    Advance(0.5f); S.fortifiedUntil = S.AbsHour + 6f; S.chaseBonus = Mathf.Max(S.chaseBonus, 15);
                    Done("绊线", "你把晾衣绳绑在门把和柜脚之间，再挂上两个空罐头。有人推门，你会先听见。", new List<string> { "6 小时内搜查涨得慢", "下次被找上门逃、藏 +15%" });
                }, trapped ? "已经设好了" : "花 30 分钟") { Enabled = !trapped });
                bool needRoom = pl.id == "廉价旅社" && !S.flags.Contains("旅社房间");
                p.Choices.Add(new Choice("等一阵……", () => Show(WaitMenu()), "一次跳过一段时间，路上有事会停下来"));
                p.Choices.Add(new Choice("在这里睡", () => Show(SleepMenu(pl.sleepRisk, pl.id)),
                    needRoom ? "要先开一间房" : (pl.sleepRisk <= 0.05f ? "比较安全" : "有一点风险")) { Enabled = !needRoom });
            }
            p.Choices.Add(new Choice($"离开「{pl.id}」", () =>
            {
                var w = WalkCost();
                var ch = Walk(); S.place = ""; S.hideStreak = 0;
                Done("离开", $"你离开了{pl.id}，回到{S.district}的街上。" + (w.why.Length > 0 ? $"\n{w.why}。" : ""), ch);
            }, WalkLabel()));
            return p;
        }

        void AddLookAndTrend(Page p, string lookLabel)
        {
            // 同一件事重复做没有新收获：看四周、刷热搜要隔 1 小时或等下一次广播
            int lookWait = CooldownLeft("look", 60);
            p.Choices.Add(new Choice(lookLabel, LookAround,
                lookWait > 0 ? $"刚看过，没有变化（{lookWait} 分钟后再看）" : "花 15 分钟") { Enabled = lookWait == 0 });
            int trendWait = CooldownLeft("trend", 60);
            p.Choices.Add(new Choice("刷一下手机热搜", () =>
            {
                Advance(0.25f); MarkUsed("trend"); S.hideStreak = 0;
                Show(TrendResultPage());
            }, trendWait > 0 ? $"刚刷过，没有新消息（{trendWait} 分钟后或下次广播后）" : "花 15 分钟") { Enabled = trendWait == 0 });
        }

        // ---------------- 跑来跑去会累 ----------------

        /// <summary>最近 3 小时内移动了几次（3 小时没移动、或睡满 2 小时就重新算）。</summary>
        int RecentMoves()
        {
            if (S.moves.Count > 0 && S.AbsHour - S.moves[S.moves.Count - 1] >= 3f) S.moves.Clear();
            return S.moves.Count;
        }

        /// <summary>走路去一个地点（或离开）要多久、扣多少体力、为什么。</summary>
        public (float hours, int stamina, string why) WalkCost()
        {
            int n = RecentMoves();
            float h = 0.25f + Mathf.Min(n, 3) * 0.25f;
            if (S.stamina < 30) h += 0.25f;
            int st = n >= 3 ? 2 : n >= 2 ? 1 : 0; // 头两趟不累，跑多了才扣体力
            string why = n == 0 ? "" : n == 1 ? "来回跑，有点喘" : n == 2 ? "跑来跑去，腿有点软" : "你已经快跑不动了";
            if (S.stamina < 30) why = (why.Length > 0 ? why + "，" : "") + "体力太低";
            return (h, st, why);
        }

        /// <summary>搭 Grab 去别区：车程不变，下车找路的时间是走路加时的一半。</summary>
        public float GrabHours(string d)
        {
            float extra = (WalkCost().hours - 0.25f) / 2f;
            extra = Mathf.Round(extra * 4f) / 4f;
            return GameData.TravelHours(S.district, d) + extra;
        }

        string WalkLabel() { var w = WalkCost(); return $"花 {GameData.TravelText(w.hours)}" + (w.why.Length > 0 ? $" · {w.why}" : ""); }

        List<string> Walk()
        {
            var w = WalkCost();
            Advance(w.hours);
            S.stamina = Mathf.Max(0, S.stamina - w.stamina);
            S.moves.Add(S.AbsHour);
            var ch = new List<string> { GameData.TravelText(w.hours) }; if (w.stamina > 0) ch.Add($"体力 -{w.stamina}");
            return ch;
        }

        void EnterPlace(PlaceDef pl)
        {
            if (pl.id == "自己的房间" && S.night >= 8 && !S.flags.Contains("撕开封条"))
            {
                var sp = new Page { Title = "封条", Blocking = true,
                    Body = "你的房门上贴着两道交叉的封条，盖着特别事务署的章。门把手上缠着一圈红线，打了一个你没见过的结。\n楼下有人在看。" };
                sp.Choices.Add(OptionChoice("seal", "撕开封条进去（15 分钟 · 暴露 +15）→ 封条撕开的声音，整条走廊都听得见。屋里被翻过，阿嫲的相簿不见了。标记「撕开封条」 进入「自己的房间」"));
                sp.Choices.Add(new Choice("算了，离开", Hub));
                Show(sp); return;
            }
            var w = WalkCost();
            Walk(); S.place = pl.id; S.hideStreak = 0;
            if (w.why.Length > 0) Toast = $"走到「{pl.id}」花了 {GameData.TravelText(w.hours)}。{w.why}。";
            S.Log($"进入 {pl.id}");
            Hub();
        }

        // ---------------- 等待（快速过时间） ----------------

        Page WaitMenu()
        {
            bool street = string.IsNullOrEmpty(S.place);
            var p = new Page { Title = "等一阵", Blocking = true,
                Body = (street ? "你找了个不显眼的角落站着。在街上待越久，越容易被人认出来。" : "你坐下来，盯着门口。") +
                       "\n\n中途有人找上门、有广播或剧情，就会停下来。" };
            var (bh, bm) = NextBroadcast();
            p.Choices.Add(new Choice("等到下一件事发生", () => WaitLoop(12f, "等到下一件事", null, true),
                "广播、剧情、今晚情报、搜查到 80%、体力或理智太低，都会停下来"));
            if (bm > 30) p.Choices.Add(new Choice($"等到 {bh:00}:00 广播前", () => WaitFor((bm - 15) / 60f, $"等到 {bh:00}:00 广播前"),
                $"约 {(bm - 15) / 60f:0.#} 小时" + (street ? " · 每小时暴露 +1" : "")));
            if (S.hour < 6) p.Choices.Add(new Choice("等到天亮（06:00）", () => WaitFor(6f - S.hour, "等到天亮"),
                $"约 {6f - S.hour:0.#} 小时 · 天亮就会广播位置"));
            if (S.hour >= 6 && S.hour < 22) p.Choices.Add(new Choice("等到天黑（22:00）", () => WaitFor(22f - S.hour, "等到天黑"),
                $"约 {22f - S.hour:0.#} 小时" + (street ? " · 每小时暴露 +1" : "")));
            if (S.sanity > 50 && S.awakeHours > 8) p.Choices.Add(new Choice("撑到理智降到 50 为止", () => WaitUntilSanity(50), "不睡觉的疲劳会一直扣理智"));
            p.Choices.Add(new Choice("算了", Hub));
            return p;
        }

        bool SomethingHappens()
        {
            if (pending.Count > 0 || NeedDraw() || MoonUp) return true;
            if (GameData.Scenes.Any(sc => !S.doneScenes.Contains(sc.id) && (S.night > sc.night || (S.night == sc.night && S.hour >= sc.hour)))) return true;
            return false;
        }

        void WaitFor(float hours, string what) => WaitLoop(hours, what, null);
        void WaitUntilSanity(int target) => WaitLoop(48f, $"撑到理智降到 {target}", () => S.sanity <= target);

        void WaitLoop(float hours, string what, Func<bool> stop, bool smart = false)
        {
            bool street = string.IsNullOrEmpty(S.place);
            float passed = 0; int expo = 0; bool interrupted = false; string why = null;
            int sanity0 = S.sanity, stamina0 = S.stamina, log0 = S.log.Count, heat0 = S.GetHeat(S.district);
            float search0 = S.search; bool intel0 = IntelNow() != null;
            waiting = true;
            while (passed + 0.001f < hours)
            {
                Advance(0.25f); passed += 0.25f;
                // 安全的室内（可以安心睡的地方）休息：每小时理智 +2
                if (!street && Mathf.Abs(passed % 1f) < 0.01f) { var spl = GameData.Place(S.place); if (spl != null && spl.sleepRisk >= 0 && spl.sleepRisk <= 0.1f) { if (S.sanity < 100) S.sanity = Mathf.Min(100, S.sanity + 2); if (Mathf.Abs(passed % 3f) < 0.01f) S.exposure = Mathf.Max(0, S.exposure - 2); } }
                if (smart)
                {
                    if (!intel0 && IntelNow() != null) { why = "今晚的情报出现了：" + IntelTeaser(IntelNow().Id); break; }
                    if (search0 < 80f && S.search >= 80f && S.search < 100f) { why = "<color=#FF5A6A>搜查到 80% 了。再待下去，就会有人找上门。</color>"; break; }
                    if (sanity0 > 20 && S.sanity <= 20) { why = "<color=#E57373>你的理智快撑不住了。</color>"; break; }
                    if (stamina0 > 15 && S.stamina <= 15) { why = "<color=#E57373>你的体力快没了。</color>"; break; }
                }
                if (street && Mathf.Abs(passed % 1f) < 0.01f) { S.GainExposure(1); expo++; }
                if (stop != null && stop()) break;
                if (SomethingHappens()) { interrupted = true; break; }
                // 每小时检查一次打扰（和平常一样，热度越高越容易）
                if (Mathf.Abs(passed % 1f) < 0.01f && S.AbsHour >= S.scoutUntil && rng.NextDouble() < 0.05 + S.GetHeat(S.district) / 400.0) { pending.Enqueue(InterruptPage); interrupted = true; break; }
            }
            waiting = false;
            var ch = new List<string> { $"过了 {GameData.TravelText(passed)}" };
            if (expo > 0) ch.Add($"暴露 +{expo}");
            int heat1 = S.GetHeat(S.district); if (heat1 != heat0) ch.Add($"热度 {heat1 - heat0:+0;-0}");
            int ds = Mathf.RoundToInt(S.search - search0); if (ds != 0 && S.search < 100f) ch.Add($"搜查 {ds:+0;-0}");
            if (S.sanity != sanity0) ch.Add($"理智 {S.sanity - sanity0:+0;-0}");
            if (S.stamina != stamina0) ch.Add($"体力 {S.stamina - stamina0:+0;-0}");
            // 折叠履历：这段时间里记下的小事
            var notes = S.log.Skip(log0).Where(l => !l.StartsWith("对峙")).Take(6).ToList();
            string recap = notes.Count > 0 ? "\n\n<color=#9AA5B1>这段时间：\n· " + string.Join("\n· ", notes) + "</color>" : "";
            S.Log(what);
            string body = why != null ? $"过了 {GameData.TravelText(passed)}。\n\n{why}"
                : interrupted ? $"你本来打算{what}，但才过了 {GameData.TravelText(passed)}，就出事了。"
                : smart ? $"过了 {GameData.TravelText(passed)}，一直没有什么事。" : $"你{what}。什么都没发生。";
            Done(what, body + recap, ch);
        }

        Page SleepMenu(float risk, string where)
        {
            var p = new Page { Title = "睡觉", Blocking = true,
                Body = where == "街边" ? "你缩在一排店屋的五脚基下面。随时可能有人经过。" : $"你在{where}找了个角落躺下。" };
            foreach (int h in new[] { 2, 4, 6, 8 })
            {
                int hh = h;
                p.Choices.Add(new Choice($"睡 {h} 小时", () => Sleep(hh, risk),
                    h >= 6 ? "睡满 6 小时，疲劳清零" : "小睡：疲劳不会清零"));
            }
            p.Choices.Add(new Choice("算了，不睡", Hub));
            return p;
        }

        /// <summary>地点此刻的状况（谁在、发生过什么），接在描述后面。</summary>
        string PlaceNow(PlaceDef pl)
        {
            switch (pl.id)
            {
                case "苏棠家":
                    if (S.night >= 7) return "\n苏棠被带走了。屋里还是她走时的样子，桌上有半杯没喝完的美禄。";
                    return PlaceCond("苏棠在家") ? "\n苏棠在家。" : "\n苏棠去楼下便利店上夜班了，早上六点才回来。屋里只有你。";
                case "阿嫲的香烛店":
                    return S.seenEvents.Contains("A106") ? "\n铁闸上泼了红漆：「厉鬼滚出去」。" : "";
            }
            return "";
        }

        /// <summary>地点行动的前提。苏棠做夜班（22:00–6:00 不在家），第 1 夜轮休；第 7 夜起被特别事务署带走问话。</summary>
        bool PlaceCond(string c)
        {
            if (string.IsNullOrEmpty(c)) return true;
            bool working = S.night != 1 && (S.hour >= 22 || S.hour < 6);
            bool detained = S.night == 7 && !S.flags.Contains("救出苏棠");
            if (c.Contains("&")) return c.Split('&').All(PlaceCond);
            if (c.StartsWith("!")) return !PlaceCond(c.Substring(1));
            var nm = System.Text.RegularExpressions.Regex.Match(c, @"^夜(\d+)-(\d+)$");
            if (nm.Success) return S.night >= int.Parse(nm.Groups[1].Value) && S.night <= int.Parse(nm.Groups[2].Value);
            if (S.gear.Contains(c)) return true;
            switch (c)
            {
                case "营救苏棠": return S.flags.Contains("苏棠被带走") && !S.flags.Contains("救出苏棠") && !S.flags.Contains("放弃苏棠");
                case "苏棠在家": return !working && !detained;
                case "苏棠上班": return working || detained;
                default: return S.flags.Contains(c);
            }
        }

        bool InWindow(string w)
        {
            if (string.IsNullOrEmpty(w)) return true;
            var m = System.Text.RegularExpressions.Regex.Match(w, @"(\d+):\d+\s*[–\-~]\s*(\d+):\d+");
            if (!m.Success) return true;
            int a = int.Parse(m.Groups[1].Value), b = int.Parse(m.Groups[2].Value);
            return a < b ? S.hour >= a && S.hour < b : S.hour >= a || S.hour < b;
        }

        static string FormatWait(int minutes) => minutes >= 60 ? $"{minutes / 60} 小时" : $"{minutes} 分钟";

        void Hide()
        {
            int[] hideGain = { 5, 3, 1, 0 };
            int gain = hideGain[Mathf.Min(S.hideStreak, hideGain.Length - 1)];
            Advance(0.5f);
            S.hideStreak++;
            var ch = new List<string>();
            string text;
            if (gain > 0)
            {
                S.exposure = Mathf.Max(0, S.exposure - gain); S.AddHeat(S.district, -gain); AddSearch(-gain * 3);
                ch.Add($"暴露 -{gain}"); ch.Add($"热度 -{gain}"); ch.Add($"搜查 -{gain * 3}%");
                text = S.hideStreak == 1
                    ? (Setting == "W" ? (S.district == "巴生港" ? "你缩在两排货柜中间的缝里，坐了半个小时。海风很咸。" : "你躲在一棵大树的板根后面，坐了半个小时。蚊子很多。")
                                      : "你在一条后巷的冷气机后面坐了半个小时。")
                    : "你还躲在同一个地方。外面的声音听起来没那么近了，但也没走远。";
            }
            else if (rng.NextDouble() < 0.35)
            {
                S.GainExposure(10); ch.Add("暴露 +10");
                text = "你在同一个角落待太久了。一个收垃圾的 Uncle 第三次经过，停下来多看了你一眼，然后拿出手机。";
            }
            else text = "你继续躲着。什么都没有改变，只有时间过去了。";
            Done("躲起来", text, ch);
        }

        int AbsMinutes => (S.night - 1) * 1440 + Mathf.RoundToInt(S.hour * 60);
        void MarkUsed(string key) { S.SetUse(key, AbsMinutes); }
        int CooldownLeft(string key, int minutes)
        {
            int last = S.GetUse(key);
            if (last < 0) return 0;
            return Mathf.Max(0, last + minutes - AbsMinutes);
        }

        void LookAround()
        {
            Advance(0.25f); MarkUsed("look"); S.hideStreak = 0;
            int h = S.GetHeat(S.district);
            string set = Setting;
            string seen = set == "W"
                ? (h >= 67 ? "远处有好几道手电筒的光，正在一点一点往这边扫。" : h >= 34 ? "远处的路口停着一辆车，没有熄火，车灯一直开着。" : "四周只有虫叫和风声。偶尔有车灯从远处的大路扫过。")
                : set == "H"
                ? (h >= 67 ? "楼下站着三个人，一直抬头数窗户。有一个已经在看你这一层。" : h >= 34 ? "楼下有人在五脚基抽烟，抽完一支又点一支，一直没走。" : "楼下很安静。只有隔壁的冷气机在滴水。")
                : (h >= 67 ? "街上至少有三个人在对照手机上的照片找人。有一个已经往你这边看了。"
                        : h >= 34 ? "对面 Mamak 档有两个人一直在看手机，又抬头看街上的人。"
                        : "街上的人各忙各的。没有人在找你，至少现在没有。");
            if (S.hour < 6) seen += "\n现在是静默期，通告不会报你的位置。";
            Done("看一眼四周", seen, new List<string> { "15 分钟" });
        }



        static readonly string[] KlWords = { "吉隆坡", "茨厂街", "秋杰路", "KLCC", "Bangsar", "八打灵", "PJ", "巴生", "甲洞", "Kepong", "Bukit Bintang", "Petaling", "MRT", "LRT", "双子塔", "Chow Kit", "Pudu" };
        static bool KlOnly(EventDef e)
        {
            string t = (e.Scene ?? "") + (e.Detail ?? "") + (e.Options != null ? string.Join("", e.Options) : "");
            return KlWords.Any(w => t.Contains(w));
        }

        void Wander()
        {
            Advance(1); S.hideStreak = 0;
            var pool = GameData.Events.Where(e => e.Pool != "情报" && e.Pool != "主线" && Rules.EventAvailable(e, S)).ToList();
            bool outstation = GameData.IsOutstation(S.district);
            if (outstation)
            {
                // 在外州：当地的事件优先；内容写死吉隆坡地方的通用事件不出现
                pool = pool.Where(e => e.Pool == "外州" || !KlOnly(e)).ToList();
                var local = pool.Where(e => e.Pool == "外州").ToList();
                if (local.Count > 0 && rng.NextDouble() < 0.7) pool = local;
            }
            else pool = pool.Where(e => e.Pool != "外州").ToList();
            // 第一幕专属事件优先一点
            string actPool = S.Act switch { 1 => "第一幕", 2 => "第二幕", 3 => "第三幕", _ => "第四幕" };
            var act = outstation ? new List<EventDef>() : pool.Where(e => e.Pool == actPool).ToList();
            var pick = (act.Count > 0 && rng.NextDouble() < 0.6) ? act[rng.Next(act.Count)]
                     : pool.Count > 0 ? pool[rng.Next(pool.Count)] : null;
            if (pick == null)
            {
                S.GainExposure(2);
                Done("四处走动", "你走了一个小时。路上有人多看了你两眼，但什么都没发生。", new List<string> { "暴露 +2" });
                return;
            }
            pending.Enqueue(() => EventPage(pick));
            Next();
        }

        void Sleep(int hours, float risk)
        {
            int heat = S.GetHeat(S.district);
            // 定时的剧情（敲门、手机震、倒数）会把你吵醒：睡到那一刻就醒来
            float slept = 0;
            while (slept + 0.001f < hours)
            {
                Advance(0.25f, sleeping: true); slept += 0.25f;
                if (GameData.Scenes.Any(sc => sc.window > 0 && !S.doneScenes.Contains(sc.id) && S.night == sc.night && S.hour >= sc.hour && S.hour - sc.hour <= sc.window)) break;
                if (MoonUp) break;
            }
            bool wokenByStory = slept + 0.001f < hours;
            int planned = hours;
            hours = Mathf.Max(0, Mathf.RoundToInt(slept));
            S.hideStreak = 0;
            // 要睡满 6 小时，疲劳才会清零；睡不够只是小睡，醒着的时数接着算
            if (hours >= 6) S.awakeHours = 0;
            if (hours >= 2) S.moves.Clear();
            // 热度高的时候睡不安稳：恢复减半
            bool restless = heat >= 40;
            int st = restless ? hours * 4 : hours * 8, sa = restless ? hours * 1 : hours * 3;
            S.stamina = Mathf.Min(100, S.stamina + st);
            S.sanity = Mathf.Min(100, S.sanity + sa);
            var ch = new List<string> { $"体力 +{st}", $"理智 +{sa}" };
            if (restless) ch.Add("睡不安稳");
            if (hours < 6) ch.Add($"睡不够 6 小时，疲劳没有消除（已经醒着 {S.awakeHours:0.#} 小时）");
            if (hours >= 6 && S.wounds > 0) { S.wounds--; ch.Add("伤势 -1"); }
            if (S.place == "廉价旅社") S.flags.Remove("旅社房间");
            // 同一个地方连续睡：邻居和楼下的人开始记住你进出的时间
            string where = S.district + "/" + S.place;
            S.sleepStreak = S.sleepPlace == where ? S.sleepStreak + 1 : 0;
            S.sleepPlace = where;
            if (S.sleepStreak >= 2) ch.Add($"连续第 {S.sleepStreak + 1} 次睡在这里");
            if (wokenByStory)
            {
                ch.Insert(0, $"只睡了 {slept:0.##} 小时（本来要睡 {planned} 小时）");
                Done("被吵醒", "你还没睡够，就被吵醒了。", ch);
                return;
            }
            double wake = risk + heat / 250.0 + S.sleepStreak * 0.08;
            if (S.safeSleep) { wake = 0; S.safeSleep = false; ch.Add("没有人找到你"); }
            if (rng.NextDouble() < wake)
            {
                pending.Enqueue(ChasePage);
                Done("被吵醒", string.IsNullOrEmpty(S.place) ? "有人用脚踢你：「喂，你是不是那个……」" : "你被门外的脚步声吵醒。有人在一间一间地敲门。", ch);
                return;
            }
            Done("睡觉", restless ? $"你睡了 {hours} 小时，每隔一阵就被楼下的声音吵醒。" : $"你睡了 {hours} 小时。梦里什么都没有。", ch);
        }

        /// <summary>地图上点一个地方：同在吉隆坡就搭 Grab；跨州就选交通方式。</summary>
        public void TravelTo(string d)
        {
            if (Current != null && Current.Blocking) return;
            bool sameState = GameData.IsOutstation(d) && GameData.IsOutstation(S.district) && GameData.StateOf(d) == GameData.StateOf(S.district);
            if (!sameState && (GameData.IsOutstation(d) || GameData.IsOutstation(S.district))) { Show(LongTripPage(d)); return; }
            MoveTo(d);
        }

        Page LongTripPage(string d)
        {
            float h = GameData.TravelHours(S.district, d);
            bool home = !GameData.IsOutstation(d);
            string note = home ? "回吉隆坡。" : GameData.Outstations.First(o => o.name == d).note + "。";
            var p = new Page { Title = $"去{d}", Blocking = true,
                Body = $"从 {S.district} 到 {d}，路上大约 {GameData.TravelText(h)}。{note}\n\n<color=#8B93A3>通告不准你出国，可是在马来西亚境内，你想去哪里都可以。到了外州，广播只会报你在哪一个州；认得你的人也少一些。</color>" };
            int bus = Mathf.RoundToInt(10 * h), grab = Mathf.RoundToInt(45 * h);
            int busRisk = Mathf.Clamp(S.exposure - 40, 0, 60);
            p.Choices.Add(new Choice("搭长途巴士", () => LongTrip(d, h, "bus", bus), $"{GameData.TravelText(h)} · 令吉 -{bus} · 车站有人认出你的机会 {busRisk}%") { Enabled = S.ringgit >= bus });
            p.Choices.Add(new Choice("叫长途 Grab", () => LongTrip(d, h, "grab", grab), $"{GameData.TravelText(h)} · 令吉 -{grab} · 最安全") { Enabled = S.ringgit >= grab });
            p.Choices.Add(new Choice("偷一辆车，走乡道", () => LongTrip(d, h + 2f, "car", 0), $"{GameData.TravelText(h + 2f)} · 罪孽 +1 · 不经过收费站，可能遇到路障"));
            p.Choices.Add(new Choice("给钱，藏在货车后面", () => LongTrip(d, h + 1f, "lorry", 60), $"{GameData.TravelText(h + 1f)} · 令吉 -60 · 司机可能会报警") { Enabled = S.ringgit >= 60 });
            p.Choices.Add(new Choice("算了", Hub));
            return p;
        }

        void LongTrip(string d, float hrs, string how, int cost)
        {
            S.ringgit = Mathf.Max(0, S.ringgit - cost);
            Advance(hrs);
            string from = S.district;
            S.district = d; S.place = ""; S.hideStreak = 0; S.moves.Add(S.AbsHour);
            S.stamina = Mathf.Max(0, S.stamina - Mathf.RoundToInt(hrs * 2));
            S.search = Mathf.Max(5f, S.GetHeat(d) / 4f);
            var ch = new List<string> { GameData.TravelText(hrs), $"体力 -{Mathf.RoundToInt(hrs * 2)}" };
            if (cost > 0) ch.Add($"令吉 -{cost}");
            string body;
            switch (how)
            {
                case "bus":
                    bool seen = rng.Next(100) < Mathf.Clamp(S.exposure - 40, 0, 60);
                    nextRoll = new RollInfo { chance = 100 - Mathf.Clamp(S.exposure - 40, 0, 60), ok = !seen, what = "不被认出", fast = true };
                    if (seen) { S.GainExposure(15); S.AddHeat(d, 15); ch.Add("暴露 +15"); ch.Add($"{d} 热度 +15"); body = $"巴士站的安检员看了你的脸三秒，没有拦你，却拿出了手机。你一路戴着口罩假装睡觉。下车的时候，{d} 的车站已经有人在等。"; }
                    else body = "巴士很旧，冷气很冷。你坐在最后一排，旁边的阿伯一路在睡。没有人看你一眼。";
                    break;
                case "grab": body = "司机是一个话不多的马来大叔，一路放着电台的老歌。他从头到尾没有看后视镜。"; break;
                case "car":
                    S.sin++; ch.Add("罪孽 +1");
                    if (rng.NextDouble() < 0.15) { pending.Enqueue(ChasePage); body = "你撬开一辆停在组屋楼下的旧车，沿着乡道开。快到的时候，前面有一个路障。你掉头，后面的车灯跟了上来。"; }
                    else body = "你撬开一辆停在组屋楼下的旧车，沿着乡道开，经过一片又一片油棕园。天上只有月亮。到了以后，你把车丢在一个废弃的加油站。";
                    break;
                default:
                    if (rng.NextDouble() < 0.2) { S.GainExposure(15); S.AddHeat(d, 20); ch.Add("暴露 +15"); ch.Add($"{d} 热度 +20"); body = "货车开到一半停了下来。你听见司机在前面讲电话，声音压得很低。你从后门跳下车，自己走完最后一段路。"; }
                    else body = "你缩在一堆榴莲箱子后面，一路颠到天亮。司机收了钱，一句话都没问。";
                    break;
            }
            if (GameData.IsOutstation(d) && !S.flags.Contains("到过:" + GameData.StateOf(d))) { S.flags.Add("到过:" + GameData.StateOf(d)); body += $"\n\n这是你第一次在通告之后离开吉隆坡。手机上的广播，以后只会写「{GameData.StateOf(d)}」。"; }
            S.Log($"远行：从 {from} 到 {d}");
            Done($"到了{d}", body, ch);
        }

        public void MoveTo(string d)
        {
            if (Current != null && Current.Blocking) return;
            float h = GrabHours(d);
            float extra = h - GameData.TravelHours(S.district, d);
            Advance(h);
            S.moves.Add(S.AbsHour);
            string from = S.district;
            S.district = d; S.place = ""; S.hideStreak = 0;
            S.search = Mathf.Max(5f, S.GetHeat(d) / 3f); // 新的一区，追兵要重新找
            S.Log($"从 {from} 到 {d}");
            Done("移动", $"你搭 Grab 从 {from} 到了 {d}，一路低着头。" + (extra > 0 ? "\n下车以后，你绕了好几条巷子才敢停下来。今天跑太多地方了。" : ""), new List<string> { GameData.TravelText(h) });
        }

        // ---------------- 追兵 ----------------

        Page ChasePage()
        {
            Page p;
            string set = Setting;
            if (set == "W")
            {
                bool port = S.district == "巴生港";
                p = new Page { Title = "有人找上门", Blocking = true,
                    Body = port ? $"货柜之间有手电筒的光在晃。有人用对讲机说：「他在这一排，慢慢收。」\n脚步声从两头同时靠过来。"
                                : $"林子里亮起好几道手电筒的光，正一点一点往{(string.IsNullOrEmpty(S.place) ? "这边" : S.place)}收拢。\n有人在喊：「这边有脚印！」" };
                p.Choices.Add(OptionChoice("chase", port ? "从货柜缝钻到另一排（30 分钟 · 进入「逃」 · 离开地点）→ 成功：你从另一头钻出去，听见他们在原地转圈。热度 -15 失败：你卡在缝里，被人抓住了脚。挣脱的时候小腿被铁皮划开。伤势 +1"
                                                         : "往林子深处跑（30 分钟 · 进入「逃」 · 离开地点）→ 成功：手电筒的光越来越远。热度 -15 失败：你被树根绊倒，膝盖磕在石头上，还是爬起来跑掉了。伤势 +1"));
                p.Choices.Add(OptionChoice("chase", port ? "躲进一个空货柜，把门拉上（30 分钟 · 进入「藏」）→ 成功：脚步声在货柜外停了一下，走了。热度 -10 失败：有人一个一个货柜地拉开门。你冲出去的时候被打了一下。伤势 +1 暴露 +10 离开地点"
                                                         : "趴在草丛里不动（30 分钟 · 进入「藏」）→ 成功：光从你头顶扫过去，没有停。热度 -10 失败：一只狗冲着你狂吠，你只能跳起来跑。伤势 +1 暴露 +10 离开地点"));
            }
            else if (string.IsNullOrEmpty(S.place))
            {
                p = new Page { Title = "有人找上门", Blocking = true,
                    Body = $"{S.district} 的热度太高了。巷口有人举着手机，在对照通告上的照片。\n他们朝你这边走过来。" };
                p.Choices.Add(OptionChoice("chase", "从后巷跑（30 分钟 · 进入「逃」）→ 成功：你甩掉了他们。热度 -15 失败：你被追上，挨了几下才挣脱。伤势 +1"));
                p.Choices.Add(OptionChoice("chase", "躲进旁边的店里（30 分钟 · 进入「藏」）→ 成功：他们从门口走了过去。热度 -10 失败：店主大喊「他在这里！」伤势 +1 暴露 +10"));
            }
            else if (set == "V")
            {
                p = new Page { Title = "有人找上门", Blocking = true,
                    Body = $"{S.place}门口进来了几个人，一边看手机一边看每一张脸。\n其中一个，已经往你这边走过来。" };
                p.Choices.Add(OptionChoice("chase", "从后门或厨房溜出去（30 分钟 · 进入「逃」 · 离开地点）→ 成功：你从后门出去，混进了街上的人群。热度 -15 失败：后门被人堵住，你硬冲出去，撞翻了一堆东西。伤势 +1"));
                p.Choices.Add(OptionChoice("chase", "躲进厕所或储物间（30 分钟 · 进入「藏」）→ 成功：他们找了一圈，走了。热度 -10 失败：有人用力拉开门。你推开他冲了出去。伤势 +1 暴露 +10 离开地点"));
            }
            else
            {
                p = new Page { Title = "有人找上门", Blocking = true,
                    Body = $"楼下聚了一群人，举着手机在对照通告上的照片。\n有人开始一间一间地敲门。快敲到{S.place}了。" };
                p.Choices.Add(OptionChoice("chase", "从后窗离开（30 分钟 · 进入「逃」 · 离开地点）→ 成功：你沿着后巷的水管爬下去，回到街上。热度 -15 失败：你从水管上滑下来，摔进后巷。伤势 +1"));
                p.Choices.Add(OptionChoice("chase", "关灯，躲在屋里不出声（30 分钟 · 进入「藏」）→ 成功：敲门声在门口停了三秒，然后走向下一间。热度 -10 失败：门被撞开，你从后窗逃了出去。伤势 +1 暴露 +10 离开地点"));
                if (S.place == "苏棠家" && PlaceCond("苏棠在家"))
                    p.Choices.Add(OptionChoice("chase", "让苏棠去应门（15 分钟 · 苏棠亲密度 -2）→ 苏棠开门，挡在门口：「这里只有我一个。要搜就拿搜查令来。」敲门的人骂了几句，走了。热度 -10"));
            }
            if (S.night >= 3)
            {
                var foe = PickFoe();
                if (foe != null) p.Choices.Add(new Choice($"正面对峙：{foe.name}", () => StartFight(foe), "回合制 · 可以攻击、防守、逃、说服、抓身边的东西 · 每场最多发动 2 次权柄"));
            }
            else p.Choices.Add(new Choice("正面对峙", null, "第 3 夜才会解锁") { Enabled = false });
            // 被找上门的人不会留在原地
            return p;
        }

        // ---------------- 打扰 ----------------

        // 打扰：街上和屋里各一组，看过的先不重复
        static readonly (string body, string a, string b)[] InterruptsIndoor =
        {
            ("门外有脚步声，在门口停了一下。\n然后又走了。", "屏住呼吸，等它走远（15 分钟）→ 脚步声下了楼。你数到一百，才敢动。理智 -2", "从门缝往外看（15 分钟）→ 走廊没有人。楼梯上留着一个湿的脚印，脚尖朝着你的门。理智 -3"),
            ("手机震了一下。陌生号码：\n「我知道你在哪。」", "回：「你是谁？」（15 分钟）→ 对方已读。没有回。暴露 +5", "封锁这个号码（15 分钟）→ 一分钟后，另一个陌生号码：「封锁没有用的。」理智 -2"),
            ("灯闪了两下，灭了。\n整栋楼一片黑。楼下有人在喊：「TNB 又跳电了！」", "等电来（30 分钟）→ 黑暗里，你一直觉得有人站在你旁边。电来的时候，旁边什么都没有。理智 -2", "趁黑换个位置（15 分钟）→ 没有人看得见你。搜查 -10"),
            ("有人在楼下用扩音器喊：「马影彬！出来！我们知道你在这一栋！」", "关灯，躲到厕所（30 分钟）→ 喊了二十分钟，他们走了。可是你听见有人在拍照。搜查 +10", "从窗缝看是谁（15 分钟）→ 是几个中学生，举着手机在直播。其中一个，抬头看了你的窗口。暴露 +5"),
            ("隔壁传来电视的声音。新闻在播你的照片。\n墙很薄，你听得见隔壁的人在说：「这个人……是不是很像楼上那个？」", "把电视声音盖过去，假装在家看球赛（15 分钟）→ 隔壁安静了。过了很久，有人关上了门。理智 -2", "收拾东西，准备随时走（15 分钟）→ 你把背包放在门口。今晚你大概睡不好了。搜查 -5"),
            ("门缝底下，有人塞进来一张纸。\n上面只写了一句：「天亮前离开。」", "照做，准备离开（15 分钟）→ 你不知道是谁写的。字迹很工整，像在写报告。搜查 -15", "把纸烧掉，留下来（15 分钟）→ 你告诉自己，这只是恶作剧。理智 -3"),
            ("外卖员按了门铃：「你的外卖。」\n你没有叫外卖。", "不开门，从猫眼看（15 分钟）→ 门外的外卖员一直没走，站了五分钟，才慢慢下楼。他没有拿外卖袋。理智 -3", "隔着门说「放门口就好」（15 分钟）→ 他笑了一声：「好啊，马先生。」暴露 +5 搜查 +10"),
        };
        static readonly (string body, string a, string b)[] InterruptsStreet =
        {
            ("后面有人一直跟着你。\n你快，他也快。你停，他也停。", "加快脚步，转进小巷（15 分钟 · 进入「逃」）→ 成功：脚步声没有跟进来。 失败：他追上来，撞了你一下就跑了。你回头的时候，他已经在拍你的背影。暴露 +5", "停下来，回头看（15 分钟）→ 没有人。只有一只猫，蹲在你刚才走过的地方。理智 -3"),
            ("整排店屋的灯同时灭了。\n远处有人在喊：「TNB 又跳电了！」", "等电来（30 分钟）→ 黑暗里，有人从你身边擦过，在你耳边说了一句：「找到你了。」电来的时候，旁边什么都没有。理智 -3", "趁黑换个位置（15 分钟）→ 没有人看得见你。这是今晚第一次，你觉得自己是安全的。搜查 -15"),
            ("一辆 Grab 在你身边停下，车窗摇下来：「Bro，要去哪？」\n你没有叫车。", "摇头走开（15 分钟）→ 车跟了你半条街，才开走。理智 -2", "看一眼司机（15 分钟）→ 司机的手机架上，是你的照片。他笑了笑，踩油门走了。暴露 +5 搜查 +10"),
            ("一个小孩拉住你的衣角：「叔叔，你是不是电视上那个人？」\n他妈妈在不远处打电话，还没注意到。", "蹲下来，跟他说「不是哦」（15 分钟）→ 小孩点点头，跑回妈妈身边。妈妈抬头看了你一眼。暴露 +5", "甩开他，快步走开（15 分钟）→ 小孩哭了。好几个人转过头来看。暴露 +10"),
            ("街上突然一阵骚动，有人在喊：「抓贼啊！」\n所有人都往另一边看。", "趁乱走开（15 分钟）→ 没有人有空看你的脸。搜查 -15", "站着看热闹（30 分钟）→ 被抓的是个瘦小的少年。他被按在地上的时候，一直在喊：「我以为是他！我以为是他！」理智 -3"),
            ("路边的电视墙同时切换了画面。\n每一块屏幕上，都是你的脸，下面一行字：「继承物估值还在上升」。", "拉低帽子，继续走（15 分钟）→ 你走过去的时候，屏幕上你的眼睛好像跟着你转。理智 -3", "绕路，避开电视墙（30 分钟）→ 你多走了半个小时。搜查 -5"),
            ("一个拿着纸箱的 Aunty 拦住你：「靓仔，买张护身符？挡鬼的，也挡人。」", "买一张（15 分钟 · 令吉 -20）→ 「戴着，今晚有人找你，会找错门。」搜查 -10", "摇头走开（15 分钟）→ 她在你背后小声说：「你会回来买的。」理智 -2"),
        };
        readonly List<string> recentInterrupts = new List<string>();

        // 场景类型：H 住处（有邻居、有门）、V 店里或公共室内、S 城里的街、W 荒郊（森林、港口、废弃地方）
        static readonly HashSet<string> HomePlaces = new HashSet<string> { "苏棠家", "自己的房间", "同学的空屋", "廉价旅社", "大学宿舍" };
        static readonly HashSet<string> WildPlaces = new HashSet<string> { "废弃工寮", "旧锡矿湖", "废弃实验楼", "货柜场", "渔船码头", "金宝旧锡矿", "三宝山", "走私码头", "红树林", "石灰岩山采石场" };
        public string Setting =>
            string.IsNullOrEmpty(S.place) ? (GameData.IsFar(S.district) ? "W" : "S")
            : HomePlaces.Contains(S.place) ? "H" : WildPlaces.Contains(S.place) ? "W" : "V";

        // 每个打扰适合出现在哪些场景
        static string InterruptTags(string body) =>
              body.StartsWith("门外有脚步声") ? "HW"
            : body.StartsWith("手机震了一下") ? "HVSW"
            : body.StartsWith("灯闪了两下") ? "HV"
            : body.StartsWith("有人在楼下用扩音器") ? "H"
            : body.StartsWith("隔壁传来电视") ? "H"
            : body.StartsWith("门缝底下") ? "H"
            : body.StartsWith("外卖员按了门铃") ? "H"
            : body.StartsWith("一个小孩拉住你") || body.StartsWith("街上突然一阵骚动") || body.StartsWith("一个拿着纸箱的 Aunty") ? "SV"
            : body.StartsWith("店里的电视") || body.StartsWith("收银的店员") ? "V"
            : body.StartsWith("林子里") || body.StartsWith("头顶传来") || body.StartsWith("远处的狗") || body.StartsWith("黑暗里") || body.StartsWith("一艘巡逻船") ? "W"
            : "S";

        static readonly (string body, string a, string b)[] InterruptsExtra =
        {
            ("店里的电视突然插播新闻，屏幕上是你的照片。\n店里的人一个接一个抬起头。", "低头付钱，慢慢走出去（15 分钟）→ 你走到门口的时候，听见有人在拍照的快门声。暴露 +5", "若无其事地继续坐着（15 分钟）→ 你的手在桌子底下一直发抖。过了很久，大家才低回头。理智 -3 搜查 +10"),
            ("收银的店员一直盯着你看，一只手在桌子底下按手机。", "马上离开（15 分钟）→ 你走出去之后，听见他在后面打电话。搜查 -10", "走过去问他在看什么（15 分钟）→ 他把手机翻过来，结结巴巴地说没有。屏幕亮了一下，是你的照片。暴露 +5"),
            ("林子里有手电筒的光，一晃一晃地往这边过来。\n有人在喊：「这边有脚印！」", "熄掉手机屏幕，趴低不动（15 分钟）→ 光从你头顶扫过去，停了一下，又移走了。搜查 -10", "往林子更深的地方走（30 分钟 · 进入「逃」）→ 成功：喊声越来越远。 失败：你被树根绊倒，膝盖磕在石头上。伤势 +1"),
            ("头顶传来无人机的嗡嗡声，绕着你上空打转。", "躲到屋檐或树下，一动不动（15 分钟）→ 嗡嗡声绕了三圈，飞走了。理智 -2 搜查 -10", "捡石头把它砸下来（15 分钟）→ 无人机摔在地上。镜头还亮着红灯，有人在另一头看着。暴露 +10"),
            ("远处的狗一起叫了起来，越叫越近。", "往下风的方向走，踩着水沟走（30 分钟）→ 狗叫声停在你刚才待的地方。体力 -5 搜查 -15", "原地不动，等它们过去（15 分钟）→ 狗叫了很久。有人在远处吹口哨，把它们叫回去。理智 -3 搜查 +10"),
            ("黑暗里，有人用很轻的声音叫你的名字：\n「阿彬……」\n是阿嫲的声音。", "不回应，捂住耳朵（15 分钟）→ 声音叫了七次，停了。你发现自己一直在哭。理智 -5", "回头看（15 分钟）→ 什么都没有。只有地上一小堆还没烧完的香灰。理智 -8"),
            ("一艘巡逻船的探照灯扫过码头，停在你附近的货柜上。", "钻进两个货柜中间的缝（15 分钟）→ 灯光照了很久，才慢慢移开。搜查 -10", "装作是码头工人，慢慢走开（15 分钟 · 判定：伪装）→ 成功：没有人叫住你。 失败：船上有人用扩音器喊：「那个人，站住！」暴露 +10 搜查 +15"),
        };

        Page InterruptPage()
        {
            string set = Setting;
            var pool = InterruptsIndoor.Concat(InterruptsStreet).Concat(InterruptsExtra)
                .Where(x => InterruptTags(x.body).Contains(set))
                .Where(x => !x.body.StartsWith("一艘巡逻船") || S.district == "巴生港")
                .Where(x => !x.body.StartsWith("林子里") || S.district == "甲洞森林")
                .ToArray();
            var fresh = pool.Where(x => !recentInterrupts.Contains(x.body)).ToList();
            if (fresh.Count == 0) { recentInterrupts.RemoveAll(b => pool.Any(x => x.body == b)); fresh = pool.ToList(); }
            var it = fresh[rng.Next(fresh.Count)];
            recentInterrupts.Add(it.body);
            var p = new Page { Title = "……", Blocking = true, Body = it.body };
            p.Choices.Add(OptionChoice("interrupt", it.a));
            p.Choices.Add(OptionChoice("interrupt", it.b));
            return p;
        }

        bool MoonUp => S.night > 30 || (S.night == 30 && S.hour >= 19f);

        /// <summary>理智归零：每夜第一次是「失控」（断片、醒在别处，付出代价），同一夜第二次才熄魂灯。</summary>
        void SanityBreak(string why)
        {
            string key = "失控:" + S.night;
            if (S.flags.Contains(key)) { S.sanity = 30; LoseLamp(why); return; }
            S.flags.Add(key);
            float hrs = 2f + rng.Next(3);
            Advance(hrs);
            var near = GameData.Districts.Where(d => d != S.district && !GameData.IsFar(d)).ToList();
            string to = GameData.IsOutstation(S.district) ? S.district : near[rng.Next(near.Count)];
            S.district = to; S.place = "";
            S.sanity = 30; S.ghost = Mathf.Min(100, S.ghost + 8); S.GainExposure(15);
            var ch = new List<string> { $"过了 {GameData.TravelText(hrs)}", "到了 " + to, "理智回到 30", "鬼化 +8%", "暴露 +15" };
            bool hurt = rng.NextDouble() < 0.3;
            if (hurt) { S.sin++; ch.Add("罪孽 +1"); }
            S.Log("失控：醒来在 " + to);
            Done("失控", why + $"\n\n你醒过来的时候，躺在 {to} 一条后巷的地上。天色变了。手机里有十几通未接来电。" +
                (hurt ? "\n你的指甲缝里有血。不是你的。" : "\n你不知道这几个小时自己去了哪里。网上有几段模糊的视频，里面的人很像你，在路中间站着不动。") +
                "\n\n<color=#FF5A6A>这一夜如果再失控一次，就会熄掉一盏魂灯。</color>", ch);
        }

        /// <summary>第 30 夜没有静默期，每 3 小时广播一次。</summary>
        int[] BroadcastHours() => S != null && S.night >= 30 ? new[] { 3, 6, 9, 12, 15, 18 } : new[] { 6, 12, 18 };

        /// <summary>下一次广播的时刻和还剩几分钟（状态栏倒数用）。</summary>
        public (int hour, int minutes) NextBroadcast()
        {
            if (S == null) return (6, 0);
            int now = Mathf.RoundToInt(S.hour * 60);
            foreach (int b in BroadcastHours()) if (now < b * 60) return (b, b * 60 - now);
            return (6, 24 * 60 - now + 6 * 60);
        }

        // ---------------- 剧情与事件 ----------------

        Page ScenePage(SceneDef sc)
        {
            if (!string.IsNullOrEmpty(sc.district)) S.district = sc.district;
            if (sc.place != "-" && sc.place != null) S.place = sc.place;
            bool away = sc.optionsAway != null && sc.optionsAway.Length > 0 &&
                        !string.IsNullOrEmpty(S.lastBroadcast) && S.district != S.lastBroadcast;
            // 玩家在室内地点时用另一版（例如第 5 夜躲在屋里、第 7 夜就在苏棠家）
            bool variant = !away && sc.variantOptions != null && sc.variantOptions.Length > 0 && !string.IsNullOrEmpty(S.place) &&
                           (sc.variantPlace == "*" || sc.variantPlace == S.place);
            var text = away ? sc.textAway : variant ? sc.variantText : sc.text;
            if (S.admitted && text != null)
                text = text.Replace("这是政府第一次承认，通告是真的。", $"他们早在第 {S.admitNight} 夜就承认了通告。今天，他们不再隐瞒，直接接手。");
            var opts = away ? sc.optionsAway : variant ? sc.variantOptions : sc.options;
            if (!away && sc.variants != null && sc.variants.Length > 0 && !string.IsNullOrEmpty(S.place))
            {
                var v = sc.variants.FirstOrDefault(x => x.place == S.place) ?? sc.variants.FirstOrDefault(x => x.place == "*");
                if (v != null) { text = v.text; opts = v.options; }
            }
            // 标题上的时间用现在的时间（剧情可能比预定时间晚一点才发生）
            string title = System.Text.RegularExpressions.Regex.Replace(sc.title ?? "", @"^第\s*\d+\s*夜\s*\d{1,2}:\d{2}", $"第 {S.night} 夜 {S.Clock.TrimStart('0').PadLeft(4, '0')}");
            var p = new Page { Title = title, Body = Rules.FillSlots(text, S), Blocking = true };
            (p.Image, p.Portrait) = SceneImage(sc.id);
            foreach (var raw in opts)
            {
                string o = raw;
                if (!Rules.Requirement(ref o, S)) continue;
                o = Rules.FillSlots(o, S);
                var (label, hours) = Rules.Preview(o);
                var (action, cost) = Rules.SplitLabel(label, hours, S, o);
                int price = Rules.Price(o);
                p.Choices.Add(new Choice(action, () =>
                {
                    S.doneScenes.Add(sc.id);
                    var r = Resolve(o, sc.id, action, false);
                    string body = r.Text;
                    if (!string.IsNullOrEmpty(sc.after))
                    {
                        Rules.ApplyText(sc.after, S, sc.id + "/after");
                        body += "\n\n" + sc.after;
                    }
                    if (sc.id == "n5_live")
                    {
                        var a112 = GameData.Event("A112");
                        if (a112 != null && !S.seenEvents.Contains("A112")) pending.Enqueue(() => EventPage(a112));
                    }
                    if (!string.IsNullOrEmpty(sc.next))
                    {
                        var nx = GameData.Scenes.FirstOrDefault(x => x.id == sc.next);
                        if (nx != null)
                        {
                            // 补上路程时间，直接接下一场
                            if (S.night == nx.night && S.hour < nx.hour) Advance(nx.hour - S.hour);
                            var ch = r.Changes;
                            var pg = new Page { Title = sc.title, Blocking = true, Body = body + (ch.Count > 0 ? "\n\n" + ChangesLine(ch) : "") };
                            pg.Choices.Add(new Choice("继续", () => Show(ScenePage(nx))));
                            S.Save(); Show(pg); return;
                        }
                    }
                    Done(sc.title, body, r.Changes);
                }, price > S.ringgit ? cost + " · 钱不够" : cost) { Enabled = price <= S.ringgit });
            }
            return p;
        }

        Page EventPage(EventDef e)
        {
            // 空位栏写着「{NPC:外卖骑士}」：正文里的 {NPC} 就换成「外卖骑士」
            var slots = new Dictionary<string, string>();
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(e.Slots ?? "", @"\{([^:{}]+):([^{}]+)\}"))
                slots[m.Groups[1].Value] = m.Groups[2].Value;
            string Fill(string t)
            {
                if (string.IsNullOrEmpty(t)) return t;
                foreach (var kv in slots) t = t.Replace("{" + kv.Key + "}", kv.Value);
                t = Rules.FillSlots(t, S);
                return System.Text.RegularExpressions.Regex.Replace(t, @"\{NPC\}", "陌生人");
            }
            string title = e.Pool == "情报" ? "今晚情报" : e.Pool == "主线" ? "剧情" : e.Type switch
            {
                "人际" => "有人找上你", "直播" => "镜头", "追兵" => "追兵", "民俗" => "怪事",
                "环境" => "四周", "感情" => "消息", _ => "突发",
            };
            var p = new Page { Title = $"{title} · {(e.Id == "S18" ? "马六甲" : S.district)}", Blocking = true,
                Body = Fill(e.Scene) + (string.IsNullOrEmpty(e.Detail) ? "" : "\n\n" + Fill(e.Detail)) };
            if (EventImages.TryGetValue(e.Id, out var eimg)) { p.Image = eimg; p.Portrait = PortraitImages.Contains(eimg); }
            foreach (var opt in e.Options)
            {
                string o = opt;
                if (!Rules.Requirement(ref o, S)) continue;
                p.Choices.Add(OptionChoice(e.Id, Fill(o)));
            }
            S.seenEvents.Add(e.Id);
            return p;
        }

        Choice OptionChoice(string id, string option)
        {
            var (label, hours) = Rules.Preview(option);
            var (action, cost) = Rules.SplitLabel(label, hours, S, option);
            int price = Rules.Price(option);
            return new Choice(action, () => Resolve(option, id, action),
                price > S.ringgit ? cost + " · 钱不够" : cost) { Enabled = price <= S.ringgit };
        }

        /// <summary>执行一个文字选项：算结果、走时间、移动、进出地点。show=false 时只算不显示。</summary>
        Rules.Outcome Resolve(string option, string id, string action, bool show = true)
        {
            var r = Rules.Resolve(option, S, id);
            if (r.MiniGame != null && S.chaseBonus > 0) S.chaseBonus = 0; // 权柄留下的加成用掉了
            if (r.Chance >= 0 && r.Success.HasValue)
            {
                string type = Rules.Chance(option, S).type;
                nextRoll = new RollInfo { chance = r.Chance, ok = r.Success.Value, what = type == "风险" ? "不出事" : type == "运气" ? "判定" : type };
            }
            Advance(r.Hours, r.Sleep);
            if (r.Sleep && r.Hours >= 6f) S.awakeHours = 0;
            if (!string.IsNullOrEmpty(r.MoveTo))
            {
                string to = r.MoveTo;
                if (to == "别区")
                {
                    if (GameData.IsOutstation(S.district)) to = S.district; // 在外州：只是换一条街
                    else { var near = GameData.Districts.Where(d => d != S.district && !GameData.IsFar(d)).ToList(); to = near[rng.Next(near.Count)]; }
                }
                if (to != S.district) { S.district = to; S.place = ""; r.Changes.Add("到了 " + to); }
            }
            if (r.WaitUntil >= 0 && S.hour < r.WaitUntil) Advance(r.WaitUntil - S.hour);
            if (!string.IsNullOrEmpty(r.EnterPlace)) S.place = r.EnterPlace;
            if (r.LeavePlace) S.place = "";
            S.hideStreak = 0;
            S.Log($"{id}：{Cut(action)}");
            if (!string.IsNullOrEmpty(r.Fight) && GameData.Foe(r.Fight) != null)
            {
                var foe = GameData.Foe(r.Fight);
                pending.Enqueue(() => StartFightPage(foe));
            }
            if (!string.IsNullOrEmpty(r.Event) && GameData.Event(r.Event) != null)
            {
                var ev = GameData.Event(r.Event);
                pending.Enqueue(() => EventPage(ev));
            }
            if (show) Done(Cut(action, 16), r.Text, r.Changes);
            return r;
        }

        // ---------------- 权柄三选一 ----------------

        bool NeedDraw() => S.night % 2 == 0 && !S.drawnNights.Contains(S.night);

        Page DrawPage()
        {
            int maxRank = S.Act - 1;
            var pool = GameData.Abilities.Where(a => !a.Id.StartsWith("fusion_") && a.RarityRank <= maxRank && !S.abilities.Contains(a.Id)).ToList();
            var picks = pool.OrderBy(_ => rng.Next()).Take(3).ToList();
            // 保底：每一幕第一次觉醒，三支香里一定有一支是这一幕新开放的稀有度
            string actKey = "保底:" + S.Act;
            if (maxRank > 0 && !S.flags.Contains(actKey))
            {
                S.flags.Add(actKey);
                if (!picks.Any(a => a.RarityRank == maxRank))
                {
                    var top = pool.Where(a => a.RarityRank == maxRank).OrderBy(_ => rng.Next()).FirstOrDefault();
                    if (top != null) { if (picks.Count >= 3) picks[2] = top; else picks.Add(top); }
                }
            }
            bool firstDraw = S.drawnNights.Count == 0;
            bool slept = S.awakeHours < 0.01f && S.hour > 0.3f; // 睡过了零点
            S.drawnNights.Add(S.night);
            var p = new Page { Title = $"第 {S.night} 夜 0:00 · 鬼之权柄", Blocking = true,
                Body = (slept ? "你在梦里回到了阿嫲的香烛店。" : "零点整，你眼前一黑。再睁开眼，你站在阿嫲的香烛店里。") +
                       (firstDraw ? "\n阿嫲坐在柜台后面，替你点了三支香。「挑一支吧，阿彬。烧完了，就是你的。」"
                        : S.flags.Contains("进过规约屋") ? "\n柜台后面坐的不是阿嫲，是那个赤脚的小男孩。他替你点了三支香，小声说：「阿嫲叫我给你的。」"
                        : S.flags.Contains("降头契纸") ? "\n阿嫲坐在柜台后面，不敢看你。你现在知道，这些香是用什么换来的了。"
                        : "\n你闻到香灰的味道。三支香在你面前烧着。") +
                       (maxRank >= 3 ? "\n其中一支香是黑色的，烟往下流。" : "") };
            foreach (var a in picks)
            {
                var ab = a;
                p.Choices.Add(new Choice(ab.Name, () => TakeAbility(ab)) { Card = ab });
            }
            if (picks.Count == 0) p.Choices.Add(new Choice("（权柄池是空的）", Next));
            return p;
        }

        Page FusionPage()
        {
            var have = S.abilities.Select(GameData.Ability).Where(x => x != null).ToList();
            var names = have.Select(x => x.Name).ToList();
            var ready = GameData.Fusions.Where(f => names.Contains(f.A) && names.Contains(f.B)).ToList();
            var half = GameData.Fusions.Where(f => names.Contains(f.A) ^ names.Contains(f.B)).ToList();
            var p = new Page { Title = "融合", Blocking = true,
                Body = ready.Count > 0 ? "两个权柄可以合成一个，腾出一个栏位。融合要花时间，鬼化也会上升。"
                                       : "你身上的权柄，没有能合在一起的。" +
                    (half.Count > 0 ? "\n\n可以留意的配方：\n" + string.Join("\n", half.Take(4).Select(f => $"【{f.A}】＋【{f.B}】＝【{f.Result}】")) : "") };
            foreach (var f in ready)
            {
                var fd = f;
                float hrs = 2f; var mh = System.Text.RegularExpressions.Regex.Match(f.Time ?? "", @"(\d+(\.\d+)?)"); if (mh.Success) hrs = float.Parse(mh.Groups[1].Value);
                int cost = 4; var mc = System.Text.RegularExpressions.Regex.Match(f.GhostCost ?? "", @"(\d+)"); if (mc.Success) cost = int.Parse(mc.Groups[1].Value);
                p.Choices.Add(new Choice($"【{f.A}】＋【{f.B}】＝【{f.Result}】", () =>
                {
                    Advance(hrs); S.ghost = Mathf.Min(100, S.ghost + cost);
                    var ia = have.First(x => x.Name == fd.A).Id; var ib = have.First(x => x.Name == fd.B).Id;
                    int idx = S.abilities.IndexOf(ia); S.abilities.Remove(ib); S.abilities[S.abilities.IndexOf(ia)] = fd.Id;
                    S.Log($"融合：{fd.A}＋{fd.B}＝{fd.Result}");
                    nextCast = new CastInfo { name = fd.Result, type = GameData.Ability(fd.Id)?.Type ?? "叙事", rarity = fd.Rarity, effect = fd.Mechanic, lowSanity = S.sanity < 30 };
                    Done("融合", $"两支香烧成了一支。你得到了【{fd.Result}】。\n\n{fd.Mechanic}\n弱点：{fd.Weakness}",
                        new List<string> { $"鬼化 +{cost}%", $"过了 {hrs:0.#} 小时", "空出一个权柄栏位" });
                }, $"花 {hrs:0.#} 小时 · 鬼化 +{cost}% · {f.Mechanic}"));
            }
            p.Choices.Add(new Choice("算了", Hub));
            return p;
        }

        void TakeAbility(AbilityDef ab)
        {
            var memo = GameState.LoadMemo();
            if (!memo.abilitiesSeen.Contains(ab.Id)) { memo.abilitiesSeen.Add(ab.Id); GameState.SaveMemo(memo); }
            if (S.abilities.Count < GameState.MaxAbilitySlots)
            {
                S.abilities.Add(ab.Id);
                QueueAbilityNotice();
                Done("觉醒", $"你得到了【{ab.Name}】。\n\n{ab.Effect}\n弱点：{ab.Weakness}");
                return;
            }
            var p = new Page { Title = "权柄栏满了", Blocking = true, Body = $"最多 5 个。要放弃哪一个，换成【{ab.Name}】？" };
            foreach (var id in S.abilities.ToList())
            {
                var old = GameData.Ability(id); string oid = id;
                p.Choices.Add(new Choice($"放弃【{old?.Name ?? id}】", () =>
                {
                    S.abilities[S.abilities.IndexOf(oid)] = ab.Id;
                    QueueAbilityNotice();
                    Done("觉醒", $"【{old?.Name}】的香灭了。你得到了【{ab.Name}】。");
                }));
            }
            p.Choices.Add(new Choice($"不要【{ab.Name}】", () => Done("放弃", "你把那支香掐灭了。")));
            Show(p);
        }

        /// <summary>得到权柄时，全城的屏幕都会收到通告，但不会说是什么权柄。全城热度上升。</summary>
        void QueueAbilityNotice()
        {
            S.abilityNotices++;
            int n = S.abilityNotices;
            pending.Enqueue(() =>
            {
                foreach (var d in GameData.Districts) S.AddHeat(d, 5);
                S.AddHeat(S.district, 5);
                S.pool += 500000;
                S.GainExposure(5);
                S.Log($"全城通告：候选人得到第 {n} 个权柄");
                string talk = n == 1 ? "热搜在问：「权柄是什么？」「他会变得更难杀吗？」"
                            : n <= 3 ? "论坛有人开了赌盘，赌他下一个权柄是什么。拾骨人的悬赏金额又涨了。"
                            : "已经没有人当它是玩笑了。好几个直播主同时开播：「今晚一定要找到他。」";
                var p = new Page { Title = "权柄 · 全城广播", Blocking = true,
                    Body = $"所有屏幕又一次同时亮起。\n【终夜通告】候选人马影彬，已获得第 {n} 个权柄。\n没有写是什么权柄。\n\n{talk}\n\n<color=#FFB84D>所有区热度 +5　你所在的区再 +5　暴露 +5\n继承物估值 +RM 500,000，现在是 {S.PoolText}</color>" };
                p.Choices.Add(new Choice("继续", Next));
                return p;
            });
        }

        public void UseAbility(string id)
        {
            if (Current != null && Current.Blocking) return;
            var a = GameData.Ability(id); if (a == null) return;
            if (Timing(a) == "对峙") { Toast = $"【{a.Name}】只能在对峙中发动。"; Changed?.Invoke(); return; }
            int left = UsesLeft(a);
            if (left == 0) { Toast = $"【{a.Name}】今天的次数用完了。"; Changed?.Invoke(); return; }
            string block = AbilityBlock(a);
            if (block != null) { Toast = $"【{a.Name}】现在用不了：{block}"; Changed?.Invoke(); return; }
            S.SetUse(UseKey(a), S.GetUse(UseKey(a)) < 0 ? 1 : S.GetUse(UseKey(a)) + 1);
            S.hideStreak = 0;
            float cost = 2f;
            var m = System.Text.RegularExpressions.Regex.Match(a.GhostCost, @"(\d+)");
            if (m.Success) cost = float.Parse(m.Groups[1].Value);
            S.ghost = Mathf.Min(100, S.ghost + cost);
            Advance(0.25f);
            var ch = new List<string> { $"鬼化 +{cost}%" };
            string extra; bool openMove;
            var fu = GameData.Fusions.FirstOrDefault(f => f.Id == a.Id);
            if (fu != null)
            {
                var pa = GameData.Abilities.FirstOrDefault(x => x.Name == fu.A); var pb = GameData.Abilities.FirstOrDefault(x => x.Name == fu.B);
                string e1 = pa != null ? ApplyAbility(pa, ch, out bool m1) : ""; string e2 = pb != null ? ApplyAbility(pb, ch, out bool m2) : "";
                m1 = false; openMove = false;
                extra = string.Join("\n", new[] { e1, e2 }.Where(x => !string.IsNullOrEmpty(x)));
            }
            else extra = ApplyAbility(a, ch, out openMove);
            nextCast = new CastInfo { name = a.Name, type = a.Type, rarity = a.Rarity, effect = a.Effect, lowSanity = S.sanity < 30 };
            S.Log($"使用 {a.Name}");
            if (openMove) { S.Save(); Show(AbilityMovePage(a)); return; }
            string body = $"你用了【{a.Name}】。\n\n{a.Effect}" + (string.IsNullOrEmpty(extra) ? "" : "\n\n" + extra);
            Done(a.Name, body, ch);
        }

        /// <summary>权柄次数：「每天 N 次」按夜计算，「整局一次」只能用一次。</summary>
        string UseKey(AbilityDef a) => a.Uses.Contains("整局") ? $"ab:{a.Id}" : $"ab:{a.Id}:{S.night}";

        public int UsesLeft(AbilityDef a)
        {
            int max = 1;
            var m = System.Text.RegularExpressions.Regex.Match(a.Uses ?? "", @"(\d+)\s*次");
            if (m.Success) max = int.Parse(m.Groups[1].Value);
            int used = Mathf.Max(0, S.GetUse(UseKey(a)));
            return Mathf.Max(0, max - used);
        }

        // ---------------- 死亡与结束 ----------------

        void LoseLamp(string why)
        {
            if (S.cheatDeath > 0)
            {
                S.cheatDeath--; S.wounds = 2;
                S.Log("多出来的那条命用掉了。");
                Done("没有死", why + "\n\n可是你又睁开了眼睛。权柄替你挡下了这一次。魂灯没有熄。", new List<string> { "多出来的那条命用掉了", "伤势 2/4" });
                return;
            }
            S.lamps--; S.deaths++; S.wounds = 1;
            S.Log("一盏魂灯熄灭。");
            if (S.lamps <= 0)
            {
                S.ended = true;
                var memo = GameState.LoadMemo(); memo.runs++; GameState.SaveMemo(memo);
                GameState.DeleteSave();
                var e = new Page { Title = "易主", Blocking = true,
                    Body = why + "\n\n三盏魂灯都灭了。\n杀你的人站起来，手机屏幕上的名字换成了他的。\n倒计时没有重来。现在轮到他被全城追杀。" };
                e.Choices.Add(new Choice("从第 1 夜重新开始（备忘录保留）", Boot));
                Show(e);
                return;
            }
            S.Save();
            var p = new Page { Title = "魂灯熄灭", Blocking = true,
                Body = why + $"\n\n你在原地醒过来。身上的伤合上了一半。\n还剩 {S.lamps} 盏魂灯。" };
            p.Choices.Add(new Choice("继续", Next));
            Show(p);
        }

        /// <summary>第 7 夜过去（第 8 夜 0:00）：苏棠的结果，和阿七的短信。游戏继续。</summary>
        Page AfterNight7Page()
        {
            S.flags.Add("第七夜过去");
            if (S.flags.Contains("陈砚线")) S.AddIntimacy("陈砚", 20);
            if (S.flags.Contains("救出苏棠")) S.AddIntimacy("苏棠", 10);
            bool saved = S.flags.Contains("救出苏棠"), chen = S.flags.Contains("陈砚线"), gaveUp = S.flags.Contains("放弃苏棠");
            string tail = saved && chen
                ? "苏棠睡着了，头靠在 Grab 的车窗上。\n你的手机亮了一下，是陈砚：「账本上那个人，我找了十二年。从明天开始，我们各走各的路。可是方向一样。」"
                : saved
                ? "你们坐在一间 24 小时 Mamak 档的最里面。苏棠捧着一杯 Milo ais，一直没喝。\n「他们一直问我，你是不是早就知道。」她看着你：「你是吗？」\n你答不出来。"
                : gaveUp
                ? "你没有去。\n凌晨，苏棠发来一张照片：她家的门上，被人用红漆写了你的名字。下面一行字：「我自己出来了。」\n之后，她再也没有回你消息。"
                : "天快黑的时候，苏棠被放了出来。她在特别事务署门口站了很久，打了一通电话给你。\n你看着屏幕上她的名字，一直响到停。";
            S.Log("第 7 夜过去。收到阿七的短信。");
            S.Save();
            var p = new Page { Title = "第 8 夜 · 陌生短信", Blocking = true, Image = "scene_chapter_end", Body = tail +
                "\n\n0:00。手机自己亮了。不是通告，是一条短信，来自一个没有显示的号码：\n「你不是第一个。我们会再联络你。——阿七」\n\n窗外，月亮比昨晚又圆了一点。还有 22 夜。" };
            p.Choices.Add(new Choice("继续", Next));
            return p;
        }

        // ---------------- 第 23 夜：背叛 ----------------

        Page BetrayalPage()
        {
            S.flags.Add("背叛之夜");
            bool F(string f) => S.flags.Contains(f);
            string body; var opts = new List<string>();
            if (F("出卖阿七位置") && F("认识阿七"))
            {
                body = "九点十五分，楼下的狗突然全部叫了起来。你从窗口往下看：黑色战术服，胸前挂着铜钱。是破煞组。\n你的手机亮了一下，是阿七：「你发过我的位置。现在扯平了。」";
                opts.Add("从后窗翻出去，回他：「扯平了。」（1 小时 · 进入「逃」）→ 成功：你在屋顶上跑了三条街。阿七回了一个字：「好。」阿七信任 +20 失败：你从雨棚上摔下来，还是逃掉了。伤势 +1 阿七信任 +10");
                opts.Add("用权柄把破煞组引去阿七那里（30 分钟 · 鬼化 +5）→ 他们的脚步声转向了巴生港。半小时后，热搜：#阿七重伤。标记「伤害过同伴」 阿七信任 -50");
                opts.Add("正面冲出去（15 分钟）→ 你一脚踹开门。对峙「pozhazu」");
            }
            else if (F("利用陈砚"))
            {
                body = "九点十五分，门被敲了三下。很轻，很有礼貌。\n带队的是陈砚。她站在门口，没有拔枪：「你偷看我手机那天，我就知道会有今天。」她身后的走廊站满了人。";
                opts.Add("对她说：「你只是在做你的工作。」（30 分钟 · 判定：说服）→ 成功：她看了你很久，侧身让开了一条路：「三分钟。」陈砚亲密度 +15 失败：她闭上眼睛：「对不起。」她身后的人冲了进来。对峙「pozhazu」");
                opts.Add("对她用权柄（15 分钟 · 鬼化 +8）→ 她倒在门口。你跨过她的身体的时候，她抓住了你的裤脚，又松开了。标记「伤害过同伴」 陈砚亲密度 -60");
                opts.Add("从后窗走（1 小时 · 进入「逃」）→ 成功：你沿着排水管滑下去。她没有追。失败：你落地的时候扭到脚，还是跑掉了。伤势 +1");
            }
            else if (F("毁掉阵图"))
            {
                body = "九点十五分，你身边的灯一盏一盏熄掉。地上有人用红绳拉了一个圈，把你围在中间。\n是守夜会的人。领头的人说：「林小姐说，你毁了她十二年的心血。」";
                opts.Add("打给林知微，跟她说你懂（30 分钟）→ 她在电话那头哭了：「我叫他们停。」红绳一根一根被收走。林知微信任 +20 搜查 -20");
                opts.Add("用权柄扯断红绳（15 分钟 · 鬼化 +5）→ 红绳断开的时候，你听见一声惨叫。其中一个人是林知微，她的手臂上多了一道很深的口子。标记「伤害过同伴」 林知微信任 -40");
                opts.Add("趁他们还没站好，冲出去（1 小时 · 进入「逃」）→ 成功：你撞开两个人，跑进了夜里。失败：红绳在你手臂上烫出一道印子，你还是跑掉了。伤势 +1");
            }
            else if (F("苏棠隐瞒") || F("出卖苏棠下落") || F("放弃苏棠") || (F("没付手术费") && S.GetIntimacy("苏棠") < 40))
            {
                body = "九点十五分，你听见楼梯上有很多脚步声。是老鬼的人。\n你的手机亮了一下，是苏棠：「对不起。我弟弟星期五要动手术。」";
                opts.Add("回她：「去帮他动手术。」然后从后门走（1 小时 · 进入「逃」）→ 成功：你从后巷跑掉了。她没有再回你。苏棠亲密度 +15 标记「苏棠出卖了你」 失败：你被铁管打中了肩膀，还是跑掉了。伤势 +1 苏棠亲密度 +10 标记「苏棠出卖了你」");
                opts.Add("先逃，然后去医院找她（2 小时 · 理智 -15）→ 你站在病房门口，看着她和她弟弟睡在一起。你最后什么都没做。可是她醒过来，看见了你的眼睛。苏棠亲密度 -40 标记「苏棠出卖了你」");
                opts.Add("正面冲出去（15 分钟）→ 楼梯很窄，一次只能上来一个。对峙「bounty」 标记「苏棠出卖了你」");
            }
            else
            {
                body = "九点十五分，你身边的人还在。出卖你的，是一个你几乎忘了的人。\n阿慧在公司群组发了一个定位，附了一句：「对不起，我的房贷。」拾骨人已经在楼下。";
                opts.Add("从后窗走（1 小时 · 进入「逃」）→ 成功：你在后巷甩掉了他们。失败：你被追了两条街，挨了几下才甩掉。伤势 +1");
                opts.Add("正面冲出去（15 分钟）→ 对峙「bounty」");
                opts.Add("回阿慧一句话（15 分钟 · 理智 +3）→ 你写：「我没有怪你。」然后你从后门走了。她没有回。");
            }
            if (F("今晚有人出卖你")) opts.Insert(0, "你早有准备：九点以前就换了地方（15 分钟 · 移动到别区）→ 他们扑了个空。你在另一区的街角，看着自己的手机慢慢暗下去。理智 +5");
            var p = new Page { Title = "第 23 夜 · 背叛", Blocking = true, Body = body, Image = "scene_betrayal" };
            foreach (var o in opts) p.Choices.Add(OptionChoice("betray", o));
            S.Log("第 23 夜：有人出卖了你。");
            return p;
        }

        // ---------------- 第 30 夜：月圆 ----------------

        /// <summary>第 30 夜 19:00 月亮升起：按你走过的路，给出能选的结局。</summary>
        void ChapterEnd()
        {
            S.Save();
            bool F(string f) => S.flags.Contains(f);
            int su = S.GetIntimacy("苏棠"), chen = S.GetIntimacy("陈砚");
            var p = new Page { Title = "第 30 夜 · 月圆", Blocking = true, Image = "scene_full_moon",
                Body = "19:00。月亮从双子塔后面升起来，又大又圆。整座城的人都在抬头。\n所有手机同时震动。通告最后一次更新：\n【终夜通告】时间到。\n\n你的指尖先冷下去。你知道，接下来的几分钟，是你最后一次能自己选。" };
            bool rewrite = F("读完条文") && F("降头契纸") && F("马六甲账簿") && F("见到父亲") && S.GetIntimacy("林知微") >= 50;
            if (rewrite) p.Choices.Add(new Choice("带着契纸和账簿，走进规约屋", () => Show(EndingPage(
                !F("伤害过同伴") && !F("出卖阿七位置") && !F("杀了阿七") ? "终夜之后" : "规约改写")), "改写最后一条"));
            if (F("父亲愿意代偿") && !F("人质死了")) p.Choices.Add(new Choice("让父亲替你", () => Show(EndingPage("父债子偿")), "血亲代偿"));
            if (su >= 80 || chen >= 80)
            {
                string who = su >= chen ? "苏棠" : "陈砚";
                p.Choices.Add(new Choice($"请{who}亲手结束这一切", () => Show(EndingPage("托付:" + who)), "在变成鬼之前"));
                if (S.ghost >= 60) p.Choices.Add(new Choice($"握住{who}的手，不放", () => Show(EndingPage("红烛:" + who)), "一起走"));
            }
            if (F("和阿七结盟") && !F("杀了阿七")) p.Choices.Add(new Choice("去找阿七", () => Show(EndingPage("双生")), "两个变成一个"));
            if (F("订好了船")) p.Choices.Add(new Choice("上船，离开这个国家", () => Show(EndingPage("渡海")), "违反条文"));
            if (F("答应老鬼") && !F("老鬼了结")) p.Choices.Add(new Choice("让老鬼动手", () => Show(EndingPage("易主:老鬼")), "你答应过他"));
            if (F("自首")) p.Choices.Add(new Choice("在特别事务署的白房间里，等陈砚进来", () => Show(EndingPage("易主:陈砚")), "你履行了交易"));
            p.Choices.Add(new Choice("闭上眼睛，撑下去", () => Show(EndingPage(S.ghost < 50 && S.sanity > 40 ? "人形之鬼" : "厉鬼降世")),
                $"鬼化 {S.ghost:0}% · 理智 {S.sanity}"));
            Show(p);
        }

        Page EndingPage(string key)
        {
            S.ended = true;
            string who = key.Contains(":") ? key.Split(':')[1] : "";
            string name = key.Split(':')[0];
            string body = name switch
            {
                "人形之鬼" => "冷从指尖一直走到心口，然后停住了。\n你睁开眼睛。月亮还在，人群还在，你也还在。\n你的影子慢了半秒，你的手不再暖了，可是你记得你自己的名字，记得苏棠的电话，记得阿嫲店门口的风铃。\n通告从所有屏幕上消失了。第二天，热搜第一是：#他还活着吗。\n你还活着。只是不完全是人了。",
                "厉鬼降世" => "冷一直往上爬，爬过心口，爬进眼睛。\n你听见很多人在叫你的名字，近的，远的，三代以前的。你想回答，可是你已经不记得哪一个才是你。\n那一夜，吉隆坡所有的灯同时熄灭了三分钟。\n灯再亮起来的时候，街上多了一样东西。它不会死，也不会停。",
                "易主" when who == "老鬼" => "老鬼来得很准时。他手里拿着那串铜钱，跪在你面前，像在拜神。\n「谢谢你。」他说。\n最后一分钟，他动手了。\n你没有变成鬼。他也没有。规约屋里，「马」那个抽屉合上了，旁边多了一个新的抽屉，写着他的名字。\n第二年中元，所有屏幕亮起来，通告上是一张瘦高的中年男人的照片。\n你的家人每个月都收到一笔钱，一直到很多年以后。",
                "易主" => "白房间里没有窗。陈砚进来的时候，没有带枪，只带了一把很旧的刀。\n「十二年前，我没有救到林知远。」她说：「今天，我也救不了你。」\n她的手在抖。你握住她的手，帮她稳住。\n第二年中元，通告上是陈砚的照片。特别事务署宣布，她「下落不明」。",
                "托付" => $"你把刀交到{who}手里。\n「你答应过我的。」你说。\n{who}哭得说不出话。月亮升到最高的时候，她闭上眼睛。\n你没有变成鬼。你只是一个人，在一个很爱你的人怀里，安静地走了。\n第二年中元，通告亮起来，上面是{who}的名字。她没有逃。她说，这一次，轮到她了。",
                "红烛" => $"你没有放开{who}的手。\n规约屋的门在你们面前打开，里面点满了红蜡烛，摆着两张椅子。\n「这样，你就不是一个人了。」她说。\n月亮升到最高的时候，屋里的蜡烛一起灭了。\n后来，茨厂街的人说，每年中秋，后巷那扇门会亮一整夜，门后有两个人在说话。",
                "双生" => "阿七在码头等你。他的手很冷，和你一样冷。\n你们站在同一盏路灯下，影子慢慢叠在一起，分不出哪一个是谁。\n月亮升起来的时候，巴生港所有的船同时鸣笛。\n第二天，两条通告同时从屏幕上消失了。有人说，看见一个人走进海里，又走了出来。他的脸，一半像你，一半像阿七。",
                "渡海" => "船在七点整开出码头。你站在船尾，看着吉隆坡的灯一点一点变小。\n过了国境线的那一刻，你的手机最后一次亮起来：\n【条文】候选人已违反条文。\n冷从你的脚底一下子冲上来。\n第三天，印尼的渔民在海上找到那艘船。船上的人都在，都坐着，都看着同一个方向。没有一个人还活着。",
                "父债子偿" => "你在甲洞的工寮找到父亲的时候，他已经换上了一件很干净的衬衫。\n「阿彬，」他说，「这一次，让爸爸来。」\n月亮升起来的时候，冷没有落到你身上。它绕过你，落在他身上。\n你看着他的头发一根一根变黑，眼睛一点一点变冷。他最后对你笑了一下，走进了森林。\n你活下来了。每年中秋，甲洞森林的入口，都会有人看见一个很年轻的男人，站在那里，等一个人。",
                "规约改写" => "规约屋的抽屉一个一个打开。你把契纸、账簿和你自己的名字，一起放在柜台上。\n那条被烧掉一半的条文，终于看得清了：「候选人于月圆之夜，亲笔改写此约者，约改。」\n你拿起笔。你写：「此约到此为止。」\n笔尖划破纸的那一刻，整间屋子都在震。\n你没有变成鬼。可是你写下的那一笔，用掉了你很多东西：你的影子，你一部分的记忆，还有以后每一个中元，你都会听见很多人在叫你。\n林知微站在门外，等你出来。",
                "终夜之后" => "规约屋的抽屉一个一个打开。你把契纸、账簿和你自己的名字，一起放在柜台上。\n那个一直跟着你的小男孩站在柜台后面，第一次笑了：「你没有伤害过任何一个陪你走过来的人。阿嫲说，这样的人，可以改。」\n你写：「此约到此为止。所有被它收走的人，回家。」\n那一夜，甲洞的旧锡矿湖冒出很多泡泡。林知微在湖边，抱住了一个浑身湿透的年轻男人。\n小男孩牵着你的手，走到香烛店门口，松开，挥了挥手，不见了。\n天亮的时候，所有的屏幕都是黑的。\n三天后，你的手机亮了。是一条新的通告：「候选人马影彬，已获准进入。」",
                _ => "",
            };
            string title = name == "易主" ? "易主" : name;
            try { var memo = GameState.LoadMemo(); memo.runs++; if (!memo.endings.Contains(title)) memo.endings.Add(title); GameState.SaveMemo(memo); } catch { }
            S.Log("结局：" + title);
            S.Save();
            body += $"\n\n<color=#9AA5B1>—— 结局：{title} ——\n活过 {Mathf.Min(S.night, 30)} 夜　死过 {S.deaths} 次　鬼化 {S.ghost:0}%　罪孽 {S.sin}\n遇到事件 {S.seenEvents.Count} 个　继承物估值 {S.PoolText}\n苏棠亲密度 {S.GetIntimacy("苏棠")}　陈砚亲密度 {S.GetIntimacy("陈砚")}　林知微信任 {S.GetIntimacy("林知微")}　阿七信任 {S.GetIntimacy("阿七")}</color>" +
                    "\n\n<color=#E8C07D>—— 第一章 完 ——　第二章制作中。</color>";
            string endImg = name switch
            {
                "人形之鬼" => "end_human_ghost", "厉鬼降世" => "end_vengeful", "易主" => "end_inherited", "托付" => "end_entrust",
                "红烛" => "end_red_candle", "双生" => "end_twin", "渡海" => "end_sea", "父债子偿" => "end_father", _ => null,
            };
            var pg = new Page { Title = "结局 · " + title, Blocking = true, Body = body, Image = endImg };
            pg.Choices.Add(new Choice("回到标题", Boot));
            return pg;
        }

        void EndDemo(string body, List<string> changes)
        {
            S.ended = true; S.Save();
            var sb = new StringBuilder(body);
            sb.Append($"\n\n—— 试玩版结束 ——\n死亡 {S.deaths} 次　鬼化 {S.ghost:0}%　罪孽 {S.sin}　遇到事件 {S.seenEvents.Count} 个");
            sb.Append($"\n\n数据问题 {Rules.DataIssues.Count} 条（在「背包」页查看，也写进了 Console）");
            var p = new Page { Title = "第一幕结束", Blocking = true, Body = sb.ToString() };
            p.Choices.Add(new Choice("回到标题", Boot));
            Show(p);
        }

        public void Restart() { GameState.DeleteSave(); S = null; Boot(); }

        // ---------------- 工具 ----------------

        static string Hours(float h) => h <= 0 ? null : $"{h:0.#} 小时";
        static string Cut(string s, int n = 30) => s.Length > n ? s.Substring(0, n) + "…" : s;
        public static string HeatWord(int h) => h >= 67 ? "高" : h >= 34 ? "中" : "低";
    }
}
