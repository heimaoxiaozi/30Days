using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ThirtyNights
{
    /// <summary>地图上的一个点。x、y 是 0 到 1 的比例（左上角是 0,0）。</summary>
    public class NodeDef
    {
        public int id; public string name; public float x, y;
        public int unlock; // 第几夜之后才出现在地图上（吉隆坡会越来越大）
        public string tags = ""; // 地点标签：shrine 神龛 / shophouse 五脚基老街 / market 巴刹夜市 / mamak Mamak 档 / tower 高楼 / water 水边 / trees 树林
        public string kind = ""; // station 车站 / cave 可以藏身 / crowd 人多 / border 国境 / spring 温泉 / cafe 网吧 / checkpoint 关卡
        public NodeDef(int id, string name, float x, float y, string kind = "") { this.id = id; this.name = name; this.x = x; this.y = y; this.kind = kind; }
    }

    /// <summary>一张地图：吉隆坡，或者一个州。</summary>
    public class MapDef
    {
        public string id, name, rule;
        public NodeDef[] nodes;
        public int[][] edges;
        public int[] safeCandidates; // 可以当安全屋的点
        public int station;           // 车站（远行从这里出发、到这里）
        public int[][][] layouts;     // 外州：另外几种连法，每次到达随机挑一种
        public int[][] ferry;         // 渡轮：只在双数夜开的路
        // ---- 以下是「今晚的地图」才有的 ----
        public bool[] off;            // 还没开放的地点
        public int[][] closed = new int[0][], extra = new int[0][]; // 今晚被封的路、今晚多出来的路
        public bool On(int i) => off == null || i < 0 || i >= off.Length || !off[i];
        public NodeDef Node(int i) => nodes[i];
        public IEnumerable<int> Adj(int i)
        {
            foreach (var e in edges) { if (e[0] == i) yield return e[1]; else if (e[1] == i) yield return e[0]; }
        }
        public bool Linked(int a, int b) => edges.Any(e => (e[0] == a && e[1] == b) || (e[0] == b && e[1] == a));
    }

    /// <summary>权柄卡：每夜最多带 3 张，每张每夜用一次。被动卡带着就生效。</summary>
    public class CardDef
    {
        public string id, name, desc; public bool passive; public bool target; public int ghost;
        // 权柄池（抽卡、融合）才有的
        public string rarity = "", kind = "", weak = "", eff = "", tgt = "", tag = "", cond = ""; public int uses = 1; public bool pool, fused;
        public CardDef() { }
        public CardDef(string id, string name, string desc, bool passive = false, bool target = false, int ghost = 0)
        { this.id = id; this.name = name; this.desc = desc; this.passive = passive; this.target = target; this.ghost = ghost; }
    }

    [Serializable] public class AbilityDef { public string id, name, rarity, kind, desc, weak, eff, tgt, tag, cond; public int ghost, uses; public bool passive; }
    [Serializable] public class FusionDef { public string a, b, id, name, desc, eff, tgt; public int ghost; public bool passive; }
    [Serializable] public class AbilityList { public AbilityDef[] abilities; public FusionDef[] fusions; }

    /// <summary>血契的一条条文。用契约碎片改写，改了规则就真的变。</summary>
    public class ClauseDef
    {
        public string id, text, rewrite, effect; public int cost, fromNight;
        public ClauseDef(string id, string text, string rewrite, string effect, int cost, int fromNight = 1)
        { this.id = id; this.text = text; this.rewrite = rewrite; this.effect = effect; this.cost = cost; this.fromNight = fromNight; }
    }

    /// <summary>地图上「？」的随机事件（沿用旧的事件表）。</summary>
    public class EventDef
    {
        public string Id, Pool, Type, Scene, Detail, Chain = ""; public int NightMin = 1, NightMax = 30; public string[] Options;
    }

    [Serializable] public class NightChoice { public string text; public string result; public string effect; public string need; }
    /// <summary>同一夜按条件换成另一个版本（例如看苏棠的信任度）。cond：「苏棠>=8」「苏棠<4」「flag:x」「!flag:x」，用 & 连起来。</summary>
    [Serializable] public class NightAlt { public string cond; public string from; public string text; public string effect; public NightChoice[] choices; }

    /// <summary>住在地图上的人（苏棠、陈砚、老鬼……）的一段剧情。走到那个地点就会触发。</summary>
    [Serializable] public class SceneDef
    {
        public string id, who, map, place, image, title, text, need;
        public int node, nightMin = 1, nightMax = 30;
        public NightChoice[] choices;
    }
    /// <summary>信任够了，那个人的地方就能当安全屋。</summary>
    [Serializable] public class HavenDef { public string who, map, name; public int node, trust = 2; }
    [Serializable] class QuestList { public SceneDef[] scenes; public HavenDef[] havens; }
    /// <summary>每一夜开始时手机上的剧情：通告、私信、选择。</summary>
    [Serializable] public class NightDef
    {
        public int night; public string title; public string image; public string from; public string text;
        public string effect; public bool checkpoint; public NightChoice[] choices; public NightAlt[] alt;
    }
    [Serializable] class NightList { public NightDef[] nights; }

    public static class GameData
    {
        public static List<EventDef> Events = new List<EventDef>();
        public static List<NightDef> Nights = new List<NightDef>();
        public static List<SceneDef> Scenes = new List<SceneDef>();
        public static List<HavenDef> Havens = new List<HavenDef>();
        static bool loaded;

        public static readonly CardDef[] Cards =
        {
            new CardDef("decoy", "纸人替身", "放下一个纸人。两回合内，发现你的猎人会去追纸人。", target: false, ghost: 0),
            new CardDef("glimpse", "阴视", "阴阳眼开一下：这一步看得见藏起来的猎人（破煞组），今晚的降头陷阱一直看得见。每晚一次。", ghost: 0),
            new CardDef("mask", "鸭舌帽和口罩", "被动：每夜第一次被身边的猎人看到时，他认不出你。之后就挡不住了。", passive: true),
            new CardDef("seal", "镇煞符", "贴一张符：身边一格内的猎人定住两回合。", ghost: 1),
            new CardDef("block", "封路符", "选一个相邻的地点，今晚猎人进不去。", target: true, ghost: 0),
            new CardDef("bell", "引魂铃", "选两格内的一个地点摇铃。所有猎人忘了你，跑去那里查看两回合。", target: true, ghost: 2),
            new CardDef("bike", "摩托钥匙", "被动：每夜多走 1 步。", passive: true),
            new CardDef("copper", "铜铃", "被动：附近有降头陷阱就会响，不开鬼眼也看得见。", passive: true),
        };
        public static CardDef Card(string id) => Cards.FirstOrDefault(c => c.id == id) ?? Pool.FirstOrDefault(c => c.id == id);
        public static CardDef CardByName(string name) => Cards.FirstOrDefault(c => c.name == name) ?? Pool.FirstOrDefault(c => c.name == name);
        /// <summary>权柄池：抽卡用的权柄 + 融合出来的权柄。</summary>
        public static List<CardDef> Pool = new List<CardDef>();
        public static List<FusionDef> Fusions = new List<FusionDef>();
        public static readonly Dictionary<string, string> TagName = new Dictionary<string, string>
            { { "shrine", "神龛" }, { "shophouse", "五脚基" }, { "market", "巴刹" }, { "mamak", "Mamak" }, { "tower", "高楼" }, { "water", "水边" }, { "trees", "树林" } };
        public static bool HasTag(MapDef m, int i, string tag) => !string.IsNullOrEmpty(tag) && i >= 0 && i < m.nodes.Length && ("," + m.nodes[i].tags + ",").Contains("," + tag + ",");

        static readonly Dictionary<string, string[]> Tags = new Dictionary<string, string[]>
        {
            { "kl", new[] { "shophouse,shrine,market", "shophouse", "market,mamak", "tower,mamak", "market,shophouse", "tower,trees", "mamak", "", "mamak,trees", "tower", "shophouse,shrine", "shophouse", "market", "shrine,market",
                            "mamak", "trees", "trees,shrine", "water", "water,trees", "shrine", "mamak", "tower", "market", "shophouse", "tower", "trees" } },
            { "pahang", new[] { "trees", "", "tower", "trees,shrine", "shophouse", "water", "", "trees", "", "water,trees", "market" } },
            { "melaka", new[] { "shophouse,market", "shrine,trees", "water", "shophouse", "water", "water", "", "trees", "shophouse", "water", "water,shrine" } },
            { "perak", new[] { "shophouse,mamak", "", "shrine", "water", "", "shophouse", "", "shophouse,market", "", "water", "trees,shrine" } },
            { "johor", new[] { "tower,mamak", "market", "water", "water", "trees,water", "water", "", "", "shophouse,shrine", "", "water" } },
            { "penang", new[] { "shophouse,shrine", "shophouse", "", "water", "trees", "trees,shrine", "water", "water", "water,trees", "water", "water" } },
        };
        static GameData()
        {
            foreach (var m in Maps) if (Tags.TryGetValue(m.id, out var t)) for (int i = 0; i < m.nodes.Length && i < t.Length; i++) m.nodes[i].tags = t[i];
        }

        public static void LoadAbilities(string json)
        {
            var l = JsonUtility.FromJson<AbilityList>(json); Pool.Clear(); Fusions.Clear();
            if (l?.abilities != null) foreach (var x in l.abilities)
                Pool.Add(new CardDef { id = x.id, name = x.name, desc = x.desc, passive = x.passive, target = !string.IsNullOrEmpty(x.tgt), ghost = x.ghost, rarity = x.rarity, kind = x.kind, weak = x.weak, eff = x.eff, tgt = x.tgt, tag = x.tag, cond = x.cond, uses = Math.Max(1, x.uses), pool = true });
            if (l?.fusions != null) foreach (var f in l.fusions)
            {
                Fusions.Add(f);
                Pool.Add(new CardDef { id = f.id, name = f.name, desc = f.desc, passive = f.passive, target = !string.IsNullOrEmpty(f.tgt), ghost = 0, rarity = "融合", kind = "融合", eff = f.eff, tgt = f.tgt ?? "", uses = 1, fused = true });
            }
            // 从猎人身上抢来的装备：用一次就没了
            void G(string id, string name, string desc, string eff, string tgt = "") => Pool.Add(new CardDef { id = id, name = name, desc = desc, eff = eff, tgt = tgt, target = tgt != "", rarity = "装备", kind = "装备", uses = 1, pool = true });
            G("gear_nail", "钉枪", "钉住 2 格内一个猎人 3 步（拿铜钱剑的也一样）。", "stunAny:3", "hunter2");
            G("gear_scan", "探测仪", "这一步看得见所有猎人和他们要去哪里。", "seeAll;revealHidden");
            G("gear_seal", "符阵残片", "封住一个相邻的路口，今晚猎人进不去。", "blockT", "adj");
            G("gear_sword", "铜钱剑", "身边 1 格内的猎人全部定住 2 步。", "stun:1:2");
            G("gear_compass", "罗盘", "看清所有猎人，包括藏起来的破煞组。", "seeAll;revealHidden");
        }

        public static readonly ClauseDef[] Clauses =
        {
            new ClauseDef("steps", "持契人的门，天亮才为他打开。", "持契人的门，提早两步为他打开。", "安全屋第 5 步就开门", 1),
            new ClauseDef("broadcast", "每日三次广播持契人所在之处。", "每日只广播一次持契人所在之处。", "每夜少一个猎人（鬼化 +10）", 2),
            new ClauseDef("inherit", "凡夺其命者，继承其力。", "凡夺其命者，同受其咒。", "每夜少一个猎人，直播者不再出现（鬼化 +10）", 2),
            new ClauseDef("border", "持契人不得离开国境。", "持契人可以渡海。", "在柔佛的国境边可以离开（结局）", 2, 15),
            new ClauseDef("moon", "月圆之夜，持契人化为厉鬼。", "月圆之夜，厉鬼归还立契之人。", "改写结局", 4, 24),
        };

        static int[] E(int a, int b) => new[] { a, b };

        public static readonly MapDef[] Maps =
        {
            new MapDef { id = "kl", name = "吉隆坡", rule = "",
                nodes = new[] {
                    new NodeDef(0, "茨厂街", 0.18f, 0.86f), new NodeDef(1, "中央艺术坊", 0.10f, 0.63f), new NodeDef(2, "秋杰", 0.24f, 0.12f),
                    new NodeDef(3, "武吉免登", 0.55f, 0.48f, "crowd"), new NodeDef(4, "半山芭", 0.44f, 0.80f), new NodeDef(5, "KLCC", 0.82f, 0.24f, "crowd"),
                    new NodeDef(6, "孟沙", 0.66f, 0.93f), new NodeDef(7, "富都车站", 0.36f, 0.60f, "station"), new NodeDef(8, "甘榜巴鲁", 0.55f, 0.10f),
                    new NodeDef(9, "敦拉萨", 0.88f, 0.52f), new NodeDef(10, "苏丹街", 0.30f, 0.37f), new NodeDef(11, "安邦路", 0.08f, 0.34f),
                    new NodeDef(12, "十五碑", 0.70f, 0.72f), new NodeDef(13, "蕉赖", 0.92f, 0.86f),
                    // 第 8 夜后：往南长出 Bangsar 和八打灵再也；第 15 夜后：往北的甲洞、往西的巴生港
                    new NodeDef(14, "Bangsar", 0.36f, 1.10f) { unlock = 8 }, new NodeDef(15, "八打灵再也", 0.06f, 1.12f) { unlock = 8 },
                    new NodeDef(16, "甲洞", 0.08f, -0.10f) { unlock = 15 }, new NodeDef(17, "巴生港", -0.16f, 0.90f) { unlock = 15 },
                    // 地图越来越大（可以拖动）：一开始就有蒂蒂旺沙湖和安邦；第 8 夜加文良港、谷中城；第 15 夜加大城堡、冼都；第 20 夜加满家乐、双溪毛糯
                    new NodeDef(18, "蒂蒂旺沙湖", 0.42f, -0.16f), new NodeDef(19, "安邦", 1.14f, 0.36f),
                    new NodeDef(20, "文良港", 0.80f, -0.18f) { unlock = 8 }, new NodeDef(21, "谷中城", 0.56f, 1.20f, "crowd") { unlock = 8 },
                    new NodeDef(22, "大城堡", 0.92f, 1.18f) { unlock = 15 }, new NodeDef(23, "冼都", 0.20f, -0.36f) { unlock = 15 },
                    new NodeDef(24, "满家乐", -0.24f, 0.18f) { unlock = 20 }, new NodeDef(25, "双溪毛糯", -0.34f, 0.52f) { unlock = 20 } },
                edges = new[] { E(0,1),E(0,4),E(0,7),E(1,10),E(1,11),E(11,2),E(2,10),E(2,8),E(10,7),E(10,3),E(7,4),E(7,3),E(3,8),E(8,5),E(3,5),E(3,9),E(5,9),E(9,12),E(9,13),E(12,6),E(12,4),E(4,6),E(6,13),E(3,12),
                                E(14,0),E(14,4),E(14,6),E(15,14),E(15,0),E(16,2),E(16,11),E(17,15),E(17,1),
                                E(18,8),E(18,2),E(19,5),E(19,9),E(20,18),E(20,8),E(20,5),E(21,14),E(21,6),E(22,13),E(22,21),E(22,6),
                                E(23,16),E(23,18),E(23,2),E(24,16),E(24,11),E(25,24),E(25,17),E(25,1) },
                safeCandidates = new[] { 2, 6, 11, 13, 8, 0, 9, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25 }, station = 7 },
            new MapDef { id = "pahang", name = "彭亨州 · 云顶和文冬", rule = "山上有雾：不开鬼眼只看得见身边一格的猎人；开了鬼眼也只看得到两格内。",
                nodes = new[] { new NodeDef(0, "云顶缆车站", 0.20f, 0.15f), new NodeDef(1, "山上的旧酒店", 0.55f, 0.08f, "cave"), new NodeDef(2, "赌场后门", 0.86f, 0.22f, "crowd"), new NodeDef(3, "山路弯道", 0.45f, 0.45f), new NodeDef(4, "文冬老街", 0.25f, 0.78f), new NodeDef(5, "温泉", 0.76f, 0.72f, "spring"), new NodeDef(6, "文冬车站", 0.50f, 0.96f, "station"), new NodeDef(7, "高原菜园", 0.08f, 0.44f), new NodeDef(8, "废弃游乐园", 0.84f, 0.48f), new NodeDef(9, "山泉瀑布", 0.62f, 0.28f), new NodeDef(10, "文冬夜市", 0.22f, 1.06f, "crowd") },
                edges = new[] { E(0,1),E(0,7),E(7,3),E(7,4),E(1,9),E(9,2),E(9,3),E(2,8),E(8,5),E(3,5),E(3,4),E(4,10),E(10,6),E(5,6),E(8,3) },
                layouts = new[] { new[] { E(0,1),E(0,7),E(7,3),E(1,9),E(9,3),E(2,8),E(8,5),E(3,5),E(3,4),E(4,10),E(5,6),E(8,3),E(8,9) }, new[] { E(0,7),E(7,3),E(1,9),E(9,2),E(9,3),E(2,8),E(8,5),E(3,5),E(4,10),E(10,6),E(5,6),E(8,3),E(1,2) } },
                safeCandidates = new[] { 1, 4, 5, 7, 8 }, station = 6 },
            new MapDef { id = "melaka", name = "马六甲州 · 古城和葡萄牙村", rule = "降头的源头：陷阱特别多，降头师的徒弟在夜里一路埋新的降头瓮；开鬼眼比较便宜。",
                nodes = new[] { new NodeDef(0, "鸡场街", 0.20f, 0.20f, "crowd"), new NodeDef(1, "三宝山", 0.72f, 0.12f), new NodeDef(2, "马六甲河畔", 0.48f, 0.42f), new NodeDef(3, "红屋广场", 0.15f, 0.58f, "crowd"), new NodeDef(4, "葡萄牙村", 0.74f, 0.64f), new NodeDef(5, "老渔村码头", 0.86f, 0.92f, "cave"), new NodeDef(6, "马六甲车站", 0.40f, 0.92f, "station"), new NodeDef(7, "圣保罗山", 0.44f, 0.14f), new NodeDef(8, "荷兰红屋后巷", 0.24f, 0.38f), new NodeDef(9, "海堤", 0.10f, 1.04f), new NodeDef(10, "河上游旧码头", 0.90f, 0.36f) },
                edges = new[] { E(0,7),E(7,1),E(0,8),E(8,2),E(8,3),E(2,7),E(1,10),E(10,4),E(2,4),E(3,6),E(3,9),E(9,6),E(6,4),E(4,5),E(6,5),E(2,6) },
                layouts = new[] { new[] { E(0,7),E(7,1),E(0,8),E(8,2),E(8,3),E(2,7),E(1,10),E(10,4),E(2,4),E(3,9),E(6,4),E(4,5),E(2,6),E(0,2) }, new[] { E(0,7),E(7,1),E(8,2),E(8,3),E(2,7),E(1,10),E(10,4),E(2,4),E(3,6),E(3,9),E(6,4),E(6,5),E(2,6),E(0,3) } },
                safeCandidates = new[] { 3, 5, 1, 9, 10 }, station = 6 },
            new MapDef { id = "perak", name = "霹雳州 · 怡保和金宝", rule = "石灰岩洞：站在洞里，猎人走过也发现不了你；可是每个洞只能躲一次，躲过就会被记住。",
                nodes = new[] { new NodeDef(0, "旧街场", 0.25f, 0.15f, "crowd"), new NodeDef(1, "怡保旧火车站", 0.72f, 0.15f), new NodeDef(2, "石灰岩洞", 0.50f, 0.42f, "cave"), new NodeDef(3, "锡矿湖", 0.15f, 0.58f), new NodeDef(4, "采石场", 0.82f, 0.56f), new NodeDef(5, "金宝老街", 0.45f, 0.78f), new NodeDef(6, "怡保车站", 0.82f, 0.94f, "station"), new NodeDef(7, "二奶巷", 0.46f, 0.10f, "crowd"), new NodeDef(8, "怡保老戏院", 0.62f, 0.30f), new NodeDef(9, "废弃锡矿船", 0.10f, 0.90f, "cave"), new NodeDef(10, "宋溪甘榜", 0.60f, 1.04f) },
                edges = new[] { E(0,7),E(7,1),E(0,3),E(0,2),E(7,8),E(8,2),E(8,1),E(2,4),E(1,4),E(2,3),E(3,9),E(9,5),E(2,5),E(5,10),E(10,6),E(4,6) },
                layouts = new[] { new[] { E(0,7),E(7,1),E(0,3),E(0,2),E(7,8),E(8,1),E(2,4),E(1,4),E(2,3),E(3,9),E(2,5),E(10,6),E(4,6),E(1,2) }, new[] { E(0,7),E(7,1),E(0,3),E(0,2),E(7,8),E(8,2),E(2,4),E(1,4),E(3,9),E(9,5),E(2,5),E(5,10),E(4,6),E(4,8) } },
                safeCandidates = new[] { 0, 3, 5, 9, 10 }, station = 6 },
            new MapDef { id = "johor", name = "柔佛州 · 新山和边佳兰", rule = "国境：长堤边就是国境线，契约没改写之前踩上去会被拉回来；移民局关卡附近有人巡逻，经过会暴露。",
                nodes = new[] { new NodeDef(0, "新山市区", 0.30f, 0.22f), new NodeDef(1, "新山夜市", 0.72f, 0.16f, "crowd"), new NodeDef(2, "长堤边", 0.52f, 0.04f, "border"), new NodeDef(3, "走私码头", 0.82f, 0.52f), new NodeDef(4, "红树林", 0.56f, 0.62f, "cave"), new NodeDef(5, "边佳兰海边", 0.86f, 0.90f), new NodeDef(6, "新山车站", 0.20f, 0.74f, "station"), new NodeDef(7, "移民局关卡", 0.24f, 0.04f, "checkpoint"), new NodeDef(8, "新山老街", 0.10f, 0.42f), new NodeDef(9, "旧火车站", 0.44f, 0.38f), new NodeDef(10, "渔村高脚屋", 0.52f, 0.98f) },
                edges = new[] { E(0,7),E(7,2),E(0,1),E(1,2),E(0,8),E(8,6),E(0,9),E(9,4),E(1,3),E(9,3),E(3,4),E(3,5),E(4,5),E(4,10),E(10,6),E(6,9) },
                layouts = new[] { new[] { E(0,7),E(7,2),E(0,1),E(1,2),E(0,8),E(8,6),E(9,4),E(9,3),E(3,5),E(4,5),E(4,10),E(10,6),E(6,9),E(2,9) }, new[] { E(0,7),E(0,1),E(1,2),E(0,8),E(8,6),E(0,9),E(9,4),E(1,3),E(9,3),E(3,4),E(3,5),E(4,10),E(10,6),E(5,10) } },
                safeCandidates = new[] { 4, 5, 0, 8, 10 }, station = 6 },
            new MapDef { id = "penang", name = "槟城州 · 乔治市和升旗山", rule = "游客多：在人多的地方，猎人要走到你同一格才认得出你。渡轮只在双数夜开。",
                nodes = new[] { new NodeDef(0, "乔治市老巷子", 0.25f, 0.20f), new NodeDef(1, "打铜街", 0.60f, 0.12f), new NodeDef(2, "网吧", 0.86f, 0.36f, "cafe"), new NodeDef(3, "姓周桥", 0.20f, 0.56f, "crowd"), new NodeDef(4, "升旗山脚", 0.55f, 0.50f, "crowd"), new NodeDef(5, "升旗山顶", 0.80f, 0.80f, "crowd"), new NodeDef(6, "槟城码头", 0.36f, 0.90f, "station"), new NodeDef(7, "峇都丁宜海边", 0.06f, 0.34f), new NodeDef(8, "亚依淡水坝", 0.50f, 0.72f), new NodeDef(9, "大桥桥头", 0.88f, 1.02f), new NodeDef(10, "渡轮码头", 0.12f, 0.98f) },
                edges = new[] { E(0,1),E(1,2),E(0,3),E(0,7),E(7,3),E(0,4),E(1,4),E(2,4),E(4,8),E(8,5),E(5,9),E(3,6),E(6,8),E(6,10),E(10,3),E(2,5) },
                layouts = new[] { new[] { E(1,2),E(0,3),E(0,7),E(0,4),E(1,4),E(4,8),E(8,5),E(5,9),E(3,6),E(6,8),E(6,10),E(10,3),E(2,5),E(3,8) }, new[] { E(0,1),E(0,3),E(0,7),E(7,3),E(1,4),E(2,4),E(4,8),E(8,5),E(5,9),E(3,6),E(6,8),E(6,10),E(2,5),E(3,8) } },
                ferry = new[] { E(10,9) }, safeCandidates = new[] { 0, 1, 5, 7, 9 }, station = 6 },
            // 序章（第 0 夜）：教学用的小地图
            new MapDef { id = "tutorial", name = "茨厂街 · 序章", rule = "",
                nodes = new[] { new NodeDef(0, "家门口", 0.18f, 0.88f), new NodeDef(1, "茨厂街口", 0.18f, 0.48f), new NodeDef(2, "后巷", 0.52f, 0.66f),
                                new NodeDef(3, "五脚基", 0.52f, 0.28f), new NodeDef(4, "巷尾", 0.86f, 0.58f), new NodeDef(5, "安全屋", 0.86f, 0.14f) },
                edges = new[] { E(0,1), E(0,2), E(1,2), E(1,3), E(2,3), E(2,4), E(3,5), E(4,5) },
                safeCandidates = new[] { 5 }, station = 99 },
        };
        public static MapDef Map(string id) => Maps.FirstOrDefault(m => m.id == id) ?? Maps[0];

        // 州与州之间大约要坐几小时车（只是剧情文字）
        public static string TripText(string from, string to)
        {
            if (from == to) return "";
            string[] order = { "kl", "pahang", "melaka", "perak", "johor", "penang" };
            int[,] h = { { 0, 2, 3, 3, 4, 5 }, { 2, 0, 4, 3, 5, 5 }, { 3, 4, 0, 5, 3, 6 }, { 3, 3, 5, 0, 7, 2 }, { 4, 5, 3, 7, 0, 8 }, { 5, 5, 6, 2, 8, 0 } };
            int a = Array.IndexOf(order, from), b = Array.IndexOf(order, to);
            return a < 0 || b < 0 ? "" : $"大约 {h[a, b]} 小时车程";
        }

        public static void Load()
        {
            if (loaded) return; loaded = true;
            var nt = Resources.Load<TextAsset>("Data/nights");
            if (nt != null) Nights = JsonUtility.FromJson<NightList>(nt.text).nights.ToList();
            var qt = Resources.Load<TextAsset>("Data/quests");
            if (qt != null) LoadQuests(qt.text);
            var ab = Resources.Load<TextAsset>("Data/abilities");
            if (ab != null) LoadAbilities(ab.text);
            var et = Resources.Load<TextAsset>("Data/events_kl_batch1");
            if (et != null) LoadEvents(et.text);
        }

        public static void LoadNights(string json) { Nights = JsonUtility.FromJson<NightList>(json).nights.ToList(); loaded = true; }

        public static void LoadQuests(string json)
        {
            var q = JsonUtility.FromJson<QuestList>(json);
            Scenes = q.scenes?.ToList() ?? new List<SceneDef>();
            Havens = q.havens?.ToList() ?? new List<HavenDef>();
        }

        public static void LoadEvents(string text)
        {
            Events.Clear();
            foreach (var r in Csv.Parse(text))
            {
                var pool = r.Get("分类");
                if (pool == "情报" || pool == "主线") continue;
                var e = new EventDef { Id = r.Get("id"), Pool = pool, Type = r.Get("类型"), Scene = r.Get("场景"), Detail = r.Get("独特细节"), Chain = r.Get("连锁") ?? "" };
                var n = (r.Get("夜数") ?? "").Replace("-", "–").Split('–');
                if (n.Length == 2 && int.TryParse(n[0], out var a) && int.TryParse(n[1], out var b)) { e.NightMin = a; e.NightMax = b; }
                e.Options = new[] { r.Get("选项A"), r.Get("选项B"), r.Get("选项C"), r.Get("选项D") }
                    .Where(o => !string.IsNullOrWhiteSpace(o) && !o.TrimStart().StartsWith("【") && !o.Contains("需【") && !o.Contains("需要")).ToArray();
                if (e.Options.Length >= 2) Events.Add(e);
            }
        }

        public static NightDef Night(int n) => Nights.FirstOrDefault(x => x.night == n);
    }
}
