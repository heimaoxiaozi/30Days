using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEngine;

namespace ThirtyNights
{
    /// <summary>一个猎人棋子。</summary>
    [Serializable]
    public class Hunter
    {
        public string type;   // bounty 拾骨人 / streamer 直播者 / agent 特别事务署 / pozhazu 破煞组 / laogui 老鬼
        public string name;
        public int at, next = -1, prev = -1;
        public bool alert, alive = true, nemesis;
        public int stun, lured = -1, lureTurns, slowTick;
        public int chase, lost, next2 = -1, fake = -1, cast = -1; public bool aim; public bool sprint, rest, guarding;   // 连追 3 步后冲刺一次（走 2 格），之后喘一步
        public int post = -1;   // 看守：没在追你的时候守在这里
        public bool Hidden => type == "pozhazu";
        public int NoticeRange => type == "agent" ? 2 : 1;
    }

    /// <summary>整局的存档。每次操作后自动存。</summary>
    [Serializable]
    public class GameState
    {
        public int night = 1, life = 3, maxLife = 3, ghost = 0, exposure = 10, frags = 0, clues = 0;
        public string map = "kl";
        public int node = 0;
        public List<string> flags = new List<string>();
        public List<string> cards = new List<string> { "decoy", "glimpse", "mask" };
        public List<string> loadout = new List<string> { "decoy", "glimpse", "mask" };
        public List<string> rewritten = new List<string>();
        public List<string> intimacyKeys = new List<string>();
        public List<int> intimacyVals = new List<int>();
        public int senseHearingUntil, senseSightUntil, senseTouchUntil; // 冷却到第几夜
        public bool ended;
        public string phase = "story"; // story 剧情 / board 夜里 / rest 安全屋 / end 结局

        // ---- 这一夜的棋盘 ----
        public int steps, hour = 21;
        public List<Hunter> hunters = new List<Hunter>();
        public List<int> traps = new List<int>();     // a*100+b，a<b
        public List<int> cut = new List<int>();
        public List<int> qnodes = new List<int>();    // 「？」事件
        public List<int> safes = new List<int>();     // 安全屋
        public List<string> usedCards = new List<string>();
        public int blocked = -1, decoy = -1, decoyTurns;
        public bool eye, touchCharge, glimpseTraps, hearing, sight, touch, teleport, lostTrack;
        public string pendingCard = "";
        public List<string> log = new List<string>();

        // ---- 今晚的委托、做了什么 ----
        public string jobText = "", jobReward = "", jobMap = "", jobScene = "";
        public int jobNode = -1;
        public bool jobDone, didSomething, alertStart;
        // 剧情选项留到今晚棋盘的效果
        public int tnHunt, tnDoor; public bool tnQuiet, tnNear, tnTraps;
        // 特别夜（dark 停电 / live 直播追猎 / rain 大雨 / lockcity 封城 / final 最后一夜）、鬼化平衡、重来次数
        public string special = ""; public int ghostDrafts, retries, phantom = -1;
        public int lastSafe = -1; public string lastSafeMap = "";
        public List<string> seenTonight = new List<string>();

        // ---- 今晚的城市：封路、临时通道、天气、流言、猎人窝 ----
        public bool maskUsed;                                // 口罩今晚挡过一次了
        // ---- 「？」类型、钥匙、开门 ----
        public List<string> qkinds = new List<string>();     // "地点:类型"（shoe 鞋 / key 钥匙 / mask 口罩 / eye 眼睛 / letter 信）
        public bool hasKey, peek, hurt;
        public string nightType = "";          // "" 平常 / timed 限时 / siege 死守 / move 搬家
        public bool eyeNight, spotted, safeMoved;
        public int deafTo, blindTo, numbTo, timedClose = 4;
        public bool midnight; public int reinforce = 1; public int tutStep;
        // 权柄：等级（"id:等级"）、今晚的效果
        public List<string> cardLv = new List<string>();
        public int hideMoves, doorBonus, restHere = -1; public bool autoEscape, noTrap, fogNight, revealHidden, restHeal, revived, fogStep;
        public List<int> haunts = new List<int>();
        public List<string> charges = new List<string>();   // 道具剩几次（"id:次数"）
        public int Charges(string id) { var k = charges.FirstOrDefault(x => x.StartsWith(id + ":")); return k == null ? 0 : int.Parse(k.Substring(k.IndexOf(':') + 1)); }
        public void SetCharges(string id, int n) { charges.RemoveAll(x => x.StartsWith(id + ":")); if (n > 0) charges.Add(id + ":" + n); }
        public bool watchAll, agentBlind, allyCover;
        public int drafts;   // 这一局从规约屋拿了几次   // 苏棠帮你留意街上的人、陈砚的巡逻表
        public List<int> trail = new List<int>(), nets = new List<int>(), sealedNodes = new List<int>();
        public List<string> gear = new List<string>();   // 从猎人身上抢来的装备（用一次就没了）   // 搜犬闻的足迹、执剑破煞官留下的符网
        public int Lv(string id) { var k = cardLv.FirstOrDefault(x => x.StartsWith(id + ":")); return k == null ? 0 : int.Parse(k.Substring(k.IndexOf(':') + 1)); }
        public void SetLv(string id, int lv) { cardLv.RemoveAll(x => x.StartsWith(id + ":")); if (lv > 0) cardLv.Add(id + ":" + lv); }      // 午夜转折、午夜会多来几个猎人
        public int sideNode = -1, marketNode = -1; public string sideText = "", sideReward = ""; public bool sideDone;
        // 今晚二选一的两件事：种类（go 普通 / timed 限时 / stealth 潜行 / escort 护送 / steal 偷）
        public string jobKind = "", sideKind = "", escortOf = ""; public int jobLimit, sideLimit, escortAt = -1; public bool jobSkip, sideFail; public string jobFail = "", escortWho = "";   // 献祭的后遗症：到第几夜为止
        public int n0ghost, n0exp, n0frag, nCatch;
        public List<string> nGot = new List<string>();
        public int hideStreak;                               // 连续露宿几夜了
        public int moves, maskCharges;
        // ---- 事件连锁 ----
        public List<string> threadKeys = new List<string>(); public List<int> threadVals = new List<int>();
        public List<string> pendingEvents = new List<string>();
        public List<string> dens = new List<string>();       // 据点 "地图:地点"
        public int Thread(string k) { int i = threadKeys.IndexOf(k); return i < 0 ? 0 : threadVals[i]; }
        public int AddThread(string k) { int i = threadKeys.IndexOf(k); if (i < 0) { threadKeys.Add(k); threadVals.Add(1); return 1; } return ++threadVals[i]; }
        public int layout;                                   // 外州用哪一种连法
        public List<int> closedEdges = new List<int>(), extraEdges = new List<int>();
        public List<string> cityNews = new List<string>();
        public string weather = "", rumor = "";
        public int rumorNode = -1;
        public List<string> lairs = new List<string>();      // "地图:地点"

        public int Intimacy(string who) { int i = intimacyKeys.IndexOf(who); return i < 0 ? 0 : intimacyVals[i]; }
        public void AddIntimacy(string who, int v)
        {
            int i = intimacyKeys.IndexOf(who);
            if (i < 0) { intimacyKeys.Add(who); intimacyVals.Add(Math.Max(0, Math.Min(10, v))); } else intimacyVals[i] = Math.Max(0, Math.Min(10, intimacyVals[i] + v));
        }
        public bool Has(string flag) => flags.Contains(flag);
        public void Flag(string f) { if (!flags.Contains(f)) flags.Add(f); }

        public static int TrapKey(int a, int b) => Math.Min(a, b) * 100 + Math.Max(a, b);
        public bool HasCard(string id) => loadout.Contains(id);

        // ---------------- 存档 ----------------
        const string SaveKey = "thirty_nights_v2_save", MemoKey = "thirty_nights_v2_memo";
        static string SavePath => Path.Combine(Application.persistentDataPath, "thirty_nights_v2_save.json");
        static string MemoPath => Path.Combine(Application.persistentDataPath, "thirty_nights_v2_memo.json");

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
                return string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<GameState>(json);
            }
            catch { return null; }
        }

        public static void DeleteSave()
        {
            try { PlayerPrefs.DeleteKey(SaveKey); PlayerPrefs.Save(); } catch { }
            try { if (File.Exists(SavePath)) File.Delete(SavePath); } catch { }
        }

        public GameState Clone() => JsonUtility.FromJson<GameState>(JsonUtility.ToJson(this));

        /// <summary>跨周目保留：解锁的卡、看过的结局、记得你的猎人、存档点。</summary>
        [Serializable]
        public class Memo
        {
            public List<string> cards = new List<string>();
            public List<string> endings = new List<string>();
            public int deaths;
            public string nemesisType = ""; public int nemesisLevel;
            public string checkpoint = ""; // 上一个存档点的整局状态
            public string nightStart = ""; // 今晚出门前的状态（重来这一夜用）
            public List<string> tips = new List<string>();   // 看过的说明卡
            public bool tutDone;
        }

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
