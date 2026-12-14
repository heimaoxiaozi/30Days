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

        static readonly Color Bg = new Color32(0x10, 0x12, 0x16, 0xFF);
        static readonly Color Panel = new Color32(0x1A, 0x1D, 0x23, 0xFF);
        static readonly Color Btn = new Color32(0x26, 0x2B, 0x33, 0xFF);
        static readonly Color BtnOff = new Color32(0x1E, 0x21, 0x26, 0xFF);
        static readonly Color Accent = new Color32(0xC9, 0x4A, 0x4A, 0xFF);
        static readonly Color TextMain = new Color32(0xE6, 0xE8, 0xEB, 0xFF);
        static readonly Color TextDim = new Color32(0x9A, 0xA5, 0xB1, 0xFF);

        GameManager gm;
        Font font;
        Text hudTop, hudStats, toast;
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
            if (toast != null && toast.enabled && Time.time > toastTime) toast.enabled = false;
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
            root = new GameObject("Root", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(safe, false);
            var colBg = NewImage("ColumnBg", root, Bg);
            Stretch(colBg.rectTransform);
            ApplyResponsive();

            // 顶部状态栏
            var top = NewImage("HUD", root, Panel).rectTransform;
            top.anchorMin = new Vector2(0, 1); top.anchorMax = new Vector2(1, 1);
            top.pivot = new Vector2(0.5f, 1); top.sizeDelta = new Vector2(0, 210); top.anchoredPosition = Vector2.zero;
            hudTop = NewText("Top", top, 46, TextMain, TextAnchor.UpperLeft);
            Place(hudTop.rectTransform, 40, 24, 40, 110);
            hudStats = NewText("Stats", top, 34, TextDim, TextAnchor.UpperLeft);
            Place(hudStats.rectTransform, 40, 100, 40, 10);

            // 底部分页
            var bar = NewImage("Tabs", root, Panel).rectTransform;
            bar.anchorMin = Vector2.zero; bar.anchorMax = new Vector2(1, 0);
            bar.pivot = new Vector2(0.5f, 0); bar.sizeDelta = new Vector2(0, 170); bar.anchoredPosition = Vector2.zero;
            var hl = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.childForceExpandWidth = true; hl.childForceExpandHeight = true; hl.spacing = 6; hl.padding = new RectOffset(10, 10, 14, 14);
            string[] names = { "剧情", "地图", "手机", "权柄", "背包" };
            tabs = new Button[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                tabs[i] = NewButton(bar, names[i], 40, () => gm.SelectTab((Tab)idx));
            }

            // 中间内容（可滚动）
            var sv = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect), typeof(Image), typeof(Mask));
            sv.transform.SetParent(root, false);
            sv.GetComponent<Image>().color = new Color(0, 0, 0, 0.01f);
            sv.GetComponent<Mask>().showMaskGraphic = false;
            var svr = sv.GetComponent<RectTransform>();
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

            toast = NewText("Toast", root, 38, Accent, TextAnchor.MiddleCenter);
            var tr = toast.rectTransform;
            tr.anchorMin = new Vector2(0, 0); tr.anchorMax = new Vector2(1, 0); tr.pivot = new Vector2(0.5f, 0);
            tr.sizeDelta = new Vector2(0, 70); tr.anchoredPosition = new Vector2(0, 180);
            toast.enabled = false;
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

            if (s != null)
            {
                hudTop.text = $"第 {s.night} 夜　{s.Clock}　<size=34><color=#9AA5B1>{s.district}</color></size>";
                string lamps = new string('●', Mathf.Max(0, s.lamps)) + new string('○', Mathf.Max(0, 3 - s.lamps));
                hudStats.text = $"体力 {s.stamina}　理智 {s.sanity}　鬼化 {s.ghost:0}%　暴露 {s.exposure}\n" +
                                $"伤势 {s.wounds}/4　魂灯 <color=#E8C07D>{lamps}</color>　令吉 RM{s.ringgit}";
            }
            else { hudTop.text = "三十夜"; hudStats.text = ""; }

            for (int i = 0; i < tabs.Length; i++)
                tabs[i].GetComponent<Image>().color = (int)gm.CurrentTab == i ? Accent : Btn;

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
                toast.text = gm.Toast; toast.enabled = true; toastTime = Time.time + 2f; gm.Toast = null;
            }
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = 1f;
        }

        void RenderPage(Page p)
        {
            if (p == null) return;
            Title(p.Title);
            Body(p.Body);
            foreach (var c in p.Choices) ChoiceButton(c);
        }

        void RenderMap()
        {
            var s = gm.S;
            Title("地图 · 吉隆坡");
            Body("区和区之间搭 Grab 要 45 分钟，去巴生港或甲洞森林要 1.5 小时。热度高的区，广播后容易被找上门。");
            foreach (var d in GameData.Districts)
            {
                string dd = d; int h = s.GetHeat(d);
                bool here = d == s.district;
                var c = new Choice(here ? $"● {d}（你在这里）" : d, () => gm.MoveTo(dd), $"热度 {GameManager.HeatWord(h)}（{h}）") { Enabled = !here };
                ChoiceButton(c);
            }
        }

        void RenderPhone()
        {
            var s = gm.S;
            Title("手机");
            Body("<b>热搜</b>\n" + Trending(s.night));
            Body("<b>记录</b>\n" + string.Join("\n", s.log.Skip(Mathf.Max(0, s.log.Count - 25)).Reverse()));
        }

        static string Trending(int night) => night switch
        {
            1 => "#终夜通告 prank　#哪家公司的营销这么狠　#黑客攻击全球屏幕",
            2 or 3 => "#终夜通告 删不掉　#恢复出厂设置也没用　#政府：正在调查",
            4 => "#倒影慢半秒　「这个……是真的吗」",
            5 or 6 => "#今晚抓鬼　#送货员被误认打死",
            _ => "#特别事务署接管　#通告是真的"
        };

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
                ChoiceButton(new Choice($"使用【{a.Name}】（{a.Rarity} · {a.Type}）", () => gm.UseAbility(aid),
                    $"{a.Effect}\n弱点：{a.Weakness}\n鬼化 {a.GhostCost} · {a.Uses} · 今天还剩 {left} 次") { Enabled = left > 0 });
            }
        }

        void RenderBag()
        {
            var s = gm.S;
            Title("背包");
            Body("装备：" + string.Join("、", s.gear));
            Body($"罪孽 {s.sin}（正式版里玩家看不到）　连续没睡 {s.awakeHours:0} 小时　死亡 {s.deaths} 次\n" +
                 "亲密度：" + (s.intimacy.Count == 0 ? "无" : string.Join("、", s.intimacy.Select(p => $"{p.key} {p.value}"))));
            Body($"<b>数据问题（{Rules.DataIssues.Count}）</b>\n" +
                 (Rules.DataIssues.Count == 0 ? "目前没有。" : string.Join("\n", Rules.DataIssues.Take(40))));
            if (GameData.LoadErrors.Count > 0) Body("<color=#E57373>读表错误：\n" + string.Join("\n", GameData.LoadErrors) + "</color>");
            ChoiceButton(new Choice("删除存档，重新开始", gm.Restart));
        }

        // ---------------- 小工具 ----------------

        void Title(string t)
        {
            var x = NewText("Title", content, 52, TextMain, TextAnchor.UpperLeft);
            x.text = $"<b>{t}</b>";
        }

        void Body(string t)
        {
            var x = NewText("Body", content, 40, TextMain, TextAnchor.UpperLeft);
            x.text = t; x.lineSpacing = 1.25f;
        }

        void ChoiceButton(Choice c)
        {
            var label = c.Label + (string.IsNullOrEmpty(c.Sub) ? "" : $"\n<size=32><color=#9AA5B1>{c.Sub}</color></size>");
            var b = NewButton(content, label, 40, () => { if (c.Enabled) c.Act?.Invoke(); });
            b.interactable = c.Enabled;
            b.GetComponent<Image>().color = c.Enabled ? Btn : BtnOff;
            var t = b.GetComponentInChildren<Text>();
            t.alignment = TextAnchor.MiddleLeft;
            Place(t.rectTransform, 36, 24, 36, 24);
            var le = b.gameObject.AddComponent<LayoutElement>(); le.minHeight = 120;
            var vl = b.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(36, 36, 26, 26); vl.childControlHeight = true; vl.childControlWidth = true;
        }

        Text NewText(string name, Transform parent, int size, Color color, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = font; t.fontSize = size; t.color = color; t.alignment = anchor;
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
