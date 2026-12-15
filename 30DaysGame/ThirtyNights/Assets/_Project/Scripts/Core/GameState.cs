using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ThirtyNights
{
    [Serializable] public class IntPair { public string key; public int value; }

    /// <summary>一局游戏的全部存档数据。每次选择后自动保存，没有手动存档，也不能回档。</summary>
    [Serializable]
    public class GameState
    {
        public int night = 1;          // 第几夜（0:00 换日）
        public float hour = 0f;        // 0–24
        public float awakeHours = 0f;  // 连续没睡的小时数
        public float staminaAcc, sanityAcc, heatAcc; // 15 分钟一格时的小数累积
        public string district = "Bangsar South";
        public string place = "";          // 区里的具体地点；空 = 在街上
        public string lastBroadcast = "";
        public double pool = 500000;  // 继承物估值（令吉）
        public double poolAcc;         // 每小时上涨的小数累积
        public int payouts;            // 领过几次存活奖励（脏钱）
        // 天气
        public string weather = "闷热"; public float weatherLeft = 3f; public float rainAgo = 99f;
        // 权柄留下的效果（到期时间用「绝对小时」：(夜-1)*24 + 小时）
        public float scoutUntil, shieldUntil, noFatigueUntil, invincibleUntil, fakeBroadcastUntil;
        public int chaseBonus, broadcastShift, skipBroadcasts, cheatDeath;
        public bool safeSleep;
        public float AbsHour => (night - 1) * 24f + hour;
        public bool Raining => weather == "阵雨" || weather == "雷雨";
        public bool Wet => Raining || rainAgo < 3f;
        public bool ShieldOn => AbsHour < shieldUntil;
        public float search;            // 这一区的搜查进度 0–100，满了就有人找上门
        public bool searchTriggered;
        public List<float> moves = new List<float>();
        public int exposureGainToday;   // 今天暴露涨了多少（0:00 淡化时用）
        /// <summary>暴露上升：戴着帽子口罩只涨一半。回传实际涨了多少。</summary>
        public int GainExposure(int v)
        {
            if (v <= 0) { exposure = Math.Max(0, exposure + v); return v; }
            if (gear.Contains("鸭舌帽和口罩")) v = (v + 1) / 2;
            exposure = Math.Min(100, exposure + v); exposureGainToday += v; return v;
        }
        /// <summary>在外州：认得你的人少，暴露对判定的影响减半。</summary>
        public int EffExposure => GameData.IsOutstation(district) ? exposure / 2 : exposure; // 最近几次移动的时间（跑来跑去会累）
        // 官方提早承认：第 3 夜起，闹得太大就会提早
        public bool admitted; public int admitNight; public bool admitPending;
        public float exposedHours; public int publicHarm; public bool filmedAbility;
        // 热搜爆料：某区接下来一段时间危险或安全
        public string tipDistrict = "", tipKind = "", tipFoe = ""; public float tipUntil; public int clueNight;
        public float fortifiedUntil;    // 锁门、设绊线：搜查涨得慢
        public int objNight, objLamps = 3; // 每夜目标用：这一夜开始时有几盏魂灯
        public int abilityNotices;    // 全城通告过几次「得到权柄」
        public int broadcastStreak;   // 同一区连续被广播几次
        public string sleepPlace = ""; public int sleepStreak; // 同一个地方连续睡几次  // 最近一次广播公布的区

        public int stamina = 100;      // 体力
        public int sanity = 100;       // 理智
        public float ghost = 0f;       // 鬼化度 %
        public int exposure = 0;       // 暴露度 0–100
        public int wounds = 0;         // 伤势等级 0–4
        public int lamps = 3;          // 魂灯
        public int sin = 0;            // 罪孽（隐藏）
        public int ringgit = 300;      // 令吉

        public List<string> abilities = new List<string>(); // 最多 5 个
        public List<string> gear = new List<string> { "手机" };
        public List<string> seenEvents = new List<string>();
        public List<string> doneScenes = new List<string>();
        public List<string> flags = new List<string> { "公司门禁" };
        public List<IntPair> heat = new List<IntPair>();      // 各区热度
        public List<IntPair> intimacy = new List<IntPair>();  // 亲密度
        public List<string> log = new List<string>();
        public List<int> drawnNights = new List<int>();
        public int deaths = 0;
        public int hideStreak = 0;                             // 连续躲藏次数
        public List<IntPair> lastUse = new List<IntPair>();    // 动作上次使用的时间（分钟）
        public bool ended = false;

        public const int MaxAbilitySlots = 5;
        public int Act => night <= 7 ? 1 : night <= 15 ? 2 : night <= 23 ? 3 : 4;
        public string PoolText => $"RM {pool:N0}";
        public bool Desperate => pool >= 3000000; // 过了 RM 300 万：普通人也会拼命
        public string Clock => $"{(int)hour:00}:{Mathf.RoundToInt((hour % 1f) * 60) % 60:00}";

        /// <summary>
        /// 热度最低值：全城都收到了通告，再怎么躲也不会变成 0。
        /// 第 1 夜大约 8，越到后面、估值越高，底线越高（最高 40）。
        /// </summary>
        public int HeatFloor => Math.Min(45, 5 + night + (int)(pool / 500000) * 2 + (admitted ? 5 : 0));
        public int GetHeat(string d) => Math.Max(HeatFloor, Find(heat, d)?.value ?? 0);
        public void AddHeat(string d, int v) => Add(heat, d, v, HeatFloor, 100);
        public int GetIntimacy(string who) => Find(intimacy, who)?.value ?? 0;
        public void AddIntimacy(string who, int v) => Add(intimacy, who, v, -50, 100);

        public int GetUse(string k) => Find(lastUse, k)?.value ?? -1;
        public void SetUse(string k, int minutes)
        {
            var p = Find(lastUse, k);
            if (p == null) { p = new IntPair { key = k }; lastUse.Add(p); }
            p.value = minutes;
        }

        static IntPair Find(List<IntPair> l, string k) => l.Find(p => p.key == k);
        static void Add(List<IntPair> l, string k, int v, int min, int max)
        {
            var p = Find(l, k);
            if (p == null) { p = new IntPair { key = k }; l.Add(p); }
            p.value = Mathf.Clamp(p.value + v, min, max);
        }

        public void Log(string s)
        {
            log.Add($"[第{night}夜 {Clock}] {s}");
            if (log.Count > 200) log.RemoveAt(0);
        }

        // ---------- 存档 ----------
        static string SavePath => Path.Combine(Application.persistentDataPath, "thirty_nights_save.json");
        static string MemoPath => Path.Combine(Application.persistentDataPath, "thirty_nights_memo.json");

        // 网页版：PlayerPrefs 会写进浏览器的 IndexedDB，换新版本、重新整理都还在。
        // 同时也写一份文件（手机 App 版用），读的时候哪个有就用哪个。
        const string SaveKey = "thirty_nights_save", MemoKey = "thirty_nights_memo";

        public void Save()
        {
            string json = JsonUtility.ToJson(this);
            try { PlayerPrefs.SetString(SaveKey, json); PlayerPrefs.Save(); } catch (Exception e) { Debug.LogError("存档失败：" + e.Message); }
            try { File.WriteAllText(SavePath, json); } catch { }
        }

        public static GameState LoadOrNull()
        {
            try
            {
                string json = PlayerPrefs.GetString(SaveKey, "");
                if (string.IsNullOrEmpty(json) && File.Exists(SavePath)) json = File.ReadAllText(SavePath);
                if (string.IsNullOrEmpty(json)) return null;
                var st = JsonUtility.FromJson<GameState>(json);
                // 旧存档：外州改成按州分区以后，旧的地名换成新的
                switch (st.district) { case "马六甲": st.district = "马六甲古城"; break; case "新山": st.district = "新山市区"; break; case "槟城": st.district = "乔治市"; break; }
                if (GameData.Place(st.place ?? "") != null && GameData.Place(st.place).district != st.district) st.place = "";
                return st;
            }
            catch { return null; }
        }

        public static void DeleteSave()
        {
            PlayerPrefs.DeleteKey(SaveKey); PlayerPrefs.Save();
            try { if (File.Exists(SavePath)) File.Delete(SavePath); } catch { }
        }

        /// <summary>备忘录：跨周目保留（见过的权柄、线索）。</summary>
        [Serializable] public class Memo { public List<string> abilitiesSeen = new List<string>(); public int runs; public List<string> endings = new List<string>(); }

        public static Memo LoadMemo()
        {
            try
            {
                string json = PlayerPrefs.GetString(MemoKey, "");
                if (string.IsNullOrEmpty(json) && File.Exists(MemoPath)) json = File.ReadAllText(MemoPath);
                return string.IsNullOrEmpty(json) ? new Memo() : JsonUtility.FromJson<Memo>(json);
            }
            catch { return new Memo(); }
        }
        public static void SaveMemo(Memo m)
        {
            string json = JsonUtility.ToJson(m);
            try { PlayerPrefs.SetString(MemoKey, json); PlayerPrefs.Save(); } catch { }
            try { File.WriteAllText(MemoPath, json); } catch { }
        }
    }
}
