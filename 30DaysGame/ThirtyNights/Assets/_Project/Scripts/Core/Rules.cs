using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;

namespace ThirtyNights
{
    /// <summary>
    /// 把表格里用文字写的选项（「做某事（1 小时 · 理智 -5）→ 结果」）变成数值变化。
    /// 这是试玩用的读法：读不懂的地方会记进「数据问题」，用来决定正式版的表格格式。
    /// </summary>
    public static class Rules
    {
        public static readonly List<string> DataIssues = new List<string>();
        static readonly HashSet<string> issueSet = new HashSet<string>();

        public static void Issue(string s)
        {
            if (issueSet.Add(s)) { DataIssues.Add(s); Debug.LogWarning("[数据问题] " + s); }
        }

        public class Outcome
        {
            public string Label;      // 按钮上的字
            public float Hours;
            public string Text;       // 结果文字
            public List<string> Changes = new List<string>();
            public bool? Success;     // 有判定时的结果
            public int Chance = -1;   // 成功率（%）
            public string MiniGame;   // 逃 / 藏 / null
            public bool Sleep;        // 这个选项算睡觉（不累积熬夜时间）
            public string EnterPlace; // 进入「X」
            public string MoveTo;     // 移动到X（"别区" = 随机另一个近的区）
            public float WaitUntil = -1; // 等到 HH:00
            public string Fight;      // 对峙「对手 id」
            public bool LeavePlace;   // 离开地点（回到街上）
            public string Event;      // 剧情「事件 id」：接着发生的主线事件
        }

        static readonly Regex HoursRx = new Regex(@"(\d+(?:\.\d+)?)\s*(小时|分钟)");
        static readonly Regex StatRx = new Regex(@"(所有区热度|苏棠亲密度|陈砚亲密度|林知微信任|阿七信任|支持者信任|亲密度|理智|体力|鬼化|暴露|罪孽|伤势|令吉|热度|搜查|信任)\s*([+\-－]\s*\d+)\s*(%?)");

        /// <summary>只读按钮上的字和耗时，不改数值。</summary>
        public static (string label, float hours) Preview(string option)
        {
            string head = option.Split('→')[0].Trim();
            var m = HoursRx.Match(head);
            float h = m.Success ? float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : DefaultHours(head);
            if (m.Success && m.Groups[2].Value == "分钟") h /= 60f;
            return (head, h);
        }

        static readonly Regex ParenRx = new Regex(@"[（(]([^（）()]*)[）)]\s*$");

        /// <summary>按钮用：动作本身一行，括号里的耗时和代价放第二行（用游戏里的时间算）。</summary>
        public static (string action, string cost) SplitLabel(string head, float hours, GameState s = null, string fullOption = null)
        {
            var label = SplitLabelInner(head, hours);
            if (s != null && fullOption != null)
            {
                var (type, pct) = Chance(fullOption, s);
                if (pct >= 0)
                {
                    string col = pct >= 70 ? "#8BC34A" : pct >= 40 ? "#E8C07D" : "#E57373";
                    string what = type == "风险" ? "不出事" : "成功率";
                    label.cost += $" · <color={col}>{what} {pct}%</color>";
                }
            }
            return label;
        }

        static readonly Regex HiddenEffectRx = new Regex(@"^(苏棠|支持者)?(理智|体力|罪孽|伤势|热度|搜查|暴露|亲密度|信任)\s*[+\-－]");

        static (string action, string cost) SplitLabelInner(string head, float hours)
        {
            var m = ParenRx.Match(head);
            string action = m.Success ? head.Substring(0, m.Index).Trim() : head;
            var parts = new List<string>();
            if (m.Success)
                foreach (var p in m.Groups[1].Value.Split('·'))
                {
                    var t = p.Trim();
                    if (t.Length == 0 || t == "无" || HoursRx.IsMatch(t)) continue;
                    t = Clean(t);
                    if (t.Length == 0) continue;
                    // 不剧透结果：理智、体力、热度、暴露、亲密度这些变化，按下去之后才知道
                    if (HiddenEffectRx.IsMatch(t)) continue;
                    parts.Add(t);
                }
            string time = hours <= 0 ? "马上" : hours < 1 ? $"花 {hours * 60:0} 分钟" : $"花 {hours:0.#} 小时";
            parts.Insert(0, time);
            return (action, string.Join(" · ", parts));
        }

        static float DefaultHours(string head)
        {
            if (head.Contains("移动")) return 1f;
            if (head.Contains("（无）") || head.Contains("(无)")) return 0.25f;
            return 1f;
        }

        public static Outcome Resolve(string option, GameState s, string sourceId)
        {
            var parts = option.Split(new[] { '→' }, 2);
            var o = new Outcome();
            (o.Label, o.Hours) = Preview(option);
            if (!HoursRx.IsMatch(parts[0]))
                Issue($"{sourceId}：选项没写耗时，按 {o.Hours} 小时算：「{Short(parts[0])}」");

            string result = parts.Length > 1 ? parts[1].Trim() : "";
            string head = parts[0];

            // 小游戏与判定：试玩版自动结算（正式版接「藏」「逃」小游戏）
            bool hasCheck = head.Contains("判定") || head.Contains("进入「逃」") || head.Contains("进入「藏」")
                            || head.Contains("风险") || result.Contains("成功：");
            if (head.Contains("进入「逃」")) o.MiniGame = "逃";
            else if (head.Contains("进入「藏」")) o.MiniGame = "藏";

            if (hasCheck)
            {
                var (_, pct) = Chance(option, s);
                o.Chance = pct;
                o.Success = Random.Range(0, 100) < pct;
            }

            // 有「成功：… 失败：…」时只取对应的一段
            string branch = result;
            int si = result.IndexOf("成功："), fi = result.IndexOf("失败：");
            if (si >= 0 && fi > si && o.Success.HasValue)
                branch = o.Success.Value ? result.Substring(si + 3, fi - si - 3) : result.Substring(fi + 3);
            else if (si >= 0 && fi < 0 && o.Success == false)
                branch = "没有成功。";
            else if (result.Contains("风险") || head.Contains("风险"))
            {
                if (o.Success == false) { branch += " 你中了埋伏。伤势 +1"; }
            }

            // 括号里的代价总会发生；结果里的变化只算选中的那一段
            Apply(head, s, o, sourceId);
            Apply(branch, s, o, sourceId);
            if (o.Success == false && !branch.Contains("伤势") && o.MiniGame != null)
            {
                s.wounds++; o.Changes.Add("伤势 +1");
            }

            Markers(head + " " + branch, s, o);

            // 选项里写了「睡」并且超过 2 小时，算作睡觉
            if (head.Contains("睡") && o.Hours >= 2f) { o.Sleep = true; o.Changes.Add("睡了一觉"); }

            if (head.Contains("暴露锁定") || branch.Contains("暴露锁定")) { s.exposure = Mathf.Max(s.exposure, 80); o.Changes.Add("暴露锁定"); }
            if (branch.Contains("解锁支持者")) Flag(s, "支持者");

            string prefix = o.Success.HasValue ? (o.Success.Value ? $"<color=#4FE0F0><b>【成功 · {o.Chance}%】</b></color>" : $"<color=#FF5A6A><b>【失败 · {o.Chance}%】</b></color>") : "";
            o.Text = prefix + (string.IsNullOrEmpty(branch) ? "……" : Clean(branch));
            return o;
        }

        static readonly Regex EnterRx = new Regex(@"进入「([^」]+)」");
        static readonly Regex WaitRx = new Regex(@"等到\s*(\d{1,2}):(\d{2})");
        static readonly Regex GearRx = new Regex(@"获得装备「([^」]+)」");
        static readonly Regex FlagRx = new Regex(@"标记「([^」]+)」");
        static readonly Regex UnflagRx = new Regex(@"取消「([^」]+)」");
        static readonly Regex FightRx = new Regex(@"对峙「([^」]+)」");
        static readonly Regex ClueRx = new Regex(@"获得【([^】]+)】线索");

        /// <summary>选项里的特殊标记：地点、移动、等待、装备、标记。</summary>
        public static Outcome ApplyMarkers(string text, GameState s) { var o = new Outcome(); Markers(text, s, o); return o; }

        static void Markers(string text, GameState s, Outcome o)
        {
            Match m;
            foreach (Match e in EnterRx.Matches(text))
            {
                var name = e.Groups[1].Value;
                if (name != "逃" && name != "藏") { o.EnterPlace = name; Flag(s, name); }
            }
            int mi = text.IndexOf("移动到");
            if (mi >= 0)
            {
                string rest = text.Substring(mi + 3).TrimStart();
                if (rest.StartsWith("别区")) o.MoveTo = "别区";
                else foreach (var d in GameData.Districts) if (rest.StartsWith(d)) { o.MoveTo = d; break; }
            }
            if ((m = WaitRx.Match(text)).Success) o.WaitUntil = int.Parse(m.Groups[1].Value) + int.Parse(m.Groups[2].Value) / 60f;
            foreach (Match g in GearRx.Matches(text))
                if (!s.gear.Contains(g.Groups[1].Value)) { s.gear.Add(g.Groups[1].Value); o.Changes.Add("获得 " + g.Groups[1].Value); }
            foreach (Match f in FlagRx.Matches(text)) Flag(s, f.Groups[1].Value);
            foreach (Match f in ClueRx.Matches(text)) { Flag(s, f.Groups[1].Value); o.Changes.Add("线索：" + f.Groups[1].Value); }
            foreach (Match f in UnflagRx.Matches(text)) s.flags.Remove(f.Groups[1].Value);
            if (text.Contains("离开地点")) o.LeavePlace = true;
            if ((m = FightRx.Match(text)).Success) o.Fight = m.Groups[1].Value;
            if ((m = Regex.Match(text, @"剧情「([^」]+)」")).Success) o.Event = m.Groups[1].Value;
            if (text.Contains("留下你所有的令吉") && s.ringgit > 0) { o.Changes.Add($"令吉 -{s.ringgit}"); s.ringgit = 0; }
        }

        static readonly Regex CheckRx = new Regex(@"判定：\s*([^\s·（）()→，。]+)");

        /// <summary>
        /// 判定的种类和成功率（%）。每种判定看不同的数值，按下去之前就显示给玩家。
        /// 没有判定时返回 (null, -1)。
        /// </summary>
        public static (string type, int pct) Chance(string option, GameState s)
        {
            string head = option.Split('→')[0];
            string result = option.Contains("→") ? option.Substring(option.IndexOf('→')) : "";
            int heat = s.GetHeat(s.district);
            bool hasGearDisguise = s.gear.Contains("鸭舌帽和口罩") || s.gear.Contains("外卖制服") || s.gear.Contains("假身份证");
            string type; float p;

            if (head.Contains("进入「逃」"))
            { type = "逃"; p = s.chaseBonus + 55 + (s.stamina - 50) * 0.3f - s.wounds * 10 - heat * 0.2f; }
            else if (head.Contains("进入「藏」"))
            { type = "藏"; p = s.chaseBonus + 65 - s.exposure * 0.3f - heat * 0.2f + (string.IsNullOrEmpty(s.place) ? 0 : 10); }
            else
            {
                var m = CheckRx.Match(head);
                type = m.Success ? m.Groups[1].Value : (head.Contains("风险") ? "风险" : (head.Contains("判定") || result.Contains("成功：") ? "运气" : null));
                if (type == null) return (null, -1);
                switch (type)
                {
                    case "体力": p = 40 + s.stamina * 0.4f - s.wounds * 10; break;
                    case "伪装": p = (s.Raining || s.weather == "雾" ? 10 : 0) + 75 - s.exposure * 0.5f - heat * 0.2f + (hasGearDisguise ? 15 : 0); break;
                    case "说服": p = 50 + (s.sanity - 50) * 0.3f - s.sin * 3; break;
                    case "理智": p = 30 + s.sanity * 0.55f; break;
                    case "投掷": p = 45 + (s.stamina - 50) * 0.2f - s.wounds * 8; break;
                    case "风险": p = 70 - heat * 0.3f - s.exposure * 0.2f; break;
                    default:     p = 60 - s.exposure * 0.2f - s.wounds * 8; break;
                }
            }
            if (s.awakeHours > 24) p -= 10; // 超过 24 小时没睡
            return (type, Mathf.Clamp(Mathf.RoundToInt(p), 5, 95));
        }

        static readonly Regex NeedRx = new Regex(@"^【需要:([^】]+)】");
        static readonly Regex PayRx = new Regex(@"令吉\s*-\s*(\d+)");

        /// <summary>选项开头的【需要:X】：要有这个标记或装备才会出现。</summary>
        public static bool Requirement(ref string option, GameState s)
        {
            var m = NeedRx.Match(option);
            if (m.Success)
            {
                option = option.Substring(m.Length).Trim();
                foreach (var part in m.Groups[1].Value.Split('&'))
                {
                    bool neg = part.StartsWith("!"); string need = neg ? part.Substring(1) : part;
                    bool has = s.flags.Contains(need) || s.gear.Contains(need);
                    if (has == neg) return false;
                }
            }
            string head = option.Split('→')[0];
            // 选项要用某个权柄（【断影】、【灭灯】或【杂讯】）：身上没有就不出现
            var names = new List<string>();
            foreach (Match a in AbilityRx.Matches(head)) names.Add(a.Groups[1].Value);
            if (names.Count > 0)
            {
                if (!names.Exists(n => s.abilities.Exists(id => GameData.Ability(id)?.Name == n))) return false;
                foreach (var n in names)
                    if (!GameData.Abilities.Exists(x => x.Name == n)) Issue($"选项要用的权柄【{n}】不在权柄表里");
            }
            // 选项要用某样东西：没有就不出现
            foreach (var item in NeededItems)
                if (head.Contains("需要" + item) && !s.gear.Contains(item)) return false;
            return true;
        }

        static readonly Regex AbilityRx = new Regex(@"【([^】:]+)】");
        static readonly string[] NeededItems = { "干净手机", "旧手提电脑", "长铁钉", "外卖制服" };

        static readonly Regex HideRx = new Regex(@"\s*(离开地点|剧情「[^」]*」|对峙「[^」]*」|标记「[^」]*」|取消「[^」]*」|获得装备「[^」]*」|进入「(?!逃|藏)[^」]*」|移动到\s*(别区|Bangsar South|KLCC·武吉免登|茨厂街|秋杰路|巴生港|八打灵再也|甲洞森林)|等到\s*\d{1,2}:\d{2})");

        /// <summary>给玩家看的文字：拿掉只给程序读的标记。</summary>
        public static string Clean(string text) => string.IsNullOrEmpty(text) ? text : HideRx.Replace(text, "").Replace(" ·  · ", " · ").Trim();

        /// <summary>括号里写的花费；钱不够就不能选。</summary>
        public static int Price(string option)
        {
            var m = PayRx.Match(option.Split('→')[0]);
            return m.Success ? int.Parse(m.Groups[1].Value) : 0;
        }

        public static Outcome ApplyText(string text, GameState s, string sourceId)
        {
            var o = new Outcome();
            Apply(text, s, o, sourceId);
            return o;
        }

        static void Apply(string text, GameState s, Outcome o, string sourceId)
        {
            bool dirty = false, bigDirty = false;
            foreach (Match m in StatRx.Matches(text))
            {
                string key = m.Groups[1].Value;
                int v = int.Parse(m.Groups[2].Value.Replace(" ", "").Replace("－", "-").Replace("+", ""));
                switch (key)
                {
                    case "理智": s.sanity = Mathf.Clamp(s.sanity + v, 0, 100); break;
                    case "体力": s.stamina = Mathf.Clamp(s.stamina + v, 0, 100); break;
                    case "鬼化": s.ghost = Mathf.Clamp(s.ghost + v, 0, 100); break;
                    case "罪孽": s.sin += v; break;
                    case "伤势": s.wounds = Mathf.Clamp(s.wounds + v, 0, 4); break;
                    case "令吉":
                    s.ringgit = System.Math.Max(0, s.ringgit + v);
                    if (v <= -50 && s.payouts > 0) { s.exposure = System.Math.Min(100, s.exposure + 3); dirty = true; }
                    if (v <= -1000 && s.payouts > 0) { s.exposure = System.Math.Min(100, s.exposure + 5); foreach (var d in GameData.Districts) s.AddHeat(d, 3); bigDirty = true; }
                    break;
                    case "热度": s.AddHeat(s.district, v); break;
                    case "所有区热度": foreach (var d in GameData.Districts) s.AddHeat(d, v); break;
                    case "搜查": s.search = Mathf.Clamp(s.search + v, 0f, 100f); break;
                    case "暴露" when v > 0 && s.ShieldOn:
                        o.Changes.Add("暴露没有上升（权柄）"); continue;
                    case "暴露":
                        // 事件表用 ±1 这种「级」，剧本用 ±10 这种「点」。试玩版：小数字按一级 = 15 点
                        if (Mathf.Abs(v) <= 3) { Issue($"{sourceId}：暴露用了「级」({v})，剧本用「点」，两种写法要统一"); v *= 15; }
                        s.exposure = Mathf.Clamp(s.exposure + v, 0, 100); break;
                    case "苏棠亲密度": s.AddIntimacy("苏棠", v); break;
                    case "陈砚亲密度": s.AddIntimacy("陈砚", v); break;
                    case "林知微信任": s.AddIntimacy("林知微", v); break;
                    case "阿七信任": s.AddIntimacy("阿七", v); break;
                    case "支持者信任": s.AddIntimacy("支持者", v); break;
                    case "亲密度":
                    case "信任":
                        string who = text.Contains("苏棠") ? "苏棠" : "其他";
                        if (who == "其他") Issue($"{sourceId}：「{key}」没写是谁的");
                        s.AddIntimacy(who, v); break;
                }
                o.Changes.Add($"{key} {(v >= 0 ? "+" : "")}{v}{(key == "搜查" ? "%" : m.Groups[3].Value)}");
            }
            if (dirty) o.Changes.Add("脏钱留下转账记录：暴露 +3");
            if (bigDirty) o.Changes.Add("大额转账被全城盯上：暴露 +5，所有区热度 +3");
        }

        static void Flag(GameState s, string f) { if (!s.flags.Contains(f)) s.flags.Add(f); }

        // ---------------- 事件触发条件 ----------------

        public static bool EventAvailable(EventDef e, GameState s)
        {
            if (s.seenEvents.Contains(e.Id)) return false;
            if (s.night < e.NightMin || s.night > e.NightMax) return false;
            if (!InTimeWindow(e.Time, s.hour, e.Id)) return false;
            if (!InRegion(e.Region, s.district)) return false;
            return ConditionMet(e.Condition, s, e.Id);
        }

        static bool InTimeWindow(string w, float hour, string id)
        {
            if (string.IsNullOrEmpty(w) || w == "任意") return true;
            var m = Regex.Match(w, @"(\d+):\d+\s*[–\-~]\s*(\d+):\d+");
            if (!m.Success) { Issue($"{id}：看不懂时间「{w}」"); return true; }
            int a = int.Parse(m.Groups[1].Value), b = int.Parse(m.Groups[2].Value);
            return a < b ? hour >= a && hour < b : hour >= a || hour < b;
        }

        static bool InRegion(string r, string district)
        {
            if (string.IsNullOrEmpty(r) || r == "任意") return true;
            foreach (var part in r.Split('/'))
                if (district.Contains(part.Trim()) || part.Trim().Contains(district)) return true;
            return false;
        }

        static readonly Dictionary<string, int> Level = new Dictionary<string, int> { { "低", 1 }, { "中", 34 }, { "高", 67 } };

        static bool ConditionMet(string c, GameState s, string id)
        {
            if (string.IsNullOrEmpty(c) || c == "无") return true;
            Match m;
            if ((m = Regex.Match(c, @"暴露\s*[≥>=]+\s*(低|中|高)")).Success) return s.exposure >= Level[m.Groups[1].Value];
            if ((m = Regex.Match(c, @"鬼化\s*[≥>=]+\s*(\d+)")).Success) return s.ghost >= int.Parse(m.Groups[1].Value);
            if ((m = Regex.Match(c, @"伤势\s*[≥>=]+\s*(\d+)")).Success) return s.wounds >= int.Parse(m.Groups[1].Value);
            if ((m = Regex.Match(c, @"(\S+?)亲密度\s*[≥>=]+\s*(\d+)")).Success) return s.GetIntimacy(m.Groups[1].Value) >= int.Parse(m.Groups[2].Value);
            if ((m = Regex.Match(c, @"连续\s*(\d+)\s*小时未睡")).Success) return s.awakeHours >= int.Parse(m.Groups[1].Value);
            if ((m = Regex.Match(c, @"([AG]\d+)\s*后")).Success) return s.seenEvents.Contains(m.Groups[1].Value);
            if ((m = Regex.Match(c, @"标记「([^」]+)」")).Success) return s.flags.Contains(m.Groups[1].Value);
            if (c.Contains("第一次广播后")) return s.flags.Contains("第一次广播");
            if (c.Contains("直播围猎后")) return s.doneScenes.Contains("n5_live");
            if (c.Contains("已解锁支持者")) return s.flags.Contains("支持者");
            Issue($"{id}：看不懂条件「{c}」，当作不满足");
            return false;
        }

        public static string FillSlots(string text, GameState s)
        {
            if (string.IsNullOrEmpty(text)) return text;
            text = text.Replace("{区域}", s.district);
            if (text.Contains("{人质}"))
                text = text.Replace("{人质}", s.flags.Contains("放弃苏棠") || s.flags.Contains("苏棠出卖了你") ? "你的同事阿慧" : "苏棠");
            text = text.Replace("{广播区}", string.IsNullOrEmpty(s.lastBroadcast) ? s.district : s.lastBroadcast);
            if (text.Contains("{别区}"))
            {
                var others = new List<string>(GameData.Districts); others.Remove(s.district);
                text = text.Replace("{别区}", others[UnityEngine.Random.Range(0, others.Count)]);
            }
            return Regex.Replace(text, @"\{[^:{}]+:([^{}]+)\}", "$1");
        }

        static string Short(string t) => t.Length > 24 ? t.Substring(0, 24) + "…" : t;
    }
}
