using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ThirtyNights
{
    /// <summary>
    /// 界面：全部用代码搭。上面是状态栏，下面是可以滑动的内容：剧情页，或者夜里的棋盘。
    /// </summary>
    public class GameUI : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            if (FindAnyObjectByType<GameUI>() != null) return;
            var go = new GameObject("ThirtyNights");
            DontDestroyOnLoad(go);
            go.AddComponent<GameUI>();
        }

        static readonly Color Bg = new Color32(0x0B, 0x0D, 0x11, 0xFF);
        static readonly Color Panel = new Color32(0x12, 0x15, 0x1B, 0xFF);
        static readonly Color Line = new Color32(0x1F, 0x24, 0x30, 0xFF);
        static readonly Color Btn = new Color32(0x16, 0x1A, 0x22, 0xFF);
        static readonly Color BtnBorder = new Color32(0x2A, 0x31, 0x40, 0xFF);
        static readonly Color BtnOff = new Color32(0x10, 0x13, 0x18, 0xFF);
        static readonly Color Accent = new Color32(0xFF, 0x3B, 0x4E, 0xFF);
        static readonly Color Gold = new Color32(0xFF, 0xC8, 0x57, 0xFF);
        static readonly Color Teal = new Color32(0x4F, 0xE0, 0xC8, 0xFF);
        static readonly Color Purple = new Color32(0xB3, 0x6B, 0xFF, 0xFF);
        static readonly Color TextMain = new Color32(0xE8, 0xEA, 0xEE, 0xFF);
        static readonly Color TextBody = new Color32(0xC9, 0xCE, 0xD8, 0xFF);
        static readonly Color TextDim = new Color32(0x8B, 0x93, 0xA3, 0xFF);
        const string AccentHex = "#FF3B4E", DimHex = "#8B93A3", OffHex = "#5D6575", GoldHex = "#FFC857";

        GameManager gm;
        Font font;
        Text hudTop, hudPlace, hudStats, toast;
        Image toastBox, flashOverlay;
        RectTransform hudRect, scrollRect, content, safe, root;
        ScrollRect scroll;
        RawImage titleBg;
        CanvasScaler scaler;
        float toastTime;
        Vector2Int lastScreen; Rect lastSafe;
        const float TabletAspect = 0.62f, ColumnWidth = 1200f;
        static readonly Dictionary<string, Texture2D> imgCache = new Dictionary<string, Texture2D>();
        static Texture2D gradTex;
        Page lastPage, lastRendered; bool lastDanger;

        static Texture2D LoadImg(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (!imgCache.TryGetValue(name, out var t)) { t = Resources.Load<Texture2D>("Images/" + name); imgCache[name] = t; }
            return t;
        }

        void Start()
        {
            font = Resources.Load<Font>("Fonts/NotoSansSC-Regular");
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            BuildEventSystem();
            BuildLayout();
            gm = new GameManager();
            gm.Changed += Render;
            gm.Boot();
        }

        void Update()
        {
            if (lastScreen.x != Screen.width || lastScreen.y != Screen.height || lastSafe != Screen.safeArea) { ApplyResponsive(); if (gm != null) Render(); }
            if (toastBox != null && toastBox.gameObject.activeSelf && Time.time > toastTime) toastBox.gameObject.SetActive(false);
        }

        // ---------------- 搭界面 ----------------

        void BuildEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
            es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
            es.AddComponent<StandaloneInputModule>();
#endif
            DontDestroyOnLoad(es);
        }

        void BuildLayout()
        {
            var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            Stretch(NewImage("Background", canvasGo.transform, Bg).rectTransform);

            safe = new GameObject("SafeArea", typeof(RectTransform)).GetComponent<RectTransform>();
            safe.SetParent(canvasGo.transform, false);
            Sfx.Init(gameObject);
            root = new GameObject("Root", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(safe, false);
            Stretch(NewImage("ColumnBg", root, Bg).rectTransform);
            titleBg = new GameObject("TitleBg", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            titleBg.transform.SetParent(root, false); Stretch(titleBg.rectTransform);
            titleBg.raycastTarget = false; titleBg.color = new Color(1, 1, 1, 0.55f); titleBg.enabled = false;
            ApplyResponsive();

            var top = NewImage("HUD", root, Panel).rectTransform; hudRect = top;
            top.anchorMin = new Vector2(0, 1); top.anchorMax = new Vector2(1, 1); top.pivot = new Vector2(0.5f, 1);
            top.sizeDelta = new Vector2(0, 200); top.anchoredPosition = Vector2.zero;
            hudTop = NewText("Top", top, 52, TextMain, TextAnchor.UpperLeft); FX.AddGlow(hudTop, Accent, 0.5f);
            Place(hudTop.rectTransform, 44, 24, 44, 100);
            hudPlace = NewText("Place", top, 32, TextDim, TextAnchor.UpperRight);
            Place(hudPlace.rectTransform, 44, 36, 44, 100);
            hudStats = NewText("Stats", top, 34, TextDim, TextAnchor.UpperLeft);
            Place(hudStats.rectTransform, 44, 108, 44, 8);
            var hl = NewImage("Line", top, Line).rectTransform;
            hl.anchorMin = Vector2.zero; hl.anchorMax = new Vector2(1, 0); hl.pivot = new Vector2(0.5f, 0); hl.sizeDelta = new Vector2(0, 3);

            var sv = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect), typeof(Image), typeof(Mask));
            sv.transform.SetParent(root, false);
            sv.GetComponent<Image>().color = new Color(0, 0, 0, 0.01f);
            sv.GetComponent<Mask>().showMaskGraphic = false;
            scrollRect = sv.GetComponent<RectTransform>();
            scrollRect.anchorMin = Vector2.zero; scrollRect.anchorMax = Vector2.one;
            scroll = sv.GetComponent<ScrollRect>(); scroll.horizontal = false; scroll.scrollSensitivity = 40;
            content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(scrollRect, false);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = content.offsetMax = Vector2.zero;
            var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(44, 44, 34, 80); vl.spacing = 20;
            vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content;

            toastBox = NewImage("ToastBox", root, new Color32(0x0C, 0x0E, 0x13, 0xF2));
            var tbr = toastBox.rectTransform;
            tbr.anchorMin = new Vector2(0, 0); tbr.anchorMax = new Vector2(1, 0); tbr.pivot = new Vector2(0.5f, 0);
            tbr.sizeDelta = new Vector2(-80, 0); tbr.anchoredPosition = new Vector2(0, 60);
            var tol = toastBox.gameObject.AddComponent<Outline>(); tol.effectColor = Accent; tol.effectDistance = new Vector2(2, -2);
            var tvl = toastBox.gameObject.AddComponent<VerticalLayoutGroup>(); tvl.padding = new RectOffset(30, 30, 20, 20); tvl.childControlHeight = true; tvl.childControlWidth = true;
            toastBox.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            toast = NewText("Toast", toastBox.transform, 34, new Color32(0xFF, 0xD5, 0xDA, 0xFF), TextAnchor.MiddleCenter);
            toastBox.raycastTarget = false; toastBox.gameObject.SetActive(false);

            flashOverlay = NewImage("Flash", root, new Color(1, 0.23f, 0.3f, 0));
            Stretch(flashOverlay.rectTransform); flashOverlay.raycastTarget = false; flashOverlay.enabled = false;
        }

        void ApplyResponsive()
        {
            lastScreen = new Vector2Int(Screen.width, Screen.height); lastSafe = Screen.safeArea;
            if (safe == null || Screen.width == 0 || Screen.height == 0) return;
            var sa = Screen.safeArea;
            safe.anchorMin = new Vector2(sa.xMin / Screen.width, sa.yMin / Screen.height);
            safe.anchorMax = new Vector2(sa.xMax / Screen.width, sa.yMax / Screen.height);
            safe.offsetMin = safe.offsetMax = Vector2.zero;
            bool tablet = (float)Screen.width / Screen.height > TabletAspect;
            scaler.matchWidthOrHeight = tablet ? 1f : 0f;
            if (tablet)
            {
                root.anchorMin = new Vector2(0.5f, 0f); root.anchorMax = new Vector2(0.5f, 1f); root.pivot = new Vector2(0.5f, 0.5f);
                root.sizeDelta = new Vector2(ColumnWidth, 0f); root.anchoredPosition = Vector2.zero;
            }
            else Stretch(root);
        }

        // ---------------- 画面 ----------------

        void Render()
        {
            foreach (Transform c in content) { c.gameObject.SetActive(false); Destroy(c.gameObject); }
            var s = gm.S; var p = gm.Current;
            bool title = p != null && p.IsTitle;
            hudRect.gameObject.SetActive(!title && s != null);
            scrollRect.offsetMin = Vector2.zero;
            scrollRect.offsetMax = new Vector2(0, title || s == null ? 0 : -200);
            titleBg.enabled = title;
            if (title && titleBg.texture == null) titleBg.texture = LoadImg("title_main");

            if (s != null && !title)
            {
                hudTop.text = $"<b>第 {s.night} 夜</b>  <color={AccentHex}>{(s.phase == "board" ? $"{s.hour % 24:00}:00" : "")}</color>";
                var m = gm.Map;
                hudPlace.text = m.id == "kl" ? m.Node(s.node).name : $"{m.name.Split('·')[0].Trim()} · {m.Node(s.node).name}";
                string lives = $"<color={AccentHex}>{new string('●', Mathf.Max(0, s.life))}</color>{new string('○', Mathf.Max(0, s.maxLife - s.life))}";
                hudStats.text = $"生命 {lives}　鬼化 <color=#E8EAEE>{s.ghost}</color>　暴露 <color=#E8EAEE>{s.exposure}</color>　碎片 <color={GoldHex}>{s.frags}</color>" +
                                (s.phase == "board" && p == null ? $"　步数 <color=#E8EAEE>{s.steps}</color>" : "");
            }

            if (title) RenderTitle(p);
            else if (p != null) RenderPage(p);
            else if (s != null && s.phase == "board") RenderBoard();

            if (!string.IsNullOrEmpty(gm.Toast))
            {
                toast.text = Nb(gm.Toast); toastBox.gameObject.SetActive(true); toastBox.transform.SetAsLastSibling(); toastTime = Time.time + 3f; gm.Toast = null;
            }
            Canvas.ForceUpdateCanvases();
            scroll.StopMovement();
            if (p != null || s == null || s.phase != "board" || p != lastRendered) scroll.verticalNormalizedPosition = 1f;
            lastRendered = p;
        }

        void RenderTitle(Page p)
        {
            Space(260);
            var t = NewText("Title", content, 150, TextMain, TextAnchor.MiddleCenter);
            t.text = "<b>三 十 夜</b>"; FX.AddGlow(t, Accent, 1f);
            var sub = NewText("Sub", content, 38, TextDim, TextAnchor.MiddleCenter);
            sub.text = Nb("终 夜 通 告 · 吉 隆 坡");
            Space(380);
            foreach (var c in p.Choices) ChoiceButton(c, content);
            var foot = NewText("Foot", content, 30, new Color32(0xB8, 0xBE, 0xC9, 0xFF), TextAnchor.UpperCenter);
            foot.text = Nb((string.IsNullOrEmpty(p.Body) ? "" : p.Body + "\n") + "你走一步，猎人走一步。天亮前走到安全屋。");
        }

        void RenderPage(Page p)
        {
            if (p != lastPage && p.Breath == null && p.Title != null && (p.Title.Contains("找上门") || p.Title.EndsWith("来了"))) FlashScreen();
            if (p != lastPage && p.Breath != null) FlashScreen();
            lastPage = p;
            if (!string.IsNullOrEmpty(p.Image)) HeaderImage(p.Image);
            if (!string.IsNullOrEmpty(p.Title)) Title(p.Title);
            if (!string.IsNullOrEmpty(p.Notice)) Notice(p.Notice);
            if (!string.IsNullOrEmpty(p.Body)) Body(p.Body);
            if (p.Breath != null) { BreathGame(p.Breath); return; }
            foreach (var c in p.Choices) ChoiceButton(c, content);
        }

        // ---------------- 棋盘 ----------------

        void RenderBoard()
        {
            var s = gm.S; var m = gm.Map;
            float W = content.rect.width > 10 ? content.rect.width - 88 : 992f;
            float H = Mathf.Round(W * 1.12f);
            const float pad = 70f;
            float X(NodeDef n) => pad + n.x * (W - 2 * pad);
            float Y(NodeDef n) => -(pad + n.y * (H - 2 * pad));

            var boardImg = NewImage("Board", content, s.eye ? new Color32(0x2A, 0x08, 0x0E, 0xFF) : new Color32(0x0F, 0x12, 0x18, 0xFF));
            var le = boardImg.gameObject.AddComponent<LayoutElement>(); le.minHeight = H; le.preferredHeight = H;
            var board = boardImg.rectTransform;
            var bol = boardImg.gameObject.AddComponent<Outline>(); bol.effectColor = s.eye ? Accent : Line; bol.effectDistance = new Vector2(2, -2);

            // 路
            foreach (var e in m.edges)
            {
                var a = m.Node(e[0]); var b = m.Node(e[1]);
                int key = GameState.TrapKey(e[0], e[1]);
                bool trap = s.traps.Contains(key) && !s.cut.Contains(key) && gm.TrapVisible(key);
                bool cut = s.cut.Contains(key);
                var col = trap ? Accent : cut ? new Color(0.3f, 0.3f, 0.35f, 0.5f) : new Color(0.55f, 0.6f, 0.7f, 0.35f);
                Segment(board, new Vector2(X(a), Y(a)), new Vector2(X(b), Y(b)), trap ? 9 : 5, col, trap);
            }
            // 猎人的下一步
            foreach (var h in s.hunters.Where(x => gm.Visible(x)))
            {
                if (h.next < 0 || h.next == h.at || h.stun > 0) continue;
                var a = m.Node(h.at); var b = m.Node(h.next);
                var pa = new Vector2(X(a), Y(a)); var pb = new Vector2(X(b), Y(b));
                var mid = Vector2.Lerp(pa, pb, 0.55f);
                var col = h.alert ? Accent : new Color(0.6f, 0.62f, 0.68f, 0.9f);
                Segment(board, pa, mid, 10, col, !h.alert);
                var dot = NewImage("ArrowDot", board, col); dot.sprite = FX.Circle; dot.raycastTarget = false; Abs(dot.rectTransform, mid, new Vector2(30, 30));
            }

            var dist = gm.Bfs(s.node, null);
            for (int i = 0; i < m.nodes.Length; i++)
            {
                var n = m.Node(i); var pos = new Vector2(X(n), Y(n));
                bool me = i == s.node, safeN = s.safes.Contains(i), q = s.qnodes.Contains(i);
                bool can = gm.CanMoveTo(i);
                Color col = me ? Teal : safeN ? Purple : q ? Gold : new Color(0.55f, 0.6f, 0.7f, 1f);
                float size = me ? 96 : 70;
                if (can)
                {
                    var ring = NewImage("Ring", board, new Color(1f, 0.78f, 0.34f, 0.85f)); ring.sprite = FX.Circle; Abs(ring.rectTransform, pos, new Vector2(size + 26, size + 26));
                    ring.raycastTarget = false;
                }
                var dotImg = NewImage("Node", board, col); dotImg.sprite = FX.Circle; Abs(dotImg.rectTransform, pos, new Vector2(size, size));
                if (can)
                {
                    int idx = i;
                    var btn = dotImg.gameObject.AddComponent<Button>(); btn.targetGraphic = dotImg;
                    btn.onClick.AddListener(() => { Sfx.Play("tap", 0.5f); gm.Tap(idx); });
                    var hit = NewImage("Hit", dotImg.transform, new Color(0, 0, 0, 0.001f)); Abs(hit.rectTransform, new Vector2(size / 2, -size / 2), new Vector2(150, 150));
                    hit.rectTransform.anchorMin = hit.rectTransform.anchorMax = new Vector2(0.5f, 0.5f); hit.rectTransform.anchoredPosition = Vector2.zero;
                    var hb = hit.gameObject.AddComponent<Button>(); hb.targetGraphic = hit; hb.onClick.AddListener(() => { Sfx.Play("tap", 0.5f); gm.Tap(idx); });
                }
                string mark = me ? "你" : safeN ? "安" : q ? "？" : n.kind == "station" ? "车" : n.kind == "cave" ? "洞" : n.kind == "border" ? "境" : "";
                if (i == s.blocked) mark = "封";
                if (i == s.decoy) mark = "纸";
                if (mark != "")
                {
                    var mt = NewText("Mark", board, me ? 44 : 34, me || safeN || q ? new Color(0.05f, 0.06f, 0.08f) : TextMain, TextAnchor.MiddleCenter);
                    mt.text = $"<b>{mark}</b>"; Abs(mt.rectTransform, pos, new Vector2(size, size));
                }
                var lb = NewText("Label", board, 28, me ? Teal : TextBody, TextAnchor.UpperCenter);
                lb.text = s.sight && !me ? Garble(n.name, 0.6f) : Nb(n.name);
                Abs(lb.rectTransform, pos + new Vector2(0, -size / 2 - 22), new Vector2(240, 40));
            }

            // 猎人
            var stack = new Dictionary<int, int>();
            foreach (var h in s.hunters.Where(x => gm.Visible(x)))
            {
                var n = m.Node(h.at);
                stack.TryGetValue(h.at, out int k); stack[h.at] = k + 1;
                var pos = new Vector2(X(n) + 44 + k * 30, Y(n) + 40);
                Color hc = h.alert ? Accent : (Color)new Color32(0xE0, 0x7A, 0x5F, 0xFF);
                if (h.stun > 0) hc = new Color(0.5f, 0.5f, 0.55f);
                var tok = NewImage("Hunter", board, hc); tok.sprite = FX.Circle; tok.raycastTarget = false; Abs(tok.rectTransform, pos, new Vector2(62, 62));
                var t = NewText("H", board, 32, Color.white, TextAnchor.MiddleCenter);
                t.text = "<b>" + HunterGlyph(h) + "</b>"; Abs(t.rectTransform, pos, new Vector2(62, 62));
            }

            // 提示与警告
            bool danger = gm.Danger;
            if (danger && !lastDanger) { FlashScreen(); Sfx.Play("heartbeat", 0.7f); }
            lastDanger = danger;
            if (danger) Strong("下一步会被抓！快走，或者用权柄。");
            if (!string.IsNullOrEmpty(s.pendingCard)) Strong($"点亮起来的地点使用「{GameData.Card(s.pendingCard).name}」。再按一次卡片可以取消。");
            if (s.teleport) Strong("点任何一个没有猎人的地点，你会直接出现在那里。");
            var hint = gm.Hint(); if (hint != null) Body($"<color={GoldHex}>{hint}</color>");

            // 记录
            var log = string.Join("\n", s.log.Skip(Mathf.Max(0, s.log.Count - 4)));
            var logBox = NewImage("Log", content, new Color32(0x12, 0x15, 0x1B, 0xFF));
            var lvl = logBox.gameObject.AddComponent<VerticalLayoutGroup>(); lvl.padding = new RectOffset(30, 30, 20, 22); lvl.childControlHeight = true; lvl.childControlWidth = true;
            var lt = NewText("LogText", logBox.transform, 32, TextBody, TextAnchor.UpperLeft); lt.lineSpacing = 1.25f;
            lt.text = s.hearing ? Garble(log, 0.3f) : NbTags(log);

            // 操作
            var acts = new List<Choice>();
            acts.Add(new Choice(s.eye ? "鬼眼开着" : "看一眼鬼眼", gm.ToggleEye, s.eye ? "走一步就会闭上" : $"鬼化 +{(m.id == "melaka" ? 2 : 4)}，附近的破煞组会察觉") { Enabled = !s.eye, Style = "eye" });
            foreach (var id in s.loadout)
            {
                var c = GameData.Card(id); if (c.passive) continue;
                bool used = s.usedCards.Contains(id);
                string cid = id;
                acts.Add(new Choice((s.pendingCard == id ? "◆ " : "") + c.name, () => gm.UseCard(cid), used ? "今晚用过了" : c.desc) { Enabled = !used, Style = "card" });
            }
            acts.Add(new Choice("献出听觉", () => gm.Sacrifice("hearing"), gm.SenseReady("hearing") ? "看见所有猎人 · 鬼化 +15" : $"第 {s.senseHearingUntil} 夜恢复") { Enabled = gm.SenseReady("hearing"), Style = "sense" });
            acts.Add(new Choice("献出视觉", () => gm.Sacrifice("sight"), gm.SenseReady("sight") ? "瞬移一次 · 鬼化 +15" : $"第 {s.senseSightUntil} 夜恢复") { Enabled = gm.SenseReady("sight"), Style = "sense" });
            acts.Add(new Choice("献出触觉", () => gm.Sacrifice("touch"), gm.SenseReady("touch") ? "下次偷袭必成 · 鬼化 +15" : $"第 {s.senseTouchUntil} 夜恢复") { Enabled = gm.SenseReady("touch"), Style = "sense" });
            if (gm.CanTravel) acts.Add(new Choice("远行", gm.TravelMenu, "坐夜班巴士去别的州"));
            acts.Add(new Choice("躲起来到天亮", gm.HideHere, "露宿：可能被找到"));
            if (s.touch) acts = acts.OrderBy(_ => Random.value).ToList();

            Transform row = null; int inRow = 0;
            foreach (var c in acts)
            {
                if (row == null || inRow >= 2)
                {
                    var rowGo = new GameObject("Row", typeof(RectTransform), typeof(HorizontalLayoutGroup));
                    rowGo.transform.SetParent(content, false);
                    var hl = rowGo.GetComponent<HorizontalLayoutGroup>(); hl.spacing = 16; hl.childControlWidth = true; hl.childControlHeight = true; hl.childForceExpandWidth = true; hl.childForceExpandHeight = true;
                    row = rowGo.transform; inRow = 0;
                }
                var b = ChoiceButton(c, row, 36, 30); inRow++;
                var ble = b.GetComponent<LayoutElement>(); ble.minHeight = 150; ble.preferredWidth = 0; ble.flexibleWidth = 1;
            }
            if (inRow == 1) { var sp = new GameObject("Pad", typeof(RectTransform), typeof(LayoutElement)); sp.transform.SetParent(row, false); var sle = sp.GetComponent<LayoutElement>(); sle.preferredWidth = 0; sle.flexibleWidth = 1; }
            Body($"<color={DimHex}>点亮起来的地点走一步。灰色虚线是还在巡逻的猎人，红色箭头是已经发现你、正在追你的。紫色是安全屋，金色「？」会有事发生。</color>");
        }

        static string HunterGlyph(Hunter h) => h.type switch { "streamer" => "直", "agent" => "官", "pozhazu" => "破", "laogui" => "老", _ => "猎" };

        void Segment(RectTransform parent, Vector2 a, Vector2 b, float width, Color col, bool dashed)
        {
            var d = b - a; float len = d.magnitude; if (len < 1) return;
            if (!dashed)
            {
                var img = NewImage("Seg", parent, col);
                var r = img.rectTransform; r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 0.5f);
                r.anchoredPosition = a; r.sizeDelta = new Vector2(len, width); r.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                img.raycastTarget = false; return;
            }
            int n = Mathf.Max(2, Mathf.RoundToInt(len / 34f));
            for (int i = 0; i < n; i += 2)
            {
                var p0 = a + d * (i / (float)n); var p1 = a + d * ((i + 1) / (float)n);
                Segment(parent, p0, p1, width, col, false);
            }
        }

        static void Abs(RectTransform r, Vector2 center, Vector2 size)
        {
            r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = center; r.sizeDelta = size;
        }

        static string Garble(string t, float rate)
        {
            if (string.IsNullOrEmpty(t)) return t;
            var sb = new System.Text.StringBuilder(); bool tag = false; int i = 0;
            foreach (var ch in t)
            {
                if (ch == '<') tag = true;
                if (!tag && ch != '\n' && ch != ' ' && ((i * 7919 + ch) % 100) < rate * 100) sb.Append('…'); else sb.Append(ch == ' ' && !tag ? ' ' : ch);
                if (ch == '>') tag = false;
                i++;
            }
            return sb.ToString();
        }

        // ---------------- 屏息小游戏 ----------------

        void BreathGame(BreathInfo info)
        {
            var box = NewImage("Breath", content, new Color32(0x12, 0x0C, 0x10, 0xFF));
            var le = box.gameObject.AddComponent<LayoutElement>(); le.minHeight = 520; le.preferredHeight = 520;
            var br = box.rectTransform;
            var bar = NewImage("Bar", br, new Color32(0x26, 0x2B, 0x36, 0xFF));
            var barR = bar.rectTransform; barR.anchorMin = new Vector2(0.08f, 0.62f); barR.anchorMax = new Vector2(0.92f, 0.72f); barR.offsetMin = barR.offsetMax = Vector2.zero;
            var zone = NewImage("Zone", barR, new Color32(0x3F, 0xD0, 0x8A, 0xFF));
            var marker = NewImage("Marker", barR, Color.white);
            var counter = NewText("Count", br, 44, TextMain, TextAnchor.MiddleCenter);
            var cr = counter.rectTransform; cr.anchorMin = new Vector2(0, 0.80f); cr.anchorMax = new Vector2(1, 0.95f); cr.offsetMin = cr.offsetMax = Vector2.zero;
            var btnImg = NewImage("Press", br, Accent);
            var bR = btnImg.rectTransform; bR.anchorMin = new Vector2(0.2f, 0.10f); bR.anchorMax = new Vector2(0.8f, 0.44f); bR.offsetMin = bR.offsetMax = Vector2.zero;
            var bt = NewText("PressText", bR, 56, Color.white, TextAnchor.MiddleCenter); bt.text = "<b>屏 住</b>"; Stretch(bt.rectTransform);
            var btn = btnImg.gameObject.AddComponent<Button>(); btn.targetGraphic = btnImg;
            var game = box.gameObject.AddComponent<BreathMini>();
            game.Setup(info, barR, zone.rectTransform, marker.rectTransform, counter, ok => gm.CatchResult(ok));
            btn.onClick.AddListener(game.Press);
            Sfx.SetHeart(true);
        }

        // ---------------- 小元件 ----------------

        void FlashScreen()
        {
            flashOverlay.enabled = true;
            var f = flashOverlay.gameObject.AddComponent<Flash>(); f.overlay = flashOverlay; f.shake = root;
#if UNITY_ANDROID && !UNITY_EDITOR
            Handheld.Vibrate();
#endif
        }

        void HeaderImage(string name)
        {
            var tex = LoadImg(name); if (tex == null) return;
            float w = content.rect.width > 10 ? content.rect.width : 1080f, h = 520f;
            var holder = new GameObject("HeaderImage", typeof(RectTransform), typeof(LayoutElement));
            holder.transform.SetParent(content, false);
            var le = holder.GetComponent<LayoutElement>(); le.minHeight = h; le.preferredHeight = h;
            var raw = new GameObject("Img", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            raw.transform.SetParent(holder.transform, false); Stretch(raw.rectTransform);
            raw.texture = tex; raw.raycastTarget = false;
            float uvH = Mathf.Min(1f, ((float)tex.width / tex.height) / (w / h));
            raw.uvRect = new Rect(0, Mathf.Clamp01(0.55f - uvH / 2f), 1, uvH);
            if (gradTex == null)
            {
                gradTex = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int i = 0; i < 64; i++) { float a = Mathf.Clamp01(1f - i / 40f); gradTex.SetPixel(0, i, new Color(Bg.r, Bg.g, Bg.b, a * a)); }
                gradTex.Apply();
            }
            var g = new GameObject("Fade", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            g.transform.SetParent(holder.transform, false); Stretch(g.rectTransform); g.texture = gradTex; g.raycastTarget = false;
            var cg = holder.AddComponent<CanvasGroup>(); var fi = holder.AddComponent<FadeIn>(); fi.group = cg; fi.time = 0.5f;
        }

        void Space(float h) { var sp = new GameObject("Space", typeof(RectTransform), typeof(LayoutElement)); sp.transform.SetParent(content, false); sp.GetComponent<LayoutElement>().minHeight = h; }

        void Title(string t) { var x = NewText("Title", content, 54, TextMain, TextAnchor.UpperLeft); x.text = $"<b>{Nb(t)}</b>"; }

        void Body(string t) { var x = NewText("Body", content, 38, TextBody, TextAnchor.UpperLeft); x.text = NbTags(t); x.lineSpacing = 1.35f; }

        void Notice(string line)
        {
            var box = NewImage("Notice", content, new Color32(0x1C, 0x0B, 0x0F, 0xFF));
            var ol = box.gameObject.AddComponent<Outline>(); ol.effectColor = Accent; ol.effectDistance = new Vector2(3, -3);
            var vl = box.gameObject.AddComponent<VerticalLayoutGroup>(); vl.padding = new RectOffset(34, 34, 26, 28); vl.childControlHeight = true; vl.childControlWidth = true;
            var t = NewText("NoticeText", box.transform, 40, new Color32(0xFF, 0xD5, 0xDA, 0xFF), TextAnchor.UpperLeft);
            string shown = $"<b>{NbTags(line)}</b>"; t.text = shown; t.lineSpacing = 1.3f; FX.AddGlow(t, Accent, 0.7f);
            var tw = t.gameObject.AddComponent<Typewriter>(); tw.text = t; tw.full = shown; tw.charsPerSecond = 22f;
        }

        void Strong(string line)
        {
            var x = NewText("Strong", content, 40, new Color32(0xFF, 0xE4, 0xE7, 0xFF), TextAnchor.UpperLeft);
            x.text = $"<b>{NbTags(line)}</b>"; FX.AddGlow(x, Accent, 0.8f);
        }

        Button ChoiceButton(Choice c, Transform parent, int size = 42, int subSize = 32)
        {
            string main = c.Enabled ? $"<b>{NbTags(c.Label)}</b>" : $"<color={OffHex}>{NbTags(c.Label)}</color>";
            var label = main + (string.IsNullOrEmpty(c.Sub) ? "" : $"\n<size={subSize}><color={DimHex}>{NbTags(c.Sub)}</color></size>");
            var b = NewButton(parent, label, size, () => { if (c.Enabled) c.Act?.Invoke(); });
            b.interactable = c.Enabled && c.Act != null;
            var img = b.GetComponent<Image>(); img.color = c.Enabled ? Btn : BtnOff;
            var cb = b.colors; cb.disabledColor = Color.white; cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f); cb.pressedColor = new Color(1.4f, 0.9f, 0.9f); b.colors = cb;
            var ol = b.gameObject.AddComponent<Outline>(); ol.effectDistance = new Vector2(2, -2);
            ol.effectColor = !c.Enabled ? BtnBorder : c.Style == "eye" ? Accent : c.Style == "card" ? Gold : c.Style == "sense" ? Purple : BtnBorder;
            var t = b.GetComponentInChildren<Text>(); t.alignment = TextAnchor.MiddleLeft;
            var le = b.gameObject.AddComponent<LayoutElement>(); le.minHeight = 120;
            var vl = b.gameObject.AddComponent<VerticalLayoutGroup>(); vl.padding = new RectOffset(32, 32, 22, 22); vl.childControlHeight = true; vl.childControlWidth = true;
            return b;
        }

        static string Nb(string t) => string.IsNullOrEmpty(t) ? t : t.Replace(' ', ' ');
        static string NbTags(string t)
        {
            if (string.IsNullOrEmpty(t)) return t;
            var sb = new System.Text.StringBuilder(t.Length); bool inTag = false;
            foreach (char ch in t) { if (ch == '<') inTag = true; if (ch == '>') inTag = false; sb.Append(ch == ' ' && !inTag ? ' ' : ch); }
            return sb.ToString();
        }

        Text NewText(string name, Transform parent, int size, Color color, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = font; t.fontSize = size; t.color = color; t.alignment = anchor;
            t.supportRichText = true; t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false;
            return t;
        }

        Image NewImage(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>(); img.color = color; return img;
        }

        Button NewButton(Transform parent, string label, int size, UnityEngine.Events.UnityAction onClick)
        {
            var img = NewImage("Button", parent, Btn);
            var b = img.gameObject.AddComponent<Button>(); b.targetGraphic = img;
            b.onClick.AddListener(() => Sfx.Play("click", 0.5f));
            b.onClick.AddListener(onClick);
            var t = NewText("Label", img.transform, size, TextMain, TextAnchor.MiddleCenter); t.text = label; Stretch(t.rectTransform);
            return b;
        }

        static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }
        static void Place(RectTransform r, float l, float t, float rr, float b) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(l, b); r.offsetMax = new Vector2(-rr, -t); }
    }

    /// <summary>屏息：白色的心跳在条上来回跑，落进绿色时按。按中 3 次逃过，按错 3 次被抓。</summary>
    public class BreathMini : MonoBehaviour
    {
        BreathInfo info; RectTransform bar, zone, marker; Text counter; System.Action<bool> done;
        int hits, misses; float t, zoneW = 0.26f, zoneC = 0.5f, endAt = -1; bool finished;

        public void Setup(BreathInfo i, RectTransform bar, RectTransform zone, RectTransform marker, Text counter, System.Action<bool> done)
        {
            info = i; this.bar = bar; this.zone = zone; this.marker = marker; this.counter = counter; this.done = done;
            PlaceZone(); Refresh();
        }

        void PlaceZone()
        {
            zone.anchorMin = new Vector2(zoneC - zoneW / 2, 0); zone.anchorMax = new Vector2(zoneC + zoneW / 2, 1);
            zone.offsetMin = zone.offsetMax = Vector2.zero;
        }

        float Pos => Mathf.PingPong(t * 0.9f * info.speed, 1f);

        void Update()
        {
            if (info == null) return;
            if (finished) { if (endAt > 0 && Time.unscaledTime >= endAt) { endAt = -1; Sfx.SetHeart(false); done(hits >= info.need); } return; }
            t += Time.unscaledDeltaTime;
            float p = Pos;
            marker.anchorMin = new Vector2(p - 0.012f, -0.3f); marker.anchorMax = new Vector2(p + 0.012f, 1.3f);
            marker.offsetMin = marker.offsetMax = Vector2.zero;
        }

        public void Press()
        {
            if (finished || info == null) return;
            float p = Pos;
            if (Mathf.Abs(p - zoneC) <= zoneW / 2) { hits++; Sfx.Play("tap", 0.7f); zoneW = Mathf.Max(0.12f, zoneW - 0.04f); zoneC = Random.Range(0.25f, 0.75f); PlaceZone(); }
            else { misses++; Sfx.Play("fail", 0.6f); }
            if (hits >= info.need || misses >= info.misses) { finished = true; endAt = Time.unscaledTime + 0.5f; }
            Refresh();
        }

        void Refresh()
        {
            string h = new string('●', hits) + new string('○', Mathf.Max(0, info.need - hits));
            string m = new string('×', misses) + new string('·', Mathf.Max(0, info.misses - misses));
            counter.text = finished ? (hits >= info.need ? "<b>他走过去了……</b>" : "<b>被发现了！</b>") : $"<color=#3FD08A>{h}</color>　　<color=#FF3B4E>{m}</color>";
        }
    }
}
