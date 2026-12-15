using UnityEngine;
using UnityEngine.UI;

namespace ThirtyNights
{
    /// <summary>界面特效用的小工具：程序生成的圆形/光晕贴图、文字发光。</summary>
    public static class FX
    {
        static Sprite circle, glow;

        /// <summary>边缘柔和的实心圆（月亮、魂灯）。</summary>
        public static Sprite Circle => circle ??= MakeSprite(256, (d) => Mathf.Clamp01((0.5f - d) * 256f / 3f));

        /// <summary>从中间往外淡出的光晕。</summary>
        public static Sprite Glow => glow ??= MakeSprite(256, (d) => Mathf.Pow(Mathf.Clamp01(1f - d * 2f), 2.2f));

        static Sprite round, roundTop;
        /// <summary>圆角矩形（九宫格切片，可以拉伸成任何大小）。</summary>
        public static Sprite Round => round ??= MakeRound(false);
        /// <summary>上半亮、下半透明的圆角渐层，叠在按钮上做一点立体感。</summary>
        public static Sprite RoundSheen => roundTop ??= MakeRound(true);
        static Sprite MakeRound(bool sheen)
        {
            const int S = 64; const float R = 18f;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, R, S - R), cy = Mathf.Clamp(y + 0.5f, R, S - R);
                    float d = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
                    float a = Mathf.Clamp01(R - d + 0.5f);
                    if (sheen) a *= Mathf.Clamp01((y / (float)S - 0.35f) * 1.6f);
                    px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px); tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(22, 22, 22, 22));
        }

        static Sprite MakeSprite(int size, System.Func<float, float> alpha)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size - 0.5f, dy = (y + 0.5f) / size - 0.5f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(alpha(d) * 255));
                }
            tex.SetPixels32(px); tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        /// <summary>文字霓虹发光：两层半透明描边叠出光晕。</summary>
        public static void AddGlow(Graphic g, Color c, float strength = 1f)
        {
            var o1 = g.gameObject.AddComponent<Outline>();
            o1.effectColor = new Color(c.r, c.g, c.b, 0.45f * strength); o1.effectDistance = new Vector2(2, -2);
            var o2 = g.gameObject.AddComponent<Outline>();
            o2.effectColor = new Color(c.r, c.g, c.b, 0.18f * strength); o2.effectDistance = new Vector2(5, -5);
        }
    }

    /// <summary>边框（或文字光晕）慢慢呼吸。</summary>
    public class Pulse : MonoBehaviour
    {
        public Outline target; public Color color; public float speed = 2.2f, min = 0.25f, max = 0.9f;
        void Update()
        {
            if (target == null) return;
            float a = Mathf.Lerp(min, max, (Mathf.Sin(Time.unscaledTime * speed) + 1f) * 0.5f);
            target.effectColor = new Color(color.r, color.g, color.b, a);
        }
    }

    /// <summary>
    /// 打字机效果：整段文字一开始就排好版（高度不会跳），还没出现的字先透明，再一个个显示。
    /// 只用在没有富文本标签的纯文字上。
    /// </summary>
    public class Typewriter : MonoBehaviour
    {
        public Text text; public string full; public float charsPerSecond = 28f, delay = 0.15f;
        float t; int shown = -1, visible = -1;
        static readonly System.Text.RegularExpressions.Regex TagRx = new System.Text.RegularExpressions.Regex(@"</?(b|i|color|size)(=[^>]*)?>");
        int Visible { get { if (visible < 0) visible = TagRx.Replace(full ?? "", "").Length; return visible; } }
        void Start() { if (text != null) text.text = "<color=#00000000>" + TagRx.Replace(full ?? "", "") + "</color>"; }

        /// <summary>显示前 n 个字：标签完整保留、没关的标签补上关闭，剩下的字（去掉标签）用透明色占位，排版不会跳。</summary>
        string Cut(int n)
        {
            var sb = new System.Text.StringBuilder(); var open = new System.Collections.Generic.List<string>();
            int i = 0, seen = 0;
            while (i < full.Length && seen < n)
            {
                var m = TagRx.Match(full, i);
                if (m.Success && m.Index == i)
                {
                    sb.Append(m.Value);
                    if (m.Value.StartsWith("</")) { if (open.Count > 0) open.RemoveAt(open.Count - 1); }
                    else open.Add(m.Groups[1].Value);
                    i += m.Length; continue;
                }
                sb.Append(full[i]); i++; seen++;
            }
            for (int k = open.Count - 1; k >= 0; k--) sb.Append("</").Append(open[k]).Append(">");
            return sb + "<color=#00000000>" + TagRx.Replace(full.Substring(i), "") + "</color>";
        }
        void Update()
        {
            if (text == null || full == null) return;
            t += Time.unscaledDeltaTime;
            int n = Mathf.Clamp(Mathf.FloorToInt((t - delay) * charsPerSecond), 0, Visible);
            if (n == shown) return;
            shown = n;
            text.text = n >= Visible ? full : Cut(n);
            if (n >= Visible) enabled = false;
        }
    }

    /// <summary>
    /// 故障闪烁：每隔几秒，文字抖一下，同时出现红、青两层错开的残影，像被干扰的屏幕。
    /// </summary>
    public class Glitch : MonoBehaviour
    {
        public RectTransform body; public Text src, red, cyan; public float minGap = 1.8f, maxGap = 4.5f;
        float next, until; Color baseColor; bool colorSet;
        void OnEnable() { next = Time.unscaledTime + Random.Range(0.4f, 1.2f); }
        void Update()
        {
            if (src == null) return;
            if (!colorSet) { baseColor = src.color; colorSet = true; }
            float now = Time.unscaledTime;
            if (now >= next) { until = now + Random.Range(0.08f, 0.22f); next = now + Random.Range(minGap, maxGap); }
            bool on = now < until;
            // 故障时本体闪一下变暗（不动位置，避免和排版打架），红青残影左右错开
            src.color = on ? new Color(baseColor.r, baseColor.g, baseColor.b, Random.Range(0.35f, 0.8f)) : baseColor;
            if (on && src) { if (red) red.text = src.text; if (cyan) cyan.text = src.text; }
            if (red) { red.enabled = on; red.rectTransform.anchoredPosition = new Vector2(Random.Range(-9f, -3f), 0); }
            if (cyan) { cyan.enabled = on; cyan.rectTransform.anchoredPosition = new Vector2(Random.Range(3f, 9f), 0); }
        }
    }

    /// <summary>一条亮线从上往下扫过，像旧屏幕的扫描线。</summary>
    public class ScanLine : MonoBehaviour
    {
        public RectTransform bar; public float period = 2.6f;
        void Update()
        {
            if (bar == null) return;
            var parent = (RectTransform)bar.parent;
            float h = parent.rect.height;
            float p = (Time.unscaledTime % period) / period;
            bar.anchoredPosition = new Vector2(0, -p * (h + 20f) + 10f);
        }
    }

    /// <summary>出现时淡入并往上滑一点（官方公告用，比较冷静）。</summary>
    public class FadeIn : MonoBehaviour
    {
        public CanvasGroup group; public RectTransform move; public float time = 0.5f;
        float t;
        void Update()
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / time); float e = 1f - (1f - k) * (1f - k);
            if (group) group.alpha = e;
            if (move) move.localScale = Vector3.one * Mathf.Lerp(0.97f, 1f, e);
            if (k >= 1f) enabled = false;
        }
    }

    /// <summary>整个画面闪一下红光，同时轻轻震动（广播、被找上门）。</summary>
    public class Flash : MonoBehaviour
    {
        public Image overlay; public RectTransform shake; public float time = 0.7f; public Color color = new Color(1f, 0.23f, 0.3f, 0.35f);
        float t; Vector2 home;
        void Start() { if (shake) home = shake.anchoredPosition; }
        void Update()
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / time);
            if (overlay) overlay.color = new Color(color.r, color.g, color.b, color.a * (1f - k));
            if (shake) shake.anchoredPosition = k < 1f ? home + Random.insideUnitCircle * 10f * (1f - k) : home;
            if (k >= 1f) { if (overlay) overlay.enabled = false; Destroy(this); }
        }
    }
}

namespace ThirtyNights
{
    /// <summary>月亮的光晕：慢慢放大缩小、明暗呼吸。</summary>
    public class HaloPulse : MonoBehaviour
    {
        public Image img;
        void Update()
        {
            if (img == null) return;
            float k = (Mathf.Sin(Time.unscaledTime * 1.3f) + 1f) * 0.5f;
            img.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.92f, 1.06f, k);
            var c = img.color; c.a = Mathf.Lerp(0.35f, 0.65f, k); img.color = c;
        }
    }

    /// <summary>整组慢慢明暗闪（不会糊掉字）。</summary>
    public class GroupBlink : MonoBehaviour
    {
        public CanvasGroup group; public float min = 0.75f, speed = 3f;
        void Update() { if (group != null) group.alpha = Mathf.Lerp(min, 1f, (Mathf.Sin(Time.unscaledTime * speed) + 1f) * 0.5f); }
    }

    /// <summary>
    /// 判定动画「命运条」：绿段 = 成功率。白色指针来回扫、越来越慢，停在结果上；
    /// 绿就闪绿光写「成功」，红就红闪、抖一下写「失败」。点一下可以跳过。
    /// </summary>
    public class RollOverlay : MonoBehaviour
    {
        public RectTransform bar, needle, shake; public Image flash; public Text result; public CanvasGroup group;
        public float duration = 1.5f; public float target; public bool ok;
        float t; bool shown, skipping; Vector2 home; float flashT = -1f;
        const float Hold = 0.45f, Fade = 0.25f;

        float start, end; int lastTick = -1;
        static float PingPong(float d) { float m = d % 2f; return m <= 1f ? m : 2f - m; }

        void Start()
        {
            if (shake) home = shake.anchoredPosition; result.text = "";
            // 从随机的位置出发，来回跑好几趟（慢版 4 趟、快版 3 趟），终点刚好是结果
            start = Random.value;
            int passes = duration > 1f ? 4 : 3;
            end = passes * 2f + target;
        }
        public void Skip() { if (!shown) { t = duration; } else skipping = true; }

        void Update()
        {
            t += Time.unscaledDeltaTime;
            float w = bar.rect.width;
            if (t < duration)
            {
                // 指针在整条上来回扫，越来越慢，最后一趟才停在结果上（中途看不出会停在哪里）
                float k = t / duration;
                float ease = 1f - Mathf.Pow(1f - k, 3f);
                float dist = start + (end - start) * ease;
                int stepNow = Mathf.FloorToInt(dist * 4f);
                if (stepNow != lastTick) { lastTick = stepNow; Sfx.Play("tick", 0.5f); }
                needle.anchoredPosition = new Vector2(PingPong(dist) * w, 0);
                return;
            }
            needle.anchoredPosition = new Vector2(target * w, 0);
            if (!shown)
            {
                shown = true; flashT = 0f;
                result.text = ok ? "成 功" : "失 败";
                Sfx.Play(ok ? "success" : "fail");
                result.color = ok ? new Color(0.37f, 0.89f, 0.63f) : new Color(1f, 0.25f, 0.3f);
#if UNITY_ANDROID && !UNITY_EDITOR
                if (!ok) Handheld.Vibrate();
#endif
            }
            if (flashT >= 0f)
            {
                flashT += Time.unscaledDeltaTime;
                float f = Mathf.Clamp01(1f - flashT / 0.4f);
                if (flash) flash.color = ok ? new Color(0.2f, 0.9f, 0.5f, 0.25f * f) : new Color(1f, 0.15f, 0.2f, 0.4f * f);
                if (!ok && shake) shake.anchoredPosition = f > 0 ? home + Random.insideUnitCircle * 12f * f : home;
            }
            float after = t - duration;
            if (skipping && after < Hold) t = duration + Hold;
            if (after > Hold) group.alpha = Mathf.Clamp01(1f - (after - Hold) / Fade);
            if (after > Hold + Fade) { if (shake) shake.anchoredPosition = home; Destroy(gameObject); }
        }
    }

    /// <summary>
    /// 权柄发动演出：画面暗下来，一圈符文转开，权柄名故障闪出；按类型加一层效果。点一下跳过。
    /// 类型：侦察（青色眼睛光圈+扫描线）、隐匿（画面淡出又淡入）、位移（横向残影）、干扰控制（抖动+杂讯）、叙事（金色烟往上飘）。
    /// </summary>
    public class CastOverlay : MonoBehaviour
    {
        public CanvasGroup group; public RectTransform ring, shake, scan; public Image eye; public Text title, sub;
        public RectTransform[] runes, streaks, smoke; public Image[] noise; public Color color = Color.red;
        public string type; public float duration = 0.8f; public bool lowSanity;
        float t; Vector2 home; bool skipped;
        void Start() { if (shake) home = shake.anchoredPosition; group.alpha = 0; }
        public void Skip() { skipped = true; }
        void Update()
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / duration);
            float fadeIn = Mathf.Clamp01(t / 0.12f), fadeOut = Mathf.Clamp01((duration - t) / 0.18f);
            group.alpha = skipped ? Mathf.MoveTowards(group.alpha, 0, Time.unscaledDeltaTime * 8f) : Mathf.Min(fadeIn, fadeOut);
            if (skipped && group.alpha <= 0.01f || t >= duration) { if (shake) shake.anchoredPosition = home; Destroy(gameObject); return; }

            // 符文圈：展开 + 旋转
            float open = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / (duration * 0.4f)), 3f);
            ring.localScale = Vector3.one * Mathf.Lerp(0.3f, 1f, open);
            ring.localRotation = Quaternion.Euler(0, 0, -t * 140f);
            // 名字故障闪烁（理智低时更频繁）
            float glitchRate = lowSanity ? 0.35f : 0.15f;
            bool g = Random.value < glitchRate;
            title.rectTransform.anchoredPosition = new Vector2(g ? Random.Range(-14f, 14f) : 0, 40 + (g ? Random.Range(-4f, 4f) : 0));
            title.color = new Color(1, 1, 1, g ? 0.5f : 1f);
            sub.color = new Color(sub.color.r, sub.color.g, sub.color.b, Mathf.Clamp01((t - 0.2f) * 5f));

            switch (type)
            {
                case "侦察":
                    if (eye) { float pul = 0.8f + 0.25f * Mathf.Sin(t * 18f); eye.rectTransform.localScale = new Vector3(1.6f * pul, 0.7f * pul, 1); }
                    if (scan) scan.anchoredPosition = new Vector2(0, Mathf.Lerp(700f, -700f, k));
                    break;
                case "隐匿":
                    group.alpha *= 0.55f + 0.45f * Mathf.Abs(Mathf.Cos(t * 7f));
                    break;
                case "位移":
                    if (streaks != null) for (int i = 0; i < streaks.Length; i++)
                        streaks[i].anchoredPosition = new Vector2(Mathf.Lerp(-900f, 900f, Mathf.Repeat(k * 2.2f + i * 0.17f, 1f)), streaks[i].anchoredPosition.y);
                    break;
                case "干扰控制":
                    if (shake) shake.anchoredPosition = home + Random.insideUnitCircle * (lowSanity ? 16f : 9f) * (1f - k);
                    if (noise != null) foreach (var n in noise) { n.enabled = Random.value < (lowSanity ? 0.7f : 0.45f); n.rectTransform.anchoredPosition = new Vector2(0, Random.Range(-800f, 800f)); }
                    break;
                default: // 叙事
                    if (smoke != null) for (int i = 0; i < smoke.Length; i++)
                    {
                        float ph = Mathf.Repeat(k * 1.3f + i * 0.21f, 1f);
                        smoke[i].anchoredPosition = new Vector2(Mathf.Sin(ph * 6f + i) * 60f + (i - smoke.Length / 2) * 70f, Mathf.Lerp(-500f, 400f, ph));
                        smoke[i].localScale = Vector3.one * Mathf.Lerp(0.6f, 1.6f, ph);
                    }
                    break;
            }
        }
    }

    /// <summary>气势条：被打中以后，白色的残影慢慢缩回去。</summary>
    public class BarTween : MonoBehaviour
    {
        public RectTransform bar; public float from, to, delay = 0.3f, duration = 0.5f; float t;
        void Update()
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01((t - delay) / duration);
            k = 1f - Mathf.Pow(1f - k, 3f);
            bar.anchorMax = new Vector2(Mathf.Lerp(from, to, k), 1);
            if (t > delay + duration) Destroy(this);
        }
    }

    /// <summary>伤害数字往上飘、淡掉。</summary>
    public class FloatUp : MonoBehaviour
    {
        Text txt; RectTransform r; float t; Vector2 start;
        void Start() { txt = GetComponent<Text>(); r = (RectTransform)transform; start = r.anchoredPosition; }
        void Update()
        {
            t += Time.unscaledDeltaTime;
            r.anchoredPosition = start + new Vector2(0, t * 70f);
            var c = txt.color; c.a = Mathf.Clamp01(1.2f - t); txt.color = c;
            if (t > 1.2f) Destroy(gameObject);
        }
    }

    /// <summary>热搜讨论数：一直往上跳。</summary>
    public class CountUp : MonoBehaviour
    {
        public Text text; public float from = 10f, rate = 1f; float v = -1;
        void Update()
        {
            if (text == null) return;
            if (v < 0) v = from;
            v += rate * Time.unscaledDeltaTime * (0.6f + Random.value);
            text.text = $"讨论 {v:0.0} 万 · 阅读 {v * 37f:0} 万 · 还在上升";
        }
    }
}

namespace ThirtyNights
{
    /// <summary>按下去缩一点，放开弹回来。</summary>
    public class PressScale : MonoBehaviour, UnityEngine.EventSystems.IPointerDownHandler, UnityEngine.EventSystems.IPointerUpHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        float target = 1f;
        public void OnPointerDown(UnityEngine.EventSystems.PointerEventData e) { target = 0.95f; }
        public void OnPointerUp(UnityEngine.EventSystems.PointerEventData e) { target = 1f; }
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e) { target = 1f; }
        void Update() { float s = Mathf.Lerp(transform.localScale.x, target, Time.unscaledDeltaTime * 18f); transform.localScale = new Vector3(s, s, 1); }
    }
}

namespace ThirtyNights
{
    /// <summary>按下去整块往下沉，放开弹回来（立体按钮用）。</summary>
    public class PressSink : MonoBehaviour, UnityEngine.EventSystems.IPointerDownHandler, UnityEngine.EventSystems.IPointerUpHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        public RectTransform face; public float depth = 7f; float target, cur;
        public void OnPointerDown(UnityEngine.EventSystems.PointerEventData e) { target = depth; }
        public void OnPointerUp(UnityEngine.EventSystems.PointerEventData e) { target = 0; }
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e) { target = 0; }
        void Update() { if (face == null) return; cur = Mathf.Lerp(cur, target, Time.unscaledDeltaTime * 25f); face.offsetMin = new Vector2(0, -cur); face.offsetMax = new Vector2(0, -cur); }
    }

    /// <summary>光晕慢慢呼吸。</summary>
    public class Breathe : MonoBehaviour
    {
        public Image img; public float min = 0.12f, max = 0.35f, speed = 2.2f, phase;
        void Update() { if (img == null) return; var c = img.color; c.a = Mathf.Lerp(min, max, (Mathf.Sin(Time.unscaledTime * speed + phase) + 1f) * 0.5f); img.color = c; }
    }
}
