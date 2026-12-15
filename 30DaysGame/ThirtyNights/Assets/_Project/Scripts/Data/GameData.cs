using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace ThirtyNights
{
    public class AbilityDef
    {
        public string Id, Name, Rarity, Type, Region, Effect, Weakness, GhostCost, Uses, Up1, Up2;
        public int RarityRank => GameData.RarityRank(Rarity);
    }

    public class FusionDef
    {
        public string Id, A, B, Result, Rarity, Mechanic, Weakness, Time, GhostCost;
    }

    public class EventDef
    {
        public string Id, Pool, Type, Time, Region, Condition, Slots, Scene, Detail, Chain;
        public int NightMin = 1, NightMax = 30;
        public List<string> Options = new List<string>();
    }

    [Serializable] public class SceneDef
    {
        public string id; public int night; public float hour;
        public string title; public string text; public string[] options; public string after;
        public string district;   // 场景开始时所在的区（空 = 不变）
        public string place;      // 场景开始时所在的地点（空 = 街上；不写 = 不变）
        public string next;       // 结束后直接接的下一场（中间的路程时间会补上）
        public string requires;   // 需要的标记，没有就跳过这一场
        public string eventId;    // 这一场其实是一个固定发生的事件
        public string textAway;   // 玩家不在广播区时的另一版（第 5 夜）
        public string[] optionsAway;
        public string variantPlace;    // 玩家在这个地点时用另一版（"*" = 任何室内地点）
        public string variantText;
        public string[] variantOptions;
        public SceneVariant[] variants;
        public float window;          // >0：错过这么多小时就不再发生（例如睡过头） // 按地点分的多个版本："苏棠家"、"*"（任何室内）
    }
    [Serializable] public class SceneVariant { public string place; public string text; public string[] options; }
    [Serializable] class SceneFile { public SceneDef[] scenes; }

    [Serializable] public class PlaceAction { public string text; public float cooldown; public string time; public string cond; }
    [Serializable] public class PlaceDef
    {
        public string id; public string district; public string desc;
        public PlaceAction[] actions; public float sleepRisk = -1; public string requires; public string open;
    }
    [Serializable] class PlaceFile { public PlaceDef[] places; }

    /// <summary>从 Resources/Data 读入全部表。</summary>
    public static class GameData
    {
        public static readonly string[] Districts =
            { "茨厂街", "KLCC·武吉免登", "秋杰路", "巴生港", "八打灵再也", "甲洞森林", "Bangsar South" };

        public static List<AbilityDef> Abilities = new List<AbilityDef>();
        public static List<FusionDef> Fusions = new List<FusionDef>();
        public static List<EventDef> Events = new List<EventDef>();
        public static List<SceneDef> Scenes = new List<SceneDef>();
        public static List<PlaceDef> Places = new List<PlaceDef>();
        public static List<FoeDef> Foes = new List<FoeDef>();
        public static readonly List<string> LoadErrors = new List<string>();
        static bool loaded;

        public static int RarityRank(string r) => r switch
        {
            "普通" => 0, "罕见" => 1, "稀有" => 2, "传说" => 3, _ => 0
        };

        public static void Load()
        {
            if (loaded) return;
            loaded = true;

            foreach (var d in Read("abilities_kl"))
                Abilities.Add(new AbilityDef
                {
                    Id = d.Get("id"), Name = d.Get("名称"), Rarity = d.Get("稀有度"), Type = d.Get("类型"),
                    Region = d.Get("地区"), Effect = d.Get("效果"), Weakness = d.Get("弱点"),
                    GhostCost = d.Get("鬼化代价"), Uses = d.Get("次数"), Up1 = d.Get("强化一阶"), Up2 = d.Get("强化二阶")
                });

            foreach (var d in Read("fusion_kl"))
                Fusions.Add(new FusionDef
                {
                    Id = d.Get("id"), A = d.Get("权柄A"), B = d.Get("权柄B"), Result = d.Get("融合权柄"),
                    Rarity = d.Get("稀有度"), Mechanic = d.Get("机制"), Weakness = d.Get("弱点"),
                    Time = d.Get("融合耗时"), GhostCost = d.Get("融合鬼化")
                });

            foreach (var d in Read("events_kl_batch1"))
            {
                var e = new EventDef
                {
                    Id = d.Get("id"), Pool = d.Get("分类"), Type = d.Get("类型"), Time = d.Get("时间"),
                    Region = d.Get("区域"), Condition = d.Get("状态条件"), Slots = d.Get("空位"),
                    Scene = d.Get("场景"), Detail = d.Get("独特细节"), Chain = d.Get("连锁")
                };
                foreach (var k in new[] { "选项A", "选项B", "选项C", "选项D" })
                    if (!string.IsNullOrWhiteSpace(d.Get(k))) e.Options.Add(d.Get(k));
                var m = Regex.Match(d.Get("夜数"), @"(\d+)\s*[–\-~]\s*(\d+)");
                if (m.Success) { e.NightMin = int.Parse(m.Groups[1].Value); e.NightMax = int.Parse(m.Groups[2].Value); }
                if (e.Options.Count == 0) LoadErrors.Add($"事件 {e.Id} 没有选项");
                Events.Add(e);
            }

            var sceneText = Resources.Load<TextAsset>("Data/act1_scenes");
            if (sceneText != null) Scenes = JsonUtility.FromJson<SceneFile>(sceneText.text).scenes.ToList();
            else LoadErrors.Add("缺少 Data/act1_scenes.json");

            var placeText = Resources.Load<TextAsset>("Data/places_kl");
            if (placeText != null) Places = JsonUtility.FromJson<PlaceFile>(placeText.text).places.ToList();
            else LoadErrors.Add("缺少 Data/places_kl.json");
            var foeText = Resources.Load<TextAsset>("Data/foes_kl");
            if (foeText != null) Foes = JsonUtility.FromJson<FoeFile>(foeText.text).foes.ToList();
            else LoadErrors.Add("缺少 Data/foes_kl.json");

            // 融合权柄：也是一个权柄，效果是同时发动两个来源权柄
            foreach (var f in Fusions)
            {
                var a = Abilities.FirstOrDefault(x => x.Name == f.A); var b = Abilities.FirstOrDefault(x => x.Name == f.B);
                if (a == null || b == null) { LoadErrors.Add($"融合 {f.Id}：找不到【{f.A}】或【{f.B}】"); continue; }
                int Cost(string c) { var m = System.Text.RegularExpressions.Regex.Match(c ?? "", @"(\d+)"); return m.Success ? int.Parse(m.Groups[1].Value) : 2; }
                Abilities.Add(new AbilityDef { Id = f.Id, Name = f.Result, Rarity = f.Rarity, Type = a.Type, Region = a.Region,
                    Effect = $"{f.Mechanic}（同时发动【{f.A}】和【{f.B}】的效果）", Weakness = f.Weakness,
                    GhostCost = $"+{Mathf.Max(Cost(a.GhostCost), Cost(b.GhostCost)) + 1}%", Uses = a.Uses, Up1 = "", Up2 = "" });
            }
            Debug.Log($"[三十夜] 地点 {Places.Count} 个");
            Debug.Log($"[三十夜] 读入 权柄 {Abilities.Count}、融合 {Fusions.Count}、事件 {Events.Count}、剧情场景 {Scenes.Count}");
            foreach (var err in LoadErrors) Debug.LogWarning("[三十夜] " + err);
        }

        static List<Dictionary<string, string>> Read(string name)
        {
            var ta = Resources.Load<TextAsset>("Data/" + name);
            if (ta == null) { LoadErrors.Add($"缺少 Data/{name}.csv"); return new List<Dictionary<string, string>>(); }
            return Csv.Parse(ta.text);
        }

        public static AbilityDef Ability(string id) => Abilities.FirstOrDefault(a => a.Id == id);
        public static EventDef Event(string id) => Events.FirstOrDefault(e => e.Id == id);
        public static PlaceDef Place(string id) => Places.FirstOrDefault(p => p.id == id);
        public static FoeDef Foe(string id) => Foes.FirstOrDefault(f => f.id == id);
        public static bool IsFar(string d) => d == "巴生港" || d == "甲洞森林";

        // ---------------- 远行（跨州） ----------------
        public static readonly (string name, string state, float hours, string note)[] Outstations =
        {
            ("云顶高原", "彭亨州", 2f, "山上常年起雾，广播在山上不太准"),
            ("文冬", "彭亨州", 1.5f, "山脚的小镇，老街和温泉，生姜很出名"),
            ("马六甲古城", "马六甲州", 3f, "鸡场街、三宝山。阿嫲年轻时去过的地方"),
            ("葡萄牙村", "马六甲州", 3f, "海边的渔村，烧烤摊，晚上很安静"),
            ("怡保", "霹雳州", 3f, "旧街场、旧火车站。人少，吃得便宜"),
            ("金宝", "霹雳州", 2.5f, "一个接一个的旧锡矿湖和石灰岩山"),
            ("新山市区", "柔佛州", 4f, "看得到新加坡，过不去"),
            ("边佳兰海边", "柔佛州", 4.5f, "偏僻的海边和红树林，有人做偷渡"),
            ("乔治市", "槟城州", 5f, "老巷子、网吧多，删照片比较有效"),
            ("升旗山", "槟城州", 5f, "山顶看得到整个槟岛，游客很多"),
        };
        public static bool IsOutstation(string d) => Outstations.Any(o => o.name == d);
        public static string StateOf(string d) { foreach (var o in Outstations) if (o.name == d) return o.state; return "吉隆坡"; }
        // 外州之间直接走，不用绕回吉隆坡（大约的公路车程）
        static readonly (string a, string b, float h)[] Routes =
        {
            ("彭亨州", "马六甲州", 3.5f), ("彭亨州", "霹雳州", 3f), ("彭亨州", "柔佛州", 5f), ("彭亨州", "槟城州", 5f),
            ("马六甲州", "霹雳州", 4.5f), ("马六甲州", "柔佛州", 3f), ("马六甲州", "槟城州", 6f),
            ("霹雳州", "柔佛州", 6.5f), ("霹雳州", "槟城州", 2f), ("柔佛州", "槟城州", 8f),
        };
        static float Between(string a, string b)
        {
            string sa = StateOf(a), sb = StateOf(b);
            if (sa == sb) return 1f; // 同一个州里，搭 Grab 大约一小时
            foreach (var r in Routes) if ((r.a == sa && r.b == sb) || (r.a == sb && r.b == sa)) return r.h;
            return OutHours(a) + OutHours(b);
        }
        static float OutHours(string d) { foreach (var o in Outstations) if (o.name == d) return o.hours; return 0; }
        static readonly string[][] Adjacent =
        {
            new[] { "茨厂街", "KLCC·武吉免登" }, new[] { "茨厂街", "秋杰路" }, new[] { "茨厂街", "Bangsar South" },
            new[] { "KLCC·武吉免登", "秋杰路" }, new[] { "Bangsar South", "八打灵再也" },
        };
        /// <summary>搭 Grab 的时间：隔壁区 30 分钟，其他区 1 小时，巴生港和甲洞森林 1.5 小时。</summary>
        public static float TravelHours(string a, string b)
        {
            if (a == b) return 0;
            if (IsOutstation(a) && IsOutstation(b)) return Between(a, b);
            if (IsOutstation(a) || IsOutstation(b)) return OutHours(a) + OutHours(b);
            if (IsFar(a) || IsFar(b)) return 1.5f;
            return Adjacent.Any(p => (p[0] == a && p[1] == b) || (p[0] == b && p[1] == a)) ? 0.5f : 1f;
        }
        public static string TravelText(float h) => h < 1 ? $"{h * 60:0} 分钟" : $"{h:0.#} 小时";
    }
}
