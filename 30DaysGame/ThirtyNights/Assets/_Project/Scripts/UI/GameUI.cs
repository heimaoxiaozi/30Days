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
        ScrollRect scroll; RectTransform choiceBar, choiceContent;
        RawImage titleBg;
        CanvasScaler scaler;
        float toastTime;
        Vector2Int lastScreen; Rect lastSafe;
        const float TabletAspect = 0.62f, ColumnWidth = 1200f;
        static readonly Dictionary<string, Texture2D> imgCache = new Dictionary<string, Texture2D>();
        static Texture2D gradTex;
        Page lastPage, lastRendered; bool lastDanger;
        RectTransform boardView; Board3D board3d; Canvas canvas;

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
            string url = Application.absoluteURL ?? "";
            Board3D.Clean = !url.Contains("oldlook");
            BtnStyle = url.Contains("btn=flat") ? "flat" : url.Contains("oldlook") ? "" : "slim";
            gm.Boot();
            if (url.Contains("breathtest")) gm.DebugBreath();
            var mN = System.Text.RegularExpressions.Regex.Match(url, @"[?&]night=(\d+)");
            if (mN.Success) gm.DebugNight(int.Parse(mN.Groups[1].Value));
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
            es.GetComponent<EventSystem>().pixelDragThreshold = Mathf.Max(12, Mathf.RoundToInt(Screen.dpi > 0 ? Screen.dpi / 10f : 20f));   // 手机上轻点不要被当成拖动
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
            canvas = canvasGo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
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

            // 剧情页的选项：固定在最下面一条，不跟着文字长短跑
            var cbGo = new GameObject("ChoiceBar", typeof(RectTransform), typeof(Image), typeof(ScrollRect), typeof(RectMask2D));
            cbGo.transform.SetParent(root, false);
            cbGo.GetComponent<Image>().color = new Color32(0x0A, 0x0B, 0x10, 0xF5);
            choiceBar = cbGo.GetComponent<RectTransform>();
            choiceBar.anchorMin = new Vector2(0, 0); choiceBar.anchorMax = new Vector2(1, 0); choiceBar.pivot = new Vector2(0.5f, 0); choiceBar.sizeDelta = new Vector2(0, 0);
            var cbLine = NewImage("Line", choiceBar, new Color(0.73f, 0.5f, 0.26f, 0.7f)).rectTransform;
            cbLine.anchorMin = new Vector2(0, 1); cbLine.anchorMax = new Vector2(1, 1); cbLine.pivot = new Vector2(0.5f, 1); cbLine.sizeDelta = new Vector2(0, 3);
            choiceContent = new GameObject("Choices", typeof(RectTransform)).GetComponent<RectTransform>();
            choiceContent.SetParent(choiceBar, false);
            choiceContent.anchorMin = new Vector2(0, 1); choiceContent.anchorMax = new Vector2(1, 1); choiceContent.pivot = new Vector2(0.5f, 1);
            choiceContent.offsetMin = choiceContent.offsetMax = Vector2.zero;
            var cvl = choiceContent.gameObject.AddComponent<VerticalLayoutGroup>();
            cvl.padding = new RectOffset(44, 44, 26, 34); cvl.spacing = 16; cvl.childControlHeight = true; cvl.childControlWidth = true; cvl.childForceExpandHeight = false;
            choiceContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var cbs = cbGo.GetComponent<ScrollRect>(); cbs.horizontal = false; cbs.content = choiceContent; cbs.scrollSensitivity = 40; cbs.movementType = ScrollRect.MovementType.Clamped;
            cbGo.SetActive(false);

            boardView = new GameObject("BoardView", typeof(RectTransform)).GetComponent<RectTransform>();
            boardView.SetParent(root, false); boardView.anchorMin = Vector2.zero; boardView.anchorMax = Vector2.one;
            boardView.offsetMin = Vector2.zero; boardView.offsetMax = new Vector2(0, -200); boardView.gameObject.SetActive(false);
            board3d = new GameObject("Board3DHost").AddComponent<Board3D>(); DontDestroyOnLoad(board3d.gameObject); board3d.Init();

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
            foreach (Transform c in choiceContent) { c.gameObject.SetActive(false); Destroy(c.gameObject); }
            bool bar = false;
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
                string eff = StatEffects(s);
                if (eff.Length > 0) hudStats.text += $"\n<size=24>{eff}</size>";
            }

            bool modal = p != null && p.Modal && s != null && s.phase == "board" && p.Breath == null;
            bool boardMode = !title && (p == null || modal) && s != null && s.phase == "board";
            scrollRect.gameObject.SetActive(!boardMode);
            boardView.gameObject.SetActive(boardMode);
            if (board3d.Cam != null && !boardMode) board3d.Cam.enabled = false;
            if (title) RenderTitle(p);
            else if (modal) { RenderBoard3D(); RenderModal(p); }
            else if (p != null) bar = RenderPage(p);
            else if (boardMode) RenderBoard3D();
            PopNews(s, title);

            if (!string.IsNullOrEmpty(gm.Toast))
            {
                toast.text = Nb(gm.Toast); toastBox.gameObject.SetActive(true); toastBox.transform.SetAsLastSibling(); toastTime = Time.time + 3f; gm.Toast = null;
            }
            choiceBar.gameObject.SetActive(bar);
            Canvas.ForceUpdateCanvases();
            if (bar)
            {
                float want = LayoutUtility.GetPreferredHeight(choiceContent);
                float h = Mathf.Min(want, root.rect.height * 0.42f);
                choiceBar.sizeDelta = new Vector2(0, h);
                scrollRect.offsetMin = new Vector2(0, h);
                choiceContent.anchoredPosition = Vector2.zero;
                Canvas.ForceUpdateCanvases();
            }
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

        bool RenderPage(Page p)
        {
            if (p != lastPage && p.Breath == null && p.Title != null && (p.Title.Contains("找上门") || p.Title.EndsWith("来了"))) FlashScreen();
            if (p != lastPage && p.Breath != null) FlashScreen();
            lastPage = p;
            if (p.Breath == null) board3d.StageStop();
            if (!string.IsNullOrEmpty(p.Image)) HeaderImage(p.Image);
            if (!string.IsNullOrEmpty(p.Title)) Title(p.Title);
            if (!string.IsNullOrEmpty(p.Notice)) Notice(p.Notice);
            if (!string.IsNullOrEmpty(p.Body) && p.Rows == null) Body(p.Body);
            if (p.Rows != null) { if (!string.IsNullOrEmpty(p.Body)) Body(p.Body); foreach (var r in p.Rows) PortraitRow(r.img, r.text); }
            if (p.Breath != null) { BreathGame(p.Breath); return false; }
            if (p.Choices.Count == 0) return false;
            foreach (var c in p.Choices) ChoiceButton(c, choiceContent);
            return true;
        }

        // ---------------- 棋盘 ----------------

        // ---------------- 3D 棋盘页：上面立体沙盘，下面固定的操作区（整页不滑动） ----------------

        void RenderBoard3D()
        {
            foreach (Transform c in boardView) Destroy(c.gameObject);
            boardLabels.Clear();
            var s = gm.S; var m = gm.Map;
            Canvas.ForceUpdateCanvases();
            float dockH = 660f;

            // 立体沙盘
            var rawGo = new GameObject("Board", typeof(RectTransform), typeof(RawImage), typeof(RectMask2D));   // 地名拖出沙盘外就裁掉，不会压到上面的状态栏
            rawGo.transform.SetParent(boardView, false);
            var raw = rawGo.GetComponent<RawImage>(); var rr = raw.rectTransform;
            if (gm.S != null && gm.S.ghost >= 80) raw.color = new Color(1f, 0.72f, 0.72f);   // 鬼化 80 以上：整个世界偏红
            rr.anchorMin = Vector2.zero; rr.anchorMax = Vector2.one; rr.offsetMin = new Vector2(0, dockH); rr.offsetMax = Vector2.zero;
            Canvas.ForceUpdateCanvases();
            float sf = canvas != null ? canvas.scaleFactor : 1f;
            board3d.SetSize(Mathf.RoundToInt(rr.rect.width * sf), Mathf.RoundToInt(rr.rect.height * sf));
            board3d.Refresh(gm);
            raw.texture = board3d.RT;
            var click = rawGo.AddComponent<BoardClick>(); click.ui = this;
            if (Board3D.Clean)
            {
                var vg0 = new GameObject("Vignette", typeof(RectTransform), typeof(RawImage)); vg0.transform.SetParent(rr, false);
                var vgi = vg0.GetComponent<RawImage>(); vgi.texture = Vignette(); vgi.raycastTarget = false; Stretch(vgi.rectTransform);
            }

            // 地名（贴在立体沙盘上方）
            for (int i = 0; i < m.nodes.Length; i++)
            {
                if (!m.On(i)) continue;
                var v = board3d.Viewport(i);
                bool me = i == s.node, can = gm.CanMoveTo(i);
                if (Board3D.Clean) { CleanLabel(rr, i, v, me, can); continue; }
                var lb = NewText("Label", rr, me ? 30 : 26, me ? Teal : can ? Gold : new Color(0.78f, 0.82f, 0.9f, 0.9f), TextAnchor.UpperCenter);
                string nm = m.Node(i).name;
                lb.text = me || can ? $"<b>{Nb(nm)}</b>" : Nb(nm);
                string who = gm.PersonAt(i);
                if (who != null) lb.text += $"\n<size=24><color=#FFB3C7>{Nb(gm.SceneAt(i) != null ? who + " 在等你" : gm.HavenName(i))}</color></size>";
                else if (i == gm.JobNode) lb.text += $"\n<size=24><color=#FF9A3C>{Nb(s.jobMap != s.map ? "坐夜车" : "今晚的事")}</color></size>";
                var sh = lb.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.9f); sh.effectDistance = new Vector2(2, -2);
                var ol = lb.gameObject.AddComponent<Outline>(); ol.effectColor = new Color(0, 0, 0, 0.75f); ol.effectDistance = new Vector2(1.5f, -1.5f);
                var lr = lb.rectTransform; lr.anchorMin = lr.anchorMax = v; lr.pivot = new Vector2(0.5f, 1f);
                lr.sizeDelta = new Vector2(300, 80); lr.anchoredPosition = new Vector2(0, -30);
            }

            // 横幅：危险、选目标、瞬移、气息
            string banner = null; Color bc = Accent;
            bool danger = gm.Danger;
            if (gm.TutorialHint != null) { banner = gm.TutorialHint; bc = Gold; }
            else if (danger) banner = "下一步会被抓！快走，或者用权柄";
            else if (gm.Aiming != null && gm.Visible(gm.Aiming)) banner = "钉枪在瞄准你！这一步走到他 3 格以外";
            else if (!string.IsNullOrEmpty(s.pendingCard)) { banner = $"点一个发光的地点使用「{GameData.Card(s.pendingCard).name}」· 再按一次取消"; bc = Gold; }
            else if (s.teleport) { banner = "点任何一个没有猎人的地点（安全屋除外），直接出现在那里"; bc = Purple; }
            else { var hint = gm.Hint(); if (hint != null) { banner = hint; bc = new Color(0.85f, 0.7f, 0.35f); } }
            // 今晚的委托：一直贴在上面
            var job = gm.JobBanner;
            float bannerY = -54;
            if (job != null)
            {
                var jImg = NewImage("Job", boardView, new Color(0.16f, 0.1f, 0.03f, 0.88f)); jImg.sprite = FX.Round; jImg.type = Image.Type.Sliced; jImg.pixelsPerUnitMultiplier = 1.4f;
                var jr = jImg.rectTransform; jr.anchorMin = new Vector2(0, 1); jr.anchorMax = new Vector2(1, 1); jr.pivot = new Vector2(0.5f, 1);
                int lines = job.Split('\n').Length; float jh = lines >= 3 ? 132 : lines == 2 ? 96 : 72;
                jr.sizeDelta = new Vector2(-48, jh); jr.anchoredPosition = new Vector2(0, -52);
                var jol = jImg.gameObject.AddComponent<Outline>(); jol.effectColor = new Color(1f, 0.6f, 0.24f, s.jobDone ? 0.3f : 0.8f); jol.effectDistance = new Vector2(2, -2);
                var jt = NewText("JobText", jr, 27, Color.white, TextAnchor.MiddleCenter); jt.text = Nb(job); Stretch(jt.rectTransform);
                jt.rectTransform.offsetMin = new Vector2(16, 0); jt.rectTransform.offsetMax = new Vector2(-16, 0);
                jt.resizeTextForBestFit = true; jt.resizeTextMinSize = 18; jt.resizeTextMaxSize = 27;
                bannerY = -62 - jh;
            }
            // 地名不能盖到上面的图例和任务条
            labelTop = 1f - (-bannerY + 6f) / Mathf.Max(1f, rr.rect.height);
            foreach (var (lrt, ln) in boardLabels) if (lrt != null) lrt.gameObject.SetActive(lrt.anchorMin.y < labelTop);
            if (banner != null)
            {
                var bImg = NewImage("Banner", boardView, new Color(bc.r * 0.25f, bc.g * 0.12f, bc.b * 0.12f, 0.92f));
                var br = bImg.rectTransform; br.anchorMin = new Vector2(0, 1); br.anchorMax = new Vector2(1, 1); br.pivot = new Vector2(0.5f, 1);
                br.sizeDelta = new Vector2(-48, 84); br.anchoredPosition = new Vector2(0, bannerY);
                var bol = bImg.gameObject.AddComponent<Outline>(); bol.effectColor = bc; bol.effectDistance = new Vector2(2, -2);
                var bt = NewText("BannerText", br, 32, Color.white, TextAnchor.MiddleCenter); bt.text = $"<b>{Nb(banner)}</b>"; Stretch(bt.rectTransform);
                if (danger) { var pu = bImg.gameObject.AddComponent<Pulse>(); pu.target = bol; pu.color = Accent; pu.speed = 6f; }
            }
            if (danger && !lastDanger) { FlashScreen(); Sfx.Play("heartbeat", 0.7f); }
            lastDanger = danger;

            // 图例
            var leg = NewText("Legend", boardView, 24, TextDim, TextAnchor.MiddleCenter);
            if (Board3D.Clean) { leg.fontSize = 28; leg.text = $"<color=#4FE0C8>●</color> 你　<color=#4FE0C8>○</color> 能走　<color=#B36BFF>●</color> 安全屋　<color=#FF9A3C>●</color> 今晚　<color={GoldHex}>？</color> 事件　<color={AccentHex}>＞</color> 猎人去向　<color={AccentHex}>◆</color> 陷阱"; leg.resizeTextForBestFit = true; leg.resizeTextMinSize = 20; leg.resizeTextMaxSize = 28; }
            else leg.text = $"<color=#4FE0C8>●</color> 你　<color={GoldHex}>◎</color> 可以走　<color=#B36BFF>●</color> 安全屋　<color=#FF9A3C>●</color> 今晚的事　<color={GoldHex}>？</color> 事件　<color={AccentHex}>●</color> 猎人　<color={AccentHex}>◆</color> 降头陷阱";
            var lgr = leg.rectTransform; lgr.anchorMin = new Vector2(0, 1); lgr.anchorMax = new Vector2(1, 1); lgr.pivot = new Vector2(0.5f, 1);
            lgr.sizeDelta = new Vector2(0, 40); lgr.anchoredPosition = new Vector2(0, -8);

            // 操作区
            var dock = NewImage("Dock", boardView, Panel).rectTransform;
            dock.anchorMin = Vector2.zero; dock.anchorMax = new Vector2(1, 0); dock.pivot = new Vector2(0.5f, 0); dock.sizeDelta = new Vector2(0, dockH);
            var topLine = NewImage("Line", dock, Line).rectTransform; topLine.anchorMin = new Vector2(0, 1); topLine.anchorMax = Vector2.one; topLine.pivot = new Vector2(0.5f, 1); topLine.sizeDelta = new Vector2(0, 3);
            var vl = dock.gameObject.AddComponent<VerticalLayoutGroup>(); vl.padding = new RectOffset(32, 32, 22, 26); vl.spacing = 16;
            vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;

            // 记录：最新两行
            var logBox = NewImage("Log", dock, new Color32(0x0B, 0x0D, 0x11, 0xFF)); logBox.sprite = FX.Round; logBox.type = Image.Type.Sliced; logBox.pixelsPerUnitMultiplier = 1.4f;
            logBox.gameObject.AddComponent<LayoutElement>().minHeight = 118;
            var lvl = logBox.gameObject.AddComponent<VerticalLayoutGroup>(); lvl.padding = new RectOffset(24, 24, 14, 14); lvl.childControlHeight = true; lvl.childControlWidth = true;
            var lt = NewText("LogText", logBox.transform, 33, TextBody, TextAnchor.UpperLeft); lt.lineSpacing = 1.2f;
            var logLines = Board3D.Clean ? s.log.Where(x => !x.Contains("今晚：")).ToList() : s.log;
            var log = string.Join("\n", logLines.Skip(Mathf.Max(0, logLines.Count - 2)));
            lt.text = NbTags(log);

            // 技能栏：一排墓碑（鬼眼、带着的权柄和道具、抢来的装备、捏碎碎片、献祭）。按一下看说明卡，再按一下使用
            var skills = new List<Skill>();
            // 鬼眼拿掉了：看藏起来的猎人改用「阴视」
            foreach (var id in s.loadout.Concat(s.gear))
            {
                var c = GameData.Card(id); if (c == null || c.passive) continue;
                if (s.night < 3 && !s.gear.Contains(id)) continue;
                string cid = id, kind = gm.KindOf(id);
                bool pend = s.pendingCard == id, ready = pend || gm.CardReady(id);
                string chip, detail, reason = null;
                if (c.pool)
                {
                    int left = gm.UsesLeft(id), gh = gm.CardGhost(id); string why = gm.CardBlock(id);
                    chip = kind == "装备" ? "一次" : left <= 0 ? "已用完" : gh > 0 ? $"鬼化+{gh}" : $"剩{left}次";
                    detail = (kind == "装备" ? "抢来的装备 · 用一次就没了" : $"{(c.rarity == "" ? "" : c.rarity + " · ")}鬼化 +{gh} · 今晚还能用 {Mathf.Max(0, left)} 次") + (string.IsNullOrEmpty(c.weak) ? "" : $"\n弱点：{c.weak}");
                    reason = left <= 0 ? "今晚已经用完了" : why;
                }
                else
                {
                    bool used = s.usedCards.Contains(id);
                    chip = used ? "已用" : gm.IsItem(id) ? $"剩{s.Charges(id)}" : c.ghost > 0 ? $"鬼化+{c.ghost}" : "每晚1";
                    detail = gm.IsItem(id) ? $"道具 · 还剩 {s.Charges(id)} 次，用完就没了 · 每晚最多一次" : (c.ghost > 0 ? $"鬼化 +{c.ghost} · " : "") + "每晚一次";
                    if (used) reason = "今晚已经用过了";
                }
                if (pend) chip = "选目标中";
                skills.Add(new Skill { key = id, glyph = c.name.Substring(0, 1), name = c.name + (s.Lv(id) > 0 ? $"+{s.Lv(id)}" : ""), kind = kind, col = kind == "装备" ? "red" : "gold", chip = chip, ready = ready, reason = ready ? null : reason ?? "现在不能用",
                    desc = c.desc + (c.target ? "（按「使用」以后，再点地图上一个发光的地点）" : ""), detail = detail, act = () => gm.UseCard(cid), pending = pend });
            }
            if (s.night >= 3)
                skills.Add(new Skill { key = "freeze", glyph = "捏", name = "捏碎碎片", col = "pur", chip = "碎片-1", ready = gm.CanFreeze, reason = s.frags <= 0 ? "没有契约碎片" : "现在不能用",
                    desc = "捏碎一片契约碎片：所有猎人停一步（拿铜钱剑的不怕）。", detail = $"碎片 -1（你有 {s.frags} 片）", act = gm.FragFreeze });
            bool anySense = gm.SenseReady("hearing") || gm.SenseReady("sight") || gm.SenseReady("touch");
            if (s.night >= 3)
                skills.Add(new Skill { key = "sacrifice", glyph = "祭", name = "献祭", col = "pur", chip = anySense ? "鬼化+15" : "冷却中", ready = anySense, reason = "三种感官都在冷却",
                    desc = "献出听觉、视觉或触觉，换今晚一次很强的鬼力。", detail = "鬼化 +15 · 之后 3 夜那种感官都不会回来", act = gm.SacrificeMenu });
            foreach (var who in new[] { "苏棠", "陈砚" })
            {
                if (s.Intimacy(who) < 4 || !s.Has(who == "苏棠" ? "scene:su1" : "scene:cy1") || (who == "苏棠" && s.Has("苏棠出卖"))) continue;
                string w2 = who; bool ok = gm.CanCall(who);
                skills.Add(new Skill { key = "call_" + who, glyph = who.Substring(0, 1), name = "打给" + who, kind = "求援", col = "gold", chip = "信任-1", ready = ok, reason = s.Has($"call{s.night}") ? "今晚已经打过电话了" : "现在打不通",
                    desc = who == "苏棠" ? "苏棠帮你盯着店里的监视器：今晚剩下的时间看得到所有猎人，无人机和热成像也找不到你。" : "陈砚发一条假指令：特别事务署和破煞组的人全部被调去远处 3 步，也跟丢你。",
                    detail = $"信任 -1（现在 {s.Intimacy(who)}/10）· 每晚只能打一通电话", act = () => gm.Call(w2) });
            }
            if (gm.CanRetry)
                skills.Add(new Skill { key = "retry", glyph = "重", name = "重来", kind = $"剩{GameManager.RetryMax - s.retries}", col = "grey", chip = "鬼化+5", ready = true,
                    desc = "回到今晚出门前，重新开始这一夜。", detail = $"鬼化 +5 · 这一局还能用 {GameManager.RetryMax - s.retries} 次 · 猎人、安全屋和今晚的事会重新安排", act = gm.RetryNightMenu });
            if (selSkill != null && !skills.Any(k => k.key == selSkill)) selSkill = null;
            if (skills.Count > 0) StoneBar(dock, skills);
            var sel = skills.FirstOrDefault(k => k.key == selSkill);
            if (sel != null) SkillCard(boardView, sel, dockH);

            // 下面一排：搜一搜、远行、在门口等 / 躲到天亮
            var row2 = new List<Choice>();
            if (gm.CanSearch) row2.Add(new Choice("搜一搜", gm.Search, "会发出声音") { Style = "plain", Cost = "1 步" });
            if (gm.CanPray) row2.Add(new Choice("上香", gm.Pray, "鬼化 -8") { Style = "plain", Cost = "1 步" });
            if (gm.CanBang) row2.Add(new Choice(GameData.HasTag(m, s.node, "water") ? "推倒油桶" : "掀翻摊子", gm.Bang, "引开附近猎人") { Style = "plain", Cost = "暴露+5" });
            if (gm.CanTravel) row2.Add(new Choice("远行", gm.TravelMenu, "去别的州") { Cost = "结束今晚" });
            if (gm.CanWait) row2.Add(new Choice("在门口等", gm.Wait, "等一步，会被看到") { Style = "plain", Cost = "1 步" });
            else row2.Add(new Choice("躲到天亮", gm.HideHere, "原地过夜") { Style = "plain", Cost = "露宿" });
            DockRow(dock, row2, 124);

            var passives = s.loadout.Where(x => GameData.Card(x).passive).Select(x => GameData.Card(x).name).ToList();
            if (s.hasKey) passives.Add("<color=#FFD140>安全屋钥匙</color>");
            if (s.maskCharges > 0 && s.HasCard("mask")) passives.Add($"口罩还能挡 {s.maskCharges} 次");
            if (passives.Count > 0)
            {
                var ps = NewText("Passive", dock, 29, TextDim, TextAnchor.MiddleLeft);
                ps.text = Nb("随身道具：" + string.Join("、", passives));
            }
            var hereTags = m.nodes[s.node].tags;
            if (!string.IsNullOrEmpty(hereTags))
            {
                var tg = NewText("HereTags", dock, 29, new Color(0.79f, 0.63f, 1f), TextAnchor.MiddleLeft);
                tg.text = Nb("这里是：" + string.Join("、", hereTags.Split(',').Where(x => GameData.TagName.ContainsKey(x)).Select(x => GameData.TagName[x])));
            }
            if (gm.SenseLoss() is string loss)
            {
                var sl = NewText("SenseLoss", dock, 29, new Color(0.73f, 0.65f, 1f), TextAnchor.MiddleLeft);
                sl.text = Nb(loss);
            }
        }

        class Skill { public string key, glyph, name, kind = "", col, chip, desc, detail, reason; public bool ready, pending; public System.Action act; }
        string selSkill;
        static readonly Dictionary<string, Texture2D> stoneTex = new Dictionary<string, Texture2D>();
        static Texture2D Stone(string col) { if (!stoneTex.TryGetValue(col, out var t)) { t = Resources.Load<Texture2D>("UI/stone_" + col); stoneTex[col] = t; } return t; }

        void TapSkill(Skill k)
        {
            if (selSkill == k.key)
            {
                if (k.ready) { selSkill = null; Sfx.Play("tap", 0.6f); k.act(); return; }
            }
            else { selSkill = k.key; Sfx.Play("tap", 0.4f); }
            Render();
        }

        /// <summary>一排墓碑按钮（墓园包的 3D 墓碑）：字刻在碑面上，上面是种类和代价，下面是名字。</summary>
        void StoneBar(Transform parent, List<Skill> list)
        {
            var rowGo = new GameObject("Stones", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            rowGo.transform.SetParent(parent, false);
            rowGo.GetComponent<LayoutElement>().minHeight = 214;
            var hl = rowGo.GetComponent<HorizontalLayoutGroup>(); hl.spacing = 0; hl.childControlWidth = true; hl.childControlHeight = true; hl.childForceExpandWidth = false; hl.childForceExpandHeight = true; hl.childAlignment = TextAnchor.MiddleCenter;   // 墓碑少的时候靠中间排，代价标签贴着墓碑
            float w = Mathf.Min(170f, 1016f / Mathf.Max(1, list.Count));
            foreach (var k in list)
            {
                var kk = k; bool sel = selSkill == k.key || k.pending;
                var cell = new GameObject("Stone_" + k.key, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
                cell.transform.SetParent(rowGo.transform, false);
                cell.GetComponent<Image>().color = new Color(0, 0, 0, 0.001f);
                cell.GetComponent<LayoutElement>().preferredWidth = w;
                cell.GetComponent<Button>().onClick.AddListener(() => TapSkill(kk));
                var cr = (RectTransform)cell.transform;
                float sz = Mathf.Min(150f, w + 6f);
                if (sel)
                {
                    var glow = NewImage("Glow", cr, new Color(1f, 0.78f, 0.35f, 0.55f)); glow.sprite = FX.Circle; glow.raycastTarget = false;
                    var gr = glow.rectTransform; gr.anchorMin = gr.anchorMax = new Vector2(0.5f, 1); gr.pivot = new Vector2(0.5f, 1); gr.sizeDelta = new Vector2(sz * 0.95f, sz * 0.95f); gr.anchoredPosition = new Vector2(0, -26);
                    var br = glow.gameObject.AddComponent<Breathe>(); br.img = glow; br.min = 0.25f; br.max = 0.6f; br.speed = 4f;
                }
                var st = new GameObject("Tomb", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>(); st.transform.SetParent(cr, false);
                st.texture = Stone(k.ready || k.pending ? k.col : "grey"); st.raycastTarget = false;
                if (!k.ready && !k.pending) st.color = new Color(0.55f, 0.55f, 0.6f, 0.85f);
                var sr = st.rectTransform; sr.anchorMin = sr.anchorMax = new Vector2(0.5f, 1); sr.pivot = new Vector2(0.5f, 1); sr.sizeDelta = new Vector2(sz, sz); sr.anchoredPosition = new Vector2(0, sel ? -2 : -14);
                Color gc = !k.ready && !k.pending ? new Color(0.7f, 0.7f, 0.75f) : k.col == "red" ? new Color(1f, 0.85f, 0.86f) : k.col == "pur" ? new Color(0.95f, 0.9f, 1f) : new Color(1f, 0.95f, 0.8f);
                var gl = NewText("Glyph", sr, Mathf.RoundToInt(sz * 0.32f), gc, TextAnchor.MiddleCenter); gl.text = "<b>" + k.glyph + "</b>"; gl.raycastTarget = false;
                var glr = gl.rectTransform; glr.anchorMin = new Vector2(0, 0); glr.anchorMax = new Vector2(1, 1); glr.offsetMin = new Vector2(0, sz * 0.18f); glr.offsetMax = new Vector2(0, -sz * 0.2f);
                var gsh = gl.gameObject.AddComponent<Shadow>(); gsh.effectColor = new Color(0, 0, 0, 0.7f); gsh.effectDistance = new Vector2(0, -3);
                // 代价（左上）、种类（右上）
                if (!string.IsNullOrEmpty(k.chip)) Chip(cr, k.chip, k.col == "pur" ? Purple : k.col == "red" ? Accent : Gold, new Vector2(0, 1), new Vector2(4, -2));
                if (!string.IsNullOrEmpty(k.kind)) Chip(cr, k.kind, k.kind == "权柄" ? Purple : Gold, new Vector2(1, 1), new Vector2(-4, -2));
                var nm = NewText("Name", cr, 25, sel ? Gold : !k.ready && !k.pending ? TextDim : TextBody, TextAnchor.LowerCenter); nm.text = "<b>" + Nb(k.name) + "</b>"; nm.raycastTarget = false;
                nm.horizontalOverflow = HorizontalWrapMode.Overflow;
                var nr = nm.rectTransform; nr.anchorMin = new Vector2(0, 0); nr.anchorMax = new Vector2(1, 0); nr.pivot = new Vector2(0.5f, 0); nr.sizeDelta = new Vector2(0, 34); nr.anchoredPosition = new Vector2(0, 2);
            }
        }

        void Chip(RectTransform parent, string text, Color col, Vector2 anchor, Vector2 pos)
        {
            var chip = NewImage("Chip", parent, new Color(col.r * 0.22f, col.g * 0.16f, col.b * 0.2f, 0.95f)); chip.sprite = FX.Round; chip.type = Image.Type.Sliced; chip.pixelsPerUnitMultiplier = 3f; chip.raycastTarget = false;
            var ol = chip.gameObject.AddComponent<Outline>(); ol.effectColor = new Color(col.r, col.g, col.b, 0.8f); ol.effectDistance = new Vector2(1.5f, -1.5f);
            var t = NewText("T", chip.transform, 20, Color.Lerp(col, Color.white, 0.45f), TextAnchor.MiddleCenter); t.text = "<b>" + Nb(text) + "</b>"; Stretch(t.rectTransform); t.raycastTarget = false;
            var r = chip.rectTransform; r.anchorMin = r.anchorMax = anchor; r.pivot = anchor; r.sizeDelta = new Vector2(t.preferredWidth + 16, 30); r.anchoredPosition = pos;
        }

        /// <summary>说明卡：名字、种类、效果、代价、弱点；「收起」和「使用」。</summary>
        void SkillCard(RectTransform parent, Skill k, float dockH)
        {
            var card = NewImage("SkillCard", parent, new Color32(0x1E, 0x17, 0x22, 0xF5)); card.sprite = FX.Round; card.type = Image.Type.Sliced; card.pixelsPerUnitMultiplier = 1.2f;
            var ol = card.gameObject.AddComponent<Outline>(); ol.effectColor = Gold; ol.effectDistance = new Vector2(2.5f, -2.5f);
            var r = card.rectTransform; r.anchorMin = new Vector2(0, 0); r.anchorMax = new Vector2(1, 0); r.pivot = new Vector2(0.5f, 0); r.anchoredPosition = new Vector2(0, dockH + 14); r.sizeDelta = new Vector2(-52, 0);
            var vl = card.gameObject.AddComponent<VerticalLayoutGroup>(); vl.padding = new RectOffset(30, 30, 22, 22); vl.spacing = 8; vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            card.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var t = NewText("Title", card.transform, 42, Gold, TextAnchor.MiddleLeft); t.text = $"<b>{Nb(k.name)}</b>" + (string.IsNullOrEmpty(k.kind) ? "" : $"  <size=26><color=#C9A0FF>{k.kind}</color></size>");
            var d = NewText("Desc", card.transform, 31, TextBody, TextAnchor.UpperLeft); d.text = Nb(k.desc); d.lineSpacing = 1.15f;
            var dt = NewText("Detail", card.transform, 27, new Color(1f, 0.62f, 0.66f), TextAnchor.UpperLeft); dt.text = Nb(k.detail ?? "");
            if (!k.ready && !string.IsNullOrEmpty(k.reason)) { var rs = NewText("Reason", card.transform, 27, TextDim, TextAnchor.UpperLeft); rs.text = Nb("现在不能用：" + k.reason); }
            var row = new GameObject("Btns", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement)); row.transform.SetParent(card.transform, false);
            row.GetComponent<LayoutElement>().minHeight = 84;
            var hl = row.GetComponent<HorizontalLayoutGroup>(); hl.spacing = 18; hl.childControlWidth = true; hl.childControlHeight = true; hl.childForceExpandWidth = true; hl.childForceExpandHeight = true;
            CardBtn(row.transform, "收起", false, true, () => { selSkill = null; Render(); });
            CardBtn(row.transform, k.pending ? "取消选地点" : "使用", true, k.ready, () => { selSkill = null; k.act(); });
        }

        void CardBtn(Transform parent, string label, bool main, bool on, System.Action act)
        {
            var img = NewImage("Btn_" + label, parent, main && on ? new Color32(0x8A, 0x45, 0x20, 0xFF) : new Color32(0x1C, 0x18, 0x20, 0xFF)); img.sprite = FX.Round; img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 2f;
            var ol = img.gameObject.AddComponent<Outline>(); ol.effectColor = main && on ? new Color(1f, 0.69f, 0.44f) : new Color(0.35f, 0.31f, 0.38f); ol.effectDistance = new Vector2(2, -2);
            var b = img.gameObject.AddComponent<Button>(); b.interactable = on; b.onClick.AddListener(() => act());
            var t = NewText("T", img.transform, 32, on ? new Color(1f, 0.9f, 0.78f) : TextDim, TextAnchor.MiddleCenter); t.text = "<b>" + label + "</b>"; Stretch(t.rectTransform);
        }

        /// <summary>操作区的按钮：圆角卡片、左边一个图标章、名字、下面一颗代价小标签。</summary>
        /// <summary>鬼化、暴露现在有什么影响；快到下一档时提醒。</summary>
        static string StatEffects(GameState s)
        {
            var parts = new List<string>();
            int g = s.ghost;
            if (g >= 80) parts.Add("<color=#FF4D5A>鬼化≥80：月圆只剩厉鬼结局，到 100 当场化鬼</color>");
            else if (g >= 60) parts.Add($"<color=#FF8A8A>鬼化≥60：有些选项锁住{(g >= 72 ? " · 到 80 月圆只剩厉鬼" : "")}</color>");
            else if (g >= 50) parts.Add($"<color=#FF8A8A>鬼化≥50：雷达车（20 夜起）甩不掉你{(g >= 54 ? " · 到 60 有些选项会锁" : "")}</color>");
            else if (g >= 42) parts.Add("<color=#FFB86B>鬼化到 50：雷达车（20 夜起）会甩不掉你</color>");
            int e = s.exposure;
            if (e >= 100) parts.Add("<color=#FF4D5A>暴露满了：全城封锁</color>");
            else
            {
                int n = e / 30, next = (n + 1) * 30;
                string t = n > 0 ? $"暴露：每晚多 {n} 个猎人" : "";
                if (next - e <= 8) t += (t.Length > 0 ? " · " : "") + (next >= 100 ? $"再 {next - e} 就全城封锁" : $"再 {next - e} 多一个猎人");
                if (t.Length > 0) parts.Add($"<color={(n >= 2 || next - e <= 8 ? "#FF8A8A" : "#FFB86B")}>{t}</color>");
            }
            return string.Join("　", parts);
        }

        void DockRow(Transform parent, List<Choice> items, float h)
        {
            var rowGo = new GameObject("Row", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            rowGo.transform.SetParent(parent, false);
            rowGo.GetComponent<LayoutElement>().minHeight = h;
            var hl = rowGo.GetComponent<HorizontalLayoutGroup>(); hl.spacing = 16; hl.childControlWidth = true; hl.childControlHeight = true; hl.childForceExpandWidth = true; hl.childForceExpandHeight = true;
            // 每个按钮大约多宽（画面 1080 宽，左右各留一点，按钮之间 16）：说明文字放得下就一行
            float bw = (root.rect.width > 10 ? root.rect.width : 1080f) - 48f;
            float each = (bw - 16f * (items.Count - 1)) / Mathf.Max(1, items.Count);
            foreach (var c in items) DockButton(rowGo.transform, c, each);
        }

        static string OneLine(string label) => label.StartsWith("鬼眼") ? "看见猎人和陷阱" : label.Contains("纸人") ? "骗走追你的人" : label.Contains("阴视") ? "免费看陷阱"
            : label.Contains("镇煞") ? "定住身边猎人" : label.Contains("封路") ? "封住一个路口" : label.Contains("引魂") ? "把猎人引开" : label.Contains("献祭") ? "换鬼的力量"
            : label.Contains("远行") ? "去别的州" : label.Contains("躲") ? "原地过夜" : label.Contains("门口") ? "等一步，会被看到" : null;

        static string CardShort(string id) => id switch
        {
            "decoy" => "放纸人，骗走追你的人",
            "glimpse" => "看见藏起来的猎人，整晚看得见陷阱",
            "seal" => "定住身边的猎人两回合",
            "block" => "封住一个路口",
            "bell" => "摇铃，把猎人引开",
            _ => GameData.Card(id)?.desc ?? "",
        };

        static string IconFor(Choice c) => c.Label.StartsWith("鬼眼") ? "眼" : c.Label.Contains("纸人") ? "纸" : c.Label.Contains("阴视") ? "阴" : c.Label.Contains("镇煞") ? "镇"
            : c.Label.Contains("封路") ? "封" : c.Label.Contains("引魂") ? "铃" : c.Label.Contains("献祭") ? "祭" : c.Label.Contains("远行") ? "车" : c.Label.Contains("躲") ? "躲" : c.Label.Contains("门口") ? "等" : c.Label.Substring(0, 1);

        /// <summary>样图开关：""=现在的回纹框；"slim"=回纹框变细变暗、说明一行；"flat"=没有框、简洁黑漆加一条色边。</summary>
        static string BtnStyle = "";
        static Texture2D vignetteTex;
        static Texture2D Vignette()
        {
            if (vignetteTex != null) return vignetteTex;
            const int n = 128; vignetteTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2 - 1, dy = (y + 0.5f) / n * 2 - 1;
                    float d = Mathf.Sqrt(dx * dx * 1.1f + dy * dy * 0.9f);
                    float a = Mathf.Clamp01((d - 0.55f) / 0.6f); a = a * a * 0.85f;
                    vignetteTex.SetPixel(x, y, new Color(0.01f, 0.005f, 0.02f, a));
                }
            vignetteTex.Apply(); return vignetteTex;
        }

        static Sprite fretSprite;
        static Sprite Fret()
        {
            if (fretSprite != null) return fretSprite;
            var t = Resources.Load<Texture2D>("UI/border-fret");
            if (t == null) return null;
            t.filterMode = FilterMode.Point;
            fretSprite = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(16, 16, 16, 16));
            return fretSprite;
        }

        /// <summary>立体按钮：黑漆底、铜色回纹框（Kenney Fantasy UI Borders）、底下一层厚度；图标和字放中间。</summary>
        void DockButton(Transform parent, Choice c, float btnW = 480f)
        {
            Color acc = c.Style == "eye" ? Accent : c.Style == "card" ? Gold : c.Style == "sense" ? Purple : new Color(0.55f, 0.6f, 0.7f);
            bool on = c.Enabled;
            Color copper = on ? new Color32(0xBA, 0x80, 0x42, 0xFF) : new Color32(0x50, 0x40, 0x32, 0xFF);

            var root = NewImage("Btn", parent, new Color(0, 0, 0, 0.001f));
            var le = root.gameObject.AddComponent<LayoutElement>(); le.preferredWidth = 0; le.flexibleWidth = 1;
            var b = root.gameObject.AddComponent<Button>(); b.targetGraphic = root; b.interactable = on && c.Act != null; b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => { if (c.Enabled) { Sfx.Play("hit_dull", 0.35f); c.Act?.Invoke(); } });

            // 光晕（能用时会呼吸）
            if (on)
            {
                var glowImg = NewImage("Glow", root.transform, new Color(acc.r, acc.g, acc.b, 0.25f)); glowImg.sprite = FX.Round; glowImg.type = Image.Type.Sliced; glowImg.raycastTarget = false;
                var gr = glowImg.rectTransform; Stretch(gr); gr.offsetMin = new Vector2(-8, -16); gr.offsetMax = new Vector2(8, 4);
                var br0 = glowImg.gameObject.AddComponent<Breathe>(); br0.img = glowImg; br0.phase = parent.childCount * 0.9f;
            }
            // 厚度（往下一层）
            var depth = NewImage("Depth", root.transform, on ? new Color32(0x3A, 0x24, 0x12, 0xFF) : new Color32(0x1E, 0x1A, 0x18, 0xFF));
            depth.sprite = FX.Round; depth.type = Image.Type.Sliced; depth.pixelsPerUnitMultiplier = 1.6f; depth.raycastTarget = false;
            var dr = depth.rectTransform; Stretch(dr); dr.offsetMin = new Vector2(0, -10); dr.offsetMax = new Vector2(0, -10);

            // 正面（按下去会往下沉）
            var face = new GameObject("Face", typeof(RectTransform)).GetComponent<RectTransform>(); face.SetParent(root.transform, false); Stretch(face);
            var body = NewImage("Lacquer", face, on ? new Color32(0x16, 0x11, 0x13, 0xFF) : new Color32(0x0F, 0x0E, 0x10, 0xFF));
            body.sprite = FX.Round; body.type = Image.Type.Sliced; body.pixelsPerUnitMultiplier = 1.6f; body.raycastTarget = false; Stretch(body.rectTransform);
            var sheen = NewImage("Sheen", face, new Color(1f, 0.88f, 0.75f, on ? 0.09f : 0.03f));
            sheen.sprite = FX.RoundSheen; sheen.type = Image.Type.Sliced; sheen.pixelsPerUnitMultiplier = 1.6f; sheen.raycastTarget = false; Stretch(sheen.rectTransform);
            var fret = BtnStyle == "flat" ? null : Fret();
            if (fret != null)
            {
                var fr = NewImage("Fret", face, BtnStyle == "slim" ? new Color(copper.r, copper.g, copper.b, 0.55f) : copper); fr.sprite = fret; fr.type = Image.Type.Sliced; fr.pixelsPerUnitMultiplier = BtnStyle == "slim" ? 1.0f : 0.55f; fr.raycastTarget = false;
                var frr = fr.rectTransform; Stretch(frr); frr.offsetMin = new Vector2(5, 5); frr.offsetMax = new Vector2(-5, -5);
            }
            if (BtnStyle == "flat")
            {
                var edge = NewImage("Edge", face, on ? new Color(acc.r, acc.g, acc.b, 0.9f) : new Color(0.3f, 0.28f, 0.28f)); edge.raycastTarget = false;
                var er = edge.rectTransform; er.anchorMin = new Vector2(0, 0); er.anchorMax = new Vector2(0, 1); er.pivot = new Vector2(0, 0.5f); er.sizeDelta = new Vector2(7, -20); er.anchoredPosition = new Vector2(8, 0);
                var ol0 = body.gameObject.AddComponent<Outline>(); ol0.effectColor = new Color(1, 1, 1, on ? 0.08f : 0.04f); ol0.effectDistance = new Vector2(1.5f, -1.5f);
            }
            if (on && BtnStyle == "")
            {
                var bar = NewImage("Light", face, new Color(acc.r, acc.g, acc.b, 0.85f)); bar.raycastTarget = false;
                var bar2 = bar.rectTransform; bar2.anchorMin = new Vector2(0.18f, 0); bar2.anchorMax = new Vector2(0.82f, 0); bar2.pivot = new Vector2(0.5f, 0); bar2.sizeDelta = new Vector2(0, 4); bar2.anchoredPosition = new Vector2(0, 16);
            }
            if (S_pending(c)) { var pu = NewImage("Selected", face, new Color(acc.r, acc.g, acc.b, 0.25f)); pu.sprite = FX.Round; pu.type = Image.Type.Sliced; pu.raycastTarget = false; Stretch(pu.rectTransform); var bb = pu.gameObject.AddComponent<Breathe>(); bb.img = pu; bb.min = 0.1f; bb.max = 0.35f; bb.speed = 6f; }

            // 中间一组：图标章 + 名字 / 代价
            var group = new GameObject("Content", typeof(RectTransform), typeof(HorizontalLayoutGroup)).GetComponent<RectTransform>();
            group.SetParent(face, false); Stretch(group); bool nb = btnW < 420f && !string.IsNullOrEmpty(c.Cost); group.offsetMin = new Vector2(14, nb ? 12 : 20); group.offsetMax = new Vector2(-14, nb ? -40 : -30);
            var hg = group.GetComponent<HorizontalLayoutGroup>(); hg.childAlignment = TextAnchor.MiddleCenter; hg.spacing = 14; hg.childControlWidth = true; hg.childControlHeight = true; hg.childForceExpandWidth = false; hg.childForceExpandHeight = false;

            var badge = NewImage("Seal", group, on ? new Color32(0x28, 0x18, 0x0E, 0xFF) : new Color32(0x18, 0x16, 0x16, 0xFF)); badge.sprite = FX.Circle; badge.raycastTarget = false;
            var ble = badge.gameObject.AddComponent<LayoutElement>(); ble.preferredWidth = ble.minWidth = 58; ble.preferredHeight = ble.minHeight = 58;
            var ring = NewImage("Ring", badge.transform, BtnStyle == "flat" ? new Color(acc.r, acc.g, acc.b, on ? 0.7f : 0.2f) : copper); ring.sprite = FX.Circle; ring.raycastTarget = false; Stretch(ring.rectTransform); ring.rectTransform.offsetMin = new Vector2(-3, -3); ring.rectTransform.offsetMax = new Vector2(3, 3); ring.transform.SetAsFirstSibling();
            var inner = NewImage("Inner", badge.transform, on ? new Color32(0x28, 0x18, 0x0E, 0xFF) : new Color32(0x18, 0x16, 0x16, 0xFF)); inner.sprite = FX.Circle; inner.raycastTarget = false; Stretch(inner.rectTransform);
            var ic = NewText("Glyph", badge.transform, 30, on ? acc : new Color(0.4f, 0.38f, 0.38f), TextAnchor.MiddleCenter); ic.text = "<b>" + IconFor(c) + "</b>"; Stretch(ic.rectTransform);

            var col = new GameObject("Text", typeof(RectTransform), typeof(VerticalLayoutGroup)).GetComponent<RectTransform>(); col.SetParent(group, false);
            var vg = col.GetComponent<VerticalLayoutGroup>(); vg.childAlignment = TextAnchor.MiddleLeft; vg.spacing = 0; vg.childControlWidth = true; vg.childControlHeight = true; vg.childForceExpandWidth = false; vg.childForceExpandHeight = false;
            var nm = NewText("Name", col, 36, on ? new Color32(0xEC, 0xD6, 0xAC, 0xFF) : new Color32(0x69, 0x60, 0x58, 0xFF), TextAnchor.MiddleLeft);
            string label = c.Label.Replace("◉", "").Trim(); nm.text = $"<b>{Nb(label)}</b>"; nm.horizontalOverflow = HorizontalWrapMode.Overflow;
            float wName = nm.preferredWidth, wTag = 0;
            if (!string.IsNullOrEmpty(c.Sub))
            {
                Color tc = !on ? new Color32(0x69, 0x60, 0x58, 0xFF) : Color.Lerp(acc, Color.white, 0.3f);
                string sub = BtnStyle != "" ? (OneLine(c.Label) ?? c.Sub) : c.Sub;
                if (BtnStyle != "" && (c.Sub.StartsWith("开着") || c.Sub.StartsWith("点地图"))) sub = c.Sub;
                bool narrow = btnW < 420f; var tg = NewText("Tag", col, narrow ? 24 : 26, tc, TextAnchor.MiddleLeft); tg.text = sub; tg.horizontalOverflow = narrow ? HorizontalWrapMode.Overflow : HorizontalWrapMode.Wrap; tg.lineSpacing = 1.05f;
                // 按钮扣掉圆形图标（58）、间隔（14）、两边留白，剩下的都给说明文字
                float avail = Mathf.Max(170f, btnW - 58f - 14f - 70f);
                wTag = Mathf.Min(tg.preferredWidth + 4f, avail);
            }
            var cle = col.gameObject.AddComponent<LayoutElement>(); cle.preferredWidth = Mathf.Min(Mathf.Max(wName, wTag), Mathf.Max(170f, btnW - 58f - 14f - 70f));

            // 右上角：代价
            if (!string.IsNullOrEmpty(c.Cost))
            {
                var chip = NewImage("Cost", face, on ? new Color(acc.r * 0.35f, acc.g * 0.2f, acc.b * 0.2f, 0.95f) : new Color(0.12f, 0.11f, 0.12f, 0.95f));
                chip.sprite = FX.Round; chip.type = Image.Type.Sliced; chip.pixelsPerUnitMultiplier = 3f; chip.raycastTarget = false;
                var cr = chip.rectTransform; cr.anchorMin = cr.anchorMax = new Vector2(1, 1); cr.pivot = new Vector2(1, 1); cr.anchoredPosition = new Vector2(-12, -10);
                var ct = NewText("CostText", chip.transform, 24, on ? Color.Lerp(acc, Color.white, 0.45f) : new Color(0.45f, 0.42f, 0.4f), TextAnchor.MiddleCenter);
                ct.text = "<b>" + Nb(c.Cost) + "</b>"; ct.horizontalOverflow = HorizontalWrapMode.Overflow; Stretch(ct.rectTransform);
                cr.sizeDelta = new Vector2(ct.preferredWidth + 22, 36);
            }

            if (on) { var ps = root.gameObject.AddComponent<PressSink>(); ps.face = face; }
        }

        /// <summary>安全屋门口的字：开门是第几步、现在第几步，不用自己算。</summary>
        string DoorText(int i)
        {
            var s = gm.S; int left = gm.DoorAt - s.moves;
            if (s.node == i) return $"门还锁着，等 {left} 步";
            return left <= 1 ? "下一步就开" : $"第 {gm.DoorAt} 步开门（现在第 {s.moves} 步）";
        }

        /// <summary>减法版地名：黑色半透明小胶囊 + 白字；重要的人或事在下面加一颗小彩点。</summary>
        void CleanLabel(RectTransform rr, int i, Vector2 v, bool me, bool can)
        {
            var s = gm.S; var m = gm.Map;
            string nm = m.Node(i).name;
            string who = gm.PersonAt(i), extra = null, dot = null;
            var downH = s.hunters.FirstOrDefault(h => h.alive && h.at == i && h.stun > 0 && gm.Visible(h));
            var castH = s.hunters.FirstOrDefault(h => h.alive && h.at == i && h.cast > 0 && gm.Visible(h));
            if (s.phase == "board" && s.hunters.Any(h => h.at == i && gm.CanAmbush(h))) { extra = "可扑倒"; dot = "#4DFF80"; }
            else if (downH != null) { extra = $"倒地 {downH.stun}"; dot = "#9AA0AA"; }
            else if (s.phase == "board" && s.hunters.Any(h => h.at == i && gm.Visible(h) && gm.WillSprint(h))) { extra = "要冲了"; dot = "#FF3B4E"; }
            else if (castH != null) { extra = $"布阵 {castH.cast}"; dot = "#C9A0FF"; }
            else if (i == gm.Phantom) { extra = "？"; dot = "#FF3B4E"; }
            else if (s.sealedNodes.Contains(i)) { extra = "符阵封住"; dot = "#C9A0FF"; }
            else if (who != null) { extra = gm.SceneAt(i) != null ? who + "在等你" : gm.HavenName(i); dot = "#FF8FB3"; }
            else if (i == gm.JobNode) { string tg = gm.TaskTag(s.jobKind); extra = s.jobMap != s.map ? "坐夜车" : (gm.TwoTasks ? "①" : "今晚的事") + (tg.Length > 0 ? " " + tg : ""); dot = "#FF9A3C"; }
            else if (i == s.sideNode && !s.sideDone && !string.IsNullOrEmpty(s.sideText)) { string tg = gm.TaskTag(s.sideKind); extra = (gm.TwoTasks ? "②" : "今晚的事") + (tg.Length > 0 ? " " + tg : ""); dot = "#FF9A3C"; }
            else if (i == gm.EscortAt) { extra = "跟着你的人"; dot = "#99E6FF"; }
            else if (i == s.marketNode && !s.Has($"roam{s.night}")) { extra = "流动黑市"; dot = "#C9A0FF"; }
            else if (s.qnodes.Contains(i)) { var k = gm.QKind(i); extra = k == "letter" ? (gm.LetterFrom() ?? "有人找你") : GameManager.QName(k); dot = k == "shoe" ? "#73FF80" : k == "key" ? "#FFD140" : k == "mask" ? "#EAF2FF" : k == "eye" ? "#59E6FF" : "#FF8CBF"; }
            else if (s.safes.Contains(i)) { bool op = gm.DoorOpen(i); extra = s.nightType == "timed" && !s.hasKey ? (op ? $"第 {gm.TimedClose} 步前要进门" : "门锁上了") : op ? (s.hasKey ? "有钥匙，能进" : "门开了") : DoorText(i); dot = op ? "#4DFF80" : "#FF4D5A"; }
            else if (gm.Burnt(i)) { extra = "烧掉的便利店"; dot = "#8A8A8A"; }
            else if (gm.IsLair(i)) { extra = "猎人窝"; dot = "#FF3B4E"; }
            else if (s.haunts.Contains(i)) { extra = "凶宅"; dot = "#C9A0FF"; }
            else
            {
                var need = s.loadout.Select(x => GameData.Card(x)).Where(c => c != null && c.pool).SelectMany(c => new[] { c.tag, c.eff.StartsWith("tpTag:") ? c.eff.Split(';')[0].Split(':')[1] : "" }).Where(x => !string.IsNullOrEmpty(x) && GameData.HasTag(m, i, x)).Distinct().ToList();
                if (need.Count > 0) { extra = string.Join("·", need.Select(x => GameData.TagName[x])); dot = "#C9A0FF"; }
            }
            // 次要的信息（倒地、黑市、东西、凶宅、地点种类……）平常只留一颗小点，点一下那个地方才显示字
            bool primary = extra == null || extra == "可扑倒" || extra == "要冲了" || extra.StartsWith("布阵") || extra == "符阵封住" || who != null
                || i == gm.JobNode || i == s.sideNode || i == gm.EscortAt || s.safes.Contains(i) || i == gm.Phantom;
            if (!primary && i != gm.FocusNode && !me) extra = "";
            if (s.ghost >= 50 && nm.Length >= 2 && UnityEngine.Random.value < 0.07f) { int gi = UnityEngine.Random.Range(0, nm.Length); nm = nm.Substring(0, gi) + "鬼" + nm.Substring(gi + 1); }   // 鬼化 50 以上：地名偶尔写错
            var pill = NewImage("Pill", rr, new Color(0.02f, 0.02f, 0.04f, me ? 0.82f : 0.62f)); pill.sprite = FX.Round; pill.type = Image.Type.Sliced; pill.pixelsPerUnitMultiplier = 2.6f; pill.raycastTarget = false;
            var t = NewText("Label", pill.transform, me ? 30 : 26, me ? Teal : can ? new Color(0.55f, 1f, 0.9f) : new Color(0.8f, 0.83f, 0.9f), TextAnchor.MiddleCenter);
            t.text = (me || can ? $"<b>{Nb(nm)}</b>" : Nb(nm)) + (extra != null ? $"  <color={dot}>●</color>" + (extra.Length > 0 ? $" <size={(me ? 26 : 23)}>{Nb(extra)}</size>" : "") : "");
            t.horizontalOverflow = HorizontalWrapMode.Overflow; Stretch(t.rectTransform);
            var pr = pill.rectTransform; pr.anchorMin = pr.anchorMax = v; pr.pivot = new Vector2(0.5f, 1f); boardLabels.Add((pr, i)); pr.gameObject.SetActive(v.y < labelTop);
            pr.sizeDelta = new Vector2(t.preferredWidth + 28, me ? 46 : 40); pr.anchoredPosition = new Vector2(0, -34);
        }

        bool S_pending(Choice c) => gm != null && gm.S != null && !string.IsNullOrEmpty(gm.S.pendingCard) && c.Cost == "选目标中";

        float labelTop = 0.86f;   // 地名跑到图例、今晚任务那一条下面就先藏起来
        readonly List<(RectTransform rt, int node)> boardLabels = new List<(RectTransform, int)>();
        public void PanBoard(Vector2 vd)
        {
            board3d.Pan(vd);
            foreach (var (rt, node) in boardLabels) if (rt != null) { var v = board3d.Viewport(node); rt.anchorMin = rt.anchorMax = v; rt.gameObject.SetActive(v.y < labelTop); }
        }

        public void TapBoard(Vector2 viewport)
        {
            int i = board3d.Pick(viewport);
            if (i < 0) return;
            if (gm.CanMoveTo(i)) { Sfx.Play("tap", 0.5f); gm.Tap(i); }
            else if (i != gm.S.node) { gm.Toast = $"{gm.Map.Node(i).name}太远了，一次只能走到相邻、发光的地点。"; Render(); }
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
            var box = NewImage("Breath", content, new Color32(0x0C, 0x09, 0x0D, 0xFF)); box.sprite = FX.Round; box.type = Image.Type.Sliced; box.pixelsPerUnitMultiplier = 1.4f;
            var le = box.gameObject.AddComponent<LayoutElement>(); le.minHeight = 1150; le.preferredHeight = 1150;
            var br = box.rectTransform;
            // 上面：3D 小巷
            var stageGo = new GameObject("Stage", typeof(RectTransform), typeof(RawImage));
            stageGo.transform.SetParent(br, false);
            var stage = stageGo.GetComponent<RawImage>(); stage.raycastTarget = false;
            var sR = stage.rectTransform; sR.anchorMin = new Vector2(0.02f, 0.35f); sR.anchorMax = new Vector2(0.98f, 0.985f); sR.offsetMin = sR.offsetMax = Vector2.zero;
            stage.texture = board3d.StageStart(gm.CatcherType);
            var counter = NewText("Count", sR, 44, TextMain, TextAnchor.MiddleCenter);
            var cr = counter.rectTransform; cr.anchorMin = new Vector2(0, 0.84f); cr.anchorMax = new Vector2(1, 0.99f); cr.offsetMin = cr.offsetMax = Vector2.zero;
            var csh = counter.gameObject.AddComponent<Outline>(); csh.effectColor = new Color(0, 0, 0, 0.9f); csh.effectDistance = new Vector2(2, -2);
            // 中间：心跳槽（圆角、内凹）
            var bar = NewImage("Bar", br, new Color32(0x1A, 0x1D, 0x26, 0xFF)); bar.sprite = FX.Round; bar.type = Image.Type.Sliced; bar.pixelsPerUnitMultiplier = 2.4f;
            var barR = bar.rectTransform; barR.anchorMin = new Vector2(0.07f, 0.25f); barR.anchorMax = new Vector2(0.93f, 0.30f); barR.offsetMin = barR.offsetMax = Vector2.zero;
            var bol = bar.gameObject.AddComponent<Outline>(); bol.effectColor = new Color(0.73f, 0.5f, 0.26f, 0.8f); bol.effectDistance = new Vector2(2, -2);
            // 立体感：槽的上沿压一道暗影（凹进去），下沿一道亮边
            var lip = NewImage("Lip", barR, new Color(1f, 0.85f, 0.6f, 0.18f)); lip.sprite = FX.Round; lip.type = Image.Type.Sliced; lip.pixelsPerUnitMultiplier = 2.4f; lip.raycastTarget = false;
            var lipR = lip.rectTransform; lipR.anchorMin = new Vector2(0, 0); lipR.anchorMax = new Vector2(1, 0); lipR.pivot = new Vector2(0.5f, 1f); lipR.sizeDelta = new Vector2(-6, 6); lipR.anchoredPosition = new Vector2(0, -2);
            var inner = NewImage("InnerShadow", barR, new Color(0, 0, 0, 0.55f)); inner.raycastTarget = false;
            var inR = inner.rectTransform; inR.anchorMin = new Vector2(0, 1); inR.anchorMax = new Vector2(1, 1); inR.pivot = new Vector2(0.5f, 1f); inR.sizeDelta = new Vector2(-14, 14); inR.anchoredPosition = new Vector2(0, -3);
            var zone = NewImage("Zone", barR, new Color32(0x3F, 0xD0, 0x8A, 0xF2)); zone.sprite = FX.Round; zone.type = Image.Type.Sliced; zone.pixelsPerUnitMultiplier = 2.4f;
            // 绿色区块：像一颗果冻，上半亮、下半暗
            var zHi = NewImage("Shine", zone.rectTransform, new Color(1f, 1f, 1f, 0.32f)); zHi.sprite = FX.Round; zHi.type = Image.Type.Sliced; zHi.pixelsPerUnitMultiplier = 3f; zHi.raycastTarget = false;
            var zhR = zHi.rectTransform; zhR.anchorMin = new Vector2(0.06f, 0.55f); zhR.anchorMax = new Vector2(0.94f, 0.9f); zhR.offsetMin = zhR.offsetMax = Vector2.zero;
            var zLo = NewImage("Shade", zone.rectTransform, new Color(0f, 0.15f, 0.08f, 0.45f)); zLo.raycastTarget = false;
            var zlR = zLo.rectTransform; zlR.anchorMin = new Vector2(0, 0); zlR.anchorMax = new Vector2(1, 0.22f); zlR.offsetMin = zlR.offsetMax = Vector2.zero;
            var zsh = zone.gameObject.AddComponent<Shadow>(); zsh.effectColor = new Color(0, 0, 0, 0.6f); zsh.effectDistance = new Vector2(0, -4);
            var marker = NewImage("Marker", barR, Color.white);
            var msh = marker.gameObject.AddComponent<Shadow>(); msh.effectColor = new Color(0, 0, 0, 0.7f); msh.effectDistance = new Vector2(4, -4);
            var hint = NewText("Hint", br, 26, TextDim, TextAnchor.MiddleCenter); hint.text = Nb("白线落进绿色的时候按下去。失误越多，他走得越近。");
            var hr2 = hint.rectTransform; hr2.anchorMin = new Vector2(0, 0.305f); hr2.anchorMax = new Vector2(1, 0.345f); hr2.offsetMin = hr2.offsetMax = Vector2.zero;
            // 下面：心跳圆钮（Kenney Mobile Controls 的圆形底座 + 心跳图示），跟着心跳一胀一缩
            Sprite LoadSp(string path) { var tx = Resources.Load<Texture2D>(path); return tx == null ? null : Sprite.Create(tx, new Rect(0, 0, tx.width, tx.height), new Vector2(0.5f, 0.5f), 100f); }
            var circSp = LoadSp("UI/btn_circle"); var heartSp = LoadSp("UI/heart_pulse");
            var grp = new GameObject("HeartBtn", typeof(RectTransform)).GetComponent<RectTransform>(); grp.SetParent(br, false);
            grp.anchorMin = grp.anchorMax = new Vector2(0.5f, 0.11f); grp.sizeDelta = new Vector2(210, 210);
            Image Ring(string n, float size, Color c)
            {
                var im = NewImage(n, grp, c); im.sprite = circSp != null ? circSp : FX.Round; im.raycastTarget = false;
                var r = im.rectTransform; r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f); r.sizeDelta = new Vector2(size, size); return im;
            }
            var ring2 = Ring("Ring2", 260, new Color(1f, 0.23f, 0.3f, 0.14f));
            var ring1 = Ring("Ring1", 245, new Color(1f, 0.23f, 0.3f, 0.32f));
            var btnImg = Ring("Face", 210, Color.white); btnImg.raycastTarget = false;
            var pad = NewImage("HitPad", grp, new Color(0, 0, 0, 0.001f)); var padR = pad.rectTransform; padR.anchorMin = padR.anchorMax = new Vector2(0.5f, 0.5f); padR.sizeDelta = new Vector2(300, 300);   // 比按钮大一圈的感应区
            var heart = NewImage("Heart", grp, Color.white); heart.sprite = heartSp; heart.raycastTarget = false; heart.preserveAspect = true;
            var hR = heart.rectTransform; hR.anchorMin = hR.anchorMax = new Vector2(0.5f, 0.5f); hR.sizeDelta = new Vector2(110, 110);
            var bt = NewText("PressText", br, 46, new Color(1f, 0.42f, 0.47f), TextAnchor.MiddleCenter); bt.text = "<b>屏 住</b>";
            var btR = bt.rectTransform; btR.anchorMin = new Vector2(0, -0.02f); btR.anchorMax = new Vector2(1, 0.02f); btR.offsetMin = btR.offsetMax = Vector2.zero;
            var bts = bt.gameObject.AddComponent<Shadow>(); bts.effectColor = new Color(0, 0, 0, 0.9f); bts.effectDistance = new Vector2(0, -3);
            var hb = pad.gameObject.AddComponent<HeartButton>(); hb.target = grp; hb.ring1 = ring1; hb.ring2 = ring2;
            var pop = NewText("Pop", br, 40, Color.white, TextAnchor.MiddleCenter);
            var popR = pop.rectTransform; popR.anchorMin = new Vector2(0, 0.42f); popR.anchorMax = new Vector2(1, 0.52f); popR.offsetMin = popR.offsetMax = Vector2.zero;
            var popOl = pop.gameObject.AddComponent<Outline>(); popOl.effectColor = new Color(0, 0, 0, 0.9f); popOl.effectDistance = new Vector2(2, -2);
            pop.text = "";
            var game = box.gameObject.AddComponent<BreathMini>();
            game.pop = pop; game.barOutline = bol;
            game.onFeedback = hit =>
            {
                board3d.StageHit(hit);
                if (hit) FlashColor(new Color(0.25f, 1f, 0.55f, 0.18f), false, 0.35f);
                else FlashColor(new Color(1f, 0.15f, 0.2f, 0.38f), true, 0.5f);
            };
            game.onStep = (h, m, mm) => board3d.StageStep(h, m, mm);
            game.onFinish = ok => board3d.StageFinish(ok);
            game.Setup(info, barR, zone.rectTransform, marker.rectTransform, counter, ok => { board3d.StageStop(); gm.CatchResult(ok); });
            hb.onDown = game.Press;   // 手指一碰到就算，不等放开（放开才算的话，手指一滑、按钮一缩就会没反应）
            Sfx.SetHeart(true);
        }

        // ---------------- 小元件 ----------------

        /// <summary>整个画面闪一下颜色（屏息小游戏按对是绿、按错是红）。</summary>
        void FlashColor(Color c, bool shake, float time)
        {
            flashOverlay.enabled = true;
            var f = flashOverlay.gameObject.AddComponent<Flash>(); f.overlay = flashOverlay; f.shake = shake ? root : null; f.color = c; f.time = time;
        }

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

        void Title(string t)
        {
            var x = NewText("Title", content, 54, TextMain, TextAnchor.UpperLeft); x.text = $"<b>{Nb(t)}</b>";
            var tex = Resources.Load<Texture2D>("UI/divider");
            if (tex != null)
            {
                var d = new GameObject("Divider", typeof(RectTransform), typeof(RawImage), typeof(LayoutElement)); d.transform.SetParent(content, false);
                var ri = d.GetComponent<RawImage>(); ri.texture = tex; ri.color = new Color(0.73f, 0.5f, 0.26f, 0.9f); ri.raycastTarget = false;
                var le = d.GetComponent<LayoutElement>(); le.preferredHeight = 20; le.preferredWidth = 400; le.flexibleWidth = 0;
            }
        }

        // ---------------- 弹窗：事件卡、拿到东西、危险横幅 ----------------

        /// <summary>事件：画面变暗，卡片盖在地图上，一定要选一个才会继续。</summary>
        void RenderModal(Page p)
        {
            var dim = NewImage("ModalDim", boardView, new Color(0.02f, 0.015f, 0.03f, 0.66f)); Stretch(dim.rectTransform);
            var card = NewImage("ModalCard", boardView, new Color32(0x12, 0x10, 0x15, 0xF8)); card.sprite = FX.Round; card.type = Image.Type.Sliced; card.pixelsPerUnitMultiplier = 1.4f;
            var co = card.gameObject.AddComponent<Outline>(); co.effectColor = new Color(0.55f, 0.42f, 0.23f, 1f); co.effectDistance = new Vector2(3, -3);
            var cr = card.rectTransform; cr.anchorMin = new Vector2(0.05f, 1f); cr.anchorMax = new Vector2(0.95f, 1f); cr.pivot = new Vector2(0.5f, 1f); cr.anchoredPosition = new Vector2(0, -90);
            var vl = card.gameObject.AddComponent<VerticalLayoutGroup>(); vl.padding = new RectOffset(44, 44, 40, 40); vl.spacing = 22; vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            card.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var pop = card.gameObject.AddComponent<PopIn>(); pop.from = 0.9f;
            var keep = content; content = cr;
            if (!string.IsNullOrEmpty(p.Kicker)) { var k = NewText("Kicker", cr, 28, new Color(1f, 0.7f, 0.42f), TextAnchor.UpperLeft); k.text = Nb(p.Kicker + (string.IsNullOrEmpty(p.Title) ? "" : " · " + p.Title)); }
            if (!string.IsNullOrEmpty(p.Title)) Title(p.Title);
            if (!string.IsNullOrEmpty(p.Body)) Body(p.Body);
            content = keep;
            foreach (var c in p.Choices) ChoiceButton(c, cr, 40, 28);
            Sfx.Play(p.Choices.Count > 1 ? "weird" : "tap", 0.5f);
        }

        // 跟上一次画面比：多了什么东西就弹金卡；有人发现你、要冲了、门开了、路被封就滑下横幅
        int newsNight = -1, newsMoves = -1, newsFrags, newsKeys, newsMask, newsSealed; bool newsJob, newsSide, newsDoor;
        HashSet<string> newsCards = new HashSet<string>(); HashSet<int> newsAlert = new HashSet<int>(), newsSprint = new HashSet<int>();
        readonly List<(string glyph, string name, string desc)> gainQ = new List<(string, string, string)>();
        readonly List<(string title, string sub, bool good)> alertQ = new List<(string, string, bool)>();
        void PopNews(GameState s, bool title)
        {
            if (s == null || title || gm.Tutorial) { newsNight = -1; return; }
            var hunters = s.hunters; var cardsNow = new HashSet<string>(s.cards.Concat(s.gear));
            bool door = s.phase == "board" && s.safes.Any(gm.DoorOpen);
            var alertNow = new HashSet<int>(Enumerable.Range(0, hunters.Count).Where(i => hunters[i].alive && hunters[i].alert && gm.Visible(hunters[i]) && hunters[i].type != "drone"));
            var sprintNow = new HashSet<int>(Enumerable.Range(0, hunters.Count).Where(i => gm.Visible(hunters[i]) && gm.WillSprint(hunters[i])));
            bool fresh = newsNight != s.night || s.moves < newsMoves || s.phase != "board";
            if (!fresh)
            {
                if (s.frags > newsFrags) gainQ.Add(("碎", $"契约碎片 +{s.frags - newsFrags}", "拿去规约屋，可以换一个权柄。"));
                foreach (var id in cardsNow.Where(x => !newsCards.Contains(x))) { var c = GameData.Card(id); if (c != null) gainQ.Add((c.name.Substring(0, 1), c.name, CardShort(id) ?? "")); }
                if (s.hasKey && newsKeys == 0) gainQ.Add(("钥", "钥匙", "今晚随时都能打开安全屋的门。"));
                if (s.maskCharges > newsMask) gainQ.Add(("罩", "新口罩", "今晚被看到时，口罩能多挡一次。"));
                if (s.jobDone && !newsJob && !s.jobSkip) gainQ.Add(("办", "今晚的事办完了", s.jobText));
                if (s.sideDone && !newsSide && !s.sideFail) gainQ.Add(("办", "今晚的事办完了", s.sideText));
                foreach (var i in alertNow.Where(i => !newsAlert.Contains(i))) alertQ.Add(($"{hunters[i].name}发现你了", "他开始追你。拐进岔路，或者跑远 4 格甩掉他。", false));
                foreach (var i in sprintNow.Where(i => !newsSprint.Contains(i))) gainQ.Insert(0, ("!冲", $"{hunters[i].name}要冲了", "下一步他会一次走两格，扑向你走完之后的位置。快拐进岔路、用纸人，或者冲进安全屋。"));
                if (door && !newsDoor) alertQ.Add(("安全屋开门了", "走过去就能过夜。", true));
                if (s.sealedNodes.Count > newsSealed) alertQ.Add(("有路口被封了", "封住的地方走不进去，换条路。", false));
            }
            newsNight = s.night; newsMoves = s.moves; newsFrags = s.frags; newsKeys = s.hasKey ? 1 : 0; newsMask = s.maskCharges; newsSealed = s.sealedNodes.Count;
            newsJob = s.jobDone; newsSide = s.sideDone; newsDoor = door; newsCards = cardsNow; newsAlert = alertNow; newsSprint = sprintNow;
            if (gainQ.Count > 0 && gainShown == null) ShowGain();
            if (alertQ.Count > 0 && bannerShown == null) ShowBanner();
        }

        GameObject gainShown, bannerShown;
        /// <summary>拿到东西：画面中间偏上弹一张金色小卡；最多连续两张，其余合成一张。</summary>
        void ShowGain()
        {
            if (gainQ.Count == 0) return;
            (string glyph, string name, string desc) g;
            var danger = gainQ.Where(x => x.glyph.StartsWith("!")).ToList(); var goods = gainQ.Where(x => !x.glyph.StartsWith("!")).ToList();
            if (goods.Count > 2) { var rest = goods.Skip(1).ToList(); goods = new List<(string, string, string)> { goods[0], ("多", $"还拿到 {rest.Count} 样东西", string.Join("、", rest.Select(r => r.name))) }; }
            gainQ.Clear(); gainQ.AddRange(danger); gainQ.AddRange(goods);   // 危险的先弹
            g = gainQ[0]; gainQ.RemoveAt(0);
            bool bad = g.glyph.StartsWith("!"); if (bad) g.glyph = g.glyph.Substring(1);
            Color gold = bad ? new Color(1f, 0.32f, 0.38f) : new Color(0.88f, 0.7f, 0.38f);
            var dim = NewImage("GainDim", root, new Color(0, 0, 0, 0.35f)); Stretch(dim.rectTransform);
            gainShown = dim.gameObject;
            var rays = NewImage("Rays", dim.rectTransform, bad ? new Color(1f, 0.2f, 0.25f, 0.4f) : new Color(1f, 0.82f, 0.45f, 0.35f)); rays.sprite = FX.Glow; rays.raycastTarget = false;
            var ryR = rays.rectTransform; ryR.anchorMin = ryR.anchorMax = new Vector2(0.5f, 0.6f); ryR.sizeDelta = new Vector2(900, 900);
            var card = NewImage("GainCard", dim.rectTransform, bad ? new Color32(0x26, 0x0C, 0x10, 0xFA) : new Color32(0x22, 0x19, 0x10, 0xFA)); card.sprite = FX.Round; card.type = Image.Type.Sliced; card.pixelsPerUnitMultiplier = 1.2f;
            var co = card.gameObject.AddComponent<Outline>(); co.effectColor = gold; co.effectDistance = new Vector2(4, -4);
            var cr = card.rectTransform; cr.anchorMin = cr.anchorMax = new Vector2(0.5f, 0.6f); cr.sizeDelta = new Vector2(640, 600);
            var tg = NewText("Tag", cr, 30, gold, TextAnchor.MiddleCenter); tg.text = bad ? "危 险" : "拿 到 了"; var tgR = tg.rectTransform; tgR.anchorMin = new Vector2(0, 1); tgR.anchorMax = new Vector2(1, 1); tgR.pivot = new Vector2(0.5f, 1); tgR.sizeDelta = new Vector2(0, 50); tgR.anchoredPosition = new Vector2(0, -34);
            var ic = NewImage("Icon", cr, bad ? new Color(1f, 0.25f, 0.3f) : new Color(0.9f, 0.7f, 0.3f)); ic.sprite = FX.Glow;
            var icR = ic.rectTransform; icR.anchorMin = icR.anchorMax = new Vector2(0.5f, 1); icR.sizeDelta = new Vector2(230, 230); icR.anchoredPosition = new Vector2(0, -200);
            var disc = NewImage("Disc", icR, bad ? new Color32(0xD8, 0x2A, 0x38, 0xFF) : new Color32(0xC8, 0x92, 0x38, 0xFF)); disc.sprite = FX.Round; disc.type = Image.Type.Sliced; disc.pixelsPerUnitMultiplier = 0.1f;
            var dR = disc.rectTransform; dR.anchorMin = dR.anchorMax = new Vector2(0.5f, 0.5f); dR.sizeDelta = new Vector2(170, 170);
            var gl = NewText("Glyph", dR, 92, bad ? Color.white : (Color)new Color32(0x3A, 0x24, 0x08, 0xFF), TextAnchor.MiddleCenter); gl.text = $"<b>{Nb(g.glyph)}</b>"; Stretch(gl.rectTransform);
            var nm = NewText("Name", cr, 50, Color.white, TextAnchor.MiddleCenter); nm.text = $"<b>{Nb(g.name)}</b>"; var nR = nm.rectTransform; nR.anchorMin = new Vector2(0, 0); nR.anchorMax = new Vector2(1, 0); nR.pivot = new Vector2(0.5f, 0); nR.sizeDelta = new Vector2(-40, 70); nR.anchoredPosition = new Vector2(0, 210);
            var ds = NewText("Desc", cr, 30, new Color(0.85f, 0.8f, 0.71f), TextAnchor.UpperCenter); ds.text = Nb(g.desc); var dsR = ds.rectTransform; dsR.anchorMin = new Vector2(0, 0); dsR.anchorMax = new Vector2(1, 0); dsR.pivot = new Vector2(0.5f, 0); dsR.sizeDelta = new Vector2(-70, 120); dsR.anchoredPosition = new Vector2(0, 90);
            var tp = NewText("Tap", cr, 26, new Color(0.7f, 0.62f, 0.45f), TextAnchor.MiddleCenter); tp.text = "点一下继续"; var tpR = tp.rectTransform; tpR.anchorMin = new Vector2(0, 0); tpR.anchorMax = new Vector2(1, 0); tpR.pivot = new Vector2(0.5f, 0); tpR.sizeDelta = new Vector2(0, 40); tpR.anchoredPosition = new Vector2(0, 40);
            card.gameObject.AddComponent<PopIn>().from = 0.6f;
            Sfx.Play(bad ? "hit_sharp" : "windchime", 0.55f);
            var btn = dim.gameObject.AddComponent<Button>(); btn.transition = Selectable.Transition.None;   // 点画面任何地方都能关；不会自己关
            System.Action close = () => { if (gainShown == dim.gameObject) { Destroy(dim.gameObject); gainShown = null; if (gainQ.Count > 0) ShowGain(); } };
            btn.onClick.AddListener(() => { Sfx.Play("tap", 0.5f); close(); });
        }

        /// <summary>危险、好消息：从上面滑下来的横幅，一条一条来，自己收起。</summary>
        void ShowBanner()
        {
            if (alertQ.Count == 0) return;
            var a = alertQ[0]; alertQ.RemoveAt(0);
            var bg = NewImage("AlertBanner", root, a.good ? new Color32(0x0F, 0x4A, 0x3A, 0xF2) : new Color32(0x6E, 0x0E, 0x18, 0xF2)); bg.sprite = FX.Round; bg.type = Image.Type.Sliced; bg.pixelsPerUnitMultiplier = 1.4f; bg.raycastTarget = false;
            var ol = bg.gameObject.AddComponent<Outline>(); ol.effectColor = a.good ? new Color(0.25f, 0.82f, 0.54f) : new Color(1f, 0.35f, 0.41f); ol.effectDistance = new Vector2(3, -3);
            var r = bg.rectTransform; r.anchorMin = new Vector2(0.03f, 1); r.anchorMax = new Vector2(0.97f, 1); r.pivot = new Vector2(0.5f, 1); r.sizeDelta = new Vector2(0, 130); r.anchoredPosition = new Vector2(0, -215);
            var ic = NewImage("Ic", r, a.good ? new Color(0.25f, 0.82f, 0.54f) : new Color(1f, 0.23f, 0.3f)); ic.sprite = FX.Round; ic.type = Image.Type.Sliced; ic.pixelsPerUnitMultiplier = 0.1f;
            var icR = ic.rectTransform; icR.anchorMin = icR.anchorMax = new Vector2(0, 0.5f); icR.sizeDelta = new Vector2(84, 84); icR.anchoredPosition = new Vector2(70, 0);
            var it = NewText("IcT", icR, 50, Color.white, TextAnchor.MiddleCenter); it.text = a.good ? "<b>门</b>" : "<b>!</b>"; Stretch(it.rectTransform);
            var t = NewText("T", r, 36, Color.white, TextAnchor.MiddleLeft); t.text = $"<b>{Nb(a.title)}</b>\n<size=25><color={(a.good ? "#BFF2D6" : "#FFC9CF")}>{Nb(a.sub)}</color></size>";
            var tR = t.rectTransform; tR.anchorMin = new Vector2(0, 0); tR.anchorMax = new Vector2(1, 1); tR.offsetMin = new Vector2(130, 8); tR.offsetMax = new Vector2(-20, -8);
            bannerShown = bg.gameObject;
            var sl = bg.gameObject.AddComponent<SlideBanner>(); sl.rt = r; sl.y = -215f;
            Sfx.Play(a.good ? "tap" : "hit_sharp", 0.45f);
            sl.onDone = () => { if (bannerShown == bg.gameObject) { Destroy(bg.gameObject); bannerShown = null; if (alertQ.Count > 0) ShowBanner(); } };
        }

        /// <summary>左边一张模型图，右边一段字。</summary>
        void PortraitRow(string img, string text)
        {
            var row = new GameObject("Row", typeof(RectTransform)).GetComponent<RectTransform>(); row.SetParent(content, false);
            var hl = row.gameObject.AddComponent<HorizontalLayoutGroup>(); hl.spacing = 26; hl.childControlWidth = true; hl.childControlHeight = true; hl.childForceExpandWidth = false; hl.childForceExpandHeight = false; hl.childAlignment = TextAnchor.UpperLeft;
            hl.padding = new RectOffset(0, 0, 10, 18);
            var frame = NewImage("Frame", row, new Color(0.08f, 0.07f, 0.1f)); frame.sprite = FX.Round; frame.type = Image.Type.Sliced; frame.pixelsPerUnitMultiplier = 2.4f;
            var fle = frame.gameObject.AddComponent<LayoutElement>(); fle.preferredWidth = fle.minWidth = 210; fle.preferredHeight = fle.minHeight = 210; fle.flexibleWidth = 0;
            var fo = frame.gameObject.AddComponent<Outline>(); fo.effectColor = new Color(0.73f, 0.5f, 0.26f, 0.6f); fo.effectDistance = new Vector2(2, -2);
            var tex = string.IsNullOrEmpty(img) ? null : board3d.Portrait(img);
            if (tex != null)
            {
                var ri = new GameObject("Model", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>(); ri.transform.SetParent(frame.transform, false);
                ri.texture = tex; ri.raycastTarget = false; Stretch(ri.rectTransform); ri.rectTransform.offsetMin = new Vector2(6, 6); ri.rectTransform.offsetMax = new Vector2(-6, -6);
            }
            else { var q = NewText("Q", frame.transform, 90, new Color(0.35f, 0.35f, 0.42f), TextAnchor.MiddleCenter); q.text = "？"; Stretch(q.rectTransform); }
            var t = NewText("Text", row, 34, TextBody, TextAnchor.UpperLeft); t.text = NbTags(text); t.lineSpacing = 1.3f;
            var tle = t.gameObject.AddComponent<LayoutElement>(); tle.flexibleWidth = 1;
        }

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
            Color fc = !c.Enabled ? new Color32(0x50, 0x40, 0x32, 0xFF) : c.Style == "eye" ? Accent : c.Style == "card" ? Gold : c.Style == "sense" ? Purple : (Color)new Color32(0xBA, 0x80, 0x42, 0xFF);
            var fs = Fret();
            if (fs != null)
            {
                var fr = NewImage("Frame", b.transform, fc); fr.sprite = fs; fr.type = Image.Type.Sliced; fr.pixelsPerUnitMultiplier = 0.6f; fr.raycastTarget = false;
                fr.gameObject.AddComponent<LayoutElement>().ignoreLayout = true; Stretch(fr.rectTransform);
            }
            else { var ol = b.gameObject.AddComponent<Outline>(); ol.effectDistance = new Vector2(2, -2); ol.effectColor = fc; }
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
    /// <summary>弹出来：从小放大一点点再回到原大小。</summary>
    public class PopIn : MonoBehaviour
    {
        public float from = 0.8f; float t;
        void OnEnable() { t = 0; transform.localScale = Vector3.one * from; }
        void Update() { if (t >= 1f) return; t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.28f); float e = 1f + 1.7f * Mathf.Pow(t - 1f, 3) + 0.7f * Mathf.Pow(t - 1f, 2); transform.localScale = Vector3.one * Mathf.LerpUnclamped(from, 1f, e); }
    }
    /// <summary>过几秒自己关掉。</summary>
    public class AutoClose : MonoBehaviour
    {
        public float seconds = 1.5f; public System.Action onClose; float t;
        void Update() { t += Time.unscaledDeltaTime; if (t >= seconds) { var c = onClose; onClose = null; c?.Invoke(); } }
    }
    /// <summary>横幅：从上面滑下来，停一下，再滑回去。</summary>
    public class SlideBanner : MonoBehaviour
    {
        public RectTransform rt; public float y; public System.Action onDone; float t;
        void Update()
        {
            t += Time.unscaledDeltaTime; if (rt == null) return;
            float off = t < 0.22f ? Mathf.Lerp(160f, 0f, t / 0.22f) : t < 1.5f ? 0f : Mathf.Lerp(0f, 200f, (t - 1.5f) / 0.25f);
            rt.anchoredPosition = new Vector2(0, y + off);
            if (t >= 1.75f) { var d = onDone; onDone = null; d?.Invoke(); }
        }
    }

    /// <summary>心跳圆钮：跟着心跳「咚、咚」一胀一缩，外圈的红光跟着亮；按下去会缩一下。</summary>
    public class HeartButton : MonoBehaviour, UnityEngine.EventSystems.IPointerDownHandler, UnityEngine.EventSystems.IPointerUpHandler
    {
        public RectTransform target; public Image ring1, ring2; public System.Action onDown; bool down; float press;
        public void OnPointerDown(UnityEngine.EventSystems.PointerEventData e) { down = true; onDown?.Invoke(); }
        public void OnPointerUp(UnityEngine.EventSystems.PointerEventData e) { down = false; }
        void Update()
        {
            if (target == null) return;
            float t = Time.unscaledTime * 1.25f % 1f;   // 一分钟大约 75 下
            float beat = Mathf.Exp(-Mathf.Pow((t - 0.08f) * 18f, 2)) + 0.6f * Mathf.Exp(-Mathf.Pow((t - 0.3f) * 18f, 2));
            press = Mathf.MoveTowards(press, down ? 1f : 0f, Time.unscaledDeltaTime * 12f);
            target.localScale = Vector3.one * (1f + 0.07f * beat - 0.1f * press);
            if (ring1 != null) { var c = ring1.color; c.a = 0.22f + 0.3f * beat; ring1.color = c; }
            if (ring2 != null) { var c = ring2.color; c.a = 0.08f + 0.16f * beat; ring2.color = c; ring2.rectTransform.localScale = Vector3.one * (1f + 0.08f * beat); }
        }
    }

    /// <summary>立体按钮：按下去按钮面往下沉，放开弹回来。</summary>
    public class Press3D : MonoBehaviour, UnityEngine.EventSystems.IPointerDownHandler, UnityEngine.EventSystems.IPointerUpHandler
    {
        public RectTransform face; public float up = 18f, down = 5f; float target = -1f;
        public void OnPointerDown(UnityEngine.EventSystems.PointerEventData e) { target = down; }
        public void OnPointerUp(UnityEngine.EventSystems.PointerEventData e) { target = up; }
        void Update()
        {
            if (face == null || target < 0) return;
            float y = Mathf.MoveTowards(face.offsetMin.y, target, Time.unscaledDeltaTime * 260f);
            face.offsetMin = new Vector2(face.offsetMin.x, y); face.offsetMax = new Vector2(face.offsetMax.x, y - up);
        }
    }

    public class BreathMini : MonoBehaviour
    {
        BreathInfo info; RectTransform bar, zone, marker; Text counter; System.Action<bool> done;
        public System.Action<int, int, int> onStep; public System.Action<bool> onFinish, onFeedback;
        public Text pop; public Outline barOutline; float popT = -1; Color barBase = new Color(0.73f, 0.5f, 0.26f, 0.8f);
        int hits, misses; float t, ph, zoneW = 0.26f, zoneC = 0.5f, endAt = -1; bool finished;

        public void Setup(BreathInfo i, RectTransform bar, RectTransform zone, RectTransform marker, Text counter, System.Action<bool> done)
        {
            info = i; zoneW = i.zone; this.bar = bar; this.zone = zone; this.marker = marker; this.counter = counter; this.done = done;
            PlaceZone(); Refresh();
        }

        void PlaceZone()
        {
            zone.anchorMin = new Vector2(zoneC - zoneW / 2, 0); zone.anchorMax = new Vector2(zoneC + zoneW / 2, 1);
            zone.offsetMin = zone.offsetMax = Vector2.zero;
        }

        float Pos => Mathf.PingPong(ph, 1f);

        void Update()
        {
            if (info == null) return;
            if (finished) { if (endAt > 0 && Time.unscaledTime >= endAt) { endAt = -1; Sfx.SetHeart(false); done(hits >= info.need); } return; }
            t += Time.unscaledDeltaTime; ph += Time.unscaledDeltaTime * 0.9f * info.speed * (1f + info.accel * hits);
            if (popT >= 0)
            {
                popT += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(popT / 0.7f);
                if (pop != null) { var c = pop.color; pop.color = new Color(c.r, c.g, c.b, 1f - k); pop.rectTransform.anchoredPosition = new Vector2(0, k * 40f); }
                if (barOutline != null) barOutline.effectColor = Color.Lerp(barOutline.effectColor, barBase, k);
                if (k >= 1f) popT = -1;
            }
            float p = Pos;
            marker.anchorMin = new Vector2(p - 0.012f, -0.3f); marker.anchorMax = new Vector2(p + 0.012f, 1.3f);
            marker.offsetMin = marker.offsetMax = Vector2.zero;
        }

        public void Press()
        {
            if (finished || info == null) return;
            float p = Pos;
            bool hit = Mathf.Abs(p - zoneC) <= zoneW / 2;
            if (hit) { hits++; Sfx.Play("breath", 0.8f); Sfx.Play("tap", 0.4f); zoneW = Mathf.Max(info.minZone, zoneW - 0.03f); zoneC = Random.Range(0.25f, 0.75f); PlaceZone(); }
            else { misses++; Sfx.Play("hit_sharp", 0.7f); Sfx.Play("fail", 0.5f); }
            // 画面反馈：按对绿光、「稳住」往上飘；按错红光、画面一震、「心跳太快！」
            if (pop != null) { pop.text = hit ? "<b>稳住</b>" : "<b>心跳太快！</b>"; pop.color = hit ? new Color(0.3f, 1f, 0.6f) : new Color(1f, 0.3f, 0.35f); popT = 0; }
            if (barOutline != null) barOutline.effectColor = hit ? new Color(0.3f, 1f, 0.6f, 1f) : new Color(1f, 0.2f, 0.25f, 1f);
            onFeedback?.Invoke(hit);
            onStep?.Invoke(hits, misses, info.misses);
            if (hits >= info.need || misses >= info.misses)
            {
                finished = true; endAt = Time.unscaledTime + 1.1f; onFinish?.Invoke(hits >= info.need);
                if (hits >= info.need) Sfx.Play("success", 0.8f); else { Sfx.Play("grunt", 0.8f); Sfx.Play("glass", 0.5f); }
            }
            Refresh();
        }

        void Refresh()
        {
            string h = new string('●', hits) + new string('○', Mathf.Max(0, info.need - hits));
            string m = new string('×', misses) + new string('·', Mathf.Max(0, info.misses - misses));
            counter.text = finished ? (hits >= info.need ? "<b>他走过去了……</b>" : "<b>被发现了！</b>") : $"<color=#3FD08A>{h}</color>　　<color=#FF3B4E>{m}</color>";
        }
    }

    /// <summary>点立体沙盘：换算成画面上的位置，交给界面找最近的地点。</summary>
    public class BoardClick : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IPointerDownHandler
    {
        public GameUI ui;
        bool dragged;
        public void OnPointerDown(PointerEventData e) { dragged = false; }
        public void OnBeginDrag(PointerEventData e) { dragged = true; }
        /// <summary>拖动地图：镜头平移，地名跟着移动。</summary>
        public void OnDrag(PointerEventData e)
        {
            var r = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(r, e.position, e.pressEventCamera, out var a)) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(r, e.position - e.delta, e.pressEventCamera, out var b)) return;
            var d = a - b; var rect = r.rect;
            ui.PanBoard(new Vector2(d.x / rect.width, d.y / rect.height));
        }
        public void OnPointerClick(PointerEventData e)
        {
            // 刚拖完地图放手：不要当成点了那个地点
            if (dragged || e.dragging) { dragged = false; return; }
            var r = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(r, e.position, e.pressEventCamera, out var local)) return;
            var rect = r.rect;
            ui.TapBoard(new Vector2((local.x - rect.x) / rect.width, (local.y - rect.y) / rect.height));
        }
    }
}
