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
    public class BreathInfo { public int need = 3, misses = 3; public float speed = 1f; public string who; }

    public class Page
    {
        public string Title; public string Body; public List<Choice> Choices = new List<Choice>();
        public string Image; public bool Portrait; public BreathInfo Breath; public bool IsTitle; public string Notice;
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

        public MapDef Map => GameData.Map(S.map);
        public void SetSeed(int seed) => rng = new System.Random(seed);
        void Push() { if (S != null && !S.ended) S.Save(); Changed?.Invoke(); }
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
            GameState.DeleteSave();
            S = new GameState();
            foreach (var c in Memo.cards) if (!S.cards.Contains(c)) S.cards.Add(c);
            Memo.checkpoint = ""; GameState.SaveMemo(Memo);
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
            var nd = GameData.Night(S.night);
            if (nd != null && nd.checkpoint) { Memo.checkpoint = JsonUtility.ToJson(S); GameState.SaveMemo(Memo); }
            if (nd == null) { BeginBoard(); return; }
            var p = new Page { Title = $"第 {S.night} 夜 · {nd.title}", Image = nd.image, Body = (string.IsNullOrEmpty(nd.from) ? "" : $"<b>{nd.from}</b>\n") + nd.text };
            if (nd.choices != null && nd.choices.Length > 0)
                foreach (var c in nd.choices)
                {
                    var cc = c;
                    p.Choices.Add(new Choice(cc.text, () =>
                    {
                        string sum = ApplyEffect(cc.effect);
                        var r = new Page { Title = $"第 {S.night} 夜", Body = cc.result + (sum.Length > 0 ? $"\n\n<color=#8B93A3>{sum}</color>" : "") };
                        r.Choices.Add(new Choice("出门", BeginBoard));
                        Show(r);
                    }));
                }
            else
            {
                string sum = ApplyEffect(nd.effect);
                if (sum.Length > 0) p.Body += $"\n\n<color=#8B93A3>{sum}</color>";
                p.Choices.Add(new Choice("出门", BeginBoard));
            }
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
                if (e.StartsWith("card:")) { var id = e.Substring(5); if (GainCard(id)) sum.Add($"获得权柄「{GameData.Card(id).name}」"); continue; }
                var m = Regex.Match(e, @"^(.+?)([+-]\d+)$"); if (!m.Success) continue;
                string k = m.Groups[1].Value; int v = int.Parse(m.Groups[2].Value);
                switch (k)
                {
                    case "frag": S.frags += v; sum.Add($"契约碎片 {v:+#;-#}"); break;
                    case "ghost": AddGhost(v); sum.Add($"鬼化 {v:+#;-#}"); break;
                    case "exposure": AddExposure(v); sum.Add($"暴露 {v:+#;-#}"); break;
                    case "life": S.life = Mathf.Clamp(S.life + v, 0, S.maxLife); sum.Add($"生命 {v:+#;-#}"); break;
                    default: S.AddIntimacy(k, v); sum.Add($"{k} {(v > 0 ? "更信任你" : "离你更远")}"); break;
                }
            }
            return string.Join(" · ", sum);
        }

        bool GainCard(string id)
        {
            if (GameData.Card(id) == null || S.cards.Contains(id)) return false;
            S.cards.Add(id); if (S.loadout.Count < 3) S.loadout.Add(id);
            if (!Memo.cards.Contains(id)) { Memo.cards.Add(id); GameState.SaveMemo(Memo); }
            return true;
        }
        void AddGhost(int v) { S.ghost = Mathf.Clamp(S.ghost + v, 0, 100); }
        void AddExposure(int v) { S.exposure = Mathf.Clamp(S.exposure + v, 0, 100); }

        // ================= 棋盘：开局 =================

        static readonly string[] HunterNames = { "bounty", "拾骨人", "streamer", "直播者", "agent", "特别事务署", "pozhazu", "破煞组", "laogui", "老鬼" };
        public static string HunterName(string type) { int i = Array.IndexOf(HunterNames, type); return i >= 0 ? HunterNames[i + 1] : type; }

        public void BeginBoard()
        {
            S.phase = "board"; Current = null;
            var m = Map;
            S.steps = 6 + (S.rewritten.Contains("steps") ? 2 : 0) + (S.HasCard("bike") ? 1 : 0);
            S.hour = 21; S.eye = false; S.usedCards.Clear(); S.blocked = -1; S.decoy = -1; S.decoyTurns = 0;
            S.touchCharge = false; S.glimpseTraps = false; S.hearing = false; S.sight = false; S.touch = false; S.teleport = false; S.pendingCard = "";
            S.log.Clear(); S.cut.Clear();

            for (int tries = 0; tries < 40; tries++)
            {
                S.traps.Clear(); S.safes.Clear(); S.qnodes.Clear(); S.hunters.Clear();
                var dist = Bfs(S.node, null);
                // 安全屋：离你至少两格
                int far = m.nodes.Length >= 10 ? 3 : 2;
                var cands = m.safeCandidates.Where(i => i != S.node && dist[i] >= far).OrderBy(_ => rng.Next()).ToList();
                if (cands.Count < 2) cands.AddRange(Enumerable.Range(0, m.nodes.Length).Where(i => dist[i] >= far && !cands.Contains(i)).OrderBy(_ => rng.Next()));
                if (cands.Count < 2) cands.AddRange(Enumerable.Range(0, m.nodes.Length).Where(i => dist[i] >= 2 && !cands.Contains(i)).OrderBy(_ => rng.Next()));
                S.safes.AddRange(cands.Take(2));
                // 降头线
                int trapN = 2 + S.night / 10 + (m.id == "melaka" ? 2 : 0);
                foreach (var e in m.edges.OrderBy(_ => rng.Next()))
                {
                    if (S.traps.Count >= trapN) break;
                    if (e[0] == S.node || e[1] == S.node) continue;
                    S.traps.Add(GameState.TrapKey(e[0], e[1]));
                }
                // 猎人
                int count = 1 + (S.night + 1) / 6 + S.exposure / 30;
                if (S.rewritten.Contains("broadcast")) count--;
                if (S.rewritten.Contains("inherit")) count--;
                if (S.lostTrack) count--;
                if (m.id != "kl") count--;
                count = Mathf.Clamp(count, 1, Mathf.Min(5, m.nodes.Length - 4));
                var spots = Enumerable.Range(0, m.nodes.Length).Where(i => dist[i] >= 3 && !S.safes.Contains(i)).OrderBy(_ => rng.Next()).ToList();
                if (spots.Count < count) spots.AddRange(Enumerable.Range(0, m.nodes.Length).Where(i => dist[i] == 2 && !S.safes.Contains(i)).OrderBy(_ => rng.Next()));
                bool laogui = false;
                for (int k = 0; k < count && k < spots.Count; k++)
                {
                    string type = PickHunterType(ref laogui);
                    var h = new Hunter { type = type, name = HunterName(type), at = spots[k], alert = type == "laogui" };
                    S.hunters.Add(h);
                }
                if (!string.IsNullOrEmpty(Memo.nemesisType) && S.hunters.Count > 0 && rng.Next(100) < 50)
                {
                    var h = S.hunters[0]; h.type = Memo.nemesisType; h.name = "记得你的" + HunterName(Memo.nemesisType); h.nemesis = true; h.alert = true;
                }
                // 「？」事件
                foreach (var i in Enumerable.Range(0, m.nodes.Length).Where(i => i != S.node && !S.safes.Contains(i) && !S.hunters.Any(h => h.at == i)).OrderBy(_ => rng.Next()).Take(2))
                    S.qnodes.Add(i);
                if (HasEscape()) break;
            }
            foreach (var h in S.hunters) h.next = ComputeNext(h);
            S.lostTrack = false;
            string where = m.id == "kl" ? m.Node(S.node).name : m.name;
            Log($"21:00　广播：马影彬在{where}。今晚有 {S.hunters.Count} 个猎人在找你。");
            if (!string.IsNullOrEmpty(m.rule)) Log(m.rule);
            if (S.hunters.Any(h => h.nemesis)) Log($"<color=#FF3B4E>{S.hunters.First(h => h.nemesis).name}也来了。它一开始就知道你在哪。</color>");
            Push();
        }

        string PickHunterType(ref bool laogui)
        {
            var pool = new List<string> { "bounty", "bounty" };
            if (S.night >= 3 && !S.rewritten.Contains("inherit")) pool.Add("streamer");
            if (S.night >= 6) pool.Add("agent");
            if (S.night >= 10) { pool.Add("pozhazu"); pool.Add("pozhazu"); }
            if (S.night >= 20 && !laogui && rng.Next(100) < 30) { laogui = true; return "laogui"; }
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

        HashSet<int> HunterBlocked()
        {
            var s = new HashSet<int>(S.safes);
            if (S.blocked >= 0) s.Add(S.blocked);
            return s;
        }

        int ComputeNext(Hunter h)
        {
            if (!h.alive || h.stun > 0) return h.at;
            if (h.type == "agent" && !h.alert && S.hour % 2 == 0) return h.at; // 特别事务署慢慢地搜
            var avoid = HunterBlocked();
            int target = -1;
            if (h.lured >= 0) target = h.lured;
            else if (h.alert) target = S.decoy >= 0 ? S.decoy : S.node;
            if (target >= 0)
            {
                var p = PathTo(h.at, target, avoid);
                return p.Count > 1 && !avoid.Contains(p[1]) ? p[1] : h.at;
            }
            var opts = Map.Adj(h.at).Where(x => !avoid.Contains(x) && x != h.prev).ToList();
            if (opts.Count == 0) opts = Map.Adj(h.at).Where(x => !avoid.Contains(x)).ToList();
            if (opts.Count == 0) return h.at;
            // 巡逻的猎人会往广播说的方向慢慢靠：暴露越高，越常朝你走
            if (rng.Next(100) < 30 + S.exposure / 2)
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
            if (S.eye || S.hearing) return true;
            if (h.Hidden) return false;
            if (Map.id == "pahang") return Dist(S.node, h.at) <= 1;
            return true;
        }
        public bool TrapVisible(int key) => S.eye || S.glimpseTraps || S.HasCard("copper") || S.cut.Contains(key);

        /// <summary>破煞组就在附近，但你没开鬼眼：只给一点气息。</summary>
        public string Hint()
        {
            if (S.eye || S.hearing) return null;
            var d = Bfs(S.node, null);
            if (S.hunters.Any(h => h.alive && h.Hidden && d[h.at] >= 0 && d[h.at] <= 2)) return "附近有一股铜钱和香灰的味道……破煞组在两格以内。";
            if (Map.id == "pahang" && S.hunters.Any(h => h.alive && !Visible(h) && d[h.at] == 2)) return "雾里有脚步声。";
            return null;
        }

        /// <summary>下一步会被抓吗（看得见的、已经发现你的猎人要走到你这格）。</summary>
        public bool Danger => S.hunters.Any(h => h.alive && h.alert && h.next == S.node && Visible(h) && h.stun == 0);

        void Log(string s) { S.log.Add(s); if (S.log.Count > 6) S.log.RemoveAt(0); }

        // ================= 棋盘：玩家操作 =================

        public void SacrificeMenu()
        {
            if (S.phase != "board" || Current != null) return;
            var p = new Page { Title = "献祭感官", Body = "献出一种感官，换一次鬼的力量。每种献出后要等 5 夜才会恢复，每次鬼化 +15。\n\n献出的代价，你会亲眼看到。" };
            void Add(string kind, string name, string what, int until)
            {
                bool ok = SenseReady(kind);
                p.Choices.Add(new Choice(name, () => { Current = null; Sacrifice(kind); }, ok ? what : $"第 {until} 夜才恢复") { Enabled = ok, Style = "sense" });
            }
            Add("hearing", "献出听觉", "今晚看得见所有猎人，包括藏起来的破煞组。代价：文字开始缺字。", S.senseHearingUntil);
            Add("sight", "献出视觉", "马上瞬移到任何一个没有猎人的地点。代价：今晚地名看不清。", S.senseSightUntil);
            Add("touch", "献出触觉", "下一次偷袭一定成功，就算他已经发现你。代价：按钮会乱跑。", S.senseTouchUntil);
            p.Choices.Add(new Choice("算了", () => { Current = null; Push(); }));
            Show(p);
        }

        public bool CanMoveTo(int i)
        {
            if (S == null || S.phase != "board" || Current != null) return false;
            if (!string.IsNullOrEmpty(S.pendingCard)) return CardTargetOk(S.pendingCard, i);
            if (S.teleport) return i != S.node && !S.hunters.Any(h => h.alive && h.at == i);
            return Map.Linked(S.node, i);
        }

        public void Tap(int i)
        {
            if (!CanMoveTo(i)) return;
            if (!string.IsNullOrEmpty(S.pendingCard)) { ApplyTarget(i); return; }
            int from = S.node;
            bool tele = S.teleport; S.teleport = false;
            if (!tele)
            {
                int key = GameState.TrapKey(from, i);
                if (S.traps.Contains(key) && !S.cut.Contains(key))
                {
                    S.cut.Add(key);
                    if (S.eye || S.glimpseTraps || S.HasCard("copper")) Log("路上横着一条红线。你伸手一划，把降头线扯断了。");
                    else { S.life--; Log("<color=#FF3B4E>脚踝突然被看不见的东西缠住——降头线。生命 -1。</color>"); }
                }
                var h = S.hunters.FirstOrDefault(x => x.alive && x.at == i);
                if (h != null)
                {
                    if (!h.alert || S.touchCharge)
                    {
                        S.touchCharge = false; h.alive = false; S.frags++; AddExposure(5);
                        Log($"<color=#FFC857>你从背后扑倒了{h.name}，从他身上摸出一张契约碎片。</color>");
                        Sfx("hit_dull");
                    }
                    else { S.steps--; S.hour++; StartCatch(h); return; }
                }
            }
            else Log("你的身体碎成黑雾，又在别处聚起来。");
            S.node = i; S.steps--; S.hour++; S.eye = false;
            if (S.life <= 0) { Death(null); return; }
            if (HunterPhase()) return;
            AfterMove(from);
        }

        void AfterMove(int from)
        {
            var n = Map.Node(S.node);
            if (S.safes.Contains(S.node)) { Log("你推开安全屋的门。"); EndNight(true); return; }
            if (n.kind == "border")
            {
                if (S.rewritten.Contains("border")) { SeaEnding(); return; }
                S.life--; Log("<color=#FF3B4E>你一踩上长堤，胸口就像被一只手往回拽。契约不准你离开国境。生命 -1。</color>");
                S.node = from;
                if (S.life <= 0) { Death(null); return; }
            }
            if (n.kind == "spring" && !S.Has($"spring{S.night}")) { S.Flag($"spring{S.night}"); S.life = Mathf.Min(S.maxLife, S.life + 2); Log("你把脚泡进温泉。生命 +2。"); }
            if (n.kind == "cafe" && !S.Has($"cafe{S.night}")) { S.Flag($"cafe{S.night}"); AddExposure(-15); Log("你在网吧里删掉了几百张偷拍你的照片。暴露 -15。"); }
            if (S.qnodes.Contains(S.node)) { S.qnodes.Remove(S.node); EventPage(); return; }
            if (S.steps <= 0) { Log("天快亮了。"); EndNight(false); return; }
            Push();
        }

        /// <summary>猎人全部走一步。被抓到就返回 true（已经开了屏息页面）。</summary>
        bool HunterPhase()
        {
            Hunter caught = null;
            bool cave = Map.Node(S.node).kind == "cave";
            foreach (var h in S.hunters.Where(x => x.alive))
            {
                if (h.stun > 0) { h.stun--; continue; }
                int n = h.next >= 0 ? h.next : ComputeNext(h);
                if (HunterBlocked().Contains(n)) n = h.at;
                h.prev = h.at; h.at = n;
                if (h.lureTurns > 0 && --h.lureTurns == 0) h.lured = -1;
                if (S.decoy >= 0 && h.at == S.decoy) { Log($"{h.name}一刀砍在纸人身上。纸人烧起来了。"); S.decoy = -1; }
                if (h.at == S.node && caught == null && !(cave && !h.alert)) caught = h;
            }
            if (S.decoyTurns > 0 && --S.decoyTurns == 0) S.decoy = -1;
            if (caught != null) { StartCatch(caught); return true; }

            int range0 = S.HasCard("mask") ? 0 : 1;
            var kind = Map.Node(S.node).kind;
            var d = Bfs(S.node, null);
            foreach (var h in S.hunters.Where(x => x.alive && !x.alert && x.lured < 0))
            {
                int r = Mathf.Min(range0, h.NoticeRange);
                if (h.type == "agent") r = Mathf.Max(r, S.HasCard("mask") ? 1 : 2);
                if (kind == "crowd") r = 0;
                if (kind == "cave") r = -1;
                if (d[h.at] >= 0 && d[h.at] <= r)
                {
                    h.alert = true; AddExposure(5);
                    Log($"<color=#FF3B4E>{h.name}发现你了。</color>");
                    if (h.type == "streamer")
                    {
                        foreach (var o in S.hunters) o.alert = true; AddExposure(10);
                        Log("<color=#FF3B4E>直播者对着你开了直播。全城的猎人都看到了。</color>");
                    }
                }
            }
            foreach (var h in S.hunters) h.next = ComputeNext(h);
            return false;
        }

        public void ToggleEye()
        {
            if (S.phase != "board" || Current != null || S.eye) return;
            int cost = Map.id == "melaka" ? 2 : 4;
            S.eye = true; AddGhost(cost);
            Log($"你睁开鬼眼。世界变红了。鬼化 +{cost}。");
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
                case "hearing": S.hearing = true; S.senseHearingUntil = S.night + 5; Log("你献出了听觉。整个城市安静了……可是你「看得见」每个猎人的脚步。"); break;
                case "sight": S.sight = true; S.teleport = true; S.senseSightUntil = S.night + 5; Log("你献出了视觉。眼前一片模糊——点任何一个地方，你会直接出现在那里。"); break;
                default: S.touch = true; S.touchCharge = true; S.senseTouchUntil = S.night + 5; Log("你献出了触觉。下一次偷袭一定成功，就算他已经发现了你。"); break;
            }
            Sfx("weird");
            CheckGhost();
            Push();
        }

        public bool CardReady(string id) => S.loadout.Contains(id) && !S.usedCards.Contains(id) && !GameData.Card(id).passive;

        public void UseCard(string id)
        {
            if (S.phase != "board" || Current != null || !CardReady(id)) return;
            var c = GameData.Card(id);
            if (c.target) { S.pendingCard = S.pendingCard == id ? "" : id; Log(S.pendingCard == "" ? "收起了符。" : $"「{c.name}」：点地图上一个地点。"); Push(); return; }
            S.usedCards.Add(id); AddGhost(c.ghost);
            switch (id)
            {
                case "decoy": S.decoy = S.node; S.decoyTurns = 2; Log("你把纸人放在脚边。它慢慢长成你的样子。"); break;
                case "glimpse": S.eye = true; S.glimpseTraps = true; Log("阴视：你不动声色地看了一眼。今晚的降头线你都看得见。"); break;
                case "seal":
                    var d = Bfs(S.node, null); int n = 0;
                    foreach (var h in S.hunters.Where(x => x.alive && d[x.at] >= 0 && d[x.at] <= 1)) { h.stun = 2; h.next = h.at; n++; }
                    Log(n > 0 ? $"镇煞符贴上去，{n} 个猎人定在原地。" : "你贴了一张符，可是身边没有人。"); break;
            }
            foreach (var h in S.hunters) if (h.stun == 0) h.next = ComputeNext(h);
            CheckGhost();
            Push();
        }

        bool CardTargetOk(string id, int i)
        {
            if (id == "block") return Map.Linked(S.node, i) && !S.hunters.Any(h => h.alive && h.at == i) && !S.safes.Contains(i);
            if (id == "bell") { int d = Dist(S.node, i); return d >= 1 && d <= 2; }
            return false;
        }

        void ApplyTarget(int i)
        {
            var id = S.pendingCard; S.pendingCard = ""; var c = GameData.Card(id);
            S.usedCards.Add(id); AddGhost(c.ghost);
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

        public bool CanTravel => S.phase == "board" && Current == null && S.node == Map.station;

        public void TravelMenu()
        {
            if (!CanTravel) return;
            var p = new Page { Title = "远行", Body = "坐夜班巴士离开。今晚就在车上度过；到了别的州，吉隆坡的猎人会跟丢你一阵子。" };
            foreach (var m in GameData.Maps.Where(x => x.id != S.map))
            {
                var mm = m;
                p.Choices.Add(new Choice(mm.name, () => Travel(mm.id), GameData.TripText(S.map, mm.id)));
            }
            p.Choices.Add(new Choice("还是留下", () => { Current = null; Push(); }));
            Show(p);
        }

        void Travel(string to)
        {
            S.map = to; S.node = Map.station; S.lostTrack = true;
            AddExposure(-20); S.life = Mathf.Min(S.maxLife, S.life + 1);
            S.phase = "rest";
            var p = new Page { Title = "夜班巴士", Body = $"车窗外的路灯一盏一盏往后退。天亮的时候，你到了{Map.name}。\n\n<color=#8B93A3>暴露 -20 · 生命 +1</color>" };
            p.Choices.Add(new Choice("睡一下", NextNight));
            Show(p);
        }

        public void HideHere() { if (S.phase == "board" && Current == null) { Log("你缩进一个角落，打算熬到天亮。"); EndNight(false); } }

        // ================= 被抓：屏息 =================

        void StartCatch(Hunter h)
        {
            catcher = h;
            var p = new Page { Title = $"{h.name}来了", Body = $"脚步声停在你面前。屏住呼吸——在心跳落进绿色的时候按下去。",
                Breath = new BreathInfo { who = h.name, speed = h.type == "laogui" ? 1.6f : h.type == "pozhazu" ? 1.35f : 1f + S.night / 40f } };
            Sfx("heartbeat");
            Show(p);
        }

        public void CatchResult(bool ok)
        {
            var h = catcher ?? S.hunters.FirstOrDefault(x => x.alive && x.at == S.node);
            Current = null;
            if (h != null) { h.stun = 1; h.alert = true; }
            if (ok) { AddExposure(5); Log($"你屏住呼吸。{h?.name}从你身边走了过去。"); }
            else
            {
                S.life -= 2; Log($"<color=#FF3B4E>{h?.name}一把抓住你。你挣脱跑开，可是挨了一顿。生命 -2。</color>");
                if (S.life <= 0) { Death(h); return; }
            }
            foreach (var x in S.hunters) x.next = ComputeNext(x);
            if (S.phase == "rest") { RestPage(false); return; }
            if (S.steps <= 0) { EndNight(false); return; }
            Push();
        }

        // ================= 「？」事件 =================

        void EventPage()
        {
            string act = S.night <= 7 ? "第一幕" : S.night <= 15 ? "第二幕" : S.night <= 23 ? "第三幕" : "第四幕";
            var pool = GameData.Events.Where(e => S.night >= e.NightMin && S.night <= e.NightMax &&
                (S.map != "kl" ? e.Pool == "外州" : (e.Pool == "通用" || e.Pool == act))).ToList();
            if (pool.Count == 0) { AfterEvent(); return; }
            var ev = pool[rng.Next(pool.Count)];
            string place = Map.Node(S.node).name;
            var p = new Page { Title = place, Body = Fill(ev.Scene, place) + (string.IsNullOrEmpty(ev.Detail) ? "" : "\n\n" + Fill(ev.Detail, place)) };
            foreach (var opt in ev.Options)
            {
                var o = opt;
                int arrow = o.IndexOf('→');
                string head = arrow > 0 ? o.Substring(0, arrow) : o;
                string label = Regex.Replace(head, @"（[^）]*）", "").Trim();
                p.Choices.Add(new Choice(Fill(label, place), () => ResolveEvent(o, place)));
            }
            Show(p);
        }

        static readonly Regex StatRx = new Regex(@"(暴露|鬼化|理智|体力|伤势)\s*([+-]\d+)");

        void ResolveEvent(string opt, string place)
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
            if (life != 0) { S.life = Mathf.Clamp(S.life + life, 0, S.maxLife); sum.Add($"生命 {life:+#;-#}"); }
            foreach (Match m in Regex.Matches(res, @"获得装备「([^」]+)」"))
            { var c = GameData.CardByName(m.Groups[1].Value); if (c != null && GainCard(c.id)) sum.Add($"获得权柄「{c.name}」"); }
            foreach (Match m in Regex.Matches(res, @"获得【([^】]+)】线索"))
            {
                S.clues++; sum.Add($"线索「{m.Groups[1].Value}」");
                if (S.clues % 3 == 0) { S.frags++; sum.Add("三条线索拼出了一张契约碎片"); }
            }
            string text = Regex.Replace(Fill(res, place), @"[，。；]?\s*(暴露|鬼化|理智|体力|伤势|罪孽|令吉)\s*[+-]\d+%?", "").Trim();
            var p = new Page { Title = place, Body = (text.Length > 0 ? text : "……") + (sum.Count > 0 ? $"\n\n<color=#8B93A3>{string.Join(" · ", sum)}</color>" : "") };
            p.Choices.Add(new Choice("继续", AfterEvent));
            CheckGhost();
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
            S.phase = "rest"; S.eye = false;
            if (safe) { S.life = Mathf.Min(S.maxLife, S.life + 1); AddExposure(-10); AddGhost(-3); RestPage(true); return; }
            var kind = Map.Node(S.node).kind;
            float risk = kind == "cave" ? 0.05f : (kind == "crowd" ? 0.15f : 0.25f) + S.exposure / 300f;
            S.life = Mathf.Min(S.maxLife, S.life + 1); AddExposure(-5);
            if (rng.NextDouble() < risk)
            {
                var h = new Hunter { type = "bounty", name = "拾骨人", at = S.node };
                catcher = h;
                var p = new Page { Title = "有人找上门", Body = $"凌晨四点，{Map.Node(S.node).name}的巷子里有手电筒的光扫过来。屏住呼吸。",
                    Breath = new BreathInfo { who = "拾骨人", speed = 1f + S.night / 40f } };
                Show(p); return;
            }
            RestPage(false);
        }

        void RestPage(bool safe)
        {
            S.phase = "rest";
            var p = new Page { Title = safe ? "安全屋" : "露宿",
                Body = safe ? $"门锁上了。你点了一支香，香灰压住了身上的鬼气。\n\n<color=#8B93A3>生命 +1 · 鬼化 -3 · 暴露 -10</color>\n\n<color=#8B93A3>生命 {S.life}/{S.maxLife} · 鬼化 {S.ghost} · 暴露 {S.exposure} · 契约碎片 {S.frags}</color>"
                            : $"你缩在{Map.Node(S.node).name}的角落，睡睡醒醒。\n\n<color=#8B93A3>生命 {S.life}/{S.maxLife} · 鬼化 {S.ghost} · 暴露 {S.exposure}</color>" };
            if (safe)
            {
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
                    Toast = $"条文改写了：{cc.rewrite}";
                    ContractPage();
                }, why) { Enabled = ok });
            }
            p.Choices.Add(new Choice("收起来", () => RestPage(true)));
            Show(p);
        }

        void LoadoutPage()
        {
            var p = new Page { Title = "明晚带什么", Body = $"最多带 3 样。被动的带着就有效，其他的每晚用一次。\n\n<color=#8B93A3>已选 {S.loadout.Count}/3</color>" };
            foreach (var id in S.cards)
            {
                var c = GameData.Card(id); bool on = S.loadout.Contains(id);
                p.Choices.Add(new Choice((on ? "◆ " : "◇ ") + c.name, () =>
                {
                    if (on) S.loadout.Remove(id); else if (S.loadout.Count < 3) S.loadout.Add(id); else Toast = "最多带 3 样，先放下一样。";
                    LoadoutPage();
                }, c.desc + (c.ghost > 0 ? $"　鬼化 +{c.ghost}" : "")));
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
                if (cp != null) { S = cp; foreach (var c in Memo.cards) if (!S.cards.Contains(c)) S.cards.Add(c); S.ended = false; StartNight(); }
                else NewGame();
            }, "带着解锁的权柄"));
            Current = p; Changed?.Invoke();
        }

        void FinalPage()
        {
            S.phase = "end";
            var p = new Page { Title = "第 30 夜 · 月圆", Image = "scene_full_moon", Body = "月亮从双峰塔后面升起来，圆得像一只睁开的眼睛。你的影子开始不听话了。" };
            if (S.rewritten.Contains("moon")) p.Choices.Add(new Choice("把契约还给立契的人", () => Ending("human")));
            if (S.Intimacy("苏棠") >= 3) p.Choices.Add(new Choice("去找苏棠", () => Ending("entrust")));
            if (S.Intimacy("陈砚") >= 3) p.Choices.Add(new Choice("等陈砚来", () => Ending("red")));
            if (S.Has("见过父亲")) p.Choices.Add(new Choice("去甲洞找父亲", () => Ending("father")));
            p.Choices.Add(new Choice("站在月光下，等它发生", () => Ending("vengeful")));
            Show(p);
        }

        void SeaEnding() => Ending("sea");

        static readonly Dictionary<string, (string title, string image, string text)> Endings = new Dictionary<string, (string, string, string)>
        {
            { "vengeful", ("厉鬼降世", "end_vengeful", "鬼气从你的指尖漫出来，像墨滴进水里。那一夜，吉隆坡所有的灯同时熄灭。\n\n第二天的热搜只有一行字：它来了。") },
            { "human", ("人形之鬼", "end_human_ghost", "改写过的条文发出焦味。月光照在你身上，厉鬼没有来——它回到了立契的人那里。\n\n你还是会冷，还是会饿。你还是人。只是镜子里的你，慢了半拍。") },
            { "sea", ("渡海", "end_sea", "你踩上长堤。这一次，契约没有拉住你。\n\n天亮的时候，你在另一个国家的海边醒来。手机没有信号。也没有通告。") },
            { "entrust", ("托付", "end_entrust", "苏棠没有问为什么。她把门锁上，把你的手握得很紧，一直到月亮落下去。\n\n你把阿嫲的契纸交给她。「如果我变了，烧掉它。」") },
            { "red", ("红烛", "end_red_candle", "陈砚点了一对红烛。「按规矩，你得有人送。」\n\n他没有开枪。月亮落下的时候，蜡烛也烧完了。") },
            { "father", ("父债子偿", "end_father", "甲洞的湖边，父亲已经老了。他看着你，说了三十年来第一句对不起。\n\n血契要第三代。他把手放在你的额头上：「这笔账，算我的。」") },
        };

        void Ending(string key)
        {
            var e = Endings[key];
            if (!Memo.endings.Contains(key)) Memo.endings.Add(key);
            Memo.checkpoint = ""; GameState.SaveMemo(Memo);
            S.ended = true; GameState.DeleteSave();
            var p = new Page { Title = "结局 · " + e.title, Image = e.image, Body = e.text + $"\n\n<color=#8B93A3>已看过 {Memo.endings.Count} / {Endings.Count} 个结局</color>" };
            p.Choices.Add(new Choice("回到标题", Boot));
            Current = p; Changed?.Invoke();
        }

        void Sfx(string name) { try { ThirtyNights.Sfx.Play(name, 0.6f); } catch { } }
    }
}
