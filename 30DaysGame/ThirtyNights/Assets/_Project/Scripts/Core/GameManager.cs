using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace ThirtyNights
{
    public class Choice
    {
        public string Label; public string Sub; public Action Act; public bool Enabled = true; public string Style; public string Cost;
        public Choice(string label, Action act, string sub = null) { Label = label; Act = act; Sub = sub; }
    }

    /// <summary>屏息小游戏：心跳落在绿色时按，按中 need 次过关，按错 misses 次失败。</summary>
    public class BreathInfo { public int need = 3, misses = 3; public float speed = 1f, zone = 0.26f, minZone = 0.12f, accel = 0f; public string who; }

    public class Page
    {
        public string Title; public string Body; public List<Choice> Choices = new List<Choice>();
        public string Image; public bool Portrait; public BreathInfo Breath; public bool IsTitle; public string Notice;
        /// <summary>一行一张模型图 + 一段字（图鉴、人物）。img：「h:猎人种类」或「n:人名」，空字串就不放图。</summary>
        public List<(string img, string text)> Rows;
        /// <summary>弹窗：画面变暗，卡片盖在地图上（事件用）。Kicker 是标题上面那一行小字。</summary>
        public bool Modal; public string Kicker;
    }

    /// <summary>
    /// 新玩法：每一夜 = 手机剧情 → 吉隆坡（或外州）棋盘上的追逐 → 安全屋或露宿。
    /// 你走一步，猎人走一步。鬼眼、献祭感官、偷袭、改写契约。
    /// </summary>
    public class GameManager
    {
        public GameState S;
        public Page Current;
        public event Action Changed;
        public string Toast;
        public GameState.Memo Memo;
        System.Random rng = new System.Random();
        Hunter catcher;
        public string CatcherType => catcher?.type ?? "bounty";
        /// <summary>测试用：网址带 ?night=16 时直接从那一夜开新局（只给自己测试，不影响正式玩法）。</summary>
        public void DebugNight(int n)
        {
            NewGame();
            S.night = Mathf.Clamp(n, 1, 30); S.map = "kl"; S.node = 0;
            StartNight();
        }

        /// <summary>测试用：网址带 ?breathtest 时直接打开屏息小游戏。</summary>
        public void DebugBreath()
        {
            if (S == null) NewGame();
            S.phase = "board";
            StartCatch(new Hunter { type = "pozhazu", name = "破煞组", at = S.node });
        }

        MapDef liveMap; string liveKey;
        /// <summary>今晚的地图：开放了哪些地点、哪几条路被封、多了哪几条路、外州用哪种连法。</summary>
        public MapDef Map
        {
            get
            {
                var b = GameData.Map(S.map);
                int act = b.nodes.Count(n => S.night >= n.unlock);
                string key = S.map + "|" + S.layout + "|" + act + "|" + string.Join(",", S.closedEdges) + "|" + string.Join(",", S.extraEdges);
                if (liveMap != null && key == liveKey) return liveMap;
                liveKey = key; liveMap = BuildLive(b); return liveMap;
            }
        }
        /// <summary>给 3D 棋盘判断要不要重盖场景。</summary>
        public string MapKey { get { var _ = Map; return liveKey + "|" + DarkTier + "|" + S.weather + "|" + (S.Has("苏棠出卖") ? 1 : 0); } }
        /// <summary>城市越来越黑：0 正常，1（第 10 夜起）路灯灭一半，2（第 20 夜起）只剩几盏。</summary>
        public int DarkTier => S.night >= 20 ? 2 : S.night >= 10 ? 1 : 0;
        public int ActiveCount => Enumerable.Range(0, Map.nodes.Length).Count(i => Map.On(i));

        MapDef BuildLive(MapDef b)
        {
            var on = b.nodes.Select(n => S.night >= n.unlock).ToArray();
            int[][] es = b.edges;
            if (b.layouts != null && S.layout > 0 && S.layout <= b.layouts.Length) es = b.layouts[S.layout - 1];
            if (b.ferry != null && S.night % 2 == 0) es = es.Concat(b.ferry).ToArray();   // 渡轮只在双数夜开
            var baseE = es.Where(e => on[e[0]] && on[e[1]]).ToArray();
            var closed = baseE.Where(e => S.closedEdges.Contains(GameState.TrapKey(e[0], e[1]))).ToArray();
            var extra = S.extraEdges.Select(k => new[] { k / 100, k % 100 }).Where(e => e[0] < on.Length && e[1] < on.Length && on[e[0]] && on[e[1]]).ToArray();
            return new MapDef
            {
                id = b.id, name = b.name, rule = b.rule, nodes = b.nodes, station = b.station, layouts = b.layouts,
                edges = baseE.Where(e => !closed.Contains(e)).Concat(extra).ToArray(),
                safeCandidates = b.safeCandidates.Where(i => on[i]).ToArray(),
                off = on.Select(x => !x).ToArray(), closed = closed, extra = extra,
            };
        }

        // ================= 今晚的城市：封路、临时通道、天气、流言 =================

        static readonly string[] Passers = { "卖椰浆饭的阿姨", "Grab 司机", "Mamak 档的 Boss", "收旧报纸的 Uncle", "便利店的夜班店员", "倒垃圾的清洁工" };

        void RollCity()
        {
            S.closedEdges.Clear(); S.extraEdges.Clear(); S.cityNews.Clear(); S.weather = ""; S.rumor = ""; S.rumorNode = -1;
            liveMap = null;
            var m = Map; bool kl = m.id == "kl";
            string N(int i) => m.Node(i).name;
            int changes = S.night <= 1 ? 0 : S.night <= 4 ? 1 : 1 + rng.Next(2); bool closedOne = false;
            for (int c = 0; c < changes; c++)
            {
                if (!closedOne && rng.Next(100) < 45)
                {
                    closedOne = true;   // 一夜最多封一条路
                    // 封路：不能把地图切断
                    var d0 = Bfs(S.node, null);
                    // 比较常封在你出门附近的近路上
                    foreach (var e in m.edges.OrderBy(e => Mathf.Min(d0[e[0]] < 0 ? 9 : d0[e[0]], d0[e[1]] < 0 ? 9 : d0[e[1]]) + rng.NextDouble() * 4))
                    {
                        if (e[0] == m.station || e[1] == m.station) continue;
                        int key = GameState.TrapKey(e[0], e[1]);
                        if (S.closedEdges.Contains(key) || S.extraEdges.Contains(Math.Min(e[0], e[1]) * 100 + Math.Max(e[0], e[1]))) continue;
                        S.closedEdges.Add(key); liveMap = null;
                        if (!Connected()) { S.closedEdges.Remove(key); liveMap = null; continue; }
                        string[] why = kl ? new[] { $"警察在{N(e[0])}到{N(e[1])}那段路设了路障", $"{N(e[0])}到{N(e[1])}那段路水灾，车都泡在水里", $"{N(e[0])}到{N(e[1])}今晚有夜市，整条路摆满了档口" }
                                          : new[] { $"{N(e[0])}到{N(e[1])}那段路塌方了", $"{N(e[0])}到{N(e[1])}有警察在查车" };
                        S.cityNews.Add("封路：" + why[rng.Next(why.Length)] + "。");
                        break;
                    }
                }
                else
                {
                    // 临时通道：本来要绕一格的两个地点，今晚直接连起来
                    var cand = new List<int[]>();
                    for (int a = 0; a < m.nodes.Length; a++)
                    {
                        if (!m.On(a)) continue;
                        var d = Bfs(a, null);
                        for (int b2 = a + 1; b2 < m.nodes.Length; b2++)
                            if (m.On(b2) && d[b2] == 2 && Mathf.Abs(m.Node(a).x - m.Node(b2).x) + Mathf.Abs(m.Node(a).y - m.Node(b2).y) < 0.75f) cand.Add(new[] { a, b2 });
                    }
                    if (cand.Count == 0) continue;
                    var pr = cand[rng.Next(cand.Count)];
                    S.extraEdges.Add(pr[0] * 100 + pr[1]); liveMap = null;
                    string[] how = kl ? new[] { $"地下排水渠今晚从{N(pr[0])}通到{N(pr[1])}", $"LRT 末班车今晚从{N(pr[0])}直达{N(pr[1])}", $"{N(pr[0])}和{N(pr[1])}之间的后巷今晚没上锁" }
                                      : new[] { $"{N(pr[0])}和{N(pr[1])}之间有一条小路", $"有渔船今晚从{N(pr[0])}开到{N(pr[1])}" };
                    S.cityNews.Add("新路：" + how[rng.Next(how.Length)] + "。");
                }
            }
            // 天气和突发
            if (S.night >= 3 && rng.Next(100) < 35)
            {
                int w = rng.Next(3);
                if (w == 0) { S.weather = "rain"; S.cityNews.Add("暴雨：雨声盖过了脚步声。猎人比较难发现你，。"); }
                else if (w == 1) { S.weather = "blackout"; S.cityNews.Add("停电：半个城市黑了。今晚少一间安全屋。"); }
                else { S.weather = "fireworks"; S.cityNews.Add("烟花：国足赢球，满城放烟花。猎人一开始都分了心，不知道你在哪。"); }
            }
            // 夜型：第 5 夜起，有时候今晚的规矩不一样
            S.nightType = "";
            if (S.night >= 5 && rng.Next(100) < 30)
            {
                int t = rng.Next(3);
                S.nightType = t == 0 ? "timed" : t == 1 ? "siege" : "move";
                S.cityNews.Add(t == 0 ? "限时夜：安全屋的门一开始就开着，可是只够你直接跑过去——绕路就会锁上。"
                             : t == 1 ? "死守夜：安全屋的门要再晚 2 步才开。你今晚多走 2 步，要在外面撑久一点。"
                             : "搬家夜：走到第 3 步的时候，安全屋会换地方。");
            }
            // 特别夜：主线固定 5 夜，规矩完全不一样
            S.special = "";
            if (kl && !Tutorial)
            {
                switch (S.night)
                {
                    case 6: S.special = "dark"; S.weather = "blackout"; S.nightType = ""; S.cityNews.Insert(0, "<b>特别夜 · 停电</b>：全城停电。你只看得到身边 2 格以内的猎人和他们的箭头。"); break;
                    case 12: S.special = "live"; S.nightType = ""; S.cityNews.Insert(0, "<b>特别夜 · 直播追猎</b>：有人在直播找你。每走 2 步，你的位置就被直播一次，所有猎人都知道你在哪。从背后扑倒直播者，直播就断了。"); break;
                    case 18: S.special = "rain"; S.weather = "rain"; S.nightType = ""; S.cityNews.Insert(0, "<b>特别夜 · 大雨</b>：无人机飞不起来，搜东西的声音被雨盖住。可是有两条路淹水了，走不过去。");
                        for (int k = 0, tries = 0; k < 2 && tries < 60; tries++)
                        {
                            var e = m.edges[rng.Next(m.edges.Length)];
                            if (e[0] == m.station || e[1] == m.station || !m.On(e[0]) || !m.On(e[1])) continue;
                            int key = GameState.TrapKey(e[0], e[1]); if (S.closedEdges.Contains(key)) continue;
                            S.closedEdges.Add(key); liveMap = null;
                            if (!Connected()) { S.closedEdges.Remove(key); liveMap = null; continue; }
                            S.cityNews.Add($"淹水：{N(e[0])}到{N(e[1])}那段路水淹到膝盖。"); k++;
                        }
                        break;
                    case 24: S.special = "lockcity"; S.nightType = ""; S.cityNews.Insert(0, "<b>特别夜 · 封城</b>：今晚没有安全屋。在城里撑满 11 步就算熬过去。每走 3 步，路障会把一个路口封起来。"); break;
                    case 29: S.special = "final"; S.nightType = ""; S.cityNews.Insert(0, "<b>特别夜 · 最后一夜</b>：你遇过的所有猎人今晚一起出来。信任你的人会替你挡下一个。"); break;
                }
            }
            // 流言：路人告诉你今晚哪里有猎人
            var dS = Bfs(S.node, null);
            var far = Enumerable.Range(0, m.nodes.Length).Where(i => m.On(i) && dS[i] >= 3).ToList();
            if (far.Count > 0 && S.night >= 2)
            {
                S.rumorNode = far[rng.Next(far.Count)];
                S.rumor = $"{Passers[rng.Next(Passers.Length)]}说：「我刚刚在{N(S.rumorNode)}看到几个人在问你的照片。」";
            }
        }

        bool Connected()
        {
            var m = Map; var d = Bfs(m.station, null);
            return Enumerable.Range(0, m.nodes.Length).All(i => !m.On(i) || d[i] >= 0);
        }

        string CityText()
        {
            var lines = new List<string>(S.cityNews);
            if (!string.IsNullOrEmpty(S.rumor)) lines.Add("流言：" + S.rumor);
            if (S.night == 8 && S.map == "kl") lines.Add("城市变大了：Bangsar 和八打灵再也今晚开始出现在地图上。");
            if (S.night == 15 && S.map == "kl") lines.Add("城市变大了：甲洞和巴生港也开始出现在地图上。");
            if (S.night == 10) lines.Add("路灯一盏一盏灭了。这座城市越来越黑。");
            if (Map.ferry != null) lines.Add(S.night % 2 == 0 ? "渡轮今晚有开：渡轮码头直达大桥桥头。" : "渡轮今晚停航。");
            if (S.night == 20) lines.Add("整条街只剩几盏路灯还亮着。");
            return lines.Count == 0 ? "" : "\n\n<b>今晚的城市</b>\n" + string.Join("\n", lines.Select(x => "· " + x));
        }

        // ================= 安全屋的门、「？」的类型 =================

        /// <summary>洞穴能不能躲：霹雳的洞，躲过一夜就会被记住。</summary>
        public bool CaveSafe(int i) => Map.Node(i).kind == "cave" && !(Map.id == "perak" && S.Has($"cave:{S.map}:{i}:used"));

        public int DoorAt => Tutorial ? 5 : S.nightType == "timed" ? 0 : Mathf.Max(1, (S.rewritten.Contains("steps") ? 5 : 7) + (S.nightType == "siege" ? 2 : 0) - S.doorBonus);
        public int TimedClose => S.timedClose;   // 限时夜：安全屋的距离 + 1 步之后门就锁上
        public bool DoorOpen(int i) => S.hasKey || (S.nightType == "timed" ? S.moves <= TimedClose : S.moves >= DoorAt);
        // 献祭的后遗症（献出那晚之后的 3 夜）
        public bool Deaf => S.night <= S.deafTo && !S.hearing;
        public bool Blind => S.night <= S.blindTo && !S.sight;
        public bool Numb => S.night <= S.numbTo && !S.touch;
        public string SenseLoss()
        {
            var l = new List<string>();
            if (Deaf) l.Add($"听觉失去：还有 {S.deafTo - S.night + 1} 夜（箭头一真一假）");
            if (Blind) l.Add($"视觉失去：还有 {S.blindTo - S.night + 1} 夜（只看得到 2 格）");
            if (Numb) l.Add($"触觉失去：还有 {S.numbTo - S.night + 1} 夜（不能偷袭，被抓只能屏息）");
            return l.Count == 0 ? null : string.Join("\n", l);
        }
        /// <summary>听觉：今晚连猎人的第二步也看得到（追你的那些）。</summary>
        public int Peek2(Hunter h)
        {
            if (!S.hearing || h.next < 0 || h.stun > 0) return -1;
            if (h.next2 >= 0) return h.next2;
            if (h.alert && h.lured < 0 && S.decoy < 0) { var p = PathTo(h.next, S.node, HunterBlocked(h)); return p.Count > 1 ? p[1] : -1; }
            return -1;
        }
        public bool CanWait => S != null && S.phase == "board" && Current == null && S.safes.Contains(S.node) && !DoorOpen(S.node) && S.steps > 0 && S.nightType != "timed";

        /// <summary>在锁着的门口等一步：猎人照样走，附近的猎人会看到你。</summary>
        public void Wait()
        {
            if (!CanWait) return;
            S.steps--; S.moves++; S.hour++; S.eye = false; S.peek = false;
            Log("你贴着门站着，数着自己的心跳。");
            if (HunterPhase()) return;
            AfterMove2(S.node);
        }

        public string QKind(int i) { var k = S.qkinds.FirstOrDefault(x => x.StartsWith(i + ":")); return k == null ? "letter" : k.Substring(k.IndexOf(':') + 1); }
        public static string QName(string k) => k switch { "shoe" => "多一步", "key" => "钥匙", "mask" => "口罩", "eye" => "看清", _ => "有人找你" };

        void RollQKinds()
        {
            S.qkinds.Clear();
            foreach (var i in S.qnodes)
            {
                int r = rng.Next(100);
                string k = r < 25 ? "shoe" : r < 50 ? "key" : r < 65 ? "mask" : r < 80 ? "eye" : "letter";
                if (k == "letter" || PendingEvent() != null && rng.Next(2) == 0) k = "letter";
                S.qkinds.Add(i + ":" + k);
            }
        }

        // ================= 事件连锁 =================

        static readonly Dictionary<string, string> FollowUp = new Dictionary<string, string>
        {
            { "Pontianak 支线", "P1" }, { "狂信徒线", "X1" }, { "守夜会线", "W1" }, { "拾骨人线", "J1" }, { "黑市线", "H1" },
        };
        static string ThreadOf(EventDef e)
        {
            var c = (e.Chain ?? "").Trim();
            if (c.Length == 0 || c == "无" || c == "教学") return null;
            if (c.Contains("黑市")) return "黑市线";
            if (c.Contains("苏棠背叛")) return "苏棠背叛线";
            if (c.Contains("苏棠")) return "苏棠线";
            if (c.Contains("祖母") || c.Contains("母亲") || c.Contains("主线线索") || c.Contains("真相")) return "真相";
            foreach (var k in new[] { "支持者线", "线人线", "拿督公", "Mamak 据点", "据点", "流浪狗", "因你而死的人线", "守夜会线", "拾骨人线", "狂信徒线", "Pontianak 支线", "中元知识" })
                if (c.Contains(k)) return k;
            return null;
        }
        static IEnumerable<string> NextIds(EventDef e) => Regex.Matches(e.Chain ?? "", @"\b[A-Z]\d{2,3}\b").Cast<Match>().Select(m => m.Value);
        static HashSet<string> followIds;
        /// <summary>只能当「后续」出现的事件（要先做过前面那件）。</summary>
        static bool IsFollowOnly(EventDef e)
        {
            if (followIds == null) followIds = new HashSet<string>(GameData.Events.SelectMany(NextIds).Concat(FollowUp.Values));
            return followIds.Contains(e.Id);
        }
        IEnumerable<EventDef> EventPool()
        {
            string act = S.night <= 7 ? "第一幕" : S.night <= 15 ? "第二幕" : S.night <= 23 ? "第三幕" : "第四幕";
            return GameData.Events.Where(e => S.night >= e.NightMin && S.night <= e.NightMax && !S.Has("ev:" + e.Id) &&
                (S.map != "kl" ? e.Pool == "外州" : (e.Pool == "通用" || e.Pool == act)) && (!IsFollowOnly(e) || S.pendingEvents.Contains(e.Id)));
        }
        EventDef PendingEvent() => EventPool().FirstOrDefault(e => S.pendingEvents.Contains(e.Id));
        /// <summary>地图上信封的说明：有后续在等你，就写是谁。</summary>
        public string LetterFrom()
        {
            var e = PendingEvent(); if (e == null) return null;
            var t = GameData.Events.Where(x => NextIds(x).Contains(e.Id) || (ThreadOf(x) is string tt && FollowUp.TryGetValue(tt, out var f) && f == e.Id)).Select(ThreadOf).FirstOrDefault(x => x != null) ?? ThreadOf(e);
            return t == null ? null : t.Replace("线", "").Replace(" 支", "").Replace("Mamak ", "") + "来信";
        }

        static readonly string[] Decline = { "不理", "离开", "走开", "不联络", "不回头", "赶走", "拒绝", "无视" };
        void AdvanceThread(EventDef ev, string opt, List<string> sum)
        {
            S.Flag("ev:" + ev.Id); S.pendingEvents.Remove(ev.Id);
            var t = ThreadOf(ev); if (t == null) return;
            if (Decline.Any(d => opt.Contains(d))) return;
            int n = S.AddThread(t);
            foreach (var id in NextIds(ev)) if (!S.pendingEvents.Contains(id) && !S.Has("ev:" + id)) S.pendingEvents.Add(id);
            if (FollowUp.TryGetValue(t, out var fu) && n == 1 && !S.Has("ev:" + fu)) S.pendingEvents.Add(fu);
            switch (t)
            {
                case "支持者线": if (n >= 2 && !S.Has("支持者")) { S.Flag("支持者"); sum.Add("支持者：之后有一次被抓时，他们会冲出来挡住猎人"); } break;
                case "线人线": if (n >= 2 && !S.Has("线人")) { S.Flag("线人"); sum.Add("线人：之后每夜开始时，他会告诉你有哪些猎人"); } break;
                case "拿督公": if (!S.Has("拿督公")) { S.Flag("拿督公"); sum.Add("拿督公：之后每夜第一次踩到降头陷阱，不会受伤"); } break;
                case "Mamak 据点": case "据点":
                    string den = S.map + ":" + S.node; if (!S.dens.Contains(den)) { S.dens.Add(den); sum.Add($"据点：{Map.Node(S.node).name}以后躲到天亮几乎不会被找到"); } break;
                case "流浪狗": if (!S.Has("狗")) { S.Flag("狗"); sum.Add("流浪狗跟着你了：猎人走到你隔壁时，它会低声叫"); } break;
                case "因你而死的人线": AddGhost(3); sum.Add("鬼化 +3"); if (n >= 3 && !S.Has("亡者")) { S.Flag("亡者"); sum.Add("他们会一直跟着你，直到最后"); } break;
                case "苏棠线": S.AddIntimacy("苏棠", 1); sum.Add("苏棠信任 +1"); break;
                case "苏棠背叛线": S.AddIntimacy("苏棠", -1); S.Flag("苏棠动摇"); sum.Add("苏棠信任 -1"); break;
                case "真相": S.clues++; sum.Add("一条关于阿嫲的线索"); if (S.clues % 3 == 0) { S.frags++; sum.Add("三条线索拼出了一张契约碎片"); } break;
                default: if (n >= 2 && !S.Has("done:" + t)) { S.Flag("done:" + t); S.frags++; sum.Add($"「{t.Replace("线", "").Replace(" 支", "")}」这条线走完了：契约碎片 +1"); } break;
            }
        }

        public bool IsLair(int i) => S.lairs.Contains(S.map + ":" + i);
        public bool Burnt(int i) => S.map == "kl" && i == 0 && S.Has("苏棠出卖");
        /// <summary>彭亨的雾：看不见，但听得到脚步声。</summary>
        public bool Heard(Hunter h) => h.alive && !Visible(h) && Map.id == "pahang" && Dist(S.node, h.at) <= 2;
        public void SetSeed(int seed) => rng = new System.Random(seed);
        void Push()
        {
            if (S != null && !S.ended && !Tutorial) S.Save();
            if (S != null && Current == null && S.phase == "board" && tipQueue.Count > 0) { var t = tipQueue.Dequeue(); ShowTip(t.title, t.body); return; }
            Changed?.Invoke();
        }

        // ================= 序章（新手教学）和说明卡 =================

        public bool Tutorial => S != null && S.map == "tutorial";
        static readonly string[] TutHints =
        {
            "序章 1/5　你刚收到终夜通告。点发亮的「茨厂街口」走一步——你走一步，猎人也走一步。路上的「？」可以拿东西。",
            "序章 2/5　看后巷那个猎人脚下的灰色箭头，指着巷尾：那是他下一步要去的地方，不要走过去。现在按下面的「搜一搜」：花 1 步翻这里，会发出声音。",
            "序章 3/5　五脚基那个猎人旁边写着「可扑倒」：他还没发现你，也没往你这边走。点「五脚基」，从背后扑倒他、抢他的东西。",
            "序章 4/5　安全屋要走够步数才开门（看地点下面的倒数）。走到「安全屋」门口。",
            "序章 5/5　门还锁着。按「在门口等」等一步，门就开了。",
        };
        static readonly int[] TutAllowed = { 1, -1, 3, 5, -1 };
        public string TutorialHint => Tutorial && S.phase == "board" && Current == null ? TutHints[Mathf.Clamp(S.tutStep, 0, TutHints.Length - 1)] : null;

        public void StartTutorial()
        {
            S = new GameState { map = "tutorial", night = 0, node = 0, phase = "board", steps = 9, hour = 21 };
            S.loadout.Clear(); S.cards.Clear(); S.maskCharges = 0; S.deafTo = S.blindTo = S.numbTo = -1;
            S.safes.Add(5); S.qnodes.Add(1); S.qkinds.Add("1:mask");
            S.hunters.Add(new Hunter { type = "bounty", name = "拾骨人", at = 4 });
            S.hunters.Add(new Hunter { type = "bounty", name = "拾骨人", at = 3 });
            S.tutStep = 0; S.log.Clear();
            Log("21:00　农历七月十五。全城的手机同时震了一下。");
            foreach (var h in S.hunters) h.next = ComputeNext(h);
            Current = null; Push();
        }

        void TutorialEnd()
        {
            Memo.tutDone = true; GameState.SaveMemo(Memo);
            var p = new Page { Title = "序章结束", Body = "你闪进安全屋，背靠着门喘气。\n\n<b>记住这几件事：</b>\n· 你走一步，猎人走一步。看箭头，不要走到他下一步要去的地方。\n· 每晚 9 步，一步一个小时；天亮前走进安全屋（门要走够步数才开）。\n· 凌晨 1 点以后，猎人会变多、变积极。\n· 问号、搜一搜、小事、黑市都能拿到东西；从背后扑倒猎人可以抢碎片。\n· 被抓时可以用碎片或口罩挣脱，不然就要屏住呼吸。\n· 天亮前没进安全屋，就只能露宿，可能被找到。\n\n之后遇到新东西，都会再跳一张小卡告诉你。" };
            p.Choices.Add(new Choice("开始第 1 夜", NewGameReal));
            p.Choices.Add(new Choice("回到标题", Boot));
            Show(p);
        }

        readonly Queue<(string title, string body)> tipQueue = new Queue<(string, string)>();
        /// <summary>第一次遇到某个系统：跳一张小卡（整个游戏只出现一次）。</summary>
        void Tip(string key, string title, string body)
        {
            if (Memo == null || Tutorial || Memo.tips.Contains(key)) return;
            Memo.tips.Add(key); GameState.SaveMemo(Memo);
            tipQueue.Enqueue((title, body));
        }
        void ShowTip(string title, string body)
        {
            var p = new Page { Title = title, Body = body };
            p.Choices.Add(new Choice("知道了", () => { Current = null; Push(); }));
            Current = p; Changed?.Invoke();
        }
        static readonly (string title, string body)[] HelpCards =
        {
            ("走路和箭头", "你走一步，所有猎人走一步。猎人脚下的箭头是他下一步要去的地方：红色是发现你的，灰色是在巡逻的。发现你的人会「一格、两格」交替追你：头上写「要冲了」的，下一步会一次走两格，扑向你走完之后的位置（第 1 夜要连追 3 步才会冲）。"),
            ("安全屋", "每晚只有一间安全屋，门要走够步数才开（地点下面有倒数）。拿到钥匙可以提早进去。天亮前没进去，就是露宿，可能被找到。"),
            ("上半夜、下半夜", "每晚 9 步（第 15 夜起 11 步），一步一小时。凌晨 1 点（第 4 步）以后，会多出猎人，所有猎人更积极往你那边靠。"),
            ("拿东西", "问号点、搜一搜、小事、流动黑市、苏棠和陈砚那里，都能拿到碎片、口罩、药、钥匙。搜一搜会发出声音，附近的猎人会过来看。"),
            ("扑倒猎人", "从背后走到没发现你的猎人身上，可以扑倒他：你能再走 2 步他都不会动，还可能抢到碎片或装备。正面撞上就会被抓。"),
            ("被抓", "被抓时可以捏碎一片碎片、或甩掉口罩挣脱；不然就玩屏息小游戏，失败生命 -1。"),
            ("阴视、献祭、鬼化", "阴视每晚一次，看得见藏起来的猎人和整晚的陷阱；献祭感官换今晚的强力效果，之后 3 夜要付代价。用鬼力会让鬼化上升，鬼化满了就变成厉鬼。"),
            ("权柄", "在安全屋的规约屋三选一拿权柄：付 1 片碎片，或者鬼化 +10。一局最多去 8 次，要想清楚拿什么。每晚最多带 3 样出门。很多权柄要站在对的地方（神龛、五脚基、巴刹……）才能用。两个配方权柄都有，可以融合。"),
            ("甩掉猎人", "追你的猎人每两步冲一次，看到「要冲了」就拐进岔路、用纸人或冲进安全屋。离他 4 格以上连续 2 步，他就会跟丢你。在巴刹、水边可以「掀翻摊子」：3 格内的猎人全被吸过去、也跟丢你，可是会发出很大的动静。"),
            ("求援", "苏棠、陈砚的信任到 4 以上，可以打电话求援（每晚一通，信任 -1）：苏棠帮你盯着全城的猎人，陈砚把特别事务署的人调走。"),
            ("契约", "契约碎片可以在安全屋改写血契条文，真的改变游戏规则。"),
        };
        void HelpPage()
        {
            var p = new Page { IsTitle = false, Title = "玩法说明", Body = string.Join("\n\n", HelpCards.Select(c => $"<b>{c.title}</b>\n{c.body}")) };
            p.Choices.Add(new Choice("重玩序章", StartTutorial));
            p.Choices.Add(new Choice("回到标题", Boot));
            Show(p);
        }
        void Show(Page p) { Current = p; Push(); }

        // ================= 开始 =================

        public void Boot()
        {
            GameData.Load();
            Memo = GameState.LoadMemo();
            var saved = GameState.LoadOrNull();
            var p = new Page { IsTitle = true, Title = "三十夜" };
            if (saved != null && !saved.ended)
                p.Choices.Add(new Choice($"继续　第 {saved.night} 夜", () => { S = saved; Resume(); }));
            p.Choices.Add(new Choice("新的一局", NewGame));
            p.Choices.Add(new Choice("玩法说明 · 序章", () => { S = null; HelpPage(); }));
            if (Memo.endings.Count > 0) p.Body = $"看过的结局：{Memo.endings.Count} / 6";
            S = null; Current = p; Changed?.Invoke();
        }

        void Resume()
        {
            if (S.phase == "board") { Current = null; Push(); }
            else if (S.phase == "rest") RestPage(true);
            else StartNight();
        }

        public void NewGame()
        {
            if (!Memo.tutDone)
            {
                var q = new Page { Title = "第一次玩？", Body = "先玩 3 分钟的序章，学会怎么躲猎人。序章不会死，随时可以跳过。" };
                q.Choices.Add(new Choice("玩序章", StartTutorial));
                q.Choices.Add(new Choice("跳过，直接开始", () => { Memo.tutDone = true; GameState.SaveMemo(Memo); NewGameReal(); }));
                S = null; Current = q; Changed?.Invoke(); return;
            }
            NewGameReal();
        }

        void NewGameReal()
        {
            GameState.DeleteSave();
            S = new GameState();
            foreach (var it in ItemIds) if (S.cards.Contains(it)) S.SetCharges(it, 3);
            Memo.checkpoint = ""; GameState.SaveMemo(Memo);
            NewGameIntro();   // 每一局都从头开始：只有三样基本的东西
        }

        void NewGameIntro()
        {
            var p = new Page { Title = "终夜通告", Image = "title_main",
                Notice = "【终夜通告】马影彬将于下一个月圆之夜化为厉鬼。在此之前，杀死他的人，将继承他的一切。",
                Body = "全吉隆坡的手机同时震了一下。\n\n你叫马影彬，二十七岁，在 Bangsar South 写代码。农历七月十五，中元节。从今晚开始，全城都在找你。\n\n" +
                       "每一夜，你在地图上走一步，猎人也走一步。红色箭头是发现你的猎人要走的方向，灰色虚线是还在巡逻的。\n" +
                       "天亮前走到安全屋，就能熬过这一夜。" };
            p.Choices.Add(new Choice("天黑了", StartNight));
            Show(p);
        }

        // ================= 每夜剧情（手机） =================

        void StartNight()
        {
            S.phase = "story";
            if (S.maxLife > 3) { S.maxLife = 3; S.life = Mathf.Min(S.life, 3); }   // 旧存档：生命上限改成 3
            RollCity();
            var nd = Resolve(GameData.Night(S.night));
            if (nd != null && nd.checkpoint) { Memo.checkpoint = JsonUtility.ToJson(S); GameState.SaveMemo(Memo); }
            if (nd == null) { BeginBoard(); return; }
            var p = new Page { Title = $"第 {S.night} 夜 · {nd.title}", Image = nd.image, Body = (string.IsNullOrEmpty(nd.from) ? "" : $"<b>{nd.from}</b>\n") + nd.text };
            p.Body += CityText();
            if (Lockdown) p.Body += "\n\n<color=#FF3B4E>你的暴露已经满了。吉隆坡今晚全城封锁，所有猎人一开始就知道你在哪。去富都车站坐夜车离开吧。</color>";
            if (nd.choices != null && nd.choices.Length > 0)
                foreach (var c in nd.choices)
                {
                    var cc = c;
                    if (!string.IsNullOrEmpty(cc.need) && cc.need.Contains("flag:") && !Cond(cc.need)) continue;
                    p.Choices.Add(new Choice(cc.text, () =>
                    {
                        string sum = ApplyEffect(cc.effect);
                        var r = new Page { Title = $"第 {S.night} 夜", Body = cc.result + (sum.Length > 0 ? $"\n\n<color=#8B93A3>{sum}</color>" : "") };
                        r.Choices.Add(new Choice("出门", BeginBoard));
                        Show(r);
                    }, ChoiceSub(cc.need, cc.effect)) { Enabled = Cond(cc.need) });
                }
            else
            {
                string sum = ApplyEffect(nd.effect);
                if (sum.Length > 0) p.Body += $"\n\n<color=#8B93A3>{sum}</color>";
                p.Choices.Add(new Choice("出门", BeginBoard));
            }
            p.Choices.Add(new Choice("人物", () => PeoplePage(() => Show(p)), "看你和每个人的关系、信任度") { Style = "plain" });
            Show(p);
        }

        /// <summary>剧情效果：「陈砚+1;flag:x;card:block;frag+1;ghost+5;exposure-10;life+1」</summary>
        string ApplyEffect(string eff)
        {
            if (string.IsNullOrEmpty(eff)) return "";
            var sum = new List<string>();
            foreach (var raw in eff.Split(';'))
            {
                var e = raw.Trim(); if (e.Length == 0) continue;
                if (e.StartsWith("flag:")) { S.Flag(e.Substring(5)); continue; }
                if (e.StartsWith("card:")) { var id = e.Substring(5); if (GainCard(id)) sum.Add($"获得道具「{GameData.Card(id).name}」"); continue; }
                if (e == "alert") { S.alertStart = true; sum.Add("今晚：一出门就被盯上"); continue; }
                if (e == "quiet") { S.tnQuiet = true; sum.Add("今晚：出门时没人发现你"); continue; }
                if (e == "near") { S.tnNear = true; sum.Add("今晚：安全屋近一点"); continue; }
                if (e == "traps") { S.tnTraps = true; sum.Add("今晚：看得见所有陷阱"); continue; }
                if (e == "losecard")
                {
                    var lost = S.cards.LastOrDefault(x => x != "decoy" && x != "glimpse" && x != "mask");
                    if (lost != null) { S.cards.Remove(lost); S.loadout.Remove(lost); sum.Add($"失去道具「{GameData.Card(lost).name}」"); }
                    continue;
                }
                var m = Regex.Match(e, @"^(.+?)([+-]\d+)$"); if (!m.Success) continue;
                string k = m.Groups[1].Value; int v = int.Parse(m.Groups[2].Value);
                switch (k)
                {
                    case "hunt": S.tnHunt += v; sum.Add(v < 0 ? "今晚：少一个猎人" : "今晚：多一个猎人"); break;
                    case "door": S.tnDoor += -v; sum.Add($"今晚：门早 {-v} 步开"); break;
                    case "frag": S.frags += v; sum.Add($"契约碎片 {v:+#;-#}"); break;
                    case "ghost": AddGhost(v); sum.Add($"鬼化 {v:+#;-#}"); break;
                    case "exposure": AddExposure(v); sum.Add($"暴露 {v:+#;-#}"); break;
                    case "life": v = Mathf.Max(v, -1); S.life = Mathf.Clamp(S.life + v, 0, S.maxLife); sum.Add($"生命 {v:+#;-#}"); break;
                    default: S.AddIntimacy(k, v); sum.Add($"{k} {(v > 0 ? "更信任你" : "离你更远")}"); break;
                }
            }
            return string.Join(" · ", sum.Select(Paint));
        }

        static readonly string[] ItemIds = { "decoy", "seal", "block", "bell" };   // 实体道具：有次数
        static readonly string[] Legacy = { "seal", "block", "bell", "bike", "copper" };
        public bool IsItem(string id) => ItemIds.Contains(id);
        /// <summary>权柄（鬼的力量）还是道具（实体的东西）。</summary>
        public string KindOf(string id) { var c = GameData.Card(id); return c == null ? "" : c.rarity == "装备" ? "装备" : c.pool || id == "glimpse" ? "权柄" : "道具"; }
        void UseCharge(string id)
        {
            if (!IsItem(id)) return;
            int n = S.Charges(id) - 1; S.SetCharges(id, n);
            if (n <= 0) { S.cards.Remove(id); S.loadout.Remove(id); Log($"<color=#8B93A3>「{GameData.Card(id).name}」用完了。</color>"); }
        }
        bool GainCard(string id)
        {
            if (GameData.Card(id) == null) return false;
            if (IsItem(id)) { bool had = S.cards.Contains(id); S.SetCharges(id, S.Charges(id) + 3); if (had) return true; }
            if (S.cards.Contains(id)) return false;
            S.cards.Add(id); if (S.loadout.Count < 3) S.loadout.Add(id);
            if (!Memo.cards.Contains(id)) { Memo.cards.Add(id); GameState.SaveMemo(Memo); }
            return true;
        }
        void AddGhost(int v) { S.ghost = Mathf.Clamp(S.ghost + v, 0, 100); }
        void AddExposure(int v) { S.exposure = Mathf.Clamp(S.exposure + v, 0, 100); }

        public bool Lockdown => S.map == "kl" && S.exposure >= 100;

        NightDef Resolve(NightDef nd)
        {
            if (nd == null || nd.alt == null || nd.alt.Length == 0) return nd;
            foreach (var a in nd.alt)
                if (Cond(a.cond))
                    return new NightDef { night = nd.night, title = nd.title, image = nd.image, checkpoint = nd.checkpoint,
                        from = a.from, text = a.text, effect = a.effect, choices = a.choices };
            return nd;
        }

        /// <summary>条件：「苏棠>=8」「frag>=1」「cards>3」「flag:x」「scene:id」「!…」，& 是而且，| 是或者。</summary>
        public bool Cond(string c)
        {
            if (string.IsNullOrEmpty(c)) return true;
            foreach (var any in c.Split('|'))
                if (any.Split('&').All(t => Term(t.Trim()))) return true;
            return false;
        }

        bool Term(string t)
        {
            if (t.Length == 0) return true;
            if (t[0] == '!') return !Term(t.Substring(1));
            if (t.StartsWith("flag:")) return S.Has(t.Substring(5));
            if (t.StartsWith("scene:")) return S.Has(t);
            var m = Regex.Match(t, @"^(.+?)(>=|<=|>|<|=)(-?\d+)$"); if (!m.Success) return false;
            string k = m.Groups[1].Value; int v = int.Parse(m.Groups[3].Value);
            int x = k == "frag" ? S.frags : k == "cards" ? S.cards.Count : k == "ghost" ? S.ghost : k == "exposure" ? S.exposure : k == "life" ? S.life : S.Intimacy(k);
            switch (m.Groups[2].Value) { case ">=": return x >= v; case "<=": return x <= v; case ">": return x > v; case "<": return x < v; default: return x == v; }
        }

        /// <summary>按钮上的小提示：只说方向，不写数字。</summary>
        static string HintText(string eff)
        {
            if (string.IsNullOrEmpty(eff)) return null;
            var good = new List<string>(); var bad = new List<string>();
            foreach (var raw in eff.Split(';'))
            {
                var e = raw.Trim(); if (e.Length == 0 || e.StartsWith("flag:")) continue;
                if (e.StartsWith("card:")) { good.Add("拿到东西"); continue; }
                switch (e)
                {
                    case "losecard": bad.Add("失去一样东西"); continue;
                    case "alert": bad.Add("一出门就被盯上"); continue;
                    case "quiet": good.Add("出门没人发现"); continue;
                    case "near": good.Add("安全屋更近"); continue;
                    case "traps": good.Add("看得见陷阱"); continue;
                }
                var m = Regex.Match(e, @"^(.+?)([+-]\d+)$"); if (!m.Success) continue;
                string k = m.Groups[1].Value; bool up = m.Groups[2].Value[0] == '+';
                switch (k)
                {
                    case "frag": (up ? good : bad).Add(up ? "契约碎片" : "花掉碎片"); break;
                    case "ghost": (up ? bad : good).Add(up ? "鬼气变重" : "鬼气变淡"); break;
                    case "exposure": (up ? bad : good).Add(up ? "暴露行踪" : "风声变小"); break;
                    case "life": good.Add("恢复体力"); break;
                    case "hunt": (up ? bad : good).Add(up ? "今晚猎人更多" : "今晚少一个猎人"); break;
                    case "door": good.Add("今晚门早开"); break;
                    default: (up ? good : bad).Add(up ? $"{k}会记得" : $"{k}会疏远"); break;
                }
            }
            var parts = new List<string>();
            if (good.Count > 0) parts.Add("<color=#7FD9A8>【收获】" + string.Join("、", good.Distinct()) + "</color>");
            if (bad.Count > 0) parts.Add("<color=#FF8A8A>【风险】" + string.Join("、", bad.Distinct()) + "</color>");
            return parts.Count == 0 ? null : string.Join("  ", parts);
        }
        static string ChoiceSub(string need, string eff)
        {
            string a = NeedText(need), b = null;   // 选项的奖励和效果不先写出来：选了之后才告诉玩家
            return a == null ? b : b == null ? a : a + "  " + b;
        }

        static string NeedText(string need)
        {
            if (string.IsNullOrEmpty(need)) return null;
            var m = Regex.Match(need, @"frag>=(\d+)"); if (m.Success) return $"需要 {m.Groups[1].Value} 张契约碎片";
            if (need.Contains("cards>")) return "需要一样开局之外的道具";
            return null;
        }

        /// <summary>结果小字上色：对你好的是绿色，坏的是红色，线索和道具是金色。</summary>
        static string Paint(string item)
        {
            if (string.IsNullOrEmpty(item)) return item;
            var m = Regex.Match(item, @"(生命|碎片|信任|鬼化|暴露|步)[^+\-]*([+-])\d+");
            if (m.Success)
            {
                bool up = m.Groups[2].Value == "+";
                bool badStat = m.Groups[1].Value == "鬼化" || m.Groups[1].Value == "暴露";
                return $"<color={(up != badStat ? "#4DE08A" : "#FF4D5A")}>{item}</color>";
            }
            if (item.Contains("失去")) return $"<color=#FF4D5A>{item}</color>";
            if (item.Contains("线索") || item.Contains("获得") || item.Contains("碎片") || item.Contains("：")) return $"<color=#FFD166>{item}</color>";
            return item;
        }

        static string EffText(string eff)
        {
            if (string.IsNullOrEmpty(eff)) return "";
            var parts = new List<string>();
            foreach (var e0 in eff.Split(';'))
            {
                var e = e0.Trim();
                switch (e)
                {
                    case "quiet": parts.Add("下一夜出门没人发现"); continue;
                    case "traps": parts.Add("下一夜看得见陷阱"); continue;
                    case "near": parts.Add("下一夜安全屋近一点"); continue;
                    case "alert": parts.Add("一出门就被盯上"); continue;
                }
                if (e.StartsWith("flag:") || e.StartsWith("card:") || e.StartsWith("msg:")) continue;
                var m = Regex.Match(e, @"^(\w+)([+-]\d+)$"); if (!m.Success) continue;
                string k = m.Groups[1].Value, v = m.Groups[2].Value;
                if (k == "hunt") { parts.Add(v.StartsWith("-") ? "少一个猎人" : "多一个猎人"); continue; }
                if (k == "door") { parts.Add("门早开"); continue; }
                parts.Add((k == "frag" ? "契约碎片 " : k == "ghost" ? "鬼化 " : k == "exposure" ? "暴露 " : k == "life" ? "生命 " : k + "信任 ") + v);
            }
            return string.Join("、", parts);
        }

        // ================= 住在地图上的人、每夜的委托 =================

        IEnumerable<SceneDef> AvailableScenes() => GameData.Scenes.Where(sc => !S.Has("scene:" + sc.id) && S.night >= sc.nightMin && S.night <= sc.nightMax
                                                                              && !S.seenTonight.Contains(sc.who) && Cond(sc.need));
        /// <summary>重来这一夜：回到今晚出门前，棋盘重新随机。</summary>
        public const int RetryMax = 3;
        public bool CanRetry => S != null && S.phase == "board" && !Tutorial && !string.IsNullOrEmpty(Memo.nightStart) && Current == null && S.retries < RetryMax;
        public void RetryNightMenu()
        {
            if (!CanRetry) return;
            var p = new Page { Title = $"第 {S.night} 夜 · 重来", Body = $"回到今晚出门的那一刻。\n\n生命、鬼化、暴露、碎片、道具都回到出门前的样子。猎人、安全屋、陷阱和今晚的事会重新安排，不会跟这一次一样。\n\n<color=#FF8A8A>代价：鬼化 +5。这一局还能重来 {RetryMax - S.retries} 次。</color>" };
            p.Choices.Add(new Choice("重来这一夜", () =>
            {
                var snap = JsonUtility.FromJson<GameState>(Memo.nightStart);
                if (snap == null) { Current = null; Push(); return; }
                int used = S.retries + 1;
                S = snap; S.retries = used; Current = null; AddGhost(5); if (CheckGhost()) return; BeginBoard(); Toast = $"第 {S.night} 夜 · 重新出门"; Push();
            }));
            p.Choices.Add(new Choice("继续这一夜", () => { Current = null; Push(); }) { Style = "plain" });
            Show(p);
        }

        public SceneDef SceneAt(int node) => S == null ? null : AvailableScenes().FirstOrDefault(sc => sc.map == S.map && sc.node == node && !(S.jobSkip && sc.id == S.jobScene));
        IEnumerable<HavenDef> ActiveHavens() => GameData.Havens.Where(h => h.map == S.map && S.Intimacy(h.who) >= h.trust && !(h.who == "苏棠" && S.Has("苏棠出卖")));
        /// <summary>地图上这个地点有谁（给界面画人和名字）。</summary>
        public string PersonAt(int node)
        {
            var sc = SceneAt(node); if (sc != null) return sc.who;
            var hv = ActiveHavens().FirstOrDefault(h => h.node == node); return hv?.who;
        }
        public string HavenName(int node) => ActiveHavens().FirstOrDefault(h => h.node == node)?.name;
        public int JobNode => S == null || S.jobDone || string.IsNullOrEmpty(S.jobText) ? -1 : S.jobMap == S.map ? S.jobNode : (S.jobMap != S.map && S.map == "kl" ? Map.station : -1);
        string TaskLine(string text, string reward, string kind)
        {
            string tag = TaskTag(kind); string r = EffText(reward) is string et && et.Length > 0 ? et : (reward != null && reward.Contains("剧情") ? reward : (reward != null && reward.Contains("flag:") ? "剧情线索" : ""));
            return (tag.Length > 0 ? $"<color=#C9A0FF>[{tag}]</color> " : "") + text + (string.IsNullOrEmpty(r) ? "" : $"｜<color=#FFC857>{r}</color>");
        }
        public bool TwoTasks => S != null && !string.IsNullOrEmpty(S.jobText) && !string.IsNullOrEmpty(S.sideText) && !S.jobDone && !S.sideDone;
        public string JobBanner
        {
            get
            {
                if (S == null) return null;
                bool hasA = !string.IsNullOrEmpty(S.jobText), hasB = !string.IsNullOrEmpty(S.sideText);
                if (!hasA && !hasB) return null;
                if (TwoTasks) return "<color=#FFC857>今晚二选一</color>\n① " + TaskLine(S.jobText, S.jobReward, S.jobKind) + "\n② " + TaskLine(S.sideText, S.sideReward, S.sideKind);
                if (hasA && S.jobDone && !S.jobSkip) return "<color=#3FD08A>今晚的事办完了</color>　" + S.jobText;
                if (hasB && S.sideDone && !S.sideFail) return "<color=#3FD08A>今晚的事办完了</color>　" + S.sideText;
                if (hasA && !S.jobDone) return "<color=#FFC857>今晚：</color>" + TaskLine(S.jobText, S.jobReward, S.jobKind);
                if (hasB && !S.sideDone) return "<color=#FFC857>今晚：</color>" + TaskLine(S.sideText, S.sideReward, S.sideKind);
                return "<color=#8B93A3>今晚的事没办成</color>";
            }
        }

        /// <summary>主线夜的专属任务（吉隆坡）。node 写地名，找不到或太近就按 tag 找一个远一点的点。</summary>
        class NightTask { public int night; public string need = "", kind, node, tag = "", text, reward, fail = "", failMsg = "", who = ""; public int limit; }
        static readonly NightTask[] NightTasks =
        {
            new NightTask { night = 3, kind = "timed", node = "KLCC", tag = "tower", limit = 5, text = "去{0}的 B2 停车场拿阿慧帮你留的手提电脑", reward = "quiet;traps", failMsg = "阿慧等不到你，先走了。电脑明天就会被 IT 收走。" },
            new NightTask { night = 5, kind = "stealth", node = "苏丹街", tag = "market", text = "去{0}拔掉猎鬼阿杰架在路口的直播摄像头", reward = "exposure-20", fail = "exposure+10", failMsg = "你出现在直播画面里。几万人看见了你。" },
            new NightTask { night = 7, kind = "escort", node = "秋杰", who = "苏棠", text = "陪苏棠去{0}那边的医院看她弟弟", reward = "苏棠+2", failMsg = "苏棠被拦下来盘问了一整晚。" },
            new NightTask { night = 10, kind = "steal", node = "茨厂街", tag = "shrine", text = "拾骨人守在{0}，地砖下还藏着阿嫲留下的一张碎片", reward = "frag+1", fail = "exposure+10", failMsg = "守着的人看见你了。" },
            new NightTask { night = 11, kind = "timed", node = "蒂蒂旺沙湖", tag = "trees", limit = 4, text = "医院的探病时间快过了，去{0}那边陪苏棠", reward = "苏棠+2", failMsg = "苏棠发来一句：「没关系，你顾好自己。」" },
            new NightTask { night = 14, kind = "stealth", node = "敦拉萨", tag = "tower", text = "潜进{0}特别事务署后门的档案室，看林知远的旧案", reward = "flag:旧案档案;frag+1", fail = "陈砚-1", failMsg = "监视器拍到了你。陈砚会知道你来过。" },
            new NightTask { night = 17, kind = "timed", node = "巴生港", tag = "water", limit = 5, text = "阿七在{0}的码头等你", reward = "阿七+1", fail = "阿七-1", failMsg = "阿七发来一句：「你不来，我就当你是敌人。」" },
            new NightTask { night = 20, kind = "timed", node = "", tag = "shrine", limit = 5, text = "白蜡烛的门在{0}出现了，只开到第 5 步", reward = "frag+1;ghost-5", failMsg = "门不见了。你只看到一面空墙。" },
            new NightTask { night = 22, kind = "steal", node = "八打灵再也", tag = "tower", text = "守夜会的人守着{0}的废弃实验楼，从他身上偷走阵图", reward = "frag+1;flag:阵图被偷", fail = "exposure+10", failMsg = "阵图还留在那里。" },
            new NightTask { night = 26, kind = "escort", node = "甲洞", tag = "trees", who = "父亲", text = "父亲走得很慢。带他去{0}的锡矿湖", reward = "flag:见过父亲;frag+1", failMsg = "父亲在半路被拾骨人带走了。" },
            new NightTask { night = 28, need = "封城苏棠", kind = "escort", node = "巴生港", tag = "water", who = "苏棠", text = "带苏棠从{0}出封锁线", reward = "苏棠+2", failMsg = "路障前，苏棠被拦了下来。" },
            new NightTask { night = 28, need = "封城陈砚", kind = "stealth", node = "冼都", tag = "trees", text = "从路障中间穿过去，到{0}跟陈砚会合", reward = "陈砚+2", fail = "exposure+10", failMsg = "路障的人看见你了。陈砚没有出现。" },
        };

        /// <summary>今晚有专属任务就用它，返回 true。</summary>
        bool PickNightTask()
        {
            if (S.map != "kl") { if (S.night == 26) S.Flag("见过父亲"); return false; }   // 那晚不在吉隆坡：父亲的事照剧情走
            var t = NightTasks.FirstOrDefault(x => x.night == S.night && (x.need == "" || S.Has(x.need)));
            if (t == null) return false;
            var d = Bfs(S.node, null);
            bool Ok(int i) => i >= 0 && Map.On(i) && i != S.node && d[i] >= 2 && !S.safes.Contains(i) && (t.kind != "steal" || d[i] >= 3);
            int node = Enumerable.Range(0, Map.nodes.Length).FirstOrDefault(i => Map.Node(i).name == t.node && Ok(i)) is int n0 && Map.Node(n0).name == t.node && Ok(n0) ? n0 : -1;
            if (node < 0) node = Enumerable.Range(0, Map.nodes.Length).Where(i => Ok(i) && d[i] <= 5 && (t.tag == "" || GameData.HasTag(Map, i, t.tag))).OrderBy(i => -d[i] + rng.NextDouble()).DefaultIfEmpty(-1).First();
            if (node < 0) node = Enumerable.Range(0, Map.nodes.Length).Where(i => Ok(i) && d[i] <= 5).OrderBy(_ => rng.Next()).DefaultIfEmpty(-1).First();
            if (node < 0) return false;
            S.jobNode = node; S.jobText = string.Format(t.text, Map.Node(node).name); S.jobReward = t.reward; S.jobKind = t.kind; S.jobFail = t.fail + (t.failMsg != "" ? ";msg:" + t.failMsg : "");
            if (t.kind == "timed") { S.jobLimit = Mathf.Max(t.limit, d[node] + 1); S.jobText += $"（第 {S.jobLimit} 步前）"; }
            if (t.kind == "stealth") S.jobText += "（路上别被发现）";
            if (t.kind == "escort") { S.escortOf = "job"; S.escortAt = S.node; S.escortWho = t.who; }
            if (t.kind == "steal") PlaceGuard(node, t.night == 22 ? "守夜会的人" : "看守的拾骨人");
            return true;
        }
        void PlaceGuard(int node, string name)
        {
            if (!S.hunters.Any(h => h.at == node)) { var gd = new Hunter { type = "bounty", name = name, at = node, post = node }; gd.next = gd.at; S.hunters.Add(gd); }
            else foreach (var h in S.hunters.Where(h => h.at == node)) h.post = node;
        }

        static string Cat(string reward) { if (string.IsNullOrEmpty(reward)) return ""; var m = Regex.Match(reward.Split(';')[0], @"^(\w+)[+-]"); return m.Success ? m.Groups[1].Value : ""; }

        static readonly (string text, string reward)[] EscortJobs =
        {
            ("带报摊阿伯去{0}躲起来，他的照片也被贴上网了", "exposure-15"),
            ("扶阿嫲的老朋友去{0}的黑诊所拿药", "life+1"),
            ("带庙祝的孙子去{0}，他知道一张碎片藏在哪", "frag+1"),
        };
        static readonly (string text, string reward)[] StealJobs =
        {
            ("{0}有个拾骨人身上带着一张契约碎片，去偷回来", "frag+1"),
            ("拾骨人在{0}抢了阿嫲的香炉，去偷回来烧完", "ghost-5"),
            ("{0}守着的人手机里有你的偷拍照，去偷来删掉", "exposure-15"),
        };

        /// <summary>做一件今晚的事：普通、限时、潜行、护送、偷（第 4 夜起才有花样）。</summary>
        (string text, string reward, string kind, int limit) MakeTask(int node, string avoidCat, bool first)
        {
            var d = Bfs(S.node, null); string nm = Map.Node(node).name;
            var kinds = new List<string> { "go", "go", "go" };
            if (S.night >= 4) { kinds.Add("timed"); kinds.Add("timed"); if (!Lockdown) { kinds.Add("stealth"); kinds.Add("stealth"); } }
            if (S.night >= 5 && string.IsNullOrEmpty(S.escortOf)) kinds.Add("escort");
            if (S.night >= 6 && d[node] >= 3) kinds.Add("steal");
            string kind = kinds[rng.Next(kinds.Count)];
            (string text, string reward) g;
            var pool = kind == "escort" ? EscortJobs : kind == "steal" ? StealJobs : GenericJobs;
            var ok = pool.Where(x => Cat(x.reward) != avoidCat).ToList(); if (ok.Count == 0) ok = pool.ToList();
            g = ok[rng.Next(ok.Count)];
            string text = string.Format(g.text, nm); int limit = 0;
            switch (kind)
            {
                case "timed": limit = Mathf.Max(3, d[node] + 1); text += $"（第 {limit} 步前）"; break;
                case "stealth": text += "（路上别被发现）"; break;
                case "escort": S.escortOf = first ? "job" : "side"; S.escortAt = S.node; S.escortWho = ""; break;
                case "steal": PlaceGuard(node, "看守的拾骨人"); break;
            }
            return (text, g.reward, kind, limit);
        }
        public string TaskTag(string kind) => kind switch { "timed" => "限时", "stealth" => "潜行", "escort" => "护送", "steal" => "偷东西", _ => "" };
        public int EscortAt => S == null || string.IsNullOrEmpty(S.escortOf) ? -1 : S.escortAt;
        public string EscortWho => S?.escortWho ?? "";

        // ---------- 特别夜：每一步 ----------
        void SpecialStep()
        {
            if (S.special == "live")
            {
                var st = S.hunters.FirstOrDefault(h => h.type == "streamer" && h.alive);
                if (st != null && st.stun > 0 && !S.Has($"liveStop{S.night}")) { S.Flag($"liveStop{S.night}"); Log("<color=#7FD9A8>直播者倒在地上，手机摔出去了。直播断了。</color>"); }
                if (!S.Has($"liveStop{S.night}") && st != null && S.moves > 0 && S.moves % 2 == 0)
                {
                    foreach (var h in S.hunters.Where(h => h.alive && h.stun == 0 && h.type != "drone")) { h.alert = true; h.lured = -1; }
                    foreach (var h in S.hunters) h.next = ComputeNext(h);
                    Log($"<color=#FF3B4E>直播：「他在{Map.Node(S.node).name}！」所有猎人都收到了你的位置。</color>");
                }
            }
            if (S.special == "lockcity" && S.moves > 0 && S.moves % 3 == 0 && !S.Has($"lock{S.night}:{S.moves}"))
            {
                S.Flag($"lock{S.night}:{S.moves}");
                var d = Bfs(S.node, null);
                var c = Enumerable.Range(0, Map.nodes.Length).Where(i => Map.On(i) && i != S.node && d[i] >= 2 && d[i] <= 4 && !S.sealedNodes.Contains(i) && !S.hunters.Any(h => h.at == i)).OrderBy(_ => rng.Next()).DefaultIfEmpty(-1).First();
                if (c >= 0) { S.sealedNodes.Add(c); Log($"<color=#FF9A3C>路障：{Map.Node(c).name}被封起来了，走不进去。</color>"); }
            }
        }
        /// <summary>特别夜开局：直播夜放一个直播者；最后一夜所有遇过的猎人都出来，信任你的人替你挡一个。</summary>
        void SpecialStart()
        {
            var d = Bfs(S.node, null);
            int Spot(int min) => Enumerable.Range(0, Map.nodes.Length).Where(i => Map.On(i) && d[i] >= min && d[i] <= 6 && !S.safes.Contains(i) && !S.hunters.Any(h => h.at == i)).OrderBy(_ => rng.Next()).DefaultIfEmpty(-1).First();
            if (S.special == "live" && !S.hunters.Any(h => h.type == "streamer"))
            {
                int sp = Spot(3); if (sp >= 0) { var h = new Hunter { type = "streamer", name = HunterName("streamer"), at = sp }; h.next = ComputeNext(h); S.hunters.Add(h); }
            }
            if (S.special == "final")
            {
                foreach (var t in HunterBook.Keys.Where(t => S.Has("met:" + t) && t != "aqi" && t != "laogui" && !S.hunters.Any(h => h.type == t)))
                {
                    if (S.hunters.Count(h => h.alive) >= 8) break;
                    int sp = Spot(3); if (sp < 0) break;
                    var h = new Hunter { type = t, name = HunterName(t), at = sp }; h.next = ComputeNext(h); S.hunters.Add(h);
                }
                string ally = S.Intimacy("苏棠") >= 6 ? "苏棠" : S.Intimacy("陈砚") >= 6 ? "陈砚" : null;
                var near = S.hunters.Where(h => h.alive && h.type != "aqi").OrderBy(h => d[h.at] < 0 ? 99 : d[h.at]).FirstOrDefault();
                if (ally != null && near != null) { near.alive = false; Log($"<color=#FF8FB3>{ally}在路口拦住了{near.name}。「你走。」</color>"); }
            }
        }
        /// <summary>鬼化高了的副作用：只吓人、扰乱判断，不直接扣数值。</summary>
        void GhostOmens()
        {
            if (S.phantom >= 0 && Dist(S.node, S.phantom) <= 1) { Log("<color=#8B93A3>你走近一看，那里什么人都没有。</color>"); S.phantom = -1; }
            if (S.ghost >= 70)
            {
                if (S.phantom < 0 && rng.Next(100) < 25)
                {
                    var d = Bfs(S.node, null);
                    S.phantom = Enumerable.Range(0, Map.nodes.Length).Where(i => Map.On(i) && d[i] >= 2 && d[i] <= 3 && !S.hunters.Any(h => h.at == i)).OrderBy(_ => rng.Next()).DefaultIfEmpty(-1).First();
                }
                if (rng.Next(100) < 15) Log("<color=#FF3B4E>你听见身后有脚步声……回头，什么都没有。</color>");
            }
            else if (S.ghost >= 50 && rng.Next(100) < 12) Log("<color=#8B93A3>眼角好像闪过一个黑影。</color>");
        }

        // ---------- 上香：神龛的点，每晚一次 ----------
        public bool CanPray => S != null && S.phase == "board" && Current == null && S.steps > 0 && !Tutorial && S.ghost > 0 && GameData.HasTag(Map, S.node, "shrine") && !S.Has($"pray{S.night}");
        public void Pray()
        {
            if (!CanPray) return;
            S.Flag($"pray{S.night}");
            S.steps--; S.moves++; S.hour++; S.eye = false; S.peek = false;
            AddGhost(-8); Did();
            var d = Bfs(S.node, null); int n = 0;
            foreach (var h in S.hunters.Where(x => x.alive && !x.alert && x.stun == 0 && d[x.at] >= 0 && d[x.at] <= 2)) { h.lured = S.node; h.lureTurns = 2; n++; }
            Log("<color=#FFC857>你在神龛前点了三炷香。烟往上飘，身上的黑气淡了。鬼化 -8。</color>");
            if (n > 0) Log("<color=#FF3B4E>香的味道飘出去了，附近的猎人往这边走过来。</color>");
            foreach (var h in S.hunters) h.next = ComputeNext(h);
            if (HunterPhase()) return;
            AfterMove2(S.node);
        }

        // ---------- 点地图上的猎人：看他是谁、怎么对付 ----------
        public int FocusNode = -1;
        public int Phantom => S == null || S.phase != "board" ? -1 : S.phantom;
        public void Focus(int i)
        {
            FocusNode = FocusNode == i ? -1 : i;
            var h = S.hunters.FirstOrDefault(x => x.alive && x.at == i && Visible(x));
            if (h != null && HunterBook.TryGetValue(h.type, out var b)) Toast = $"{h.name}：{b.does}";
            Push();
        }

        /// <summary>做完一件，另一件就来不及了。</summary>
        void CancelOther(bool doneJob)
        {
            if (doneJob) { if (!S.sideDone && !string.IsNullOrEmpty(S.sideText)) { S.sideDone = true; S.sideFail = true; Log("<color=#8B93A3>另一件事今晚来不及了。</color>"); } if (S.escortOf == "side") S.escortOf = ""; }
            else { if (!S.jobDone && !string.IsNullOrEmpty(S.jobText) && S.jobMap == S.map) { S.jobDone = true; S.jobSkip = true; Log("<color=#8B93A3>另一件事今晚来不及了。</color>"); } if (S.escortOf == "job") S.escortOf = ""; }
        }
        void FailTask(bool job, string why)
        {
            if (job)
            {
                S.jobDone = true; S.jobSkip = true; if (S.escortOf == "job") S.escortOf = "";
                if (!string.IsNullOrEmpty(S.jobFail))
                {
                    var parts = S.jobFail.Split(';'); string msg = parts.FirstOrDefault(x => x.StartsWith("msg:"));
                    string sum = ApplyEffect(string.Join(";", parts.Where(x => !x.StartsWith("msg:"))));
                    if (msg != null) why += "\n" + msg.Substring(4);
                    if (sum.Length > 0) why += "　" + sum;
                    S.jobFail = "";
                }
            }
            else { S.sideDone = true; S.sideFail = true; if (S.escortOf == "side") S.escortOf = ""; }
            Log($"<color=#FF8A8A>{why}</color>");
        }
        /// <summary>每走一步检查：限时过了、潜行被发现、护送的人被截住。</summary>
        void CheckTasks(int from)
        {
            bool jobOpen = !S.jobDone && S.jobMap == S.map && !string.IsNullOrEmpty(S.jobText);
            bool sideOpen = !S.sideDone && !string.IsNullOrEmpty(S.sideText);
            if (!string.IsNullOrEmpty(S.escortOf) && S.node != from)
            {
                S.escortAt = from;   // 跟着你的人走到你刚刚站的地方
                var hh = S.hunters.FirstOrDefault(h => h.alive && h.stun == 0 && h.type != "drone" && h.at == S.escortAt);
                if (hh != null) FailTask(S.escortOf == "job", $"{hh.name}截住了跟着你的人。护送失败了。");
            }
            if (jobOpen && S.jobKind == "timed" && S.moves > S.jobLimit && S.node != S.jobNode) FailTask(true, "来不及了。那件事的时间过了。");
            if (sideOpen && S.sideKind == "timed" && S.moves > S.sideLimit && S.node != S.sideNode) FailTask(false, "来不及了。那件事的时间过了。");
            if (jobOpen && !S.jobDone && S.jobKind == "stealth" && S.spotted) FailTask(true, "你被看见了。对方不肯露面，那件事办不成了。");
            if (sideOpen && !S.sideDone && S.sideKind == "stealth" && S.spotted) FailTask(false, "你被看见了。对方不肯露面，那件事办不成了。");
        }

        static readonly (string text, string reward)[] GenericJobs =
        {
            ("阿嫲的老朋友在{0}留了一包东西给你", "frag+1"),
            ("{0}的拿督公神龛还有半炷香，去把它烧完", "ghost-5"),
            ("{0}有人在卖你的偷拍照，去把手机抢回来", "exposure-15"),
            ("{0}的黑诊所医生欠阿嫲人情，去换一包药", "life+1"),
            ("{0}的报摊老板替你撕掉了贴在墙上的通缉照", "exposure-10"),
        };

        /// <summary>小事（第二件事）和流动黑市：放在跟主任务、安全屋不同的地方。</summary>
        void PickSideAndMarket()
        {
            var d = Bfs(S.node, null);
            bool Free(int i) => Map.On(i) && i != S.node && !S.safes.Contains(i) && !S.qnodes.Contains(i) && i != S.jobNode && !S.hunters.Any(h => h.at == i) && PersonAt(i) == null && SceneAt(i) == null;
            if (S.night >= 2)
            {
                // 二选一：第二件事放在第一件的反方向，奖励也不同类，一晚只来得及做一件
                int a = JobNode;
                var c = Enumerable.Range(0, Map.nodes.Length).Where(i => Free(i) && d[i] >= 2 && d[i] <= 5)
                    .OrderByDescending(i => a >= 0 ? Dist(i, a) + rng.NextDouble() * 1.5 : rng.NextDouble()).ToList();
                if (c.Count > 0)
                {
                    string avoid = !string.IsNullOrEmpty(S.jobScene) ? "trust" : Cat(S.jobReward);
                    var t = MakeTask(c[0], avoid, false);
                    S.sideNode = c[0]; S.sideText = t.text; S.sideReward = t.reward; S.sideKind = t.kind; S.sideLimit = t.limit;
                }
            }
            if (S.night >= 3 && Map.id != "johor")
            {
                var c = Enumerable.Range(0, Map.nodes.Length).Where(i => Free(i) && i != S.sideNode && d[i] >= 2).OrderBy(_ => rng.Next()).ToList();
                if (c.Count > 0) S.marketNode = c[0];
            }
        }

        /// <summary>凌晨一点：有人把你的位置贴上网。更多猎人出来，所有人都往你这边靠。</summary>
        void Midnight()
        {
            S.midnight = true;
            Toast = "凌晨一点 · 有人把你的位置贴上网了";
            Tip("midnight", "下半夜", "凌晨 1 点以后是下半夜：会多出猎人（常常从猎人窝出来），所有猎人更积极往你那边靠。上半夜拿东西，下半夜往安全屋跑。");
            Log("<color=#FF3B4E>01:00　手机震个不停。有人把你刚刚的照片贴上网了——下半夜开始了。</color>");
            var d = Bfs(S.node, null);
            var spots = Enumerable.Range(0, Map.nodes.Length).Where(i => Map.On(i) && d[i] >= 3 && !S.safes.Contains(i) && !S.hunters.Any(h => h.alive && h.at == i))
                .OrderBy(i => IsLair(i) || i == S.rumorNode ? 0 : 1).ThenBy(_ => rng.Next()).ToList();
            bool laogui = S.hunters.Any(h => h.type == "laogui");
            int n = 0;
            for (int k = 0; k < S.reinforce && k < spots.Count; k++)
            {
                string type = PickHunterType(ref laogui);
                var h = new Hunter { type = type, name = HunterName(type), at = spots[k] };
                S.hunters.Add(h); h.next = ComputeNext(h); n++;
            }
            if (n > 0) IntroNew(Push);
            if (n > 0) Log($"<color=#FF3B4E>又有 {n} 个猎人出来了{(IsLair(spots[0]) ? $"，从{Map.Node(spots[0]).name}的猎人窝" : "")}。</color>");
            foreach (var h in S.hunters) h.next = ComputeNext(h);
        }

        public bool CanSearch => S != null && S.phase == "board" && Current == null && S.steps > 0 && (Tutorial ? S.tutStep == 1 : S.night >= 2) && !S.Has($"search{S.night}:{S.map}:{S.node}") && !S.safes.Contains(S.node);

        /// <summary>搜一搜：花 1 步翻这个地方，会发出声音。</summary>
        public void Search()
        {
            if (!CanSearch) return;
            S.Flag($"search{S.night}:{S.map}:{S.node}");
            S.steps--; S.moves++; S.hour++; S.eye = false; S.peek = false;
            int r = Tutorial ? 30 : rng.Next(100); string got = null;
            if (Tutorial) S.tutStep = 2;
            if (r < 25) Log("你翻遍了垃圾桶和后巷，什么都没有。");
            else if (r < 45) { S.frags++; got = "碎片"; Log("<color=#FFC857>水沟盖下面压着一张发黄的纸——是一片契约碎片。</color>"); }
            else if (r < 65) { S.maskCharges++; got = "口罩"; Log("<color=#FFC857>你在晾衣架上扯下一顶帽子和口罩。今晚口罩多挡一次。</color>"); }
            else if (r < 80) { S.life = Mathf.Min(S.maxLife, S.life + 1); got = "药"; Log("<color=#FFC857>药房后门的纸箱里有几包止痛药。生命 +1。</color>"); }
            else if (r < 90) { S.hasKey = true; got = "钥匙"; Log("<color=#FFC857>信箱里有一把钥匙，上面贴着安全屋的地址。</color>"); }
            else { AddExposure(-10); got = "撕掉通缉照"; Log("<color=#FFC857>墙上贴着你的通缉照。你把它们全部撕了下来。暴露 -10。</color>"); }
            if (got != null) S.nGot.Add(got);
            // 翻东西的声音：两格内没发现你的猎人会过来看
            var dd = Bfs(S.node, null); int heard = 0;
            if (S.special != "rain") foreach (var h in S.hunters.Where(x => x.alive && !x.alert && dd[x.at] >= 0 && dd[x.at] <= 2)) { h.lured = S.node; h.lureTurns = 2; heard++; }
            else Log("<color=#7FD9A8>雨声把你翻东西的声音盖住了。</color>");
            if (heard > 0) Log("<color=#FF3B4E>你弄出了声音。附近的猎人正往这里走过来。</color>");
            foreach (var h in S.hunters) h.next = ComputeNext(h);
            if (HunterPhase()) return;
            AfterMove2(S.node);
        }

        void PickJob()
        {
            S.jobDone = false; S.jobScene = ""; S.jobNode = -1; S.jobMap = S.map; S.jobText = ""; S.jobReward = ""; S.jobKind = ""; S.jobLimit = 0; S.jobSkip = false; S.escortAt = -1; S.escortOf = ""; S.jobFail = ""; S.escortWho = "";
            if (PickNightTask()) return;
            var here = AvailableScenes().Where(sc => sc.map == S.map).OrderBy(sc => sc.node == S.node ? 0 : 1).ThenBy(sc => sc.nightMax).FirstOrDefault();
            if (here != null)
            {
                S.jobScene = here.id; S.jobNode = here.node; S.jobText = $"去{here.place}找{here.who}"; S.jobReward = "剧情 · 鬼化 -3";
                // 人物任务也有种类：苏棠多是护送、陈砚多是潜行、林知微多是限时、阿七和老鬼那边多是偷
                var dd = Bfs(S.node, null);
                if (S.night >= 4 && here.node != S.node && dd[here.node] >= 2 && rng.Next(100) < 50)
                {
                    string k = here.who switch { "苏棠" => "escort", "陈砚" => "stealth", "林知微" => "timed", "阿七" => "steal", "老鬼" => "steal", _ => "" };
                    if (k == "steal" && dd[here.node] < 3) k = "";
                    S.jobKind = k;
                    if (k == "escort") { S.escortOf = "job"; S.escortAt = S.node; S.escortWho = ""; S.jobText = $"送{here.who}的弟弟回{here.place}"; }
                    if (k == "stealth") S.jobText += "（路上别被发现）";
                    if (k == "timed") { S.jobLimit = dd[here.node] + 1; S.jobText += $"（第 {S.jobLimit} 步前）"; }
                    if (k == "steal") { PlaceGuard(here.node, "盯着那里的拾骨人"); S.jobText += "（有人守着）"; }
                }
                return;
            }
            var far = S.map == "kl" ? AvailableScenes().Where(sc => sc.map != "kl").OrderBy(sc => sc.nightMax).FirstOrDefault() : null;
            if (far != null)
            {
                S.jobScene = far.id; S.jobMap = far.map; S.jobNode = far.node;
                S.jobText = $"去{GameData.Map(far.map).name.Split(' ')[0]}的{far.place}找{far.who}（在{Map.Node(Map.station).name}坐夜车）"; S.jobReward = "剧情 · 道具";
                return;
            }
            var d = Bfs(S.node, null);
            var cands = Enumerable.Range(0, Map.nodes.Length).Where(i => d[i] >= 2 && d[i] <= 4 && !S.safes.Contains(i) && !S.qnodes.Contains(i)
                                                                         && !S.hunters.Any(h => h.at == i) && SceneAt(i) == null).ToList();
            if (cands.Count == 0) return;
            int node = cands[rng.Next(cands.Count)];
            var t = MakeTask(node, null, true);
            S.jobNode = node; S.jobText = t.text; S.jobReward = t.reward; S.jobKind = t.kind; S.jobLimit = t.limit;
        }

        void JobDone()
        {
            if (S.jobDone) return;
            S.jobDone = true; if (S.escortOf == "job") S.escortOf = "";
            CancelOther(true);
            string sum = string.IsNullOrEmpty(S.jobScene) ? ApplyEffect(S.jobReward) : "";
            Log($"<color=#FFC857>今晚的事办完了。{sum}</color>");
            S.jobReward = "";
            Did();
        }

        /// <summary>今晚做了事（委托、剧情、事件、偷袭）：第一次会压下一点鬼气。</summary>
        void Did(bool calm = true)
        {
            if (S.didSomething) return;
            S.didSomething = true;
            if (calm) { AddGhost(-3); Log("你做了点事，心里的鬼气压下去一点。鬼化 -3。"); }
        }

        void PlayScene(SceneDef sc, Action then)
        {
            S.seenTonight.Add(sc.who); S.Flag("scene:" + sc.id);
            string warn = "";
            var d = Bfs(S.node, null);
            if (sc.who == "苏棠" || sc.who == "陈砚")
                if (S.hunters.Any(h => h.alive && h.alert && d[h.at] >= 0 && d[h.at] <= 1))
                { S.AddIntimacy(sc.who, -2); warn = $"\n\n<color=#FF3B4E>你身后跟着猎人。{sc.who}看见了，脸色一下子白了。（{sc.who}离你更远）</color>"; }
            bool portrait = sc.image != null && sc.image.StartsWith("char_");
            var p = new Page { Title = $"{sc.place} · {sc.title}", Image = sc.image, Portrait = portrait, Body = sc.text + warn };
            foreach (var c in sc.choices)
            {
                var cc = c;
                if (!string.IsNullOrEmpty(cc.need) && cc.need.Contains("flag:") && !Cond(cc.need)) continue;
                p.Choices.Add(new Choice(cc.text, () =>
                {
                    string sum = ApplyEffect(cc.effect);
                    if (S.jobScene == sc.id) JobDone(); else Did();
                    foreach (var h in S.hunters.Where(x => x.alive)) { h.stun = Mathf.Max(h.stun, 1); h.next = h.at; }
                    var r = new Page { Title = sc.place, Image = sc.image, Portrait = portrait,
                        Body = cc.result + (sum.Length > 0 ? $"\n\n<color=#8B93A3>{sum}</color>" : "") + "\n\n<color=#8B93A3>你们说话的时候，猎人没有动。</color>" };
                    r.Choices.Add(new Choice("继续", () => { Current = null; if (CheckGhost()) return; then(); }));
                    Show(r);
                }, ChoiceSub(cc.need, cc.effect)) { Enabled = Cond(cc.need) });
            }
            Show(p);
        }

        // ================= 棋盘：开局 =================

        static readonly string[] HunterNames = { "bounty", "拾骨人", "streamer", "直播者", "agent", "特别事务署", "pozhazu", "破煞组", "laogui", "老鬼",
            "dog", "搜犬队", "drone", "无人机", "thermal", "热成像小队", "sword", "执剑破煞官", "compass", "罗盘追魂者",
            "nailgun", "镇魂钉枪手", "radar", "鬼气雷达车", "sealer", "封域小组", "aqi", "阿七" };
        /// <summary>第一次遇到的猎人：一张简介卡。</summary>
        static readonly Dictionary<string, string> HunterIntro = new Dictionary<string, string>
        {
            { "dog", "<b>搜犬队</b>（第 10 夜起）\n狗靠鼻子找你：2 格内就闻得到，口罩和隐身都没用。它还会顺着你刚走过的两格足迹追上来。\n\n<color=#7FD9A8>对策：走进巴刹或水边，气味就断了；站在那里，狗也闻不到你。</color>" },
            { "drone", "<b>无人机</b>（第 10 夜起）\n从天上看：3 格内都看得到你，地上会亮一圈红色告诉你它看多远。它自己抓不了人，可是一看到你，3 格内的猎人全部会追过来；附近没人，它会从远处叫一个增援（每晚一次）。发现你以后，它会飞到你头顶一直报你的位置。\n\n<color=#7FD9A8>对策：躲进五脚基老街、树林，它就跟丢你；下雨天它飞不起来；苏棠可以帮你盯住监控。</color>" },
            { "thermal", "<b>热成像小队</b>（第 10 夜起）\n他们看的是体温：口罩、隐身类的权柄对他们没用。\n\n<color=#7FD9A8>对策：站在水边，体温会被水盖住。</color>" },
            { "sword", "<b>执剑破煞官</b>（第 15 夜起）\n拿铜钱剑：定身符、冰封、镇煞这类定住人的东西对他没用。他走过的路会留下符网，你踩到就少 1 步。\n\n<color=#7FD9A8>对策：看清地上的紫色符网，绕路；从背后偷袭还是可以打倒他。</color>" },
            { "nailgun", "<b>镇魂钉枪手</b>（第 20 夜起，特别事务署收容科）\n发现你以后，只要你在他 2 格内，他就会先瞄准——地上出现一条红线。下一步你还在 2 格内，就会被钉住：少 1 步。\n\n<color=#7FD9A8>对策：看到红线，马上走到 3 格以外。从背后偷袭他，可以抢到钉枪。</color>" },
            { "radar", "<b>鬼气雷达车</b>（第 20 夜起，特别事务署收容科）\n一辆白色厢型车，一次开 2 格。你的鬼化到 50 以上，它一直知道你在哪。它只能走大路：五脚基老街和树林它进不去。\n\n<color=#7FD9A8>对策：鬼化压在 50 以下；躲进五脚基老街、树林。偷袭它可以抢到探测仪。</color>" },
            { "sealer", "<b>封域小组</b>（第 20 夜起，特别事务署收容科）\n他们会走到你回安全屋的路上，花 2 步布下符阵。布好以后，那个地点今晚你进不去。\n\n<color=#7FD9A8>对策：看到「布阵」标签，趁他还没布完去偷袭他，阵就破了，还能抢到符阵残片。或者早点绕路。</color>" },
            { "aqi", "<b>阿七</b>（排在名单最前面的候选人）\n普通人，可是经验很多：一直知道你在哪，一次走 2 格；路上的「？」会被他先拿走；遇到别的猎人会跟他们打起来。\n\n<color=#7FD9A8>对策：把他引到别的猎人那边，让他们互相纠缠。偷袭他可以抢到探测仪。</color>" },
            { "compass", "<b>罗盘追魂者</b>（第 15 夜起）\n他的罗盘会指向鬼气：你每次献祭、用要付鬼化的权柄、捏碎碎片，他都会马上发现你，免费往你那边走 1 步。\n\n<color=#7FD9A8>对策：多用不靠鬼力的东西；站在拿督公神龛旁边，罗盘会乱转。</color>" },
        };
        /// <summary>猎人图鉴：他会做什么、怎么对付。</summary>
        public static readonly Dictionary<string, (string does, string counter)> HunterBook = new Dictionary<string, (string, string)>
        {
            { "bounty", ("拾骨人：为了赏金找你的普通人。看到你就追。", "从背后扑倒他；走进人多的地方、拐进岔路甩掉他。") },
            { "streamer", ("直播者：边走边直播。被他看到，暴露会涨。", "从背后扑倒他，手机会摔坏；别站在他面前。") },
            { "agent", ("特别事务署：官方的人，慢慢地搜，拿手电筒和手枪。", "他每两步才动一次，可以抢在他前面过去。") },
            { "pozhazu", ("破煞组：看不见的猎人，只闻得到铜钱和香灰味。", "用「阴视」看见他们；闻到味道就换条路。") },
            { "laogui", ("老鬼：拾骨人的头目，一出来就知道你在哪。", "跑远 4 格甩掉他；或者跟他谈条件。") },
            { "dog", ("搜犬队：狗靠鼻子找你，2 格内就闻得到，口罩没用。", "下雨天闻不到；走过水边能断掉气味。") },
            { "drone", ("无人机：天上看，3 格内看得到你。自己不抓人，会叫人来。", "躲进五脚基、树林；下雨天它飞不起来；苏棠能帮你盯监控。") },
            { "thermal", ("热成像小队：看体温，口罩和隐身都挡不住，拿步枪。", "人多的地方体温混在一起；从背后扑倒。") },
            { "sword", ("执剑破煞官：拿铜钱剑，定身、冰封对他没用，走过的路会留下网。", "绕开他走过的路；用纸人、掀摊子引开他。") },
            { "compass", ("罗盘追魂者：罗盘指向鬼气。你献祭或用鬼的力量，他就知道你在哪。", "他在附近时少用要付鬼化的权柄。") },
            { "nailgun", ("镇魂钉枪手：发现你以后会瞄准，下一步开枪把你钉在原地。", "看到瞄准线就立刻离开那条线。") },
            { "radar", ("鬼气雷达车：每步走两格。鬼化 50 以上会一直找到你。", "把鬼化压在 50 以下；它是车，进不了窄巷。") },
            { "sealer", ("封域小组：走到路口布阵，几步后把那个路口封住。", "看到「布阵」就别往那边走，或趁他布阵时扑倒他。") },
            { "aqi", ("阿七：另一个候选人。知道你在哪，每步走两格，会先抢走地上的东西。", "让他和别的猎人撞上，他们会打起来。") },
        };
        public void HunterBookPage(Action back)
        {
            var rows = new List<(string, string)>();
            foreach (var kv in HunterBook)
            {
                bool met = S.Has("met:" + kv.Key) || S.hunters.Any(h => h.type == kv.Key && Visible(h));
                rows.Add(met ? ("h:" + kv.Key, $"<b>{HunterName(kv.Key)}</b>\n{kv.Value.does.Substring(kv.Value.does.IndexOf('：') + 1)}\n<color=#7FD9A8>对付：{kv.Value.counter}</color>")
                             : ("", "<b>？？？</b>\n<color=#8B93A3>还没遇到。</color>"));
            }
            var p = new Page { Title = "猎人图鉴", Body = "在地图上点一下猎人，也会看到他是谁。", Rows = rows };
            p.Choices.Add(new Choice("返回", back));
            Show(p);
        }
        bool Immune(Hunter h) => h.type == "sword";
        bool Sniffer(Hunter h) => h.type == "dog";
        public static string HunterName(string type) { int i = Array.IndexOf(HunterNames, type); return i >= 0 ? HunterNames[i + 1] : type; }

        public void BeginBoard()
        {
            if (!Tutorial) { S.phase = "board"; Memo.nightStart = JsonUtility.ToJson(S); GameState.SaveMemo(Memo); }   // 记下出门前的状态：可以重来这一夜
            S.phase = "board"; Current = null;
            var m = Map;
            // 一步 = 一小时：21:00 出门，9 步走到 06:00 天亮；第 15 夜起 11 步
            S.steps = S.special == "lockcity" ? 11 : 9 + (S.HasCard("bike") ? 1 : 0) - (S.hurt ? 1 : 0) + (S.nightType == "siege" ? 2 : 0) + (S.night >= 15 ? 2 : 0);
            S.trail.Clear(); S.nets.Clear(); S.sealedNodes.Clear(); S.gear.Clear(); S.watchAll = false; S.agentBlind = false; S.allyCover = false;
            S.hideMoves = 0; S.doorBonus = 0; S.restHere = -1; S.autoEscape = false; S.noTrap = false; S.fogNight = false; S.revealHidden = false; S.restHeal = false; S.fogStep = false; S.haunts.Clear();
            S.midnight = false; S.sideDone = false; S.sideFail = false; S.sideNode = -1; S.sideText = ""; S.sideKind = ""; S.sideLimit = 0; S.marketNode = -1;
            S.eyeNight = false; S.spotted = false; S.safeMoved = false; S.n0ghost = S.ghost; S.n0exp = S.exposure; S.n0frag = S.frags; S.nCatch = 0; S.nGot.Clear();
            bool hurtNow = S.hurt; S.hurt = false;
            S.moves = 0; S.hasKey = false; S.peek = false; S.maskCharges = S.HasCard("mask") ? 1 : 0;
            S.hour = 21; S.eye = false; S.usedCards.Clear(); S.blocked = -1; S.decoy = -1; S.decoyTurns = 0;
            S.touchCharge = false; S.glimpseTraps = false; S.hearing = false; S.sight = false; S.touch = false; S.teleport = false; S.pendingCard = "";
            S.log.Clear(); S.cut.Clear(); S.seenTonight.Clear(); S.didSomething = false; S.maskUsed = false;
            S.doorBonus += S.tnDoor; if (S.tnTraps) S.glimpseTraps = true;
            if (hurtNow) Log("<color=#FF3B4E>昨晚的伤还在痛。今晚少走 1 步。</color>");
            if (S.night == 1) Log("第一夜：走到紫色的安全屋，门开了就进去。看着红色、灰色的箭头，别和猎人撞在一起。");
            if (S.night == 2) Log("站在任何地方都可以「搜一搜」，可是会发出声音。「阴视」每晚能用一次，看得见藏起来的猎人和陷阱。");
            if (S.night == 3) Log("今晚开始可以用符、献祭感官、契约碎片。从背后走到没发现你的猎人身上，可以偷袭他。");

            for (int tries = 0; tries < 40; tries++)
            {
                S.traps.Clear(); S.safes.Clear(); S.qnodes.Clear(); S.hunters.Clear();
                var dist = Bfs(S.node, null);
                // 安全屋：离你至少两格
                int act = ActiveCount;
                int far = Mathf.Max(2, (act >= 10 ? 3 : 2) + (S.night >= 15 ? 1 : 0) - (S.tnNear ? 1 : 0));   // 越到后面，安全屋越远；剧情选项可以近一点
                // 只有一间时：放在 far 到 far+1 步、至少有两条路能到的地方（不会被一个猎人堵死）
                var cands = m.safeCandidates.Where(i => i != S.node && dist[i] >= far && m.Adj(i).Count() >= 2).OrderBy(i => (dist[i] <= far + 1 ? 0 : 1) + rng.NextDouble()).ToList();
                if (cands.Count < 2) cands.AddRange(Enumerable.Range(0, m.nodes.Length).Where(i => dist[i] >= far && !cands.Contains(i)).OrderBy(_ => rng.Next()));
                if (cands.Count < 2) cands.AddRange(Enumerable.Range(0, m.nodes.Length).Where(i => dist[i] >= far - 1 && !cands.Contains(i)).OrderBy(_ => rng.Next()));
                if (cands.Count < 2) cands.AddRange(Enumerable.Range(0, m.nodes.Length).Where(i => dist[i] >= 2 && !cands.Contains(i)).OrderBy(_ => rng.Next()));
                // 平常只有一间安全屋。第二间只在：有人收留你（苏棠/陈砚）、今晚猎人特别多、吉隆坡封城。停电和外州永远只有一间。
                int expect = 1 + S.night / 7 + S.exposure / 30 - (S.rewritten.Contains("broadcast") ? 1 : 0) - (S.rewritten.Contains("inherit") ? 1 : 0) - (S.lostTrack ? 1 : 0) - (m.id != "kl" ? 1 : 0);
                // 安全屋永远只有一间。苏棠、陈砚那里可以进去拿东西，但不能过夜。
                var havenNodes = ActiveHavens().Select(hv => hv.node).ToList();
                S.safes.AddRange(cands.Where(i => !havenNodes.Contains(i)).Take(1));
                if (S.safes.Count == 0) S.safes.AddRange(cands.Take(1));
                if (S.special == "lockcity") S.safes.Clear();   // 封城夜：没有安全屋，撑到天亮
                // 降头陷阱
                int trapN = 2 + S.night / 10 + (m.id == "melaka" ? 2 : 0);
                foreach (var e in m.edges.OrderBy(_ => rng.Next()))
                {
                    if (S.traps.Count >= trapN) break;
                    if (e[0] == S.node || e[1] == S.node) continue;
                    S.traps.Add(GameState.TrapKey(e[0], e[1]));
                }
                // 猎人
                int count = 1 + S.night / 7 + S.exposure / 30;
                if (S.rewritten.Contains("broadcast")) count--;
                if (S.rewritten.Contains("inherit")) count--;
                if (S.lostTrack) count--;
                if (m.id != "kl") count--;   // 外州的人比较少
                if (Lockdown) count += 2;
                if (m.id == "kl") count++;   // 吉隆坡地图大、夜长：多一个猎人
                if (m.id == "kl" && act >= 18 && S.night >= 25) count++;
                if (m.id == "kl" && S.night >= 20) count = Mathf.Max(count, 2);   // 后期再怎么改条文，也至少两个猎人    // 最后几夜，地图最大，猎人也多一个
                count += S.tnHunt;   // 剧情选项：多一个 / 少一个
                count = Mathf.Clamp(count, 1, Mathf.Min(Lockdown ? 8 : 7, act - 4));
                // 上半夜人少；午夜转折时再来几个
                S.reinforce = Lockdown || S.night <= 1 ? 0 : Mathf.Min(count - 1, 1 + S.night / 10);
                count -= S.reinforce;
                var spots = Enumerable.Range(0, m.nodes.Length).Where(i => dist[i] >= 3 && !S.safes.Contains(i)).OrderBy(_ => rng.Next()).ToList();
                // 猎人窝、流言说的地方：先放那里
                var lairNow = Enumerable.Range(0, m.nodes.Length).Where(i => IsLair(i) && dist[i] >= 3 && !S.safes.Contains(i)).OrderBy(_ => rng.Next()).Take(1);
                foreach (var i in lairNow.Concat(S.rumorNode >= 0 && dist[S.rumorNode] >= 3 && !S.safes.Contains(S.rumorNode) ? new[] { S.rumorNode } : new int[0]).Distinct().Reverse().ToList())
                { spots.Remove(i); spots.Insert(0, i); }
                if (spots.Count < count) spots.AddRange(Enumerable.Range(0, m.nodes.Length).Where(i => dist[i] == 2 && !S.safes.Contains(i)).OrderBy(_ => rng.Next()));
                bool laogui = false;
                for (int k = 0; k < count && k < spots.Count; k++)
                {
                    string type = PickHunterType(ref laogui);
                    // 无人机自己抓不了人：今晚至少要有一个地面上的猎人
                    if (type == "drone" && (k == count - 1 || k == spots.Count - 1) && S.hunters.All(x => x.type == "drone")) type = "bounty";
                    var h = new Hunter { type = type, name = HunterName(type), at = spots[k], alert = type == "laogui" };
                    S.hunters.Add(h);
                }
                if (!string.IsNullOrEmpty(Memo.nemesisType) && S.hunters.Count > 0 && rng.Next(100) < 50)
                {
                    var h = S.hunters[0]; h.type = Memo.nemesisType; h.name = "记得你的" + HunterName(Memo.nemesisType); h.nemesis = true; h.alert = true;
                }
                // 「？」事件
                foreach (var i in Enumerable.Range(0, m.nodes.Length).Where(i => m.On(i) && i != S.node && !S.safes.Contains(i) && !S.hunters.Any(h => h.at == i) && PersonAt(i) == null).OrderBy(_ => rng.Next()).Take(S.night == 1 ? 1 : S.night >= 8 ? 4 : 3))
                    S.qnodes.Add(i);
                if (HasEscape()) break;
            }
            { var dd = Bfs(S.node, null); S.timedClose = S.safes.Count > 0 && dd[S.safes[0]] > 0 ? dd[S.safes[0]] + 1 : 4; }
            if (SenseLoss() is string loss) Log("<color=#B9A6FF>" + loss + "</color>");
            if (!string.IsNullOrEmpty(S.nightType)) Tip("nighttype", "特别的夜", "有些夜晚规矩不一样：\n· 限时夜：门一开始就开着，可是绕路就会锁上。\n· 死守夜：门晚 2 步才开，可是多给你 2 步。\n· 搬家夜：走到第 3 步，安全屋会换地方。\n看开场「今晚的城市」就知道今晚是哪一种。");
            if (S.loadout.Any(x => GameData.Card(x) is CardDef cd && cd.pool && !string.IsNullOrEmpty(cd.tag))) Tip("tags", "地点标签", "有些权柄要站在对的地方才能用：神龛、五脚基老街、巴刹、Mamak 档、高楼、水边、树林。地图上能用的地点会出现紫色标签，按钮下面也会写你现在站的地方是什么。");
            if (S.frags > 0 && S.night >= 3) Tip("frags", "契约碎片", "碎片有很多用处：被抓时捏碎一片一定挣脱；按「捏碎碎片」让所有猎人停一步；在规约屋拿权柄；在安全屋改写契约条文。要自己决定用在哪里。");
            if (m.id == "kl" && (S.night == 22 || S.night == 26 || S.night == 29))
            {
                var dq = Bfs(S.node, null);
                int sp = Enumerable.Range(0, m.nodes.Length).Where(i => m.On(i) && dq[i] >= 4 && !S.safes.Contains(i) && !S.hunters.Any(h => h.at == i)).OrderByDescending(i => dq[i]).ThenBy(_ => rng.Next()).DefaultIfEmpty(-1).First();
                if (sp >= 0) { S.hunters.Add(new Hunter { type = "aqi", name = "阿七", at = sp, alert = true }); Log("<color=#FF9A3C>阿七今晚也出来了。他知道你在哪。</color>"); }
            }
            if (Lockdown || S.alertStart) foreach (var h in S.hunters) h.alert = true;
            else if (S.weather == "fireworks" || S.tnQuiet) foreach (var h in S.hunters) if (!h.nemesis) h.alert = false;
            foreach (var h in S.hunters) h.next = ComputeNext(h);
            S.lostTrack = false;
            RollQKinds();
            PickJob();
            S.qnodes.Remove(S.jobNode);
            PickSideAndMarket();
            string where = m.id == "kl" ? m.Node(S.node).name : m.name;
            Log($"21:00　广播：马影彬在{where}。今晚有 {S.hunters.Count} 个猎人在找你。");
            if (!string.IsNullOrEmpty(m.rule)) Log(m.rule);
            if (S.hunters.Any(h => h.nemesis)) Log($"<color=#FF3B4E>{S.hunters.First(h => h.nemesis).name}也来了。它一开始就知道你在哪。</color>");
            if (S.Has("线人") && S.hunters.Count > 0) Log($"<color=#8FB8FF>线人发来短信：今晚有 {S.hunters.Count} 个人在找你——{string.Join("、", S.hunters.Select(x => x.name).Distinct())}。</color>");
            if (Lockdown) Log("<color=#FF3B4E>全城封锁。所有猎人都知道你在哪。</color>");
            else if (S.alertStart) Log("<color=#FF3B4E>你的定位被发出去了。所有猎人都知道你在哪。</color>");
            S.phantom = -1; FocusNode = -1;
            if (!Tutorial) SpecialStart();
            S.alertStart = false; S.tnHunt = 0; S.tnDoor = 0; S.tnQuiet = false; S.tnNear = false; S.tnTraps = false;
            foreach (var n in S.cityNews) Log($"<color=#8FB8FF>{n}</color>");
            if (!string.IsNullOrEmpty(S.jobText)) Log($"<color=#FFC857>今晚：{S.jobText}</color>");
            if (!string.IsNullOrEmpty(S.sideText)) Log($"<color=#FFC857>小事：{S.sideText}</color>");
            if (S.reinforce > 0) Log("<color=#8B93A3>上半夜街上人还多，猎人只来了一部分。凌晨一点以后，会有更多人出来。</color>");
            Push();
            var sc0 = SceneAt(S.node);
            if (IntroNew(() => { if (sc0 != null) PlayScene(sc0, Push); else Push(); })) return;
            if (sc0 != null) PlayScene(sc0, Push);
        }

        /// <summary>第一次遇到新的猎人，先给一张简介卡。</summary>
        bool IntroNew(Action then)
        {
            foreach (var h0 in S.hunters.Where(h => h.alive && !HunterIntro.ContainsKey(h.type))) S.Flag("met:" + h0.type);
            var nw = S.hunters.Where(h => h.alive && HunterIntro.ContainsKey(h.type) && !S.Has("met:" + h.type)).Select(h => h.type).Distinct().ToList();
            if (nw.Count == 0) return false;
            foreach (var t in nw) S.Flag("met:" + t);
            var p = new Page { Title = "新的追兵", Body = string.Join("\n\n", nw.Select(t => HunterIntro[t])) };
            p.Choices.Add(new Choice("知道了", () => { Current = null; then(); }));
            Show(p); return true;
        }

        string PickHunterType(ref bool laogui)
        {
            var pool = new List<string> { "bounty", "bounty" };
            if (S.night >= 3 && !S.rewritten.Contains("inherit")) pool.Add("streamer");
            if (S.night >= 6) pool.Add("agent");
            if (S.night >= 10) { pool.Add("pozhazu"); pool.Add("dog"); pool.Add("drone"); pool.Add("thermal"); }
            if (S.night >= 15) { pool.Add("sword"); pool.Add("compass"); }
            if (S.night >= 20) { pool.Add("nailgun"); pool.Add("radar"); pool.Add("sealer"); }
            if (S.night >= 20 && !laogui && !S.Has("老鬼中计") && rng.Next(100) < 30) { laogui = true; return "laogui"; }
            return pool[rng.Next(pool.Count)];
        }

        /// <summary>开局检查：在步数内一定有一条路走到安全屋，不经过猎人和他们身边。</summary>
        bool HasEscape()
        {
            var bad = new HashSet<int>();
            foreach (var h in S.hunters) { bad.Add(h.at); foreach (var a in Map.Adj(h.at)) bad.Add(a); }
            bad.Remove(S.node);
            var d = Bfs(S.node, bad);
            return S.safes.Any(s => d[s] >= 0 && d[s] <= S.steps);
        }

        // ================= 棋盘：工具 =================

        /// <summary>从 a 出发到每个点的步数（走不到是 -1）。avoid 里的点不能经过。</summary>
        public int[] Bfs(int a, HashSet<int> avoid)
        {
            var m = Map; var d = Enumerable.Repeat(-1, m.nodes.Length).ToArray();
            var q = new Queue<int>(); d[a] = 0; q.Enqueue(a);
            while (q.Count > 0)
            {
                int x = q.Dequeue();
                foreach (var y in m.Adj(x)) if (d[y] < 0 && (avoid == null || !avoid.Contains(y))) { d[y] = d[x] + 1; q.Enqueue(y); }
            }
            return d;
        }
        public int Dist(int a, int b) => Bfs(a, null)[b];

        List<int> PathTo(int a, int b, HashSet<int> avoid)
        {
            var m = Map; var prev = Enumerable.Repeat(-2, m.nodes.Length).ToArray();
            var q = new Queue<int>(); prev[a] = -1; q.Enqueue(a);
            while (q.Count > 0)
            {
                int x = q.Dequeue(); if (x == b) break;
                foreach (var y in m.Adj(x).OrderBy(_ => rng.Next())) if (prev[y] == -2 && (y == b || !avoid.Contains(y))) { prev[y] = x; q.Enqueue(y); }
            }
            if (prev[b] == -2) return new List<int> { a };
            var path = new List<int>(); for (int x = b; x != -1; x = prev[x]) path.Insert(0, x);
            return path;
        }

        /// <summary>猎人不能走的地点。安全屋：巡逻的不会走进去，已经在追你的会追到门口。</summary>
        HashSet<int> HunterBlocked(Hunter h = null)
        {
            var s = h != null && h.alert ? new HashSet<int>() : new HashSet<int>(S.safes);
            foreach (var sf in S.safes) if (DoorOpen(sf)) s.Add(sf);   // 门开了的安全屋：谁都不能踩进去堵门
            if (S.blocked >= 0) s.Add(S.blocked);
            if (h != null && h.type == "radar")   // 雷达车只能走大路
                for (int i = 0; i < Map.nodes.Length; i++) if (GameData.HasTag(Map, i, "shophouse") || GameData.HasTag(Map, i, "trees")) s.Add(i);
            return s;
        }

        /// <summary>屏息小游戏：夜越深越难（要按中的次数多、绿色格子小、白线越按越快）。</summary>
        BreathInfo MakeBreath(string who, float speed)
        {
            int tier = S.night >= 20 ? 2 : S.night >= 10 ? 1 : 0;
            return new BreathInfo { who = who, speed = speed, need = 3 + tier + (Numb ? 2 : 0), misses = tier == 2 ? 2 : 3,
                zone = new[] { 0.21f, 0.17f, 0.13f }[tier], minZone = new[] { 0.10f, 0.08f, 0.07f }[tier], accel = 0.08f };
        }

        /// <summary>苏棠、陈砚那里：进去拿一样东西，每晚一次。不能过夜。</summary>
        void HavenVisit(string place, bool friend, bool roam = false)
        {
            string who = friend ? ActiveHavens().FirstOrDefault(h => h.node == S.node)?.who : null;
            int trust = who == null ? 0 : S.Intimacy(who);
            if (friend) S.Flag($"haven{S.night}");
            var opts = new List<(string name, string sub, Func<bool> ok, Action act)>();
            void Add(string n, string sub, Func<bool> ok, Action act) => opts.Add((n, sub, ok, act));
            if (who == "苏棠")
            {
                Add("一包药和绷带", "生命 +1", () => S.life < S.maxLife, () => { S.life = Mathf.Min(S.maxLife, S.life + 1); Log("<color=#FFC857>你包好了伤口。生命 +1。</color>"); });
                Add("新的口罩和帽子", "口罩 +1 次", () => true, () => { S.maskCharges++; Log("<color=#FFC857>你换上新的口罩和帽子。今晚口罩能多挡一次。</color>"); });
                Add("在阿嫲的照片前上一炷香", "鬼化 -5", () => S.ghost > 0, () => { AddGhost(-5); Log("<color=#FFC857>香烧完的时候，身上的黑气淡了一点。鬼化 -5。</color>"); });
                if (trust >= 6) Add("「我帮你看着街上」", "今晚剩下的时间，看得到所有猎人", () => true, () => { S.watchAll = true; Log("<color=#FFC857>苏棠打开店里的监视器，一个一个告诉你外面的人在哪。</color>"); });
            }
            else if (who != null)   // 陈砚
            {
                Add("新的口罩和帽子", "口罩 +1 次", () => true, () => { S.maskCharges++; Log("<color=#FFC857>她丢给你一顶帽子和口罩。今晚口罩能多挡一次。</color>"); });
                Add("内部巡逻表", "今晚特别事务署的人认不出你", () => true, () => { S.agentBlind = true; Log("<color=#FFC857>你记下了巡逻表。今晚特别事务署的人不会注意你。</color>"); });
                Add("急救包", "生命 +1", () => S.life < S.maxLife, () => { S.life = Mathf.Min(S.maxLife, S.life + 1); Log("<color=#FFC857>她替你处理了伤口。生命 +1。</color>"); });
                if (trust >= 6) Add("内线消息", "今晚安全屋提早 1 步开门", () => true, () => { S.doorBonus += 1; Log("<color=#FFC857>「今晚那栋楼的门禁会早一点关掉。」安全屋提早 1 步开门。</color>"); });
            }
            else
            {
                Add("一包药", "生命 +1", () => S.life < S.maxLife, () => { S.life = Mathf.Min(S.maxLife, S.life + 1); Log("<color=#FFC857>生命 +1。</color>"); });
                Add("一张新的身份证", "暴露 -15", () => S.exposure > 0, () => { AddExposure(-15); Log("<color=#FFC857>你换了一个名字。暴露 -15。</color>"); });
                Add("烟雾弹", "接下来 2 步，猎人发现不了你", () => true, () => { S.hideMoves = Mathf.Max(S.hideMoves, 2); Log("<color=#FFC857>你捏着一颗烟雾弹。接下来 2 步，猎人发现不了你。</color>"); });
                var lowItem = S.cards.Where(IsItem).FirstOrDefault();
                if (lowItem != null) Add($"补充「{GameData.Card(lowItem).name}」", "这样道具 +2 次", () => true, () => { S.SetCharges(lowItem, S.Charges(lowItem) + 2); Log($"<color=#FFC857>「{GameData.Card(lowItem).name}」补了 2 次。</color>"); });
            }
            var show = opts.OrderBy(_ => rng.Next()).Take(2).ToList();
            int picks = friend && trust >= 8 ? 2 : 1;
            string body = friend ? $"{place}。有人替你开了一条门缝。{(picks > 1 ? "今晚可以拿两样。" : "今晚只能拿一样。")}\n\n<color=#8B93A3>信任 {trust}/10 · 这里不能过夜，天亮前还是要回安全屋。</color>"
                        : roam ? "一辆没挂牌的货车停在路边，后厢的门开着一条缝。里面的人戴着口罩，不问你是谁：「一样。快点挑。」\n\n<color=#8B93A3>流动黑市每晚换一个地方。</color>"
                        : "码头的铁皮屋里堆满走私烟。阿坤叼着烟：「Boss，今晚要什么？一样，不讲价。」";
            void Close() { Did(); Current = null; foreach (var h in S.hunters) h.next = ComputeNext(h); if (S.steps <= 0) { Log("天快亮了。"); EndNight(false); return; } Push(); }
            void Page(List<(string name, string sub, Func<bool> ok, Action act)> list, int left)
            {
                var p = new Page { Title = place, Body = body };
                foreach (var o in list)
                {
                    var oo = o;
                    p.Choices.Add(new Choice(oo.name, () => { oo.act(); var rest = list.Where(x => x.name != oo.name).ToList(); if (left > 1 && rest.Count > 0) Page(rest, left - 1); else Close(); }, oo.sub) { Enabled = oo.ok() });
                }
                p.Choices.Add(new Choice("不用了，走了", Close));
                Show(p);
            }
            Page(show, picks);
        }

        int ComputeNext(Hunter h)
        {
            if (Tutorial)   // 序章：猎人照剧本走
            {
                if (h.stun > 0) return h.at;
                if (h == S.hunters[0]) return h.alert && h.next >= 0 && h.next != h.at ? h.next : S.tutStep == 0 && h.at == 4 ? 2 : S.tutStep == 1 && h.at == 2 ? 4 : h.at;
                return h.at;
            }
            int n = ComputeNextReal(h);
            h.fake = -1;
            if (Deaf && n != h.at)
            {
                var o = Map.Adj(h.at).Where(x => x != n && x != h.prev).ToList();
                if (o.Count == 0) o = Map.Adj(h.at).Where(x => x != n).ToList();
                if (o.Count > 0) h.fake = o[rng.Next(o.Count)];
            }
            return n;
        }

        int ComputeNextReal(Hunter h)
        {
            h.next2 = -1; h.guarding = false;
            if (!h.alive || h.stun > 0) return h.at;
            if (h.rest) return h.at;   // 刚冲刺完，喘一口气
            if (h.cast > 0) return h.at;  // 封域小组在布阵
            if (h.type == "agent" && !h.alert && S.hour % 2 == 0) return h.at; // 特别事务署慢慢地搜
            if (h.post >= 0 && h.alert && Dist(h.at, h.post) >= 3) { h.alert = false; h.sprint = false; h.chase = 0; }   // 看守不会追太远，追出 3 格就回去守着
            if (h.post >= 0 && !h.alert && h.lured < 0) { if (h.at == h.post) return h.at; h.lured = h.post; h.lureTurns = 1; }   // 看守：守在原地，被引开了还会回来
            var avoid = HunterBlocked(h);
            int target = -1;
            if (h.lured >= 0) target = h.lured;
            else if (h.alert) target = S.decoy >= 0 ? S.decoy : S.node;
            // 两个以上的猎人在追你：离你远的那个不跟在后面，去安全屋前一个路口堵你
            if (h.alert && h.lured < 0 && S.decoy < 0 && S.safes.Count > 0 && Dist(h.at, S.node) > 2)
            {
                var chasers = S.hunters.Where(x => x.alive && x.alert && x.stun == 0 && x.lured < 0).ToList();
                if (chasers.Count >= 2 && chasers.OrderBy(x => Dist(x.at, S.node)).First() != h)
                {
                    var home = PathTo(S.node, S.safes[0], new HashSet<int>());
                    if (home.Count >= 3) { target = home[home.Count - 2]; h.guarding = true; h.sprint = false; if (h.at == target) return h.at; }
                }
            }
            if (target >= 0)
            {
                var p = PathTo(h.at, target, avoid);
                if (p.Count > 1 && !avoid.Contains(p[1]))
                {
                    if ((h.sprint || h.type == "radar" || h.type == "aqi") && !h.guarding && target == S.node && p.Count > 2 && !avoid.Contains(p[2])) h.next2 = p[2];
                    return p[1];
                }
                return h.at;
            }
            var opts = Map.Adj(h.at).Where(x => !avoid.Contains(x) && x != h.prev).ToList();
            if (opts.Count == 0) opts = Map.Adj(h.at).Where(x => !avoid.Contains(x)).ToList();
            if (opts.Count == 0) return h.at;
            // 巡逻的猎人会往广播说的方向慢慢靠：暴露越高，越常朝你走
            if (rng.Next(100) < 30 + S.exposure / 2 + (S.midnight ? 25 : 0))
            {
                var d = Bfs(S.node, null);
                int best = opts.OrderBy(x => d[x] < 0 ? 99 : d[x]).First();
                if (d[best] >= 1) return best;
            }
            return opts[rng.Next(opts.Count)];
        }

        /// <summary>你看不看得见这个猎人。</summary>
        public bool Visible(Hunter h)
        {
            if (!h.alive) return false;
            if (S.hearing || S.peek || S.watchAll) return true;
            if (Blind || S.fogNight || S.fogStep || S.special == "dark") return Dist(S.node, h.at) <= 2;
            if (h.Hidden && S.revealHidden) return true;
            if (S.eye) return Map.id != "pahang" || Dist(S.node, h.at) <= 2;   // 云顶的雾：鬼眼也只看得到两格
            if (h.Hidden) return false;
            if (Map.id == "pahang") return Dist(S.node, h.at) <= 1;
            return true;
        }
        public bool TrapVisible(int key) => S.cut.Contains(key) || ((S.eye || S.peek || S.glimpseTraps || S.HasCard("copper")) && (!Blind || Mathf.Min(Dist(S.node, key / 100), Dist(S.node, key % 100)) <= 1));

        /// <summary>破煞组就在附近，但你没开阴视：只给一点气息。</summary>
        public string Hint()
        {
            if (S.eye || S.hearing) return null;
            var d = Bfs(S.node, null);
            if (S.hunters.Any(h => h.alive && h.Hidden && d[h.at] >= 0 && d[h.at] <= 2)) return "附近有一股铜钱和香灰的味道……破煞组在两格以内。用「阴视」看得到他们。";
            if (Map.id == "pahang" && S.hunters.Any(h => h.alive && !Visible(h) && d[h.at] == 2)) return "雾里有脚步声。";
            return null;
        }

        /// <summary>下一步会被抓吗（看得见的、已经发现你的猎人要走到你这格）。</summary>
        /// <summary>身边一格、还没发现你、下一步也不是往你这边走的猎人：可以从背后扑倒。</summary>
        public bool WillSprint(Hunter h) => h != null && h.alive && h.sprint && h.alert && h.stun == 0 && h.lured < 0 && S.decoy < 0 && !h.guarding && h.type != "drone";
        public bool CanAmbush(Hunter h) => h != null && h.alive && !h.alert && h.stun == 0 && h.type != "drone" && h.next != S.node && Map.Linked(S.node, h.at) && Visible(h) && !Numb && !S.sealedNodes.Contains(h.at);
        public Hunter Aiming => S?.hunters.FirstOrDefault(h => h.alive && h.aim && h.stun == 0);
        public bool Danger => !Deaf && S.hunters.Any(h => h.alive && h.alert && h.type != "drone" && (h.next == S.node || h.next2 == S.node) && Visible(h) && h.stun == 0);

        void Log(string s) { S.log.Add(s); if (S.log.Count > 6) S.log.RemoveAt(0); }

        // ================= 棋盘：玩家操作 =================

        public void SacrificeMenu()
        {
            if (S.phase != "board" || Current != null) return;
            var p = new Page { Title = "献祭感官", Body = "献出一种感官，换今晚一次鬼的力量。鬼化 +15。\n\n代价不在今晚——之后的 3 夜，那种感官都不会回来。" };
            void Add(string kind, string name, string what, int until)
            {
                bool ok = SenseReady(kind);
                p.Choices.Add(new Choice(name, () => { Current = null; Sacrifice(kind); }, ok ? what : $"第 {until} 夜才恢复") { Enabled = ok, Style = "sense" });
            }
            Add("hearing", "献出听觉", "今晚看得见所有猎人，连追你的人接下来两步都看得到。\n之后 3 夜：每个猎人都有两个箭头，一真一假；没有「会被抓」的警告。", S.senseHearingUntil);
            Add("sight", "献出视觉", "马上瞬移到任何地点（安全屋除外），所有猎人追丢你。\n之后 3 夜：只看得到身边 2 格的猎人和陷阱。", S.senseSightUntil);
            Add("touch", "献出触觉", "下一次碰到猎人，他直接倒下，今晚起不来，一定拿到 1 片碎片。\n之后 3 夜：不能偷袭；被抓不能用碎片或口罩挣脱，屏息要多按中 2 次。", S.senseTouchUntil);
            p.Choices.Add(new Choice("算了", () => { Current = null; Push(); }));
            Show(p);
        }

        public bool CanMoveTo(int i)
        {
            if (S == null || S.phase != "board" || Current != null) return false;
            if (!string.IsNullOrEmpty(S.pendingCard)) return CardTargetOk(S.pendingCard, i);
            if (S.teleport) return i != S.node && !S.safes.Contains(i) && !S.hunters.Any(h => h.alive && h.at == i);
            if (Tutorial) return Map.Linked(S.node, i) && TutAllowed[Mathf.Clamp(S.tutStep, 0, TutAllowed.Length - 1)] == i;
            return Map.Linked(S.node, i) && !S.sealedNodes.Contains(i);
        }

        public void Tap(int i)
        {
            if (!CanMoveTo(i)) { if (S.phase == "board" && Current == null && string.IsNullOrEmpty(S.pendingCard)) Focus(i); return; }
            FocusNode = -1;
            if (!string.IsNullOrEmpty(S.pendingCard)) { ApplyTarget(i); return; }
            int from = S.node;
            bool tele = S.teleport; S.teleport = false;
            if (tele) foreach (var x in S.hunters) { x.alert = false; x.lured = -1; x.sprint = false; x.chase = 0; }
            if (!tele)
            {
                int key = GameState.TrapKey(from, i);
                if (S.traps.Contains(key) && !S.cut.Contains(key))
                {
                    S.cut.Add(key);
                    if (S.eye || S.glimpseTraps || S.HasCard("copper")) Log("路中间埋着一个降头瓮。你绕过去，一脚把它踢翻。");
                    else if (S.noTrap) Log("<color=#C9A0FF>降头瓮在你脚下自己碎了，什么事都没有。</color>");
                    else if (S.HasCard("di_zhu_zhi_you") && !S.Has($"dizhu{S.night}")) { S.Flag($"dizhu{S.night}"); Log("<color=#C9A0FF>地主替你挡了这一下。降头瓮碎了，你没事。</color>"); }
                    else if (S.Has("拿督公") && !S.Has($"datuk{S.night}"))
                    {
                        S.Flag($"datuk{S.night}");
                        Log("<color=#FFC857>路边的拿督公神龛亮了一下。降头瓮在你脚下自己碎了，什么事都没有。</color>");
                    }
                    else
                    {
                        Sfx("shatter");
                        S.life--; Log("<color=#FF3B4E>你踩碎了埋在路上的降头瓮。一股黑气缠上脚踝。生命 -1。</color>");
                        // 瓮碎的声音会把附近的猎人叫过来
                        var dT = Bfs(i, null); bool any = false;
                        foreach (var x in S.hunters.Where(x => x.alive && !x.alert && dT[x.at] >= 0 && dT[x.at] <= 1)) { x.alert = true; any = true; }
                        if (any) Log("<color=#FF3B4E>瓮碎的声音传得很远。附近的猎人都朝你这边看过来了。</color>");
                    }
                }
                var h = S.hunters.FirstOrDefault(x => x.alive && x.at == i && x.type != "drone");
                if (h != null && h.stun > 0 && !S.touchCharge)
                    Log($"{h.name}还倒在地上。你从他身边跨了过去。");
                else if (h != null)
                {
                    if (S.touchCharge)
                    {
                        S.touchCharge = false; h.alive = false; S.frags++; AddExposure(5);
                        Log($"<color=#FFC857>你的手碰到{h.name}的那一刻，他整个人软了下去。你从他身上摸出一张契约碎片。</color>");
                        Did(); Sfx("hit_dull");
                    }
                    else if (!h.alert && h.next != from && !Numb)
                    {
                        // 从背后偷袭：他倒地两回合，附近的猎人会听到声音围过来
                        h.stun = 3; h.alert = false; h.sprint = false; h.chase = 0; h.cast = -1; h.aim = false; h.next = h.at; AddExposure(5);
                        string loot = GearFrom(h.type);
                        if (loot != null && !S.gear.Contains(loot)) { S.gear.Add(loot); Log($"<color=#FFC857>你从{h.name}身上抢到「{GameData.Card(loot).name}」，可以用一次。</color>"); }
                        bool frag = Map.id == "penang" || Tutorial || rng.Next(2) == 0; if (frag) S.frags++;   // 槟城：偷袭一定抢到碎片
                        if (Tutorial) { var a0 = S.hunters[0]; a0.alert = true; a0.next = i; S.tutStep = 3; }
                        Log($"<color=#FFC857>你从背后扑倒了{h.name}。{(frag ? "从他身上摸出一张契约碎片。" : "他身上什么都没有。")}你还能走 2 步他才爬得起来，而且他起来会晕，不知道你跑去哪。</color>");
                        var dA = Bfs(i, null);
                        foreach (var o in S.hunters.Where(o => o != h && o.alive && dA[o.at] >= 0 && dA[o.at] <= 2)) { o.lured = i; o.lureTurns = 3; }
                        if (S.hunters.Any(o => o != h && o.alive && o.lured == i)) Log("<color=#FF3B4E>扭打的声音传开了。附近的猎人正往这里赶。</color>");
                        Did(); Sfx("hit_dull");
                    }
                    else
                    {
                        if (!h.alert) { h.alert = true; Log($"<color=#FF3B4E>{h.name}正朝你这边走过来，你们撞了个正着。</color>"); }
                        S.steps--; S.moves++; S.hour++; catchTo = S.safes.Contains(i) && DoorOpen(i) ? i : -1; StartCatch(h); return;
                    }
                }
            }
            else Log("你的身体碎成黑雾，又在别处聚起来。");
            if (!tele)
            {
                int nk = GameState.TrapKey(from, i);
                if (S.nets.Contains(nk)) { S.nets.Remove(nk); S.steps = Mathf.Max(0, S.steps - 1); Log("<color=#C9A0FF>你踩进执剑破煞官留下的符网，脚被缠住了。少 1 步。</color>"); }
            }
            S.trail.Add(from); while (S.trail.Count > 2) S.trail.RemoveAt(0);
            S.node = i; S.steps--; S.moves++; S.hour++; S.eye = false; S.peek = false; S.fogStep = false;
            if (GameData.HasTag(Map, S.node, "water") || GameData.HasTag(Map, S.node, "market")) { if (S.trail.Count > 0 && S.hunters.Any(h => h.alive && h.type == "dog")) Log("<color=#8FB8FF>水和鱼腥味盖住了你的气味。</color>"); S.trail.Clear(); }
            if (S.life <= 0) { Death(null); return; }
            if (HunterPhase()) return;
            AfterMove(from);
        }

        void AfterMove(int from)
        {
            var sc = SceneAt(S.node);
            if (sc != null) { PlayScene(sc, () => AfterMove2(from)); return; }
            AfterMove2(from);
        }

        void AfterMove2(int from)
        {
            var n = Map.Node(S.node);
            if (Tutorial) { if (S.tutStep == 0 && S.node == 1) S.tutStep = 1; if (S.tutStep == 3 && S.node == 5) S.tutStep = 4; foreach (var th in S.hunters) th.next = ComputeNext(th); }
            else if (!S.midnight && S.moves >= 4) Midnight();
            if (!Tutorial) { CheckTasks(from); SpecialStep(); GhostOmens(); }
            if (!S.jobDone && string.IsNullOrEmpty(S.jobScene) && S.jobMap == S.map && S.jobNode == S.node) JobDone();
            if (!S.sideDone && S.sideNode == S.node && !string.IsNullOrEmpty(S.sideText))
            {
                S.sideDone = true; string sum = ApplyEffect(S.sideReward);
                Log($"<color=#FFC857>这件事办完了。{sum}</color>"); Did();
                if (S.escortOf == "side") S.escortOf = "";
                CancelOther(false);
            }
            if (S.safes.Contains(S.node))
            {
                if (DoorOpen(S.node))
                {
                    if (S.nightType != "timed" && S.moves < DoorAt && S.steps > 0)
                    {
                        int bonus = 3 * S.steps; AddExposure(-bonus);
                        Log($"<color=#FFC857>{(S.hasKey ? "你用钥匙打开了门" : "有人从里面替你开了门")}，提早躲了进去。省下 {S.steps} 步，暴露 -{bonus}。</color>");
                    }
                    else Log("天快亮了。安全屋的门开了，你闪身进去。");
                    EndNight(true); return;
                }
                if (S.nightType == "timed") Log("<color=#FF3B4E>门已经锁上了。今晚进不去了，只能找地方露宿。</color>");
                else Log($"<color=#B9A6FF>门还锁着，还要 {DoorAt - S.moves} 步才开。站在门口，附近的猎人都看得到你。</color>");
            }
            if (S.nightType == "move" && !S.safeMoved && S.moves >= 3 && S.safes.Count > 0)
            {
                S.safeMoved = true;
                var d0 = Bfs(S.node, null);
                var nw = Enumerable.Range(0, Map.nodes.Length).Where(i => Map.On(i) && d0[i] >= 2 && d0[i] <= 3 && !S.safes.Contains(i) && !S.qnodes.Contains(i) && PersonAt(i) == null && !S.hunters.Any(h => h.at == i)).OrderBy(_ => rng.Next()).DefaultIfEmpty(-1).First();
                if (nw >= 0) { S.safes[0] = nw; Log($"<color=#B9A6FF>手机震了一下：「原本的地方被盯上了，改去{Map.Node(nw).name}。」</color>"); foreach (var h in S.hunters) h.next = ComputeNext(h); }
            }
            if (n.kind == "border")
            {
                if (S.rewritten.Contains("border")) { SeaEnding(); return; }
                S.life--; Log("<color=#FF3B4E>你一踩上长堤，胸口就像被一只手往回拽。契约不准你离开国境。生命 -1。</color>");
                S.node = from;
                if (S.life <= 0) { Death(null); return; }
            }
            if (HavenName(S.node) is string hvn && !S.Has($"haven{S.night}")) { HavenVisit(hvn, true); return; }
            if (Map.id == "johor" && S.node == 3 && !S.Has($"market{S.night}")) { S.Flag($"market{S.night}"); HavenVisit("走私码头的黑市", false); return; }
            if (S.marketNode == S.node && !S.Has($"roam{S.night}")) { S.Flag($"roam{S.night}"); HavenVisit("流动黑市", false, true); return; }
            if (n.kind == "checkpoint") { AddExposure(5); Log("<color=#FF3B4E>移民局关卡的人朝你多看了两眼。暴露 +5。</color>"); }
            if (Map.id == "melaka" && S.moves % 3 == 0)
            {
                // 降头师的徒弟在夜里一路埋新的降头瓮
                var e = Map.edges.Where(x => x[0] != S.node && x[1] != S.node && !S.traps.Contains(GameState.TrapKey(x[0], x[1]))).OrderBy(_ => rng.Next()).FirstOrDefault();
                if (e != null) { S.traps.Add(GameState.TrapKey(e[0], e[1])); Log("远处有人在挖土。又一个降头瓮被埋进了路里。"); }
            }
            if (n.kind == "spring" && !S.Has($"spring{S.night}")) { S.Flag($"spring{S.night}"); S.life = Mathf.Min(S.maxLife, S.life + 2); AddGhost(-5); Log("你把脚泡进温泉。硫磺的味道把黑气压了下去。生命 +2，鬼化 -5。"); }
            if (n.kind == "cafe" && !S.Has($"cafe{S.night}")) { S.Flag($"cafe{S.night}"); AddExposure(-15); Log("你在网吧里删掉了几百张偷拍你的照片。暴露 -15。"); }
            if (S.qnodes.Contains(S.node))
            {
                string qk = QKind(S.node); S.qnodes.Remove(S.node); S.nGot.Add(QName(qk));
                switch (qk)
                {
                    case "shoe": S.steps++; Log("<color=#FFC857>你在路边捡到一双跑鞋。今晚多走 1 步。</color>"); Did(); break;
                    case "key": S.hasKey = true; Log("<color=#FFC857>你拿到一把钥匙。今晚随时都能打开安全屋的门。</color>"); Did(); break;
                    case "mask": S.maskCharges++; Log("<color=#FFC857>你换了一顶帽子、一个新口罩。今晚口罩能多挡一次。</color>"); Did(); break;
                    case "eye": S.peek = true; Log("<color=#FFC857>你爬上天桥往下看。所有猎人和降头陷阱，你这一步都看得一清二楚。</color>"); Did(); break;
                    default: EventPage(); return;
                }
            }
            if (S.steps <= 0) { Log("天快亮了。"); EndNight(false); return; }
            Push();
        }

        /// <summary>猎人全部走一步。被抓到就返回 true（已经开了屏息页面）。</summary>
        bool HunterPhase()
        {
            Hunter caught = null;
            bool cave = CaveSafe(S.node);
            foreach (var h in S.hunters.Where(x => x.alive))
            {
                if (h.stun > 0) { h.stun--; h.chase = 0; h.sprint = false; h.rest = false; continue; }
                bool fast = h.type == "radar" || h.type == "aqi";
                bool chasing = h.alert && h.lured < 0 && S.decoy < 0 && !h.guarding;
                bool resting = h.rest, sprinting = fast ? h.next2 >= 0 : h.sprint && chasing;
                int n = h.next >= 0 ? h.next : ComputeNext(h);
                if (HunterBlocked(h).Contains(n)) n = h.at;
                h.prev = h.at; h.at = n;
                if (sprinting && h.at != S.node)
                {
                    // 冲刺的第二格：扑向你走完之后的位置（不是你走之前的位置），贴在你身后的人也扑得到你
                    int s2 = fast ? h.next2 : -1;
                    if (!fast) { var bl = HunterBlocked(h); var pp = PathTo(h.at, S.node, bl); if (pp.Count > 1 && !bl.Contains(pp[1])) s2 = pp[1]; }
                    if (s2 >= 0 && !HunterBlocked(h).Contains(s2))
                    {
                        h.prev = h.at; h.at = s2;
                        if (Visible(h)) Log($"<color=#FF3B4E>{h.name}突然冲了两步！</color>");
                    }
                }
                if (resting) h.rest = false;
                else if (sprinting) { if (!fast) { h.sprint = false; h.chase = 0; } }   // 冲完这一下，下一步走一格，再下一步又冲
                else if (chasing) { if (++h.chase >= (S.night <= 1 ? 3 : 1)) h.sprint = true; }   // 第 1 夜追满 3 步才冲；之后「一格、两格」交替
                else { h.chase = 0; h.sprint = false; }
                h.next2 = -1;
                if (h.lureTurns > 0 && --h.lureTurns == 0) h.lured = -1;
                if (S.decoy >= 0 && h.at == S.decoy) { Log($"{h.name}一刀砍在纸人身上。纸人烧起来了。"); S.decoy = -1; }
                if (h.type == "aqi")
                {
                    if (S.qnodes.Contains(h.at)) { S.qnodes.Remove(h.at); if (Visible(h)) Log($"<color=#FF9A3C>阿七先你一步，拿走了{Map.Node(h.at).name}的东西。</color>"); }
                    var o = S.hunters.FirstOrDefault(x => x != h && x.alive && x.stun == 0 && x.at == h.at && x.type != "drone");
                    if (o != null) { o.stun = 2; h.stun = 2; o.next = o.at; h.next = h.at; Log($"<color=#FF9A3C>阿七和{o.name}在{Map.Node(h.at).name}撞上了，两个人扭打起来。</color>"); }
                }
                if (h.type == "sword" && h.prev != h.at) { int nk = GameState.TrapKey(h.prev, h.at); if (!S.nets.Contains(nk)) S.nets.Add(nk); }
                if (h.at == S.node && caught == null && !(cave && !h.alert) && h.type != "drone") caught = h;
            }
            if (S.decoyTurns > 0 && --S.decoyTurns == 0) S.decoy = -1;
            if (caught != null) { StartCatch(caught); return true; }

            bool maskOn = S.maskCharges > 0;
            bool atDoor = S.safes.Contains(S.node) && !DoorOpen(S.node);
            var kind = Map.Node(S.node).kind;
            var d = Bfs(S.node, null);
            // 无人机发现你之后：飞到你头顶（每步最多飞两格），一直把你的位置报出去；你躲进五脚基、树林，或下雨、有人帮你盯监控，它才跟丢
            foreach (var dr in S.hunters.Where(x => x.alive && x.type == "drone" && x.alert && x.stun == 0 && !Tutorial))
            {
                bool lose = S.allyCover || S.weather == "rain" || GameData.HasTag(Map, S.node, "shophouse") || GameData.HasTag(Map, S.node, "trees");
                if (lose) { dr.alert = false; dr.lost = 0; dr.lured = S.node; dr.lureTurns = 1; if (Visible(dr)) Log("<color=#7FD9A8>无人机在头顶转了两圈，看不见你了。</color>"); continue; }
                for (int st = 0; st < 2 && d[dr.at] > 0; st++)
                {
                    int nx = Map.Adj(dr.at).Where(j => d[j] >= 0 && d[j] < d[dr.at]).DefaultIfEmpty(dr.at).First();
                    dr.prev = dr.at; dr.at = nx;
                }
                dr.next = d[dr.at] == 0 ? dr.at : Map.Adj(dr.at).Where(j => d[j] >= 0 && d[j] < d[dr.at]).DefaultIfEmpty(dr.at).First();
                if (d[dr.at] == 0)
                {
                    int called = 0;
                    foreach (var o in S.hunters.Where(o => o != dr && o.alive && o.stun == 0 && !o.alert && d[o.at] >= 0 && d[o.at] <= 3)) { o.alert = true; called++; }
                    if (called > 0) Log("<color=#FF3B4E>无人机就停在你头顶。附近的猎人又收到了你的位置。</color>");
                }
            }
            bool hidden = S.hideMoves > 0 || (S.HasCard("qi_lou_zhi_gui") && GameData.HasTag(Map, S.node, "shophouse"))
                       || (S.HasCard("ji_hou_feng") && (S.weather == "rain" || GameData.HasTag(Map, S.node, "trees")));
            if (S.hideMoves > 0) S.hideMoves--;
            bool scentGone = GameData.HasTag(Map, S.node, "water") || GameData.HasTag(Map, S.node, "market");
            foreach (var h in S.hunters.Where(x => x.alive && !x.alert && x.lured < 0 && x.stun == 0 && !Tutorial).ToList())
            {
                bool special = h.type == "dog" || h.type == "thermal";
                if (S.agentBlind && h.type == "agent") continue;
                if (hidden && !special) continue;
                int r = Mathf.Min(1, h.NoticeRange);
                if (S.fogNight) r = 0;
                if (h.type == "agent") r = Mathf.Max(r, 2);
                if (S.weather == "rain") r--;
                if (atDoor) r = Mathf.Max(r, 1);   // 站在锁着的门口，口罩也没用
                if (kind == "crowd") r = 0;
                if (kind == "cave" && CaveSafe(S.node)) r = -1;
                if (h.type == "dog") r = scentGone ? -1 : 2;
                if (h.type == "thermal") r = GameData.HasTag(Map, S.node, "water") || S.allyCover ? -1 : 1;
                if (h.type == "drone") r = S.allyCover || S.weather == "rain" || GameData.HasTag(Map, S.node, "shophouse") || GameData.HasTag(Map, S.node, "trees") ? -1 : 3;
                if (h.type == "dog" && !scentGone && S.trail.Contains(h.at) && r >= 0 && !(d[h.at] >= 0 && d[h.at] <= r))
                {
                    h.alert = true; S.spotted = true;
                    Log($"<color=#FF3B4E>{h.name}的狗闻到你刚走过的足迹，顺着追上来了。</color>");
                    continue;
                }
                if (d[h.at] >= 0 && d[h.at] <= r && maskOn && !special)
                {
                    // 口罩每夜只能挡一次
                    S.maskCharges--; maskOn = S.maskCharges > 0;
                    Log($"{h.name}看了你一眼，没认出来。" + (maskOn ? "" : "口罩今晚已经被看过了，下次就挡不住了。"));
                    continue;
                }
                if (d[h.at] >= 0 && d[h.at] <= r)
                {
                    h.alert = true; AddExposure(5); S.spotted = true;
                    Log($"<color=#FF3B4E>{h.name}发现你了。</color>");
                    if (h.type == "drone")
                    {
                        foreach (var o in S.hunters.Where(o => o.alive && d[o.at] >= 0 && d[o.at] <= 3)) o.alert = true;
                        Log("<color=#FF3B4E>无人机的红灯对准你。3 格内的猎人都收到了你的位置。</color>");
                        // 附近没有地面上的猎人：从远处叫一个增援过来（每晚一次）
                        if (!S.hunters.Any(o => o != h && o.alive && o.type != "drone" && d[o.at] >= 0 && d[o.at] <= 3) && !S.Has($"droneCall{S.night}"))
                        {
                            int sp = Enumerable.Range(0, Map.nodes.Length).Where(i => Map.On(i) && d[i] >= 4 && d[i] <= 5 && !S.safes.Contains(i) && !S.hunters.Any(o => o.at == i)).OrderBy(_ => rng.Next()).DefaultIfEmpty(-1).First();
                            if (sp >= 0)
                            {
                                S.Flag($"droneCall{S.night}");
                                bool lg = true; string t = "bounty"; for (int g = 0; g < 10; g++) { t = PickHunterType(ref lg); if (t != "drone" && t != "laogui") break; }
                                if (t == "drone" || t == "laogui") t = "bounty";
                                var nh = new Hunter { type = t, name = HunterName(t), at = sp, alert = true }; nh.next = ComputeNext(nh); S.hunters.Add(nh);
                                Log($"<color=#FF3B4E>附近没人，无人机把位置发了出去。一个{nh.name}从{Map.Node(sp).name}赶过来了。</color>");
                            }
                        }
                    }
                    if (h.type == "streamer")
                    {
                        foreach (var o in S.hunters) o.alert = true; AddExposure(10);
                        Log("<color=#FF3B4E>直播者对着你开了直播。全城的猎人都看到了。</color>");
                    }
                }
            }
            // 拉开距离：追你的人连续 2 步离你 4 格以上，就会跟丢你（雷达车、阿七、封城除外）
            foreach (var h in S.hunters.Where(x => x.alive && x.alert && x.stun == 0 && x.type != "aqi" && !(x.type == "radar" && S.ghost >= 50) && !Lockdown))
            {
                if (d[h.at] >= (S.ghost >= 80 ? 5 : 4)) { if (++h.lost >= 2) { h.alert = false; h.lost = 0; h.sprint = false; h.chase = 0; h.lured = S.node; h.lureTurns = 2; if (Visible(h)) Log($"<color=#7FD9A8>{h.name}跟丢你了，往你最后出现的地方去找。</color>"); } }
                else h.lost = 0;
            }
            // 雷达车：鬼化 50 以上，它一直知道你在哪
            foreach (var h in S.hunters.Where(x => x.alive && x.type == "radar" && !x.alert && S.ghost >= 50 && x.stun == 0)) { h.alert = true; Log("<color=#FF3B4E>鬼气雷达车的屏幕亮了：你的鬼气太重，它锁定了你。</color>"); }
            // 钉枪手：先瞄准，下一步你还在 2 格内就开枪
            foreach (var h in S.hunters.Where(x => x.alive && x.type == "nailgun" && x.stun == 0))
            {
                int dd = d[h.at];
                if (h.aim)
                {
                    h.aim = false;
                    if (dd >= 0 && dd <= 2) { S.steps = Mathf.Max(0, S.steps - 1); Sfx("hit_sharp"); Log("<color=#FF3B4E>砰——一根镇魂钉钉进你的影子。你的脚动不了。少 1 步。</color>"); }
                    else Log("钉子打在你刚才站的地方。你躲开了。");
                }
                else if (h.alert && dd >= 0 && dd <= 2) { h.aim = true; Log("<color=#FF3B4E>镇魂钉枪手举枪瞄准你！下一步走到 3 格以外。</color>"); }
            }
            // 封域小组：走到你回家的路上布阵
            foreach (var h in S.hunters.Where(x => x.alive && x.type == "sealer" && x.stun == 0))
            {
                if (h.cast > 0)
                {
                    if (--h.cast == 0) { if (!S.sealedNodes.Contains(h.at)) S.sealedNodes.Add(h.at); h.cast = -2; Log($"<color=#C9A0FF>封域小组在{Map.Node(h.at).name}布好了符阵。今晚你进不去那里了。</color>"); }
                }
                else if (h.cast == -1 && S.safes.Count > 0 && h.at != S.safes[0] && h.at != S.node)
                {
                    var home = PathTo(S.node, S.safes[0], new HashSet<int>());
                    if (home.Contains(h.at) && Dist(h.at, S.safes[0]) <= 2) { h.cast = 2; Log($"<color=#C9A0FF>封域小组停在{Map.Node(h.at).name}，开始布符阵（还要 2 步）。</color>"); }
                }
            }
            foreach (var h in S.hunters) h.next = ComputeNext(h);
            if (S.Has("狗"))
            {
                var near = S.hunters.FirstOrDefault(x => x.alive && x.stun <= 0 && Dist(S.node, x.at) == 1);
                if (near != null) { Log($"流浪狗对着{Map.Node(near.at).name}的方向低声叫。"); Sfx("bark"); }
            }
            return false;
        }

        public void ToggleEye()
        {
            if (S.phase != "board" || Current != null || S.eye || Blind) return;
            int cost = Map.id == "melaka" || S.weather == "rain" ? 2 : 4;
            S.eye = true; S.eyeNight = true; AddGhost(cost);
            Log($"你睁开鬼眼。世界变红了。鬼化 +{cost}。");
            Tip("eye", "鬼眼", "鬼眼开着的这一步，看得见藏起来的破煞组和路上的降头陷阱（红色的瓮）。走一步就会闭上。踩到陷阱会少 1 条命，还会把附近的猎人引过来。每次开鬼眼鬼化都会上升，鬼化满了就变成厉鬼。");
            CompassPing();
            var d = Bfs(S.node, null);
            foreach (var h in S.hunters.Where(x => x.alive && x.type == "pozhazu" && !x.alert && d[x.at] >= 0 && d[x.at] <= 2))
            {
                h.alert = true; h.next = ComputeNext(h);
                Log("<color=#FF3B4E>破煞组胸前的铜钱响了——他们感应到你身上漏出来的鬼气。</color>");
            }
            CheckGhost();
            Push();
        }

        public bool SenseReady(string kind) => kind switch
        {
            "hearing" => S.night >= S.senseHearingUntil,
            "sight" => S.night >= S.senseSightUntil,
            _ => S.night >= S.senseTouchUntil,
        };

        public void Sacrifice(string kind)
        {
            if (S.phase != "board" || Current != null || !SenseReady(kind)) return;
            AddGhost(15);
            switch (kind)
            {
                case "hearing": S.hearing = true; S.deafTo = S.night + 3; S.senseHearingUntil = S.night + 4; Log("你献出了听觉。整个城市安静了……可是你「看得见」每个猎人的脚步，连下一步都看得到。"); break;
                case "sight": S.sight = true; S.teleport = true; S.blindTo = S.night + 3; S.senseSightUntil = S.night + 4; Log("你献出了视觉。趁还看得清，点一个地方——你会直接出现在那里。"); break;
                default: S.touch = true; S.touchCharge = true; S.numbTo = S.night + 3; S.senseTouchUntil = S.night + 4; Log("你献出了触觉。下一个碰到你的猎人，会直接倒下。"); break;
            }
            Sfx("weird"); CompassPing();
            CheckGhost();
            Push();
        }

        /// <summary>罗盘追魂者：你用鬼力，他马上往你走一步，而且发现你。神龛旁边罗盘会乱转。</summary>
        void CompassPing()
        {
            if (GameData.HasTag(Map, S.node, "shrine")) { if (S.hunters.Any(h => h.alive && h.type == "compass")) Log("<color=#8FB8FF>神龛的香火搅乱了罗盘。</color>"); return; }
            foreach (var h in S.hunters.Where(h => h.alive && h.type == "compass" && h.stun == 0))
            {
                h.alert = true; S.spotted = true;
                var p = PathTo(h.at, S.node, HunterBlocked(h));
                if (p.Count > 2) { h.prev = h.at; h.at = p[1]; }
                h.next = ComputeNext(h);
                Log($"<color=#FF3B4E>{h.name}的罗盘指向你。他快步朝你走了过来。</color>");
            }
        }

        public int CardUses(string id) { var c = GameData.Card(id); return c == null ? 0 : (c.rarity == "传说" ? 1 : c.uses + (S.Lv(id) >= 2 ? 1 : 0)); }
        public int CardGhost(string id) { var c = GameData.Card(id); return c == null ? 0 : Mathf.Max(0, c.ghost - (S.Lv(id) >= 1 ? 1 : 0)); }
        public int UsesLeft(string id) => c_UsesLeft(id);
        int c_UsesLeft(string id)
        {
            var c = GameData.Card(id); if (c == null) return 0;
            if (c.rarity == "传说" && S.Has("legend:" + id)) return 0;
            return CardUses(id) - S.usedCards.Count(x => x == id);
        }
        /// <summary>这个权柄现在能不能用（地点标签、天气、时间）。不能用就返回原因。</summary>
        public string CardBlock(string id)
        {
            var c = GameData.Card(id); if (c == null || !c.pool) return null;
            if (!string.IsNullOrEmpty(c.tag) && !GameData.HasTag(Map, S.node, c.tag)) return $"要站在{GameData.TagName[c.tag]}";
            switch (c.cond)
            {
                case "rain": if (S.weather != "rain") return "要下雨"; break;
                case "!rain": if (S.weather == "rain") return "下雨不能用"; break;
                case "dark": if (DarkTier == 0 && S.weather != "blackout") return "城市还太亮"; break;
                case "midnight": if (!S.midnight) return "凌晨 1 点以后"; break;
                case "late": if (S.moves < 6) return "凌晨 3 点以后"; break;
                case "state": if (Map.id == "kl") return "只在外州"; break;
                case "ghost<60": if (S.ghost >= 60) return "鬼化太高"; break;
            }
            return null;
        }
        public bool CardReady(string id) => (S.loadout.Contains(id) || S.gear.Contains(id)) && !GameData.Card(id).passive && c_UsesLeft(id) > 0 && CardBlock(id) == null;
        string GearFrom(string type) => type switch { "sword" => "gear_sword", "compass" => "gear_compass", "nailgun" => "gear_nail", "radar" => "gear_scan", "sealer" => "gear_seal", "aqi" => "gear_scan", _ => null };

        public void UseCard(string id)
        {
            if (S.phase != "board" || Current != null || !CardReady(id)) return;
            var c = GameData.Card(id);
            if (c.target) { S.pendingCard = S.pendingCard == id ? "" : id; Log(S.pendingCard == "" ? "收起了权柄。" : $"「{c.name}」：点地图上一个发光的地点。"); Push(); return; }
            if (c.pool) { UseAbility(c, -1); return; }
            S.usedCards.Add(id); AddGhost(c.ghost); UseCharge(id);
            switch (id)
            {
                case "decoy": S.decoy = S.node; S.decoyTurns = 2; Log("你把纸人放在脚边。它慢慢长成你的样子。"); break;
                case "glimpse": S.eye = true; S.glimpseTraps = true; Log("阴视：你不动声色地看了一眼。今晚的降头陷阱你都看得见。"); break;
                case "seal":
                    var d = Bfs(S.node, null); int n = 0;
                    foreach (var h in S.hunters.Where(x => x.alive && !Immune(x) && d[x.at] >= 0 && d[x.at] <= 1)) { h.stun = 2; h.next = h.at; n++; }
                    Log(n > 0 ? $"镇煞符贴上去，{n} 个猎人定在原地。" : "你贴了一张符，可是身边没有人。"); break;
            }
            foreach (var h in S.hunters) if (h.stun == 0) h.next = ComputeNext(h);
            CheckGhost();
            Push();
        }

        /// <summary>用一个权柄池里的权柄（eff 是一串小指令）。</summary>
        void UseAbility(CardDef c, int target)
        {
            S.usedCards.Add(c.id); AddGhost(CardGhost(c.id));
            if (S.gear.Contains(c.id)) { S.gear.Remove(c.id); S.usedCards.RemoveAll(x => x == c.id); }
            if (CardGhost(c.id) > 0) CompassPing();
            if (c.rarity == "传说") S.Flag("legend:" + c.id);
            var parts = new List<string>();
            bool moved = false;
            foreach (var raw in c.eff.Split(';'))
            {
                var t = raw.Split(':'); string k = t[0]; int a1 = t.Length > 1 && int.TryParse(t[1], out var v1) ? v1 : 0; int a2 = t.Length > 2 && int.TryParse(t[2], out var v2) ? v2 : 0;
                var d = Bfs(S.node, null);
                IEnumerable<Hunter> Alive() => S.hunters.Where(h => h.alive);
                IEnumerable<Hunter> Stunnable() => S.hunters.Where(h => h.alive && !Immune(h));
                switch (k)
                {
                    case "seeR": case "seeAll": S.peek = true; break;
                    case "seeTraps": S.glimpseTraps = true; break;
                    case "revealHidden": S.revealHidden = true; break;
                    case "stun": foreach (var h in Stunnable().Where(h => d[h.at] >= 0 && d[h.at] <= a1)) { h.stun = Mathf.Max(h.stun, a2); h.next = h.at; h.sprint = false; } break;
                    case "stunAny": foreach (var h in Alive().Where(h => h.at == target)) { h.stun = Mathf.Max(h.stun, a1); h.next = h.at; h.sprint = false; h.aim = false; } break;
                    case "stunT": foreach (var h in Stunnable().Where(h => h.at == target)) { h.stun = Mathf.Max(h.stun, a1); h.next = h.at; h.sprint = false; } break;
                    case "areaStun": { var dt = Bfs(target, null); foreach (var h in Stunnable().Where(h => dt[h.at] >= 0 && dt[h.at] <= 1)) { h.stun = Mathf.Max(h.stun, a1); h.next = h.at; } } break;
                    case "loop": foreach (var h in Alive().Where(h => h.at == target)) { h.lured = h.at; h.lureTurns = a1; h.alert = true; } break;
                    case "loopR": foreach (var h in Alive().Where(h => d[h.at] >= 0 && d[h.at] <= a1)) { h.lured = h.at; h.lureTurns = a2; } break;
                    case "lure": { var dt = Bfs(target, null); foreach (var h in Alive().Where(h => !h.alert && dt[h.at] >= 0 && dt[h.at] <= 2)) { h.lured = target; h.lureTurns = a1; } } break;
                    case "lureAll": foreach (var h in Alive().Where(h => !h.alert)) { h.lured = target; h.lureTurns = a1; } break;
                    case "scatter":
                        foreach (var h in Alive())
                        {
                            var opts = Enumerable.Range(0, Map.nodes.Length).Where(i => Map.On(i) && d[i] >= 3).ToList();
                            if (opts.Count > 0) { h.lured = opts[rng.Next(opts.Count)]; h.lureTurns = a1; } h.alert = false; h.sprint = false; h.chase = 0;
                        }
                        break;
                    case "unalert": foreach (var h in Alive().Where(h => d[h.at] >= 0 && d[h.at] <= a1)) { h.alert = false; h.sprint = false; h.chase = 0; } break;
                    case "scare": foreach (var h in Alive().Where(h => (h.type == "bounty" || h.type == "streamer") && d[h.at] >= 0 && d[h.at] <= a1)) { h.alert = false; h.stun = Mathf.Max(h.stun, a2); h.next = h.at; } break;
                    case "swap": { var h = Alive().FirstOrDefault(x => x.at == target); if (h != null) { h.at = S.node; h.stun = Mathf.Max(h.stun, 1); h.alert = false; S.node = target; moved = true; } } break;
                    case "tp": case "tpTag": if (target >= 0) { if (c.eff.Contains("blockFrom")) S.blocked = S.node; S.node = target; moved = true; foreach (var h in Alive()) { h.alert = false; h.sprint = false; } } break;
                    case "blockT": S.blocked = target; break;
                    case "decoy": S.decoy = S.node; S.decoyTurns = a1; break;
                    case "mask": S.maskCharges += a1; break;
                    case "steps": S.steps = Mathf.Max(0, S.steps + a1); break;
                    case "expo": AddExposure(a1); break;
                    case "ghost": AddGhost(a1); break;
                    case "life": S.life = Mathf.Clamp(S.life + a1, 0, S.maxLife); break;
                    case "door": S.doorBonus += a1; break;
                    case "jump": if (rng.Next(2) == 0) { S.doorBonus += 9; parts.Add("门禁坏了，安全屋的门开了！"); } else { S.doorBonus -= 2; parts.Add("门锁得更死了：晚 2 步开。"); } break;
                    case "hide": S.hideMoves = Mathf.Max(S.hideMoves, a1); break;
                    case "fogStep": S.fogStep = true; break;
                    case "fog": S.fogNight = true; break;
                    case "autoEscape": S.autoEscape = true; break;
                    case "noTrap": S.noTrap = true; break;
                    case "restHere": S.restHere = S.node; break;
                    case "restHeal": S.restHeal = true; break;
                    case "haunt":
                        foreach (var i in Enumerable.Range(0, Map.nodes.Length).Where(i => Map.On(i) && i != S.node && !S.safes.Contains(i) && !S.haunts.Contains(i)).OrderBy(_ => rng.Next()).Take(a1)) S.haunts.Add(i);
                        parts.Add("凶宅：" + string.Join("、", S.haunts.Select(i => Map.Node(i).name)));
                        break;
                }
            }
            Log($"<color=#C9A0FF>「{c.name}」{c.desc}</color>" + (parts.Count > 0 ? " " + string.Join(" ", parts) : ""));
            Sfx("weird"); Did();
            if (S.life <= 0) { Death(null); return; }
            foreach (var h in S.hunters) h.next = h.stun > 0 ? h.at : ComputeNext(h);
            if (moved) { S.eye = false; AfterMove2(S.node); return; }
            CheckGhost(); Push();
        }

        bool CardTargetOk(string id, int i)
        {
            var pc = GameData.Card(id);
            if (pc != null && pc.pool)
            {
                if (!Map.On(i)) return false;
                bool free = i != S.node && !S.safes.Contains(i) && !S.hunters.Any(h => h.alive && h.at == i);
                int d = Dist(S.node, i);
                switch (pc.tgt)
                {
                    case "adj": return Map.Linked(S.node, i) && !S.hunters.Any(h => h.alive && h.at == i) && !S.safes.Contains(i);
                    case "r2": return free && d >= 1 && d <= 2;
                    case "r3": return free && d >= 1 && d <= 3;
                    case "any": return free;
                    case "tag": return free && GameData.HasTag(Map, i, pc.eff.Contains("tpTag:") ? pc.eff.Split(';')[0].Split(':')[1] : pc.tag);
                    case "node2": return d >= 0 && d <= 2;
                    case "hunter1": return d == 1 && S.hunters.Any(h => h.alive && h.at == i);
                    case "hunter2": return d >= 1 && d <= 2 && S.hunters.Any(h => h.alive && h.at == i);
                }
                return false;
            }
            if (id == "block") return Map.Linked(S.node, i) && !S.hunters.Any(h => h.alive && h.at == i) && !S.safes.Contains(i);
            if (id == "bell") { int d = Dist(S.node, i); return d >= 1 && d <= 2; }
            return false;
        }

        void ApplyTarget(int i)
        {
            var id = S.pendingCard; S.pendingCard = ""; var c = GameData.Card(id);
            if (c.pool) { UseAbility(c, i); return; }
            S.usedCards.Add(id); AddGhost(c.ghost); UseCharge(id);
            if (id == "block") { S.blocked = i; Log($"你把封路符贴在通往{Map.Node(i).name}的路口。今晚猎人进不去。"); }
            if (id == "bell")
            {
                foreach (var h in S.hunters.Where(x => x.alive)) { h.lured = i; h.lureTurns = 2; h.alert = false; }
                Log($"引魂铃在{Map.Node(i).name}响了。所有猎人都转过头去。");
            }
            foreach (var h in S.hunters) if (h.stun == 0) h.next = ComputeNext(h);
            CheckGhost();
            Push();
        }

        public bool CanFreeze => S != null && S.phase == "board" && Current == null && S.frags > 0 && S.night >= 3;
        /// <summary>捏碎一片契约碎片：所有猎人停一步。</summary>
        public void FragFreeze()
        {
            if (!CanFreeze) return;
            S.frags--;
            foreach (var h in S.hunters.Where(x => x.alive && !Immune(x))) { h.stun = Mathf.Max(h.stun, 1); h.next = h.at; h.sprint = false; }
            CompassPing();
            Log("你捏碎一片契约碎片。整条街的时间停了一下——所有猎人都停住一步。");
            Sfx("weird"); Push();
        }

        public bool CanTravel => S.phase == "board" && Current == null && S.node == Map.station;

        public void TravelMenu()
        {
            if (!CanTravel) return;
            var p = new Page { Title = "远行", Body = "坐夜班巴士离开。今晚就在车上度过；到了别的州，吉隆坡的猎人会跟丢你一阵子。" };
            foreach (var m in GameData.Maps.Where(x => x.id != S.map && x.id != "tutorial"))
            {
                var mm = m;
                p.Choices.Add(new Choice(mm.name, () => Travel(mm.id), GameData.TripText(S.map, mm.id)));
            }
            p.Choices.Add(new Choice("还是留下", () => { Current = null; Push(); }));
            Show(p);
        }

        void Travel(string to)
        {
            bool leavingKl = S.map == "kl";
            S.map = to; S.closedEdges.Clear(); S.extraEdges.Clear();
            var bm = GameData.Map(to); S.layout = bm.layouts == null ? 0 : rng.Next(bm.layouts.Length + 1);
            S.node = Map.station; S.lostTrack = true;
            int before = S.exposure;
            if (leavingKl) S.exposure = 0; else AddExposure(-20);
            S.life = Mathf.Min(S.maxLife, S.life + 1);
            Did(false); S.lastSafe = -1;
            S.phase = "rest";
            var p = new Page { Title = "夜班巴士", Body = $"车窗外的路灯一盏一盏往后退。天亮的时候，你到了{Map.name}。" +
                (leavingKl ? "\n\n离开吉隆坡，没有人认得你了。" : "") + $"\n\n<color=#8B93A3>暴露 {before} → {S.exposure} · 生命 +1</color>" };
            p.Choices.Add(new Choice("睡一下", NextNight));
            Show(p);
        }

        public void HideHere() { if (S.phase == "board" && Current == null && !Tutorial) { Tip("rest", "露宿", "躲到天亮 = 在外面过夜：有机会被找到（人多的地方、Mamak 据点、洞穴比较安全）。走满 3 步才回 1 条命，暴露不会降。连续露宿会越来越危险。"); Log("你缩进一个角落，打算熬到天亮。"); EndNight(false); } }

        // ================= 被抓：屏息 =================

        void StartCatch(Hunter h)
        {
            catcher = h;
            if (S.Has("支持者") && !S.Has("支持者用过"))
            {
                S.Flag("支持者用过");
                var sp = new Page { Title = "有人挡在你前面", Body = $"一群举着手机的年轻人突然冲出来，挡在你和{h.name}中间。\n\n「他没杀过人！你们在追的是一个人！」\n\n是那个三色猫头像的网友带来的人。" };
                sp.Choices.Add(new Choice("趁乱跑掉", () => CatchResult(true)));
                Show(sp); return;
            }
            S.nCatch++;
            if (S.autoEscape)
            {
                S.autoEscape = false; Log("<color=#C9A0FF>抓住你的那一刻，他手里只剩一个纸扎人／一具空壳。你已经跑开了。</color>");
                CatchResult(true); return;
            }
            if ((S.night >= 3 || Tutorial) && !Numb && (S.frags > 0 || S.maskCharges > 0))
            {
                var cp = new Page { Title = $"{h.name}来了", Body = $"{h.name}已经走到你面前。你还有一点时间做决定。" };
                cp.Choices.Add(new Choice("捏碎一片契约碎片", () => { S.frags--; Log("碎片在你手里化成黑烟。他眼前一花，你趁机跑开。"); CatchResult(true); }, $"一定挣脱 · 碎片 -1（剩 {S.frags}）") { Enabled = S.frags > 0 });
                cp.Choices.Add(new Choice("把口罩甩到他脸上", () => { S.maskCharges = 0; Log("口罩糊在他脸上。你转身就跑。"); CatchResult(true); }, "一定挣脱 · 今晚口罩没了") { Enabled = S.maskCharges > 0 });
                cp.Choices.Add(new Choice("屏住呼吸", () => Show(BreathPage(h)), "小游戏：成功就没事，失败生命 -1"));
                Show(cp); return;
            }
            Show(BreathPage(h));
        }

        Page BreathPage(Hunter h)
        {
            Sfx("heartbeat");
            return new Page { Title = $"{h.name}来了", Body = $"脚步声停在你面前。屏住呼吸——在心跳落进绿色的时候按下去。",
                Breath = MakeBreath(h.name, h.type == "laogui" ? 1.6f : h.type == "pozhazu" ? 1.35f : 1f + S.night / 40f) };
        }

        int catchTo = -1;   // 被堵在开了门的安全屋门口：挣脱成功就冲进去
        public void CatchResult(bool ok)
        {
            int dash = catchTo; catchTo = -1;
            var h = catcher ?? S.hunters.FirstOrDefault(x => x.alive && x.at == S.node);
            Current = null;
            if (Tutorial)
            {
                if (h != null) { h.stun = 9; h.alert = false; h.next = h.at; }
                Log(ok ? "你挣脱了。正式开始以后，被抓到又没挣脱，会少 1 条命。" : "这次是教学，不算。正式开始以后，失败会少 1 条命。");
                Push(); return;
            }
            if (h != null) { h.stun = 1; h.alert = true; }
            string lair = S.map + ":" + S.node;
            if (!S.lairs.Contains(lair)) { S.lairs.Add(lair); if (S.lairs.Count > 4) S.lairs.RemoveAt(0); Log($"<color=#FF3B4E>{Map.Node(S.node).name}被猎人记住了，变成了猎人窝。</color>"); }
            if (ok && dash >= 0 && S.phase == "board")
            {
                S.node = dash; Log($"<color=#FFC857>你屏住呼吸，从{h?.name}身边钻了过去，撞开安全屋的门冲了进去。</color>");
                foreach (var x in S.hunters) x.next = ComputeNext(x);
                EndNight(true); return;
            }
            if (ok) { AddExposure(5); Log($"你屏住呼吸。{h?.name}从你身边走了过去。"); }
            else
            {
                S.life -= 1; AddExposure(12);
                string lost;
                if (S.hasKey) { S.hasKey = false; lost = "钥匙被抢走了"; }
                else if (S.maskCharges > 0) { S.maskCharges = 0; lost = "口罩被扯掉了，今晚挡不了了"; }
                else { AddGhost(5); lost = "伤口渗出黑气，鬼化 +5"; }
                var pv = S.loadout.Where(x => GameData.Card(x) is CardDef pc && pc.passive && !pc.pool).ToList();
                if (pv.Count > 0 && rng.Next(100) < 25) { var gone = pv[rng.Next(pv.Count)]; S.cards.Remove(gone); S.loadout.Remove(gone); lost += $"，「{GameData.Card(gone).name}」在扭打中弄丢了"; }
                Log($"<color=#FF3B4E>{h?.name}一把抓住你。你挣脱跑开，可是挨了一顿，还被拍了照。生命 -1，暴露 +12，{lost}。</color>");
                if (S.life <= 0) { Death(h); return; }
            }
            foreach (var x in S.hunters) x.next = ComputeNext(x);
            if (S.phase == "rest")
            {
                if (!ok) { S.hurt = true; restNote += "\n<color=#FF3B4E>你被拖出巷子打了一顿。明晚你一身是伤，少走 1 步。</color>"; }
                RestPage(false); return;
            }
            if (S.steps <= 0) { EndNight(false); return; }
            Push();
        }

        // ================= 「？」事件 =================

        void EventPage()
        {
            var pool = EventPool().ToList();
            if (pool.Count == 0) { AfterEvent(); return; }
            var ev = PendingEvent();
            if (ev == null)
            {
                // 已经开了头的线，比较容易再碰到
                var weighted = pool.SelectMany(e => ThreadOf(e) is string t && S.Thread(t) > 0 ? new[] { e, e, e } : new[] { e }).ToList();
                ev = weighted[rng.Next(weighted.Count)];
            }
            string place = Map.Node(S.node).name;
            var p = new Page { Title = place, Body = Fill(ev.Scene, place) + (string.IsNullOrEmpty(ev.Detail) ? "" : "\n\n" + Fill(ev.Detail, place)), Modal = S.phase == "board", Kicker = "事件" };
            foreach (var opt in ev.Options)
            {
                var o = opt;
                int arrow = o.IndexOf('→');
                string head = arrow > 0 ? o.Substring(0, arrow) : o;
                string label = Regex.Replace(head, @"（[^）]*）", "").Trim();
                var evv = ev;
                p.Choices.Add(new Choice(Fill(label, place), () => ResolveEvent(o, place, evv)));
            }
            Show(p);
        }

        static readonly Regex StatRx = new Regex(@"(暴露|鬼化|理智|体力|伤势)\s*([+-]\d+)");

        void ResolveEvent(string opt, string place, EventDef ev = null)
        {
            int arrow = opt.IndexOf('→');
            string head = arrow > 0 ? opt.Substring(0, arrow) : opt;
            string res = arrow > 0 ? opt.Substring(arrow + 1).Trim() : "";
            if (head.Contains("判定") && res.Contains("成功") && res.Contains("失败"))
            {
                bool ok = rng.Next(100) < 65 - S.exposure / 5;
                var m = Regex.Match(res, ok ? @"成功[：:]([^；;]*)" : @"失败[：:]([^；;]*)");
                res = (ok ? "成功：" : "失败：") + (m.Success ? m.Groups[1].Value : "");
            }
            int life = 0, mood = 0; var sum = new List<string>();
            foreach (Match m in StatRx.Matches(head + " " + res))
            {
                int v = int.Parse(m.Groups[2].Value);
                switch (m.Groups[1].Value)
                {
                    case "暴露": AddExposure(v); sum.Add($"暴露 {v:+#;-#}"); break;
                    case "鬼化": AddGhost(v); sum.Add($"鬼化 {v:+#;-#}"); break;
                    case "伤势": life -= v; break;
                    default: mood += v; break;
                }
            }
            if (mood >= 8) life++; else if (mood <= -8) life--;
            life = Mathf.Max(life, -1);
            if (life != 0) { S.life = Mathf.Clamp(S.life + life, 0, S.maxLife); sum.Add($"生命 {life:+#;-#}"); }
            foreach (Match m in Regex.Matches(res, @"获得装备「([^」]+)」"))
            {
                string item = m.Groups[1].Value;
                var c = GameData.CardByName(item);
                if (c != null) { if (GainCard(c.id)) sum.Add($"获得道具「{c.name}」"); continue; }
                switch (item)
                {
                    case "白蜡烛": AddGhost(-5); sum.Add("白蜡烛：鬼化 -5"); break;
                    case "干净手机": AddExposure(-15); sum.Add("干净手机：暴露 -15"); break;
                    case "月饼": S.life = Mathf.Min(S.maxLife, S.life + 1); sum.Add("月饼：生命 +1"); break;
                }
            }
            foreach (Match m in Regex.Matches(res, @"获得【([^】]+)】线索"))
            {
                S.clues++; sum.Add($"线索「{m.Groups[1].Value}」");
                if (S.clues % 3 == 0) { S.frags++; sum.Add("三条线索拼出了一张契约碎片"); }
            }
            if (ev != null) AdvanceThread(ev, opt, sum);
            string text = Regex.Replace(Fill(res, place), @"[，。；]?\s*(暴露|鬼化|理智|体力|伤势|罪孽|令吉)\s*[+-]\d+%?", "").Trim();
            var p = new Page { Title = place, Body = (text.Length > 0 ? text : "……") + (sum.Count > 0 ? $"\n\n<color=#8B93A3>{string.Join(" · ", sum.Select(Paint))}</color>" : ""), Modal = S.phase == "board", Kicker = "事件" };
            p.Choices.Add(new Choice("继续", AfterEvent));
            Did();
            if (CheckGhost()) return;
            if (S.life <= 0) { Death(null); return; }
            Show(p);
        }

        void AfterEvent()
        {
            Current = null;
            if (S.steps <= 0) { EndNight(false); return; }
            Push();
        }

        static string Fill(string t, string place)
        {
            if (string.IsNullOrEmpty(t)) return t;
            t = t.Replace("{区域}", place);
            t = Regex.Replace(t, @"\{NPC:([^}]+)\}", "$1");
            t = Regex.Replace(t, @"\{[^}:]+:([^}]+)\}", "$1");
            t = Regex.Replace(t, @"\{NPC\}", "那个人");
            t = Regex.Replace(t, @"\{[^}]+\}", "");
            return t;
        }

        // ================= 天亮：安全屋或露宿 =================

        void EndNight(bool safe)
        {
            if (Tutorial) { TutorialEnd(); return; }
            S.phase = "rest"; S.eye = false;
            restNote = "";
            if (S.eyeNight && !S.spotted) { AddGhost(-2); restNote += "\n<color=#8B93A3>你开了鬼眼，可是整夜没被任何人发现。鬼气退回去一点。鬼化 -2</color>"; }
            if (!S.didSomething) { AddGhost(3); restNote += "\n<color=#FF3B4E>今晚你只是在躲。鬼气在身体里一点一点积起来。鬼化 +3</color>"; }
            if (!safe && S.special == "lockcity") { safe = true; restNote += "\n<color=#7FD9A8>天亮了，路障撤了。你在封城的一夜里撑了过来。</color>"; }
            if (safe)
            {
                S.life = Mathf.Min(S.maxLife, S.life + 1); AddExposure(-10); S.hideStreak = 0;
                if (S.ghost > 0) { AddGhost(-3); restNote += "\n<color=#8B93A3>关上门睡了一觉，身上的黑气退了一点。鬼化 -3</color>"; }
                if (S.lastSafeMap == S.map && S.lastSafe == S.node) { AddExposure(10); restNote += "\n<color=#FF3B4E>连续两夜躲在同一个地方，楼下的人开始注意你了。暴露 +10</color>"; }
                S.lastSafe = S.node; S.lastSafeMap = S.map;
                if (CheckGhost()) return;
                RestPage(true); return;
            }
            S.lastSafe = -1;
            if (CheckGhost()) return;
            var kind = Map.Node(S.node).kind;
            bool sure = S.restHere == S.node || S.haunts.Contains(S.node) || (S.HasCard("di_zhu_zhi_you") && GameData.HasTag(Map, S.node, "shrine"));
            if (sure && S.restHeal) { S.life = Mathf.Min(S.maxLife, S.life + 1); restNote += "\n<color=#C9A0FF>拿督公守了你一整夜。生命 +1。</color>"; }
            if (sure) restNote += "\n<color=#C9A0FF>这里今晚没有人会找来。</color>";
            float risk = sure ? 0f : CaveSafe(S.node) || S.dens.Contains(S.map + ":" + S.node) ? 0.05f : (kind == "crowd" ? 0.15f : 0.25f) + S.exposure / 300f;
            // 连续露宿越来越危险；一步都没走就躲，广播说的地方就是你在的地方
            risk += 0.15f * S.hideStreak;
            if (S.moves == 0) { risk += 0.2f; restNote += "\n<color=#FF3B4E>你一步都没走。广播说的地方，就是你躲的地方。</color>"; }
            if (S.hideStreak > 0) restNote += $"\n<color=#FF3B4E>你已经连续 {S.hideStreak + 1} 夜睡在街上，猎人开始摸清你的习惯。</color>";
            S.hideStreak++;
            if (kind == "cave" && Map.id == "perak" && CaveSafe(S.node)) { S.Flag($"cave:{S.map}:{S.node}:used"); restNote += "\n<color=#B9A6FF>这个洞你躲过了。下次再来，他们会先搜这里。</color>"; }
            if (S.moves >= 3) { S.life = Mathf.Min(S.maxLife, S.life + 1); restNote += "\n<color=#8B93A3>你跑了一整夜，倒在路边睡着了。生命 +1，暴露不会降。</color>"; }
            else restNote += "\n<color=#8B93A3>在外面睡不好：不回血，暴露也不会降。</color>";
            if (rng.NextDouble() < risk)
            {
                var h = new Hunter { type = "bounty", name = "拾骨人", at = S.node };
                catcher = h;
                var p = new Page { Title = "有人找上门", Body = $"凌晨四点，{Map.Node(S.node).name}的巷子里有手电筒的光扫过来。屏住呼吸。",
                    Breath = MakeBreath("拾骨人", 1f + S.night / 40f) };
                Show(p); return;
            }
            RestPage(false);
        }

        string NightSummary()
        {
            string D(int v) => v > 0 ? $"+{v}" : v.ToString();
            var got = S.nGot.Count > 0 ? string.Join("、", S.nGot) : "没有";
            return $"\n\n<b>今晚小结</b>\n· 被抓 {S.nCatch} 次 · 路上拿到：{got}\n· 鬼化 {D(S.ghost - S.n0ghost)} · 暴露 {D(S.exposure - S.n0exp)} · 碎片 {D(S.frags - S.n0frag)}";
        }

        void RestPage(bool safe)
        {
            S.phase = "rest";
            var p = new Page { Title = safe ? "安全屋" : "露宿",
                Body = (safe ? (HavenName(S.node) is string hn ? $"{hn}。门锁上了，有人替你守着。" : "门锁上了。你点了一支香，靠着墙睡着了。") + "\n\n<color=#8B93A3>生命 +1 · 暴露 -10</color>"
                             : $"你缩在{Map.Node(S.node).name}的角落，睡睡醒醒。") + restNote +
                       NightSummary() +
                       $"\n\n<color=#8B93A3>生命 {S.life}/{S.maxLife} · 鬼化 {S.ghost} · 暴露 {S.exposure} · 契约碎片 {S.frags}</color>" };
            if (safe)
            {
                if (!S.Has($"draft{S.night}") && GameData.Pool.Count > 0 && S.drafts < DraftCap)
                {
                    p.Choices.Add(new Choice("规约屋：付 1 片碎片", () => { S.frags--; DraftPage(); }, $"三选一拿权柄（你有 {S.frags} 片）· 这一局还能去 {DraftCap - S.drafts} 次") { Style = "card", Enabled = S.frags >= 1 });
                    int gc = 10 + 5 * S.ghostDrafts;   // 用鬼气换越换越贵
                    p.Choices.Add(new Choice("规约屋：用鬼气换", () => { S.ghostDrafts++; AddGhost(gc); if (CheckGhost()) return; DraftPage(); }, $"三选一拿权柄 · 鬼化 +{gc}（现在 {S.ghost}）· 下次 +{gc + 5}") { Style = "sense" });
                }
                var fz = AvailFusions();
                if (fz.Count > 0) p.Choices.Add(new Choice("融合权柄", FusionPage, $"有 {fz.Count} 个可以融合") { Style = "sense" });
                p.Choices.Add(new Choice("人物", () => PeoplePage(() => RestPage(true)), "看你和每个人的关系、信任度") { Style = "plain" });
                p.Choices.Add(new Choice("改写契约", ContractPage, S.frags > 0 ? $"你有 {S.frags} 张契约碎片" : "还没有契约碎片") { Enabled = true });
                p.Choices.Add(new Choice("整理明晚带的东西", LoadoutPage, "最多带 3 样：" + string.Join("、", S.loadout.Select(x => GameData.Card(x).name))));
            }
            p.Choices.Add(new Choice("睡觉", NextNight, S.night >= 30 ? "月亮快圆了" : $"明晚是第 {S.night + 1} 夜"));
            Show(p);
        }

        void ContractPage()
        {
            var p = new Page { Title = "血契", Body = $"你摊开那张发黄的契纸。条文是用血写的，碎片贴上去，字会自己变。\n\n<color=#8B93A3>契约碎片：{S.frags}</color>" };
            foreach (var c in GameData.Clauses)
            {
                var cc = c;
                if (S.rewritten.Contains(cc.id)) { p.Choices.Add(new Choice($"<s>{cc.text}</s>", null, $"已改为：{cc.rewrite}") { Enabled = false }); continue; }
                bool ok = S.frags >= cc.cost && S.night >= cc.fromNight;
                string why = S.night < cc.fromNight ? $"第 {cc.fromNight} 夜之后才能改" : $"需要 {cc.cost} 张碎片 · 改成「{cc.rewrite}」（{cc.effect}）";
                p.Choices.Add(new Choice(cc.text, () =>
                {
                    S.frags -= cc.cost; S.rewritten.Add(cc.id);
                    if (cc.id == "broadcast" || cc.id == "inherit") AddGhost(10);
                    Toast = $"条文改写了：{cc.rewrite}";
                    ContractPage();
                }, why) { Enabled = ok });
            }
            p.Choices.Add(new Choice("收起来", () => RestPage(true)));
            Show(p);
        }

        static readonly Dictionary<string, int> RarityW = new Dictionary<string, int> { { "普通", 50 }, { "罕见", 35 }, { "稀有", 25 }, { "传说", 10 } };

        /// <summary>规约屋：每晚在安全屋三选一。</summary>
        const int DraftCap = 8;   // 一局最多去规约屋 8 次

        // ---------- 掀翻摊子：在巴刹、水边弄出大动静，调虎离山 ----------
        public bool CanBang => S != null && S.phase == "board" && Current == null && S.steps > 0 && S.night >= 2 && !Tutorial && !S.Has($"bang{S.night}")
                               && (GameData.HasTag(Map, S.node, "market") || GameData.HasTag(Map, S.node, "water"));
        public void Bang()
        {
            if (!CanBang) return;
            S.Flag($"bang{S.night}");
            S.steps--; S.moves++; S.hour++; S.eye = false; S.peek = false;
            var d = Bfs(S.node, null); int n = 0;
            foreach (var h in S.hunters.Where(x => x.alive && x.stun == 0 && d[x.at] >= 0 && d[x.at] <= 3 && x.type != "aqi"))
            { h.alert = false; h.sprint = false; h.chase = 0; h.lured = S.node; h.lureTurns = 3; n++; }
            AddExposure(5); Sfx("glass");
            Log(GameData.HasTag(Map, S.node, "water") ? "<color=#FFC857>你把一整排空油桶推进水里，轰的一声。</color>" : "<color=#FFC857>你掀翻了一整排摊子，锅碗瓢盆滚了满地。</color>");
            Log(n > 0 ? $"<color=#FF9A3C>3 格内的 {n} 个猎人全被吸过来了——他们以为你还在这里。快走！</color>" : "附近没有人。只是白白弄出一身汗。");
            foreach (var h in S.hunters) h.next = ComputeNext(h);
            if (HunterPhase()) return;
            AfterMove2(S.node);
        }

        // ---------- 打电话求援：信任换支援 ----------
        public bool CanCall(string who) => S != null && S.phase == "board" && Current == null && !Tutorial && S.Intimacy(who) >= 4 && !S.Has($"call{S.night}") && S.Has(who == "苏棠" ? "scene:su1" : "scene:cy1") && !(who == "苏棠" && S.Has("苏棠出卖"));
        public void Call(string who)
        {
            if (!CanCall(who)) return;
            S.Flag($"call{S.night}"); S.AddIntimacy(who, -1);
            if (who == "苏棠")
            {
                S.watchAll = true; S.allyCover = true;
                Log("<color=#FF8FB3>苏棠接起电话：「我在看店里的监视器……我帮你盯着。」今晚看得到所有猎人，无人机和热成像也找不到你。信任 -1。</color>");
            }
            else
            {
                var d = Bfs(S.node, null); int n = 0;
                var far = Enumerable.Range(0, Map.nodes.Length).Where(i => Map.On(i) && d[i] >= 4).ToList();
                foreach (var h in S.hunters.Where(x => x.alive && (x.type == "agent" || x.type == "sword" || x.type == "compass" || x.type == "nailgun" || x.type == "radar" || x.type == "sealer" || x.type == "pozhazu")))
                { h.alert = false; h.sprint = false; h.cast = -1; h.aim = false; if (far.Count > 0) { h.lured = far[rng.Next(far.Count)]; h.lureTurns = 3; } n++; }
                Log($"<color=#8FB8FF>陈砚压低声音：「我发一条假指令。」{(n > 0 ? $"{n} 个特别事务署的人被调走了" : "今晚特别事务署的人本来就不多")}。信任 -1。</color>");
            }
            Did(); foreach (var h in S.hunters) h.next = ComputeNext(h); Push();
        }

        void DraftPage()
        {
            S.Flag($"draft{S.night}"); S.drafts++;
            if (Memo != null && !Memo.tips.Contains("draft")) { Memo.tips.Add("draft"); GameState.SaveMemo(Memo); }
            // 传说只从剧情拿；装备只从猎人身上抢
            var pool = GameData.Pool.Where(c => !c.fused && S.Lv(c.id) < 2 && c.rarity != "传说" && c.rarity != "装备").ToList();
            var pick = new List<CardDef>();
            for (int k = 0; k < 3 && pool.Count > 0; k++)
            {
                int tot = pool.Sum(c => RarityW.TryGetValue(c.rarity, out var w) ? w : 10), r = rng.Next(tot);
                foreach (var c in pool) { r -= RarityW.TryGetValue(c.rarity, out var w) ? w : 10; if (r < 0) { pick.Add(c); pool.Remove(c); break; } }
            }
            var p = new Page { Title = "规约屋", Body = "凌晨的规约屋只亮着一盏油灯。柜台上摆着三张发黄的契纸，每一张写着一种「鬼的力量」。\n\n拿一张。拿到已经有的，就是把它练得更熟（鬼化代价 -1；再一次，每晚多用一次）——强化要多付 1 片碎片。" };
            foreach (var c in pick)
            {
                var cc = c; bool own = S.cards.Contains(c.id);
                string sub = $"{c.rarity} · {c.kind}{(string.IsNullOrEmpty(c.tag) ? "" : " · 要站在" + GameData.TagName[c.tag])}\n{c.desc}\n弱点：{c.weak}";
                p.Choices.Add(new Choice((own ? "强化 " : "") + c.name + (own ? $" +{S.Lv(c.id) + 1}" : ""), () =>
                {
                    if (S.cards.Contains(cc.id)) { S.frags--; S.SetLv(cc.id, S.Lv(cc.id) + 1); Toast = $"「{cc.name}」强化了（碎片 -1）"; }
                    else { GainCard(cc.id); Toast = $"拿到权柄「{cc.name}」"; }
                    RestPage(true);
                }, sub + (own ? $"\n强化要付 1 片碎片（你有 {S.frags}）" : "")) { Style = cc.rarity == "稀有" ? "eye" : "card", Enabled = !own || S.frags >= 1 });
            }
            p.Choices.Add(new Choice("今晚不拿", () => RestPage(true)));
            Show(p);
        }

        List<FusionDef> AvailFusions() => GameData.Fusions.Where(f => S.cards.Contains(f.a) && S.cards.Contains(f.b) && !S.cards.Contains(f.id)).ToList();

        void FusionPage()
        {
            var p = new Page { Title = "融合权柄", Body = "两种力量揉成一种。原来的两个会消失，换来一个全新的权柄。" };
            foreach (var f in AvailFusions())
            {
                var ff = f;
                p.Choices.Add(new Choice($"{GameData.Card(f.a).name} ＋ {GameData.Card(f.b).name} → {f.name}", () =>
                {
                    S.cards.Remove(ff.a); S.cards.Remove(ff.b); S.loadout.Remove(ff.a); S.loadout.Remove(ff.b); S.SetLv(ff.a, 0); S.SetLv(ff.b, 0);
                    AddGhost(ff.ghost); GainCard(ff.id);
                    if (!S.loadout.Contains(ff.id) && S.loadout.Count < 3) S.loadout.Add(ff.id);
                    Toast = $"融合成「{ff.name}」。鬼化 +{ff.ghost}";
                    if (CheckGhost()) return;
                    RestPage(true);
                }, $"{f.desc}\n鬼化 +{f.ghost}"));
            }
            p.Choices.Add(new Choice("先不要", () => RestPage(true)));
            Show(p);
        }

        /// <summary>人物：认识的人、信任度、下一个门槛、你知道的事。</summary>
        void PeoplePage(Action back)
        {
            string Bar(int v) => $"<color=#FF8FB3>{new string('●', Mathf.Clamp(v, 0, 10))}</color><color=#4A4A55>{new string('○', 10 - Mathf.Clamp(v, 0, 10))}</color> {v}/10";
            var parts = new List<string>(); var rows = new List<(string, string)>();
            void Card(string name, string role, bool met, int? trust, string[] marks, params (bool on, string text)[] notes)
            {
                if (!met) { rows.Add(("", "<b>？？？</b>\n<color=#8B93A3>还没遇到。</color>")); return; }
                var t = $"<b>{name}</b>　<color=#8B93A3>{role}</color>";
                if (trust.HasValue) t += "\n信任 " + Bar(trust.Value);
                if (trust.HasValue && marks != null)
                    foreach (var mk in marks) { var kv = mk.Split('|'); int need = int.Parse(kv[0]); t += $"\n<color={(trust.Value >= need ? "#7FD9A8" : "#8B93A3")}>{(trust.Value >= need ? "●" : "○")} 到 {need}：{kv[1]}</color>"; }
                foreach (var n in notes) if (n.on) t += $"\n<color=#FFC857>· {n.text}</color>";
                rows.Add((name == "阿七" ? "h:aqi" : "n:" + name, t));
            }
            int su = S.Intimacy("苏棠"), cy = S.Intimacy("陈砚");
            Card("苏棠", "茨厂街便利店，你的邻居", S.Has("scene:su1"), S.Has("苏棠出卖") ? (int?)null : su,
                new[] { "2|晚上可以去便利店拿东西（药、口罩、钥匙、上香）", "4|最后几夜，她会跟你说心里话", "7|她愿意为你做任何事" },
                (S.Has("苏棠出卖"), "她出卖了你。便利店被烧了。"), (S.Has("救弟弟"), "你帮她弟弟凑到了手术费"), (S.Has("答应凑钱") && !S.Has("救弟弟"), "你答应过帮她凑钱"));
            Card("陈砚", "特别事务署行动组长，追你的人", S.Has("scene:cy1"), cy,
                new[] { "2|晚上可以去她车上拿东西", "4|她开始站在你这边", "7|她愿意为你违抗命令" });
            Card("老鬼", "拾骨人的头目", S.Has("scene:lg1") || S.Has("欠老鬼") || S.Has("陈伯线索"), null, null,
                (S.Has("欠老鬼"), "你收了他的摩托钥匙：他随时知道你骑去哪"), (S.Has("陈伯线索"), "他说陈伯被关在巴生港"), (S.Has("救陈伯"), "你用碎片换回了陈伯"));
            Card("父亲", "欠下这笔债的人", S.Has("父亲线索") || S.Has("见过父亲") || S.Has("父亲来信"), null, null,
                (S.Has("父亲线索") && !S.Has("见过父亲"), "他住在怡保的锡矿湖边"), (S.Has("见过父亲"), "你见过他了。他说月圆那晚，这笔账他来还"));
            Card("阿七", "排在名单最前面的候选人", S.Has("met:aqi"), null, null, (true, "第 22、26、29 夜会出来追你"));
            var know = new List<string>();
            if (S.clues > 0) know.Add($"关于阿嫲的线索：{S.clues} 条（每 3 条拼出一片碎片）");
            if (S.rewritten.Count > 0) know.Add("改写过的条文：" + string.Join("、", S.rewritten.Select(x => GameData.Clauses.FirstOrDefault(c => c.id == x)?.rewrite ?? x)));
            if (know.Count > 0) parts.Add("<b>你知道的事</b>\n" + string.Join("\n", know.Select(k => "· " + k)));
            var p = new Page { Title = "人物", Body = parts.Count > 0 ? string.Join("\n\n", parts) : null, Rows = rows };
            p.Choices.Add(new Choice("猎人图鉴", () => HunterBookPage(() => PeoplePage(back)), "见过的猎人：会做什么、怎么对付") { Style = "plain" });
            p.Choices.Add(new Choice("返回", back));
            Show(p);
        }

        void LoadoutPage()
        {
            var p = new Page { Title = "明晚带什么", Body = $"权柄和道具加起来，最多带 3 样。\n<color=#C9A0FF>【权柄】</color>是你身上鬼的力量，这一局一直都在，每晚按次数用。\n<color=#FFC857>【道具】</color>是实体的东西：被动的带着就有效；会用掉的有次数，用完就没了。\n\n<color=#8B93A3>已选 {S.loadout.Count}/3</color>" };
            foreach (var id in S.cards)
            {
                var c = GameData.Card(id); bool on = S.loadout.Contains(id);
                int lv = S.Lv(id); string lvT = lv > 0 ? $" +{lv}" : "";
                string extra = c.pool ? $"\n<size=26>{(c.rarity == "" ? "" : c.rarity + " · ")}{(string.IsNullOrEmpty(c.tag) ? "" : "要站在" + GameData.TagName[c.tag] + " · ")}每晚 {CardUses(id)} 次{(CardGhost(id) > 0 ? " · 鬼化 +" + CardGhost(id) : "")}{(string.IsNullOrEmpty(c.weak) ? "" : "\n弱点：" + c.weak)}</size>" : "";
                p.Choices.Add(new Choice((on ? "◆ " : "◇ ") + $"<color={(KindOf(id) == "权柄" ? "#C9A0FF" : "#FFC857")}>【{KindOf(id)}】</color>" + c.name + lvT, () =>
                {
                    if (on) S.loadout.Remove(id); else if (S.loadout.Count < 3) S.loadout.Add(id); else Toast = "最多带 3 样，先放下一样。";
                    LoadoutPage();
                }, c.desc + (c.pool ? extra : (c.ghost > 0 ? $"　鬼化 +{c.ghost}" : "")) + (IsItem(id) ? $"\n<size=26>道具：还剩 {S.Charges(id)} 次</size>" : "")));
            }
            p.Choices.Add(new Choice("好了", () => RestPage(true)));
            Show(p);
        }

        void NextNight()
        {
            S.night++; AddGhost(1);
            if (CheckGhost()) return;
            if (S.night > 30) { FinalPage(); return; }
            StartNight();
        }

        // ================= 死亡、结局 =================

        bool CheckGhost()
        {
            if (S.ghost < 100) return false;
            Ending("vengeful"); return true;
        }

        void Death(Hunter h)
        {
            if (S.HasCard("hui_hun") && !S.revived)
            {
                S.revived = true; S.life = 2; AddGhost(10); Current = null;
                Log("<color=#C9A0FF>你断气了。然后，有什么东西把你拉了回来。生命 2，鬼化 +10。（回魂用掉了）</color>");
                if (h != null) { h.stun = 2; h.next = h.at; }
                if (S.phase == "rest") { RestPage(false); return; }
                Push(); return;
            }
            Memo.deaths++;
            if (h != null) { Memo.nemesisType = h.type; Memo.nemesisLevel++; }
            foreach (var c in S.cards) if (!Memo.cards.Contains(c)) Memo.cards.Add(c);
            GameState.SaveMemo(Memo);
            var cp = string.IsNullOrEmpty(Memo.checkpoint) ? null : JsonUtility.FromJson<GameState>(Memo.checkpoint);
            var p = new Page { Title = "你倒下了", Image = "scene_lockdown",
                Body = $"你倒在{Map.Node(S.node).name}的地上。" + (h != null ? $"\n\n{h.name}领走了赏金。下一次，它会记得你的样子。" : "") +
                       "\n\n可是通告还没结束。你又睁开了眼睛。" };
            S.ended = true;
            p.Choices.Add(new Choice(cp != null ? $"从第 {cp.night} 夜重来" : "从第 1 夜重来", () =>
            {
                if (cp != null) { S = cp; S.ended = false; StartNight(); }
                else NewGame();
            }, "带着解锁的权柄"));
            Current = p; Changed?.Invoke();
        }

        void FinalPage()
        {
            S.phase = "end";
            var p = new Page { Title = "第 30 夜 · 月圆", Image = "scene_full_moon", Body = "月亮从双峰塔后面升起来，圆得像一只睁开的眼睛。你的影子开始不听话了。" };
            if (S.ghost >= 80)
            {
                p.Body += "\n\n<color=#FF3B4E>你身上的鬼气太重了。你想起苏棠、陈砚、阿嫲的店——可是那些名字，一个一个从脑子里滑走。</color>";
                p.Choices.Add(new Choice("站在月光下，等它发生", () => Ending("vengeful"), $"鬼化 {S.ghost}：只剩这一条路"));
                Show(p); return;
            }
            if (S.rewritten.Contains("moon")) p.Choices.Add(new Choice("把契约还给立契的人", () => Ending("human")));
            if (S.Intimacy("苏棠") >= 6 && !S.Has("苏棠出卖")) p.Choices.Add(new Choice("去找苏棠", () => Ending("entrust")));
            if (S.Intimacy("陈砚") >= 6) p.Choices.Add(new Choice("等陈砚来", () => Ending("red")));
            if (S.Has("见过父亲")) p.Choices.Add(new Choice("去锡矿湖找父亲", () => Ending("father")));
            p.Choices.Add(new Choice("站在月光下，等它发生", () => Ending("vengeful")));
            Show(p);
        }

        void SeaEnding() => Ending("sea");
        string restNote = "";

        static readonly Dictionary<string, (string title, string image, string text)> Endings = new Dictionary<string, (string, string, string)>
        {
            { "vengeful", ("厉鬼降世", "end_vengeful", "鬼气从你的指尖漫出来，像墨滴进水里。那一夜，吉隆坡所有的灯同时熄灭。\n\n第二天的热搜只有一行字：它来了。") },
            { "human", ("人形之鬼", "end_human_ghost", "改写过的条文发出焦味。月光照在你身上，厉鬼没有来——它回到了立契的人那里。\n\n你还是会冷，还是会饿。你还是人。只是镜子里的你，慢了半拍。") },
            { "sea", ("渡海", "end_sea", "你踩上长堤。这一次，契约没有拉住你。\n\n天亮的时候，你在另一个国家的海边醒来。手机没有信号。也没有通告。") },
            { "entrust", ("托付", "end_entrust", "苏棠没有问为什么。她把门锁上，把你的手握得很紧，一直到月亮落下去。\n\n你把阿嫲的契纸交给她。「如果我变了，烧掉它。」") },
            { "red", ("红烛", "end_red_candle", "陈砚点了一对红烛。「按规矩，你得有人送。」\n\n他没有开枪。月亮落下的时候，蜡烛也烧完了。") },
            { "father", ("父债子偿", "end_father", "锡矿湖边，父亲已经老了。他看着你，说了三十年来第一句对不起。\n\n血契要第三代。他把手放在你的额头上：「这笔账，算我的。」") },
        };

        void Ending(string key)
        {
            var e = Endings[key];
            if (!Memo.endings.Contains(key)) Memo.endings.Add(key);
            Memo.checkpoint = ""; GameState.SaveMemo(Memo);
            S.ended = true; GameState.DeleteSave();
            string dead = S.Has("亡者") ? "\n\n那些因为你而死的人，站在路的尽头，一直看着你。" : "";
            var p = new Page { Title = "结局 · " + e.title, Image = e.image, Body = e.text + dead + $"\n\n<color=#8B93A3>已看过 {Memo.endings.Count} / {Endings.Count} 个结局</color>" };
            p.Choices.Add(new Choice("回到标题", Boot));
            Current = p; Changed?.Invoke();
        }

        void Sfx(string name) { try { ThirtyNights.Sfx.Play(name, 0.6f); } catch { } }
    }
}
