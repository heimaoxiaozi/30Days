using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ThirtyNights
{
    /// <summary>
    /// 试玩版界面：全部用代码搭，不需要在场景里摆任何东西。
    /// 打开任何场景按 Play，它都会自己出现。正式版再换成设计稿里的界面。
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

        // A 风格「都市霓虹恐怖」：近黑底、霓虹红、冷灰字
        static readonly Color Bg = new Color32(0x0B, 0x0D, 0x11, 0xFF);
        static readonly Color Panel = new Color32(0x12, 0x15, 0x1B, 0xFF);
        static readonly Color Line = new Color32(0x1F, 0x24, 0x30, 0xFF);
        static readonly Color Btn = new Color32(0x16, 0x1A, 0x22, 0xFF);
        static readonly Color BtnBorder = new Color32(0x2A, 0x31, 0x40, 0xFF);
        static readonly Color BtnOff = new Color32(0x10, 0x13, 0x18, 0xFF);
        static readonly Color Accent = new Color32(0xFF, 0x3B, 0x4E, 0xFF);
        static readonly Color TextMain = new Color32(0xE8, 0xEA, 0xEE, 0xFF);
        static readonly Color TextBody = new Color32(0xC9, 0xCE, 0xD8, 0xFF);
        static readonly Color TextDim = new Color32(0x8B, 0x93, 0xA3, 0xFF);
        const string AccentHex = "#FF3B4E", DimHex = "#8B93A3", OffHex = "#5D6575";

        GameManager gm;
        Font font;
        Text hudTop, hudPlace, hudStats, toast;
        Image toastBox;
        RectTransform hudRect, barRect, scrollRect;
        Image flashOverlay;
        RawImage titleBg;
        static readonly System.Collections.Generic.Dictionary<string, Texture2D> imgCache = new System.Collections.Generic.Dictionary<string, Texture2D>();
        static Texture2D gradTex;

        static Texture2D LoadImg(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (!imgCache.TryGetValue(name, out var t)) { t = Resources.Load<Texture2D>("Images/" + name); imgCache[name] = t; }
            return t;
        }

        /// <summary>页面顶部的图：地点是一条横幅，人物立绘高一点；下面渐变融进背景。</summary>
        void HeaderImage(string name, bool portrait)
        {
            var tex = LoadImg(name); if (tex == null) return;
            float w = Mathf.Max(600f, content.rect.width > 10 ? content.rect.width : 984f);
            float h = portrait ? 860f : 560f;
            var holder = new GameObject("HeaderImage", typeof(RectTransform), typeof(LayoutElement));
            holder.transform.SetParent(content, false);
            var le = holder.GetComponent<LayoutElement>(); le.minHeight = h; le.preferredHeight = h;
            var raw = new GameObject("Img", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            raw.transform.SetParent(holder.transform, false); Stretch(raw.rectTransform);
            raw.texture = tex; raw.raycastTarget = false;
            float imgAspect = (float)tex.width / tex.height, boxAspect = w / h;
            float uvH = Mathf.Min(1f, imgAspect / boxAspect);
            float y0 = portrait ? Mathf.Clamp01(0.92f - uvH) : Mathf.Clamp01(0.5f - uvH / 2f); // 立绘偏上（脸），地点取中间
            raw.uvRect = new Rect(0, y0, 1, uvH);
            if (gradTex == null)
            {
                gradTex = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int i = 0; i < 64; i++) { float a = Mathf.Clamp01(1f - i / 40f); gradTex.SetPixel(0, i, new Color(Bg.r, Bg.g, Bg.b, a * a)); }
                gradTex.Apply();
            }
            var g = new GameObject("Fade", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            g.transform.SetParent(holder.transform, false); Stretch(g.rectTransform); g.texture = gradTex; g.raycastTarget = false;
            var cg = holder.AddComponent<CanvasGroup>();
            var fi = holder.AddComponent<FadeIn>(); fi.group = cg; fi.time = 0.5f;
        }
        Page lastFlashed;
        Image[] tabBars;
        RectTransform content;
        ScrollRect scroll;
        Button[] tabs;
        float toastTime;
        CanvasScaler scaler;
        RectTransform safe, root;
        Vector2Int lastScreen;
        Rect lastSafe;

        // 宽高比超过这个值（例如平板 3:4）就改成「按高度缩放 + 中间一栏」，避免字变得太大
        const float TabletAspect = 0.62f;
        const float ColumnWidth = 1200f;

        void Start()
        {
            // 内置中文字体（网页版没有系统字体可以借，一定要自带）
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
            if (lastScreen.x != Screen.width || lastScreen.y != Screen.height || lastSafe != Screen.safeArea) ApplyResponsive();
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
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.matchWidthOrHeight = 0f;

            var bg = NewImage("Background", canvasGo.transform, Bg);
            Stretch(bg.rectTransform);

            // 安全区（刘海屏）
            safe = new GameObject("SafeArea", typeof(RectTransform)).GetComponent<RectTransform>();
            safe.SetParent(canvasGo.transform, false);

            // 内容栏：手机上铺满，平板上居中一栏
            Sfx.Init(gameObject);
            root = new GameObject("Root", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(safe, false);
            var colBg = NewImage("ColumnBg", root, Bg);
            Stretch(colBg.rectTransform);
            // 标题画面的背景大图
            titleBg = new GameObject("TitleBg", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            titleBg.transform.SetParent(root, false); Stretch(titleBg.rectTransform);
            titleBg.raycastTarget = false; titleBg.color = new Color(1, 1, 1, 0.55f); titleBg.enabled = false;
            ApplyResponsive();

            // 顶部状态栏
            var top = NewImage("HUD", root, Panel).rectTransform; hudRect = top;
            top.anchorMin = new Vector2(0, 1); top.anchorMax = new Vector2(1, 1);
            top.pivot = new Vector2(0.5f, 1); top.sizeDelta = new Vector2(0, 210); top.anchoredPosition = Vector2.zero;
            hudTop = NewText("Top", top, 54, TextMain, TextAnchor.UpperLeft);
            FX.AddGlow(hudTop, Accent, 0.5f);
            Place(hudTop.rectTransform, 48, 26, 48, 100);
            hudPlace = NewText("Place", top, 34, TextDim, TextAnchor.UpperRight);
            Place(hudPlace.rectTransform, 48, 40, 48, 100);
            hudStats = NewText("Stats", top, 31, TextDim, TextAnchor.UpperLeft);
            Place(hudStats.rectTransform, 48, 104, 48, 8);
            var hudLine = NewImage("Line", top, Line).rectTransform;
            hudLine.anchorMin = Vector2.zero; hudLine.anchorMax = new Vector2(1, 0); hudLine.pivot = new Vector2(0.5f, 0);
            hudLine.sizeDelta = new Vector2(0, 3); hudLine.anchoredPosition = Vector2.zero;

            // 底部分页
            var bar = NewImage("Tabs", root, Panel).rectTransform; barRect = bar;
            bar.anchorMin = Vector2.zero; bar.anchorMax = new Vector2(1, 0);
            bar.pivot = new Vector2(0.5f, 0); bar.sizeDelta = new Vector2(0, 170); bar.anchoredPosition = Vector2.zero;
            var hl = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.childForceExpandWidth = true; hl.childForceExpandHeight = true; hl.spacing = 0; hl.padding = new RectOffset(0, 0, 0, 0);
            var barLine = NewImage("Line", bar, Line).rectTransform;
            barLine.anchorMin = new Vector2(0, 1); barLine.anchorMax = Vector2.one; barLine.pivot = new Vector2(0.5f, 1);
            barLine.sizeDelta = new Vector2(0, 3); barLine.anchoredPosition = Vector2.zero;
            barLine.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            string[] names = { "剧情", "地图", "手机", "权柄", "背包" };
            tabs = new Button[names.Length];
            tabBars = new Image[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                tabs[i] = NewButton(bar, names[i], 38, () => gm.SelectTab((Tab)idx));
                tabs[i].GetComponent<Image>().color = Panel;
                var tb = NewImage("Active", tabs[i].transform, Accent).rectTransform;
                tb.anchorMin = new Vector2(0.15f, 1); tb.anchorMax = new Vector2(0.85f, 1); tb.pivot = new Vector2(0.5f, 1);
                tb.sizeDelta = new Vector2(0, 6); tb.anchoredPosition = Vector2.zero;
                tabBars[i] = tb.GetComponent<Image>();
            }

            // 中间内容（可滚动）
            var sv = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect), typeof(Image), typeof(Mask));
            sv.transform.SetParent(root, false);
            sv.GetComponent<Image>().color = new Color(0, 0, 0, 0.01f);
            sv.GetComponent<Mask>().showMaskGraphic = false;
            var svr = sv.GetComponent<RectTransform>(); scrollRect = svr;
            svr.anchorMin = Vector2.zero; svr.anchorMax = Vector2.one;
            svr.offsetMin = new Vector2(0, 170); svr.offsetMax = new Vector2(0, -210);
            scroll = sv.GetComponent<ScrollRect>();
            scroll.horizontal = false; scroll.scrollSensitivity = 40;

            content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(svr, false);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = content.offsetMax = Vector2.zero;
            var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(48, 48, 40, 80); vl.spacing = 22;
            vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content;

            // 提示：深色底的小框，浮在底部导航上面，不和按钮的字叠在一起
            toastBox = NewImage("ToastBox", root, new Color32(0x0C, 0x0E, 0x13, 0xF2));
            var tbr = toastBox.rectTransform;
            tbr.anchorMin = new Vector2(0, 0); tbr.anchorMax = new Vector2(1, 0); tbr.pivot = new Vector2(0.5f, 0);
            tbr.sizeDelta = new Vector2(-80, 0); tbr.anchoredPosition = new Vector2(0, 190);
            var tol = toastBox.gameObject.AddComponent<Outline>(); tol.effectColor = Accent; tol.effectDistance = new Vector2(2, -2);
            var tvl = toastBox.gameObject.AddComponent<VerticalLayoutGroup>(); tvl.padding = new RectOffset(30, 30, 20, 20); tvl.childControlHeight = true; tvl.childControlWidth = true;
            var tcf = toastBox.gameObject.AddComponent<ContentSizeFitter>(); tcf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            toast = NewText("Toast", toastBox.transform, 34, new Color32(0xFF, 0xD5, 0xDA, 0xFF), TextAnchor.MiddleCenter);
            toast.lineSpacing = 1.2f;
            toastBox.raycastTarget = false;
            toastBox.gameObject.SetActive(false);

            // 全屏闪光（广播、被找上门时闪一下红光）
            flashOverlay = NewImage("Flash", root, new Color(1, 0.23f, 0.3f, 0));
            Stretch(flashOverlay.rectTransform);
            flashOverlay.raycastTarget = false;
            flashOverlay.enabled = false;
        }

        void ApplyResponsive()
        {
            lastScreen = new Vector2Int(Screen.width, Screen.height);
            lastSafe = Screen.safeArea;
            if (safe == null || Screen.width == 0 || Screen.height == 0) return;

            var sa = Screen.safeArea;
            safe.anchorMin = new Vector2(sa.xMin / Screen.width, sa.yMin / Screen.height);
            safe.anchorMax = new Vector2(sa.xMax / Screen.width, sa.yMax / Screen.height);
            safe.offsetMin = safe.offsetMax = Vector2.zero;

            bool tablet = (float)Screen.width / Screen.height > TabletAspect;
            scaler.matchWidthOrHeight = tablet ? 1f : 0f;
            if (tablet)
            {
                root.anchorMin = new Vector2(0.5f, 0f); root.anchorMax = new Vector2(0.5f, 1f);
                root.pivot = new Vector2(0.5f, 0.5f);
                root.sizeDelta = new Vector2(ColumnWidth, 0f); root.anchoredPosition = Vector2.zero;
            }
            else Stretch(root);
        }

        // ---------------- 画面 ----------------

        void Render()
        {
            foreach (Transform c in content) { c.gameObject.SetActive(false); Destroy(c.gameObject); }
            var s = gm.S;
            bool title = s == null;
            hudRect.gameObject.SetActive(!title);
            barRect.gameObject.SetActive(!title);
            scrollRect.offsetMin = new Vector2(0, title ? 0 : 170);
            scrollRect.offsetMax = new Vector2(0, title ? 0 : -210);
            titleBg.enabled = title;
            if (title && titleBg.texture == null) titleBg.texture = LoadImg("title_main");
            if (title) { RenderTitle(gm.Current); Canvas.ForceUpdateCanvases(); scroll.verticalNormalizedPosition = 1f; return; }

            if (s != null)
            {
                hudTop.text = $"<b>第 {s.night} 夜</b>  <color={AccentHex}>{s.Clock}</color>";
                hudPlace.text = (string.IsNullOrEmpty(s.place) ? s.district : $"{s.district} · {s.place}") + $" · {s.weather}";
                string lamps = new string('●', Mathf.Max(0, s.lamps)) + new string('○', Mathf.Max(0, 3 - s.lamps));
                string v(int x) => $"<color=#E8EAEE>{x}</color>";
                var (bh, bm) = gm.NextBroadcast();
                string cd = bm >= 60 ? $"{bm / 60} 小时 {bm % 60:00} 分" : $"{bm} 分钟";
                string bc = bm <= 60 ? AccentHex : "#FFC857";
                hudStats.text = $"体力 {v(s.stamina)}　理智 {v(s.sanity)}" + (s.ghost > 0 ? $"　鬼化 <color=#E8EAEE>{s.ghost:0}%</color>" : "") +
                                (s.exposure > 0 ? $"　暴露 {v(s.exposure)}" : "") + (s.wounds > 0 ? $"　<color=#FF5A6A>伤势 {s.wounds}/4</color>" : "") + $"　{gm.SearchShort()}\n" +
                                $"魂灯 <color=#FFB84D>{lamps}</color>　RM <color=#5EE3A1>{s.ringgit}</color>　<color={bc}>下次广播 {bh:00}:00 · 还有 {cd}</color>";
            }
            else { hudTop.text = "<b>三十夜</b>"; hudPlace.text = "终夜通告 · 吉隆坡"; hudStats.text = ""; }

            for (int i = 0; i < tabs.Length; i++)
            {
                bool on = (int)gm.CurrentTab == i;
                tabBars[i].enabled = on;
                var t = tabs[i].GetComponentInChildren<Text>();
                t.color = on ? Accent : TextDim;
                t.fontStyle = on ? FontStyle.Bold : FontStyle.Normal;
            }

            switch (gm.CurrentTab)
            {
                case Tab.Story: RenderPage(gm.Current); break;
                case Tab.Map: RenderMap(); break;
                case Tab.Phone: RenderPhone(); break;
                case Tab.Ability: RenderAbilities(); break;
                case Tab.Bag: RenderBag(); break;
            }

            if (!string.IsNullOrEmpty(gm.Toast))
            {
                toast.text = Nb(gm.Toast); toastBox.gameObject.SetActive(true); toastBox.transform.SetAsLastSibling(); toastTime = Time.time + 3f; gm.Toast = null;
            }
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = 1f;
            // 回到同一个地点（做完一个选项、按了继续）：直接跳到选项那里，不用再滑下去
            var cur = gm.Current;
            if (gm.CurrentTab == Tab.Story && cur != null && !cur.Blocking && choicesAnchor != null)
            {
                string key = cur.Title;
                if (key == lastHubKey) { LayoutRebuilder.ForceRebuildLayoutImmediate(content); ScrollTo(choicesAnchor, 220f); }
                lastHubKey = key;
            }
        }

        RectTransform choicesAnchor; string lastHubKey;

        /// <summary>把某个元素卷到画面上方（留一点空间给上面的文字）。</summary>
        void ScrollTo(RectTransform target, float margin)
        {
            var viewport = scroll.viewport != null ? scroll.viewport : (RectTransform)scroll.transform;
            float contentH = content.rect.height, viewH = viewport.rect.height;
            if (contentH <= viewH) return;
            float y = -target.localPosition.y - target.rect.height * (1f - target.pivot.y) - margin;
            scroll.verticalNormalizedPosition = Mathf.Clamp01(1f - y / (contentH - viewH));
        }

        void RenderPage(Page p)
        {
            if (p == null) return;
            bool hasNotice = p.Body != null && (p.Body.Contains("【终夜通告】") || p.Body.Contains("【特别事务署公告】"));
            if (!hasNotice && gm.S != null && gm.S.doneScenes.Contains("prologue")) Ticker();
            if (!string.IsNullOrEmpty(p.Image)) HeaderImage(p.Image, p.Portrait);
            if (!string.IsNullOrEmpty(p.Title)) Title(p.Title);
            if (p.Fight != null) FightHud(p.Fight, p);

            // 正文：一般段落照常显示，「【终夜通告】」「【特别事务署公告】」开头的行做成通告框
            var block = new System.Text.StringBuilder();
            foreach (var line in (p.Body ?? "").Split('\n'))
            {
                bool notice = line.StartsWith("【终夜通告】") || line.StartsWith("【特别事务署公告】");
                bool trend = line.StartsWith("热搜第");
                bool strong = line.StartsWith("!!");
                if (notice || trend || strong)
                {
                    if (block.ToString().Trim().Length > 0) Body(block.ToString().Trim('\n'));
                    block.Clear();
                    if (notice) Notice(line, pinned: false);
                    else if (trend) Trend(line);
                    else Strong(line.Substring(2).Trim());
                }
                else block.Append(line).Append('\n');
            }
            if (block.ToString().Trim().Length > 0) Body(block.ToString().Trim('\n'));

            if (!string.IsNullOrEmpty(p.Status)) StatusPanel(p.Status);

            // 选项开始的位置（回到同一个地点时直接跳到这里）
            var anchorGo = new GameObject("ChoicesAnchor", typeof(RectTransform), typeof(LayoutElement));
            anchorGo.transform.SetParent(content, false); anchorGo.GetComponent<LayoutElement>().minHeight = 1;
            choicesAnchor = (RectTransform)anchorGo.transform;

            if (p.Choices.Any(c => c.Card != null)) CardHeader("三 支 香 · 选 一 个 权 柄");
            Transform gridRow = null; int inRow = 0;
            foreach (var c in p.Choices)
            {
                if (c.Style == "grid")
                {
                    if (gridRow == null || inRow >= 2)
                    {
                        var rowGo = new GameObject("GridRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
                        rowGo.transform.SetParent(content, false);
                        var hl = rowGo.GetComponent<HorizontalLayoutGroup>(); hl.spacing = 16; hl.childControlWidth = true; hl.childControlHeight = true; hl.childForceExpandWidth = true; hl.childForceExpandHeight = true;
                        gridRow = rowGo.transform; inRow = 0;
                    }
                    var gb = ChoiceButton(c, gridRow); inRow++;
                    var gt = gb.GetComponentInChildren<Text>(); gt.alignment = TextAnchor.MiddleCenter;
                    gb.GetComponent<LayoutElement>().minHeight = 150;
                    continue;
                }
                gridRow = null;
                if (c.Card != null) AbilityCard(c); else ChoiceButton(c);
            }

            PageSfx(p);

            // 有判定：先播命运条动画
            if (p.Roll != null && p != lastRolled) { lastRolled = p; PlayRoll(p.Roll); }
            if (p.Cast != null && p != lastCast) { lastCast = p; PlayCast(p.Cast); }

            // 广播和被找上门：整个画面闪一下红光、震一下
            if (p != lastFlashed && p.Title != null && (p.Title.EndsWith("广播") || p.Title == "有人找上门"))
            {
                lastFlashed = p;
                flashOverlay.enabled = true;
                var f = flashOverlay.gameObject.AddComponent<Flash>(); f.overlay = flashOverlay; f.shake = root;
#if UNITY_ANDROID && !UNITY_EDITOR
                Handheld.Vibrate();
#endif
            }
        }

        Page lastRolled, lastSfx, lastCast;

        /// <summary>发动权柄的全屏演出。颜色：侦察青、隐匿灰、位移血红、干扰控制红、叙事金；传说一律金色、时间较长。</summary>
        void PlayCast(CastInfo c)
        {
            Color col = c.rarity == "传说" ? new Color32(0xFF, 0xC8, 0x57, 0xFF)
                : c.type switch
                {
                    "侦察" => new Color32(0x4F, 0xE0, 0xF0, 0xFF),
                    "隐匿" => new Color32(0xA9, 0xB4, 0xC2, 0xFF),
                    "叙事" => new Color32(0xFF, 0xC8, 0x57, 0xFF),
                    _ => new Color32(0xFF, 0x3B, 0x4E, 0xFF),
                };
            var ov = NewImage("Cast", root, new Color(0.02f, 0.02f, 0.03f, 0.88f));
            Stretch(ov.rectTransform);
            var group = ov.gameObject.AddComponent<CanvasGroup>();
            var btn = ov.gameObject.AddComponent<Button>(); btn.transition = Selectable.Transition.None;

            RectTransform Center(Graphic gph, Vector2 size, Vector2 pos)
            {
                var r = gph.rectTransform; r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f); r.sizeDelta = size; r.anchoredPosition = pos; gph.raycastTarget = false; return r;
            }
            // 光晕
            var halo = NewImage("Halo", ov.transform, new Color(col.r, col.g, col.b, 0.35f)); halo.sprite = FX.Glow; Center(halo, new Vector2(900, 900), new Vector2(0, 40));
            // 符文圈
            var ringGo = new GameObject("Ring", typeof(RectTransform)); ringGo.transform.SetParent(ov.transform, false);
            var ring = (RectTransform)ringGo.transform; ring.anchorMin = ring.anchorMax = new Vector2(0.5f, 0.5f); ring.sizeDelta = new Vector2(10, 10); ring.anchoredPosition = new Vector2(0, 40);
            var circ = NewImage("Circle", ring, new Color(col.r, col.g, col.b, 0.5f)); circ.sprite = FX.Circle; Center(circ, new Vector2(620, 620), Vector2.zero);
            var inner = NewImage("Inner", ring, new Color(0.02f, 0.02f, 0.03f, 1f)); inner.sprite = FX.Circle; Center(inner, new Vector2(600, 600), Vector2.zero);
            var runes = new RectTransform[16];
            for (int i = 0; i < 16; i++)
            {
                var r = NewImage("Rune", ring, col); float ang = i * Mathf.PI * 2f / 16f;
                var rt = Center(r, new Vector2(i % 2 == 0 ? 10 : 6, i % 3 == 0 ? 70 : 40), new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 340f);
                rt.localRotation = Quaternion.Euler(0, 0, ang * Mathf.Rad2Deg + 90f); runes[i] = rt;
            }
            // 名字和效果
            var title = NewText("CastName", ov.transform, 84, Color.white, TextAnchor.MiddleCenter);
            Center(title, new Vector2(1000, 140), new Vector2(0, 40)); title.text = $"<b>【{Nb(c.name)}】</b>"; FX.AddGlow(title, col, 1f);
            var sub = NewText("CastSub", ov.transform, 34, new Color(col.r, col.g, col.b, 0f), TextAnchor.UpperCenter);
            Center(sub, new Vector2(860, 200), new Vector2(0, -110)); sub.text = NbTags(c.effect ?? "");

            var co = ov.gameObject.AddComponent<CastOverlay>();
            co.group = group; co.ring = ring; co.shake = root; co.title = title; co.sub = sub; co.color = col; co.type = c.rarity == "传说" ? "叙事" : c.type; co.lowSanity = c.lowSanity;
            co.duration = c.rarity == "传说" ? 1.2f : c.fast ? 0.45f : 0.8f;
            co.runes = runes;
            switch (co.type)
            {
                case "侦察":
                    var eye = NewImage("Eye", ov.transform, new Color(col.r, col.g, col.b, 0.55f)); eye.sprite = FX.Glow; Center(eye, new Vector2(420, 420), new Vector2(0, 40)); co.eye = eye;
                    var sc = NewImage("Scan", ov.transform, new Color(col.r, col.g, col.b, 0.35f)); co.scan = Center(sc, new Vector2(1400, 6), new Vector2(0, 700));
                    break;
                case "位移":
                    co.streaks = new RectTransform[7];
                    for (int i = 0; i < 7; i++) { var st = NewImage("Streak", ov.transform, new Color(col.r, col.g, col.b, 0.25f + 0.05f * i)); co.streaks[i] = Center(st, new Vector2(420, 4 + i % 3 * 3), new Vector2(-900, -420 + i * 140)); }
                    break;
                case "干扰控制":
                    co.noise = new Image[10];
                    for (int i = 0; i < 10; i++) { var n = NewImage("Noise", ov.transform, new Color(1, 1, 1, 0.12f + 0.06f * (i % 3))); Center(n, new Vector2(1400, 3 + i % 4 * 4), Vector2.zero); n.enabled = false; co.noise[i] = n; }
                    break;
                case "隐匿": break;
                default:
                    co.smoke = new RectTransform[6];
                    for (int i = 0; i < 6; i++) { var sm = NewImage("Smoke", ov.transform, new Color(col.r, col.g, col.b, 0.18f)); sm.sprite = FX.Glow; co.smoke[i] = Center(sm, new Vector2(260, 260), new Vector2(0, -500)); }
                    break;
            }
            btn.onClick.AddListener(co.Skip);
            ov.transform.SetAsLastSibling();
            Sfx.Play("glitch", 0.7f); Sfx.Play("drone", 0.35f);
        }

        /// <summary>状态框：目标、搜查、热度、天气放在一个有边框的深色框里，不会跟剧情正文混在一起。</summary>
        // ---------------- 对峙面板 ----------------

        Page lastFightHud;

        static Color IntentColor(string k) => k switch
        {
            "攻击" => new Color32(0xFF, 0x5A, 0x6A, 0xFF),
            "重击" => new Color32(0xFF, 0x2A, 0x3A, 0xFF),
            "叫人" => new Color32(0xFF, 0xC8, 0x57, 0xFF),
            "拍摄" => new Color32(0x4F, 0xE0, 0xF0, 0xFF),
            "打赏刷屏" => new Color32(0x4F, 0xE0, 0xF0, 0xFF),
            "抓人" => new Color32(0xFF, 0x9A, 0x4D, 0xFF),
            "麻袋" => new Color32(0xFF, 0x9A, 0x4D, 0xFF),
            "犹豫" => new Color32(0x9A, 0xA5, 0xB1, 0xFF),
            "空" => new Color32(0x5E, 0xE3, 0xA1, 0xFF),
            _ => new Color32(0xB3, 0x6B, 0xFF, 0xFF),
        };

        static string IntentWord(string k) => k switch
        {
            "攻击" => "要动手", "重击" => "要下重手", "叫人" => "要叫人", "拍摄" => "在拍你", "打赏刷屏" => "在直播",
            "抓人" => "要抓你", "麻袋" => "要套你", "犹豫" => "在犹豫", "空" => "找不到你", "铜钱阵" => "要封你的权柄", "放狗" => "要放狗", _ => "在盯着你",
        };

        RectTransform MiniBar(Transform parent, string label, float ratio, Color col, string value)
        {
            var go = new GameObject("Mini", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var vl = go.GetComponent<VerticalLayoutGroup>(); vl.spacing = 6; vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            var t = NewText("L", go.transform, 28, TextDim, TextAnchor.MiddleLeft); t.text = $"{label}  <color=#{ColorUtility.ToHtmlStringRGB(col)}><b>{value}</b></color>";
            var bg = NewImage("Bg", go.transform, new Color(1, 1, 1, 0.08f)); bg.gameObject.AddComponent<LayoutElement>().minHeight = 14;
            var fill = NewImage("Fill", bg.transform, col); var fr = fill.rectTransform;
            fr.anchorMin = Vector2.zero; fr.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1); fr.offsetMin = fr.offsetMax = Vector2.zero;
            return (RectTransform)go.transform;
        }

        void FightHud(FightView v, Page p)
        {
            bool fresh = p != lastFightHud; lastFightHud = p;
            var box = NewImage("FightHud", content, new Color32(0x14, 0x0E, 0x12, 0xFF));
            var vl = box.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(32, 32, 24, 26); vl.spacing = 14; vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            var ol = box.gameObject.AddComponent<Outline>(); ol.effectColor = new Color32(0x5A, 0x1E, 0x28, 0xFF); ol.effectDistance = new Vector2(3, -3);

            // 敌人：名字 + 气势条
            var name = NewText("Foe", box.transform, 40, new Color32(0xFF, 0x6A, 0x6A, 0xFF), TextAnchor.MiddleLeft);
            name.text = $"<b>{Nb(v.foe)}</b>　<size={Sz(28)}><color={DimHex}>第 {v.round} 回合</color></size>" + (v.phase2 ? $"　<size={Sz(28)}><color=#FF2A3A><b>第二阶段</b></color></size>" : "");
            var barBg = NewImage("WillBg", box.transform, new Color32(0x3A, 0x10, 0x16, 0xFF));
            barBg.gameObject.AddComponent<LayoutElement>().minHeight = 40;
            float from = v.maxWill > 0 ? Mathf.Clamp01((float)v.prevWill / v.maxWill) : 0, to = v.maxWill > 0 ? Mathf.Clamp01((float)v.will / v.maxWill) : 0;
            var lag = NewImage("Lag", barBg.transform, new Color(1f, 0.9f, 0.9f, 0.85f)); var lr = lag.rectTransform;
            lr.anchorMin = Vector2.zero; lr.anchorMax = new Vector2(fresh ? from : to, 1); lr.offsetMin = lr.offsetMax = Vector2.zero;
            var fill = NewImage("Will", barBg.transform, new Color32(0xE0, 0x2A, 0x3C, 0xFF)); var fr = fill.rectTransform;
            fr.anchorMin = Vector2.zero; fr.anchorMax = new Vector2(to, 1); fr.offsetMin = fr.offsetMax = Vector2.zero;
            if (fresh && from > to) { var bt = lag.gameObject.AddComponent<BarTween>(); bt.bar = lr; bt.from = from; bt.to = to; bt.delay = 0.35f; bt.duration = 0.5f; }
            var wl = NewText("WillText", barBg.transform, 26, Color.white, TextAnchor.MiddleCenter); Stretch(wl.rectTransform);
            wl.text = $"<b>气势 {v.will} / {v.maxWill}</b>";
            if (fresh && v.prevWill > v.will)
            {
                var pop = NewText("Dmg", barBg.transform, 46, new Color32(0xFF, 0xE0, 0x70, 0xFF), TextAnchor.MiddleRight);
                var prr = pop.rectTransform; Stretch(prr); prr.offsetMax = new Vector2(-12, 0);
                pop.text = $"<b>-{v.prevWill - v.will}</b>"; pop.gameObject.AddComponent<FloatUp>();
            }

            // 意图
            var ic = IntentColor(v.intentKind);
            var ib = NewImage("Intent", box.transform, new Color(ic.r, ic.g, ic.b, 0.14f));
            var ivl = ib.gameObject.AddComponent<VerticalLayoutGroup>(); ivl.padding = new RectOffset(24, 24, 16, 18); ivl.spacing = 6; ivl.childControlHeight = true; ivl.childControlWidth = true; ivl.childForceExpandHeight = false;
            var iol = ib.gameObject.AddComponent<Outline>(); iol.effectColor = ic; iol.effectDistance = new Vector2(2, -2);
            var head = NewText("IntentHead", ib.transform, 30, ic, TextAnchor.MiddleLeft);
            head.text = $"<b>他下一步：{IntentWord(v.intentKind)}</b>" + (v.scouted ? "　<color=#B36BFF>（看穿）</color>" : v.fake ? "　<color=#B36BFF>（不一定是真的）</color>" : "");
            var it = NewText("IntentText", ib.transform, 34, TextBody, TextAnchor.MiddleLeft); it.text = NbTags(v.intentText);
            if (v.fake) { var pu = ib.gameObject.AddComponent<Pulse>(); pu.target = iol; pu.color = new Color32(0xB3, 0x6B, 0xFF, 0xFF); pu.speed = 6f; pu.min = 0.1f; pu.max = 1f; }
            else if (v.intentKind == "重击" || v.intentKind == "麻袋") { var pu = ib.gameObject.AddComponent<Pulse>(); pu.target = iol; pu.color = ic; pu.speed = 3f; pu.min = 0.3f; pu.max = 1f; }
            if (v.sealedNow || v.counter)
            {
                var note = NewText("Note", box.transform, 30, TextBody, TextAnchor.MiddleLeft);
                note.text = (v.sealedNow ? "<color=#FF5A6A>铜钱阵压着你：这一回合不能发动权柄。</color>" : "") + (v.sealedNow && v.counter ? "\n" : "") +
                            (v.counter ? "<color=#5EE3A1><b>你看破了他：这一回合反击必中。</b></color>" : "");
            }

            // 你
            var row = new GameObject("You", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(box.transform, false);
            var hl = row.GetComponent<HorizontalLayoutGroup>(); hl.spacing = 22; hl.childControlWidth = true; hl.childControlHeight = true; hl.childForceExpandWidth = true;
            string pips = "";
            for (int i = 0; i < 4; i++) pips += i < v.wounds ? "<color=#FF3B4E>■</color>" : "<color=#3A4150>□</color>";
            var wt = NewText("Wounds", row.transform, 28, TextDim, TextAnchor.MiddleLeft); wt.text = $"伤势\n<size={Sz(40)}>{pips}</size>";
            wt.gameObject.AddComponent<LayoutElement>().preferredWidth = 200;
            MiniBar(row.transform, "体力", v.stamina / 100f, new Color32(0x5E, 0xE3, 0xA1, 0xFF), v.stamina.ToString());
            MiniBar(row.transform, "理智", v.sanity / 100f, v.sanity < 25 ? (Color)new Color32(0xB3, 0x6B, 0xFF, 0xFF) : (Color)new Color32(0x4F, 0xA8, 0xF0, 0xFF), v.sanity.ToString());

            // 刚受伤：画面闪红
            if (fresh && v.wounds > v.prevWounds)
            {
                flashOverlay.enabled = true;
                var f = flashOverlay.gameObject.AddComponent<Flash>(); f.overlay = flashOverlay; f.shake = root;
            }
        }

        void StatusPanel(string text)
        {
            var box = NewImage("Status", content, new Color32(0x12, 0x15, 0x1B, 0xFF));
            var vl = box.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(34, 30, 22, 24); vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            var ol = box.gameObject.AddComponent<Outline>(); ol.effectColor = new Color32(0x2A, 0x31, 0x40, 0xFF); ol.effectDistance = new Vector2(2, -2);
            var bar = NewImage("Edge", box.transform, Accent);
            var br = bar.rectTransform; br.anchorMin = new Vector2(0, 0); br.anchorMax = new Vector2(0, 1); br.pivot = new Vector2(0, 0.5f);
            br.sizeDelta = new Vector2(6, 0); br.anchoredPosition = Vector2.zero;
            bar.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var t = NewText("StatusText", box.transform, 36, TextBody, TextAnchor.UpperLeft);
            t.lineSpacing = 1.25f; t.text = NbTags(text);
        }

        /// <summary>每个新页面配一个声音；雨和心跳按情况开关。</summary>
        void PageSfx(Page p)
        {
            var s = gm.S;
            if (s != null) Sfx.SetRain(s.Raining);
            string t = p.Title ?? "", b = p.Body ?? "";
            bool fight = t.StartsWith("对峙 ·") && t.Contains("回合");
            Sfx.SetHeart(fight || t == "有人找上门" || (s != null && s.search >= 85f));
            if (p == lastSfx) return;
            lastSfx = p;
            if (t.EndsWith("广播")) Sfx.Play("broadcast", 0.8f);
            else if (t == "有人找上门") Sfx.Play("knock_door");
            else if (t == "……") Sfx.Play(b.Contains("门") || b.Contains("脚步") ? "knock_metal" : "breath", 0.8f);
            else if (t == "幻觉") Sfx.Play("drone");
            else if (t.Contains("来电")) Sfx.Play("phone_ring", 0.7f);
            else if (t.Contains("存活奖励") || t.Contains("预付款")) Sfx.Play("vibrate", 0.7f);
            else if (t.Contains("魂灯") || t.Contains("一切结束")) { Sfx.Play("fall"); Sfx.Play("drone", 0.7f); }
            else if (t.Contains("鬼之权柄") || t.Contains("觉醒")) Sfx.Play("windchime", 0.6f);
            else if (fight || t.StartsWith("对峙 ·"))
            {
                if (b.Contains("抓起")) Sfx.Play("wood_break");
                if (b.Contains("伤势 +")) { Sfx.Play("hit_dull"); Sfx.Play("grunt", 0.6f); }
                else if (b.Contains("打中") || b.Contains("砸过去") || b.Contains("推开")) Sfx.Play("hit_sharp");
                if (t.Contains("赢了")) Sfx.Play("fall", 0.7f);
            }
            else if (s != null && s.place == "阿嫲的香烛店") Sfx.Play("windchime", 0.5f);
            if (b.Contains("镜") && b.Contains("碎")) Sfx.Play("glass", 0.7f);
        }

        void PlayRoll(RollInfo r)
        {
            var ov = NewImage("Roll", root, new Color(0.03f, 0.035f, 0.05f, 1f)); // 不透明：动画没完之前看不到下面的结果
            Stretch(ov.rectTransform);
            var group = ov.gameObject.AddComponent<CanvasGroup>();
            var btn = ov.gameObject.AddComponent<Button>(); btn.transition = Selectable.Transition.None;

            var flash = NewImage("RollFlash", ov.transform, new Color(0, 0, 0, 0)); Stretch(flash.rectTransform); flash.raycastTarget = false;

            var label = NewText("RollLabel", ov.transform, 38, TextBody, TextAnchor.MiddleCenter);
            var lr = label.rectTransform; lr.anchorMin = lr.anchorMax = new Vector2(0.5f, 0.5f); lr.sizeDelta = new Vector2(900, 70); lr.anchoredPosition = new Vector2(0, 170);
            label.text = $"{Nb(r.what)}　·　成功率 {r.chance}%";

            const float W = 800f, H = 46f;
            var bar = NewImage("RollBar", ov.transform, new Color32(0x7A, 0x1E, 0x28, 0xFF));
            var br = bar.rectTransform; br.anchorMin = br.anchorMax = new Vector2(0.5f, 0.5f); br.sizeDelta = new Vector2(W, H); br.anchoredPosition = new Vector2(0, 60);
            var green = NewImage("Green", bar.transform, new Color32(0x2E, 0x9E, 0x62, 0xFF));
            var gr = green.rectTransform; gr.anchorMin = new Vector2(0, 0); gr.anchorMax = new Vector2(r.chance / 100f, 1); gr.offsetMin = gr.offsetMax = Vector2.zero;
            var bol = bar.gameObject.AddComponent<Outline>(); bol.effectColor = new Color(1, 1, 1, 0.25f); bol.effectDistance = new Vector2(2, -2);

            var needle = NewImage("Needle", bar.transform, Color.white);
            var nr = needle.rectTransform; nr.anchorMin = nr.anchorMax = new Vector2(0, 0.5f); nr.pivot = new Vector2(0.5f, 0.5f); nr.sizeDelta = new Vector2(8, H + 40);
            var nol = needle.gameObject.AddComponent<Outline>(); nol.effectColor = new Color(1, 1, 1, 0.5f); nol.effectDistance = new Vector2(3, -3);

            var res = NewText("RollResult", ov.transform, 76, Color.white, TextAnchor.MiddleCenter);
            var rr = res.rectTransform; rr.anchorMin = rr.anchorMax = new Vector2(0.5f, 0.5f); rr.sizeDelta = new Vector2(900, 120); rr.anchoredPosition = new Vector2(0, -60);
            FX.AddGlow(res, new Color(1, 1, 1, 0.35f));

            var hint = NewText("RollHint", ov.transform, 26, TextDim, TextAnchor.MiddleCenter);
            var hr = hint.rectTransform; hr.anchorMin = hr.anchorMax = new Vector2(0.5f, 0.5f); hr.sizeDelta = new Vector2(900, 50); hr.anchoredPosition = new Vector2(0, -170);
            hint.text = "点一下跳过";

            var ro = ov.gameObject.AddComponent<RollOverlay>();
            ro.bar = br; ro.needle = nr; ro.shake = root; ro.flash = flash; ro.result = res; ro.group = group;
            ro.ok = r.ok; ro.duration = r.fast ? 0.8f : 1.5f;
            // 指针停的位置：成功落在绿段里，失败落在红段里
            float c = Mathf.Clamp(r.chance, 1, 99) / 100f;
            ro.target = r.ok ? Random.Range(0.03f, Mathf.Max(0.04f, c - 0.02f)) : Random.Range(Mathf.Min(c + 0.02f, 0.96f), 0.97f);
            btn.onClick.AddListener(ro.Skip);
            ov.transform.SetAsLastSibling();
        }

        // ---------------- 标题画面 ----------------

        void RenderTitle(Page p)
        {
            if (p == null) return;
            var spacer = new GameObject("Space", typeof(RectTransform), typeof(LayoutElement));
            spacer.transform.SetParent(content, false); spacer.GetComponent<LayoutElement>().minHeight = 120;

            // 月亮：一圈红色光晕 + 柔边的白月
            var moonBox = new GameObject("Moon", typeof(RectTransform), typeof(LayoutElement)).GetComponent<RectTransform>();
            moonBox.SetParent(content, false); moonBox.GetComponent<LayoutElement>().minHeight = 520;
            var halo = NewImage("Halo", moonBox, new Color(1f, 0.23f, 0.3f, 0.55f)); halo.sprite = FX.Glow;
            halo.rectTransform.sizeDelta = new Vector2(760, 760); halo.raycastTarget = false;
            var pulse = halo.gameObject.AddComponent<HaloPulse>(); pulse.img = halo;
            halo.color = new Color(1f, 0.23f, 0.3f, 0.25f); // 背景照片里已经有月亮，这里只留一点红光

            var t = NewText("Title", content, 150, TextMain, TextAnchor.MiddleCenter);
            t.text = "<b>三 十 夜</b>"; FX.AddGlow(t, Accent, 1f);
            var sub = NewText("Sub", content, 38, TextDim, TextAnchor.MiddleCenter);
            sub.text = Nb("终 夜 通 告 · 吉 隆 坡");
            var gap = new GameObject("Space", typeof(RectTransform), typeof(LayoutElement));
            gap.transform.SetParent(content, false); gap.GetComponent<LayoutElement>().minHeight = 60;

            bool first = true;
            foreach (var c in p.Choices) { var b = ChoiceButton(c); if (first) Highlight(b); first = false; }

            var footBox = NewImage("FootBox", content, new Color32(0x0C, 0x0E, 0x13, 0xD8));
            var fvl = footBox.gameObject.AddComponent<VerticalLayoutGroup>(); fvl.padding = new RectOffset(28, 28, 18, 20); fvl.childControlHeight = true; fvl.childControlWidth = true;
            var foot = NewText("Foot", footBox.transform, 30, new Color32(0xB8, 0xBE, 0xC9, 0xFF), TextAnchor.UpperCenter);
            foot.text = Nb("每个选择都会花掉游戏里的时间。6:00、12:00、18:00 广播你在哪个区。每次选择后自动存档，不能回档。");
            foot.lineSpacing = 1.3f;
        }

        void Highlight(Button b)
        {
            var ol = b.GetComponent<Outline>(); ol.effectColor = Accent;
            var pu = b.gameObject.AddComponent<Pulse>(); pu.target = ol; pu.color = Accent; pu.min = 0.55f; pu.max = 1f;
        }

        // ---------------- 通告框 ----------------

        /// <summary>
        /// 终夜通告：红框、扫描线、打字机、故障闪烁（来源不明的系统）。
        /// 特别事务署公告：冷蓝框、淡入，没有故障（官方、冷静）。
        /// pinned = 固定在剧情页顶部的小通告，不打字。
        /// </summary>
        /// <summary>每页顶部一条细的通告提示（不再每页放整段通告，免得挤满画面）。</summary>
        void Ticker()
        {
            var s = gm.S;
            var box = NewImage("Ticker", content, new Color32(0x1C, 0x0D, 0x12, 0xFF));
            var hl = box.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.padding = new RectOffset(24, 24, 12, 12); hl.childControlHeight = true; hl.childControlWidth = true; hl.childForceExpandWidth = true;
            var ol = box.gameObject.AddComponent<Outline>(); ol.effectColor = new Color(Accent.r, Accent.g, Accent.b, 0.6f); ol.effectDistance = new Vector2(2, -2);
            var t = NewText("TickerText", box.transform, 28, new Color32(0xFF, 0xD5, 0xDA, 0xFF), TextAnchor.MiddleLeft);
            t.text = Nb($"<color={AccentHex}><b>终夜通告</b></color>　距离月圆 {Mathf.Max(0, 30 - s.night)} 夜　继承物估值 {s.PoolText}");
        }

        void Notice(string line, bool pinned)
        {
            bool gov = line.StartsWith("【特别事务署");
            int close = line.IndexOf('】');
            string body = close > 0 ? line.Substring(close + 1).Trim() : line;
            Color col = gov ? (Color)new Color32(0x6F, 0xA8, 0xFF, 0xFF) : Accent;

            var box = NewImage("Notice", content, gov ? (Color)new Color32(0x0E, 0x15, 0x22, 0xFF) : new Color32(0x1C, 0x0D, 0x12, 0xFF));
            box.gameObject.AddComponent<RectMask2D>();
            var vl = box.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = pinned ? new RectOffset(28, 28, 16, 16) : new RectOffset(34, 34, 26, 30);
            vl.spacing = 8; vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            var ol = box.gameObject.AddComponent<Outline>(); ol.effectColor = col; ol.effectDistance = new Vector2(3, -3);
            var pu = box.gameObject.AddComponent<Pulse>(); pu.target = ol; pu.color = col; pu.speed = gov ? 1.2f : 2.6f;

            var head = NewText("Head", box.transform, pinned ? 24 : 27, col, TextAnchor.UpperLeft);
            head.text = Nb(gov ? "■ 特别事务署 · 正式公告" : (pinned ? "SYSTEM NOTICE · 无法关闭" : "SYSTEM NOTICE · 来源：未知 · 无法关闭"));

            var txt = NewText("Body", box.transform, pinned ? 31 : 40, gov ? (Color)new Color32(0xDC, 0xE8, 0xFF, 0xFF) : new Color32(0xFF, 0xD5, 0xDA, 0xFF), TextAnchor.UpperLeft);
            txt.lineSpacing = 1.3f;
            string shown = Nb(body);
            txt.text = shown;

            if (gov)
            {
                var cg = box.gameObject.AddComponent<CanvasGroup>();
                var fi = box.gameObject.AddComponent<FadeIn>(); fi.group = cg; fi.move = box.rectTransform; fi.time = 0.6f;
                return;
            }

            // 红、青两层残影（故障时才出现）
            Text Ghost(Color c)
            {
                var g = NewText("Ghost", txt.transform, txt.fontSize, c, TextAnchor.UpperLeft);
                g.lineSpacing = txt.lineSpacing; g.text = shown; Stretch(g.rectTransform); g.enabled = false;
                return g;
            }
            var gl = txt.gameObject.AddComponent<Glitch>();
            gl.body = txt.rectTransform; gl.src = txt;
            gl.red = Ghost(new Color(1f, 0.15f, 0.25f, 0.6f)); gl.cyan = Ghost(new Color(0.25f, 0.9f, 1f, 0.5f));
            if (pinned) { gl.minGap = 5f; gl.maxGap = 11f; }

            // 扫描线
            var bar = NewImage("Scan", box.transform, new Color(col.r, col.g, col.b, 0.07f)).rectTransform;
            bar.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            bar.anchorMin = new Vector2(0, 1); bar.anchorMax = new Vector2(1, 1); bar.pivot = new Vector2(0.5f, 1); bar.sizeDelta = new Vector2(0, 2);
            var sl = box.gameObject.AddComponent<ScanLine>(); sl.bar = bar;

            if (!pinned)
            {
                var tw = txt.gameObject.AddComponent<Typewriter>(); tw.text = txt; tw.full = shown;
            }
        }

        /// <summary>中文段落里的半角空格换成不断行空格，避免「Bangsar / South」「24 / 小时」这样断开。</summary>
        static string Nb(string t) => string.IsNullOrEmpty(t) ? t : t.Replace(' ', '\u00A0');

        void RenderMap()
        {
            var s = gm.S;
            Title(GameData.IsOutstation(s.district) ? $"地图 · 你在{s.district}" : "地图 · 吉隆坡");
            Body("搭 Grab：隔壁区 30 分钟，其他区 1 小时，巴生港和甲洞森林 1.5 小时。热度高的区，广播后容易被找上门。\n" +
                 $"<color=#E8C07D>全城最低热度 {s.HeatFloor}：通告让所有人都在找你，再怎么躲也降不到这以下。越到后面、估值越高，底线越高。</color>");
            foreach (var d in GameData.Districts)
            {
                string dd = d; int h = s.GetHeat(d);
                bool here = d == s.district;
                float th = here ? 0 : gm.GrabHours(d);
                string dot = here ? $"<color={AccentHex}>●</color>" : $"<color={OffHex}>○</color>";
                bool fromOut = GameData.IsOutstation(s.district);
                var c = new Choice($"{dot}  {d}", () => gm.TravelTo(dd),
                    $"热度 {GameManager.HeatWord(h)} · {h}　" + (here ? "你在这里" : fromOut ? $"回吉隆坡 · 约 {GameData.TravelText(GameData.TravelHours(s.district, d))}" : $"搭 Grab {GameData.TravelText(th)}")) { Enabled = !here };
                ChoiceButton(c);
            }
            string lastState = "";
            foreach (var o in GameData.Outstations)
            {
                if (o.state != lastState) { CardHeader(o.state == GameData.Outstations[0].state ? "远 行 · 跨 州 · " + o.state : o.state); lastState = o.state; }
                string dd = o.name; int h = s.GetHeat(dd); bool here = dd == s.district;
                string dot = here ? $"<color={AccentHex}>●</color>" : $"<color={OffHex}>○</color>";
                ChoiceButton(new Choice($"{dot}  {o.name}", () => gm.TravelTo(dd),
                    here ? "你在这里" : $"约 {GameData.TravelText(GameData.TravelHours(s.district, dd))} · {o.note}") { Enabled = !here });
            }
        }

        void RenderPhone()
        {
            var s = gm.S;
            Title("手机");
            Body("<b>热搜</b>\n" + gm.TrendBoard() + "\n<color=#8B93A3>想看大家在说什么，在剧情页选「刷一下手机热搜」。</color>");
            Body("<b>记录</b>\n" + string.Join("\n", s.log.Skip(Mathf.Max(0, s.log.Count - 25)).Reverse()));
        }



        void RenderAbilities()
        {
            var s = gm.S;
            Title($"鬼之权柄（{s.abilities.Count}/{GameState.MaxAbilitySlots}）");
            if (s.abilities.Count == 0) Body("还没有权柄。第 2 夜零点会第一次三选一。");
            foreach (var id in s.abilities)
            {
                var a = GameData.Ability(id); if (a == null) continue;
                string aid = id;
                int left = gm.UsesLeft(a);
                string tm = GameManager.Timing(a);
                string blk = gm.AbilityBlock(a);
                ChoiceButton(new Choice($"使用【{a.Name}】（{a.Rarity} · {a.Type} · {tm}）", () => gm.UseAbility(aid),
                    $"{a.Effect}\n弱点：{a.Weakness}\n鬼化 {a.GhostCost} · {a.Uses} · 今天还剩 {left} 次" + (tm == "对峙" ? "\n<color=#B36BFF>只能在对峙中发动</color>" : tm == "平时" ? "\n<color=#9AA5B1>对峙中不能用</color>" : "") +
                    (blk != null ? $"\n<color=#E57373>现在用不了：{blk}</color>" : "")) { Enabled = left > 0 && tm != "对峙" && blk == null });
            }
        }

        void RenderBag()
        {
            var s = gm.S;
            HeaderImage("char_protagonist", true);
            Title("背包");
            Body("装备：" + string.Join("、", s.gear));
            Body($"罪孽 {s.sin}（正式版里玩家看不到）　连续没睡 {s.awakeHours:0} 小时　死亡 {s.deaths} 次\n" +
                 "亲密度：" + (s.intimacy.Count == 0 ? "无" : string.Join("、", s.intimacy.Select(p => $"{p.key} {p.value}"))));
            Body($"<b>数据问题（{Rules.DataIssues.Count}）</b>\n" +
                 (Rules.DataIssues.Count == 0 ? "目前没有。" : string.Join("\n", Rules.DataIssues.Take(40))));
            if (GameData.LoadErrors.Count > 0) Body("<color=#E57373>读表错误：\n" + string.Join("\n", GameData.LoadErrors) + "</color>");
            ChoiceButton(new Choice($"字体大小：{ScaleNames[ScaleIndex]}", () => { ScaleIndex = (ScaleIndex + 1) % 3; Render(); }, "点一下切换：标准 → 大 → 特大"));
            ChoiceButton(new Choice($"声音：{(Sfx.On ? "开" : "关")}", () => { Sfx.On = !Sfx.On; Render(); }, "点一下切换"));
            ChoiceButton(new Choice("删除存档，重新开始", gm.Restart));
        }

        // ---------------- 小工具 ----------------

        void Title(string t)
        {
            var x = NewText("Title", content, 58, TextMain, TextAnchor.UpperLeft);
            x.text = $"<b>{Nb(t)}</b>";
        }

        /// <summary>热搜卡：像手机热搜榜第一名，红色徽章一闪一闪，话题逐字打出，讨论数不停往上跳。</summary>
        void Trend(string line)
        {
            int colon = line.IndexOfAny(new[] { '：', ':' });
            string rank = colon > 0 ? line.Substring(0, colon) : "热搜第一";
            string topic = (colon > 0 ? line.Substring(colon + 1) : line).Trim().TrimEnd('。');
            var orange = (Color)new Color32(0xFF, 0x6A, 0x3D, 0xFF);

            var box = NewImage("Trend", content, new Color32(0x1A, 0x12, 0x10, 0xFF));
            var vl = box.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(34, 34, 22, 24); vl.spacing = 6; vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            var ol = box.gameObject.AddComponent<Outline>(); ol.effectColor = orange; ol.effectDistance = new Vector2(2, -2);
            var pu = box.gameObject.AddComponent<Pulse>(); pu.target = ol; pu.color = orange; pu.speed = 4f; pu.min = 0.3f; pu.max = 1f;
            var cg = box.gameObject.AddComponent<CanvasGroup>();
            var fi = box.gameObject.AddComponent<FadeIn>(); fi.group = cg; fi.move = box.rectTransform; fi.time = 0.35f;

            // 标题条：实心橙色底、白色粗字，清楚好认；整条慢慢闪
            var badge = NewImage("Badge", box.transform, orange);
            badge.gameObject.AddComponent<LayoutElement>().minHeight = 52;
            var head = NewText("Head", badge.transform, 30, Color.white, TextAnchor.MiddleLeft);
            head.text = $"<b>  ▲ {Nb(rank)}　·　爆</b>";
            Stretch(head.rectTransform);
            var bcg = badge.gameObject.AddComponent<CanvasGroup>();
            var bh = badge.gameObject.AddComponent<GroupBlink>(); bh.group = bcg;

            var t = NewText("Topic", box.transform, 46, TextMain, TextAnchor.UpperLeft);
            string shown = $"<b>{Nb(topic)}</b>";
            t.text = shown;
            FX.AddGlow(t, orange, 0.8f);
            var tw = t.gameObject.AddComponent<Typewriter>(); tw.text = t; tw.full = shown; tw.charsPerSecond = 18f; tw.delay = 0.3f;

            var cnt = NewText("Count", box.transform, 27, TextDim, TextAnchor.UpperLeft);
            var c = cnt.gameObject.AddComponent<CountUp>(); c.text = cnt; c.from = 12.4f; c.rate = 0.9f;
        }

        /// <summary>重点句：放大、发光、逐字打出，偶尔故障闪一下。正文里用 "!!" 开头标记。</summary>
        void Strong(string line)
        {
            var x = NewText("Strong", content, 46, new Color32(0xFF, 0xE4, 0xE7, 0xFF), TextAnchor.UpperLeft);
            x.lineSpacing = 1.3f;
            string shown = $"<b>{NbTags(line)}</b>";
            x.text = shown;
            FX.AddGlow(x, Accent, 0.9f);
            var le = x.gameObject.AddComponent<LayoutElement>(); le.minHeight = 70;
            var tw = x.gameObject.AddComponent<Typewriter>(); tw.text = x; tw.full = shown; tw.charsPerSecond = 14f; tw.delay = 0.4f;
            Text Ghost(Color c)
            {
                var g = NewText("Ghost", x.transform, x.fontSize, c, TextAnchor.UpperLeft);
                g.lineSpacing = x.lineSpacing; g.text = shown; Stretch(g.rectTransform); g.enabled = false;
                return g;
            }
            var gl = x.gameObject.AddComponent<Glitch>(); gl.body = x.rectTransform; gl.src = x;
            gl.red = Ghost(new Color(1f, 0.15f, 0.25f, 0.6f)); gl.cyan = Ghost(new Color(0.25f, 0.9f, 1f, 0.5f));
            gl.minGap = 3f; gl.maxGap = 7f;
        }

        void Body(string t)
        {
            var x = NewText("Body", content, 40, TextBody, TextAnchor.UpperLeft);
            x.text = NbTags(t); x.lineSpacing = 1.35f;
        }

        Button ChoiceButton(Choice c) => ChoiceButton(c, content);
        Button ChoiceButton(Choice c, Transform parent)
        {
            string main = c.Enabled ? $"<b>{Nb(c.Label)}</b>" : $"<color={OffHex}>{Nb(c.Label)}</color>";
            string sub = c.Sub == "马上" ? "" : (c.Sub != null && c.Sub.StartsWith("马上 · ") ? c.Sub.Substring(5) : c.Sub);
            var label = main + (string.IsNullOrEmpty(sub) ? "" : $"\n<size={Sz(34)}><color={DimHex}>{NbTags(sub)}</color></size>");
            var b = NewButton(parent, label, 42, () => { if (c.Enabled) c.Act?.Invoke(); });
            b.interactable = c.Enabled;
            var img = b.GetComponent<Image>();
            img.color = c.Enabled ? Btn : BtnOff;
            var cb = b.colors; cb.disabledColor = Color.white; cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f); cb.pressedColor = new Color(1.4f, 0.9f, 0.9f); b.colors = cb;
            var ol = b.gameObject.AddComponent<Outline>(); ol.effectColor = BtnBorder; ol.effectDistance = new Vector2(2, -2);
            if (c.Style == "ability" && c.Enabled)
            {
                var purple = (Color)new Color32(0xB3, 0x6B, 0xFF, 0xFF);
                img.color = new Color32(0x1A, 0x12, 0x24, 0xFF);
                ol.effectColor = purple; ol.effectDistance = new Vector2(3, -3);
                var pu = b.gameObject.AddComponent<Pulse>(); pu.target = ol; pu.color = purple; pu.speed = 2f; pu.min = 0.35f; pu.max = 1f;
            }
            var t = b.GetComponentInChildren<Text>();
            t.alignment = TextAnchor.MiddleLeft;
            Place(t.rectTransform, 36, 24, 36, 24);
            var le = b.gameObject.AddComponent<LayoutElement>(); le.minHeight = 120;
            var vl = b.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(36, 36, 26, 26); vl.childControlHeight = true; vl.childControlWidth = true;
            return b;
        }

        static Color RarityColor(string r) => r switch
        {
            "传说" => new Color32(0xFF, 0xB8, 0x4D, 255),
            "稀有" => new Color32(0xB3, 0x6B, 0xFF, 255),
            "罕见" => new Color32(0x4D, 0xA3, 0xFF, 255),
            _ => new Color32(0x9A, 0xA3, 0xB2, 255),
        };

        void CardHeader(string text)
        {
            var t = NewText("CardHeader", content, 30, Accent, TextAnchor.MiddleCenter);
            t.text = $"—— {Nb(text)} ——";
            var le = t.gameObject.AddComponent<LayoutElement>(); le.minHeight = 70;
        }

        /// <summary>权柄卡：像一张香签，稀有度色边、居中名字、效果、弱点和鬼化代价分开写。</summary>
        void AbilityCard(Choice c)
        {
            var a = c.Card; var rc = RarityColor(a.Rarity); string rh = "#" + ColorUtility.ToHtmlStringRGB(rc);
            var img = NewImage("AbilityCard", content, new Color32(0x17, 0x11, 0x14, 255));
            var b = img.gameObject.AddComponent<Button>(); b.targetGraphic = img;
            b.onClick.AddListener(() => { Sfx.Play("switch", 0.6f); c.Act?.Invoke(); });
            var cb = b.colors; cb.highlightedColor = new Color(1.2f, 1.2f, 1.2f); cb.pressedColor = new Color(1.5f, 1.1f, 1.1f); b.colors = cb;
            var ol = img.gameObject.AddComponent<Outline>(); ol.effectColor = rc; ol.effectDistance = new Vector2(3, -3);
            var ol2 = img.gameObject.AddComponent<Outline>(); ol2.effectColor = new Color(rc.r, rc.g, rc.b, 0.35f); ol2.effectDistance = new Vector2(7, -7);
            var pu = img.gameObject.AddComponent<Pulse>(); pu.target = ol2; pu.color = rc; pu.min = 0.1f; pu.max = 0.6f; pu.speed = 1.6f;

            var vl = img.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(40, 40, 22, 28); vl.spacing = 10;
            vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            img.gameObject.AddComponent<LayoutElement>().minHeight = 260;

            // 顶部色条
            var bar = NewImage("Bar", img.transform, rc); bar.gameObject.AddComponent<LayoutElement>().minHeight = 6;

            var tag = NewText("Tag", img.transform, 28, rc, TextAnchor.MiddleLeft);
            tag.text = $"<b>{Nb(a.Rarity)}</b>　·　{Nb(a.Type)}　·　{Nb(GameManager.Timing(a))}";

            var name = NewText("Name", img.transform, 54, TextMain, TextAnchor.MiddleCenter);
            name.text = $"<b>【{Nb(a.Name)}】</b>";
            FX.AddGlow(name, new Color(rc.r, rc.g, rc.b, 0.5f));

            var eff = NewText("Effect", img.transform, 34, TextBody, TextAnchor.MiddleCenter);
            eff.text = NbTags(a.Effect);

            var line = NewImage("Line", img.transform, new Color(1, 1, 1, 0.08f)); line.gameObject.AddComponent<LayoutElement>().minHeight = 2;

            var foot = NewText("Foot", img.transform, 29, TextDim, TextAnchor.MiddleLeft);
            foot.text = $"弱点：{NbTags(a.Weakness)}\n<color={AccentHex}>鬼化 {a.GhostCost}</color>　{Nb(a.Uses)}　<color={rh}>▶ 点燃这支香</color>";
        }

        /// <summary>和 Nb 一样，但保留富文本标签里的空格（例如 &lt;color=#...&gt; 没有空格，安全起见只换标签外的）。</summary>
        static string NbTags(string t)
        {
            if (string.IsNullOrEmpty(t)) return t;
            var sb = new System.Text.StringBuilder(t.Length);
            bool inTag = false;
            foreach (char ch in t)
            {
                if (ch == '<') inTag = true;
                if (ch == '>') inTag = false;
                sb.Append(ch == ' ' && !inTag ? '\u00A0' : ch);
            }
            return sb.ToString();
        }

        static readonly float[] Scales = { 1f, 1.15f, 1.3f };
        static readonly string[] ScaleNames = { "标准", "大", "特大" };
        static int ScaleIndex { get => Mathf.Clamp(PlayerPrefs.GetInt("font_scale", 0), 0, 2); set { PlayerPrefs.SetInt("font_scale", value); PlayerPrefs.Save(); } }
        static float FontScale => Scales[ScaleIndex];
        static int Sz(int n) => Mathf.RoundToInt(n * FontScale);

        Text NewText(string name, Transform parent, int size, Color color, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            // 正文区的字跟着「字体大小」设定放大（状态栏和底部按钮维持原样，免得挤爆）
            bool inContent = content != null && (parent == content || parent.IsChildOf(content));
            t.font = font; t.fontSize = inContent ? Mathf.RoundToInt(size * FontScale) : size; t.color = color; t.alignment = anchor;
            t.supportRichText = true; t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        Image NewImage(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>(); img.color = color;
            return img;
        }

        Button NewButton(Transform parent, string label, int size, UnityEngine.Events.UnityAction onClick)
        {
            var img = NewImage("Button", parent, Btn);
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.onClick.AddListener(() => Sfx.Play("click", 0.5f));
            b.onClick.AddListener(onClick);
            var t = NewText("Label", img.transform, size, TextMain, TextAnchor.MiddleCenter);
            t.text = label;
            Stretch(t.rectTransform);
            return b;
        }

        static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }
        static void Place(RectTransform r, float l, float t, float rr, float b)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(l, b); r.offsetMax = new Vector2(-rr, -t);
        }
    }
}
