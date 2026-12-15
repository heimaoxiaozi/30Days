using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ThirtyNights
{
    /// <summary>
    /// 3D 立体沙盘：一个倾斜的镜头拍一张夜里的吉隆坡小模型，画进界面里的 RawImage。
    /// 全部用代码生成（方块大楼、圆台地点、棋子、光晕），不需要外部模型。
    /// 用不受光的材质加上自己做的明暗和发光，所以 2D 渲染器也能画。
    /// </summary>
    public class Board3D : MonoBehaviour
    {
        public const int Layer = 31;
        public Camera Cam;
        public RenderTexture RT;
        Transform root, staticRoot, dynRoot;
        string builtMap;
        Material opaque, glow;
        static Texture2D glowTex, ringTex, windowTex, groundTex, shadowTex;
        readonly Dictionary<string, Transform> pawns = new Dictionary<string, Transform>();
        readonly Dictionary<string, Vector3> pawnTarget = new Dictionary<string, Vector3>();
        readonly List<(Transform t, float phase)> pulses = new List<(Transform, float)>();
        readonly List<Transform> spinners = new List<Transform>();
        MapDef map;
        const float Scale = 10f; // 地图 0..1 → 世界 0..10
        Vector3 camBase; float t;

        public static Vector3 World(NodeDef n) => new Vector3((n.x - 0.5f) * Scale, 0, (0.5f - n.y) * Scale * 1.15f);

        public void Init()
        {
            root = new GameObject("Board3D").transform; root.position = new Vector3(0, -500, 0);
            var camGo = new GameObject("BoardCam"); camGo.transform.SetParent(root, false);
            Cam = camGo.AddComponent<Camera>();
            Cam.clearFlags = CameraClearFlags.SolidColor; Cam.backgroundColor = new Color(0.025f, 0.03f, 0.05f);
            Cam.cullingMask = 1 << Layer; Cam.fieldOfView = 34f; Cam.nearClipPlane = 0.3f; Cam.farClipPlane = 80f;
            Cam.enabled = false;
            if (Camera.main != null) Camera.main.cullingMask &= ~(1 << Layer);

            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture") ?? Shader.Find("Sprites/Default");
            opaque = new Material(sh);
            glow = new Material(Shader.Find("Sprites/Default") ?? sh);
            MakeTextures();
        }

        public void SetSize(int w, int h)
        {
            w = Mathf.Max(64, w); h = Mathf.Max(64, h);
            Cam.enabled = true;
            if (RT != null && RT.width == w && RT.height == h) return;
            if (RT != null) RT.Release();
            RT = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            Cam.targetTexture = RT; Cam.aspect = (float)w / h;
            Cam.enabled = true;
            FrameCamera();
        }

        // ---------------- 贴图（程序生成） ----------------

        static void MakeTextures()
        {
            if (glowTex != null) return;
            glowTex = Radial(128, d => Mathf.Pow(Mathf.Clamp01(1f - d * 2f), 2f));
            shadowTex = Radial(64, d => Mathf.Clamp01(1f - d * 2f) * 0.85f);
            ringTex = Radial(128, d => { float r = Mathf.Abs(d - 0.40f); return Mathf.Clamp01(1f - r * 22f) + Mathf.Clamp01(1f - r * 7f) * 0.35f; });
            // 大楼的墙：深色，有一些亮着的窗
            windowTex = new Texture2D(32, 64, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat };
            var rnd = new System.Random(7);
            for (int y = 0; y < 64; y++) for (int x = 0; x < 32; x++)
            {
                bool win = x % 4 != 0 && y % 5 > 1;
                float lit = win && rnd.NextDouble() < 0.07 ? 1f : 0f;
                Color c = win ? new Color(0.07f, 0.08f, 0.10f) : new Color(0.11f, 0.12f, 0.15f);
                if (lit > 0) c = rnd.NextDouble() < 0.3 ? new Color(0.95f, 0.35f, 0.35f) : new Color(1f, 0.82f, 0.55f);
                windowTex.SetPixel(x, y, c);
            }
            windowTex.Apply();
            groundTex = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
            {
                float g = 0.055f + ((x * 37 + y * 91) % 13) / 900f;
                if (x % 32 == 0 || y % 32 == 0) g += 0.025f;
                groundTex.SetPixel(x, y, new Color(g * 0.9f, g, g * 1.25f));
            }
            groundTex.Apply();
        }

        static Texture2D Radial(int s, System.Func<float, float> a)
        {
            var t = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < s; y++) for (int x = 0; x < s; x++)
            {
                float dx = (x + 0.5f) / s - 0.5f, dy = (y + 0.5f) / s - 0.5f;
                t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(a(Mathf.Sqrt(dx * dx + dy * dy)))));
            }
            t.Apply(); return t;
        }

        // ---------------- 小工具 ----------------

        GameObject Prim(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Color col, Texture tex = null, Vector2? tiling = null)
        {
            var go = GameObject.CreatePrimitive(type);
            var col3d = go.GetComponent<Collider>(); if (col3d != null) Destroy(col3d);
            go.layer = Layer; go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = opaque;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            var mpb = new MaterialPropertyBlock();
            mpb.SetColor("_BaseColor", col); mpb.SetColor("_Color", col);
            var tx = tex != null ? tex : Texture2D.whiteTexture;
            mpb.SetTexture("_BaseMap", tx); mpb.SetTexture("_MainTex", tx);
            var st = tiling.HasValue ? new Vector4(tiling.Value.x, tiling.Value.y, 0, 0) : new Vector4(1, 1, 0, 0);
            mpb.SetVector("_BaseMap_ST", st); mpb.SetVector("_MainTex_ST", st);
            r.SetPropertyBlock(mpb);
            return go;
        }

        Transform Glow(Transform parent, Vector3 pos, float size, Color col, Texture tex = null, bool flat = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(go.GetComponent<Collider>());
            go.layer = Layer; go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localScale = Vector3.one * size;
            go.transform.localRotation = flat ? Quaternion.Euler(90, 0, 0) : Quaternion.identity;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = glow;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var mpb = new MaterialPropertyBlock(); mpb.SetTexture("_MainTex", tex != null ? tex : glowTex); mpb.SetColor("_Color", col);
            mpb.SetColor("_RendererColor", Color.white);
            r.SetPropertyBlock(mpb);
            return go.transform;
        }

        void Clear(Transform t) { if (t == null) return; foreach (Transform c in t) Destroy(c.gameObject); }

        // ---------------- 静态：地面、大楼、路、地点 ----------------

        void BuildStatic(MapDef m)
        {
            if (staticRoot != null) Destroy(staticRoot.gameObject);
            staticRoot = new GameObject("Static").transform; staticRoot.SetParent(root, false);
            foreach (var pw in pawns.Values) if (pw != null) Destroy(pw.gameObject);
            pawns.Clear(); pawnTarget.Clear();
            if (dynRoot != null) Destroy(dynRoot.gameObject);
            dynRoot = new GameObject("Dyn").transform; dynRoot.SetParent(root, false);
            map = m; builtMap = m.id;

            Prim(PrimitiveType.Cube, staticRoot, new Vector3(0, -0.06f, 0), new Vector3(Scale * 1.6f, 0.1f, Scale * 1.6f), new Color(0.7f, 0.75f, 0.9f), groundTex, new Vector2(8, 8));

            var pts = m.nodes.Select(World).ToArray();
            // 路：扁平的长方块
            foreach (var e in m.edges) Road(staticRoot, pts[e[0]], pts[e[1]], 0.16f, new Color(0.20f, 0.22f, 0.28f), 0.005f);

            // 大楼：避开地点和路，随机高低
            var rnd = new System.Random(m.id.GetHashCode());
            int placed = 0;
            for (int tries = 0; tries < 900 && placed < (m.id == "kl" ? 110 : 70); tries++)
            {
                var p = new Vector3((float)(rnd.NextDouble() - 0.5) * Scale * 1.5f, 0, (float)(rnd.NextDouble() - 0.5) * Scale * 1.5f);
                float w = 0.35f + (float)rnd.NextDouble() * 0.5f, d = 0.35f + (float)rnd.NextDouble() * 0.5f;
                float clear = Mathf.Max(w, d) * 0.7f + 0.35f;
                if (pts.Any(q => (q - p).magnitude < clear + 0.25f)) continue;
                if (m.edges.Any(e => DistSeg(p, pts[e[0]], pts[e[1]]) < clear)) continue;
                float edgeFade = Mathf.Clamp01(1.4f - new Vector2(p.x, p.z).magnitude / (Scale * 0.55f));
                float h = (0.3f + (float)rnd.NextDouble() * 1.6f) * (0.6f + edgeFade);
                if (rnd.NextDouble() < 0.05) h *= 2.2f;
                float shade = 0.75f + (float)rnd.NextDouble() * 0.35f;
                Prim(PrimitiveType.Cube, staticRoot, p + new Vector3(0, h / 2, 0), new Vector3(w, h, d), new Color(shade, shade, shade * 1.1f), windowTex, new Vector2(1, Mathf.Max(1, Mathf.Round(h))));
                Prim(PrimitiveType.Cube, staticRoot, p + new Vector3(0, h + 0.01f, 0), new Vector3(w * 1.02f, 0.02f, d * 1.02f), new Color(0.16f, 0.17f, 0.22f));
                placed++;
            }
            if (m.id == "kl") // 双峰塔
            {
                var kp = World(m.Node(5)) + new Vector3(1.1f, 0, 0.9f);
                foreach (var off in new[] { -0.28f, 0.28f })
                {
                    Prim(PrimitiveType.Cylinder, staticRoot, kp + new Vector3(off, 2.2f, 0), new Vector3(0.36f, 2.2f, 0.36f), new Color(0.75f, 0.8f, 0.95f), windowTex, new Vector2(2, 8));
                    Prim(PrimitiveType.Cylinder, staticRoot, kp + new Vector3(off, 4.75f, 0), new Vector3(0.06f, 0.35f, 0.06f), new Color(0.9f, 0.9f, 1f));
                }
                Prim(PrimitiveType.Cube, staticRoot, kp + new Vector3(0, 2.6f, 0), new Vector3(0.5f, 0.06f, 0.1f), new Color(0.8f, 0.85f, 1f));
            }

            // 地点：两层圆台
            for (int i = 0; i < pts.Length; i++)
            {
                var n = m.Node(i);
                Glow(staticRoot, pts[i] + new Vector3(0, 0.01f, 0), 1.3f, new Color(0, 0, 0, 0.8f), shadowTex);
                Prim(PrimitiveType.Cylinder, staticRoot, pts[i] + new Vector3(0, 0.05f, 0), new Vector3(0.78f, 0.05f, 0.78f), new Color(0.24f, 0.26f, 0.33f));
                Prim(PrimitiveType.Cylinder, staticRoot, pts[i] + new Vector3(0, 0.11f, 0), new Vector3(0.6f, 0.03f, 0.6f), new Color(0.38f, 0.41f, 0.50f));
                if (n.kind == "station") Prim(PrimitiveType.Cube, staticRoot, pts[i] + new Vector3(0.38f, 0.3f, 0.2f), new Vector3(0.08f, 0.6f, 0.08f), new Color(0.35f, 0.7f, 1f));
            }
            FrameCamera();
        }

        static float DistSeg(Vector3 p, Vector3 a, Vector3 b)
        {
            var ab = b - a; float k = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
            return (a + ab * k - p).magnitude;
        }

        void Road(Transform parent, Vector3 a, Vector3 b, float width, Color col, float y)
        {
            var d = b - a; var go = Prim(PrimitiveType.Cube, parent, (a + b) / 2 + new Vector3(0, y, 0), new Vector3(width, 0.02f, d.magnitude), col);
            go.transform.localRotation = Quaternion.LookRotation(d.normalized, Vector3.up);
        }

        void FrameCamera()
        {
            if (Cam == null || map == null) return;
            var pts = map.nodes.Select(World).ToArray();
            var c = new Vector3(pts.Average(p => p.x), 0, pts.Average(p => p.z));
            float ext = Mathf.Max(pts.Max(p => Mathf.Abs(p.x - c.x)) / Mathf.Max(0.4f, Cam.aspect), pts.Max(p => Mathf.Abs(p.z - c.z))) + 1.2f;
            float dist = ext / Mathf.Tan(Cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.05f;
            var dir = Quaternion.Euler(56f, 0, 0) * Vector3.forward;
            camBase = c - dir * dist + new Vector3(0, 0, ext * 0.18f);
            Cam.transform.localPosition = camBase;
            Cam.transform.localRotation = Quaternion.Euler(56f, 0, 0);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = dist * 0.8f; RenderSettings.fogEndDistance = dist * 1.9f;
        }

        // ---------------- 动态：棋子、光圈、箭头 ----------------

        int lastNight = -1;
        public void Refresh(GameManager gm)
        {
            var s = gm.S; var m = gm.Map;
            bool snap = s.night != lastNight; lastNight = s.night;
            if (builtMap != m.id || staticRoot == null) BuildStatic(m);
            Clear(dynRoot); pulses.Clear(); spinners.Clear();
            var pts = m.nodes.Select(World).ToArray();
            bool eye = s.eye;
            Cam.backgroundColor = eye ? new Color(0.09f, 0.01f, 0.02f) : new Color(0.025f, 0.03f, 0.05f);
            RenderSettings.fogColor = Cam.backgroundColor;

            // 降头线
            foreach (var e in m.edges)
            {
                int key = GameState.TrapKey(e[0], e[1]);
                if (s.traps.Contains(key) && !s.cut.Contains(key) && gm.TrapVisible(key))
                {
                    Road(dynRoot, pts[e[0]], pts[e[1]], 0.07f, new Color(1f, 0.15f, 0.25f), 0.03f);
                    var mid = (pts[e[0]] + pts[e[1]]) / 2;
                    pulses.Add((Glow(dynRoot, mid + new Vector3(0, 0.05f, 0), 0.9f, new Color(1f, 0.1f, 0.2f, 0.6f)), 0f));
                }
            }

            for (int i = 0; i < pts.Length; i++)
            {
                var p = pts[i];
                if (s.safes.Contains(i))
                {
                    var pillar = Glow(dynRoot, p + new Vector3(0, 0.9f, 0), 1f, new Color(0.7f, 0.4f, 1f, 0.55f), glowTex, false);
                    pillar.localScale = new Vector3(0.7f, 2f, 1f); pillar.gameObject.AddComponent<FaceCam>().cam = Cam.transform;
                    Glow(dynRoot, p + new Vector3(0, 0.14f, 0), 1.4f, new Color(0.7f, 0.4f, 1f, 0.8f));
                    Prim(PrimitiveType.Cube, dynRoot, p + new Vector3(0, 0.32f, 0), new Vector3(0.3f, 0.28f, 0.3f), new Color(0.55f, 0.35f, 0.85f));
                    Prim(PrimitiveType.Cube, dynRoot, p + new Vector3(0, 0.5f, 0), new Vector3(0.34f, 0.05f, 0.34f), new Color(0.75f, 0.55f, 1f));
                }
                if (s.qnodes.Contains(i))
                {
                    var q = Prim(PrimitiveType.Cube, dynRoot, p + new Vector3(0, 0.55f, 0), new Vector3(0.22f, 0.22f, 0.22f), new Color(1f, 0.8f, 0.3f)).transform;
                    q.localRotation = Quaternion.Euler(45, 0, 45); spinners.Add(q);
                    Glow(dynRoot, p + new Vector3(0, 0.14f, 0), 1.2f, new Color(1f, 0.75f, 0.2f, 0.6f));
                }
                if (i == s.blocked) Prim(PrimitiveType.Cube, dynRoot, p + new Vector3(0, 0.3f, 0), new Vector3(0.7f, 0.4f, 0.05f), new Color(1f, 0.85f, 0.3f));
                if (i == s.decoy) Pawn(dynRoot, p + new Vector3(-0.4f, 0, 0), new Color(0.9f, 0.85f, 0.7f), 1.5f);
                if (gm.CanMoveTo(i))
                {
                    var ring = Glow(dynRoot, p + new Vector3(0, 0.16f, 0), 1.25f, new Color(1f, 0.78f, 0.3f, 0.95f), ringTex);
                    pulses.Add((ring, i * 0.7f));
                }
            }

            // 猎人的下一步（地上的箭头）
            foreach (var h in s.hunters.Where(x => gm.Visible(x)))
            {
                if (h.next < 0 || h.next == h.at || h.stun > 0) continue;
                var a = pts[h.at]; var b = pts[h.next];
                var col = h.alert ? new Color(1f, 0.2f, 0.28f) : new Color(0.75f, 0.75f, 0.8f);
                for (int k = 1; k <= 3; k++)
                {
                    var pos = Vector3.Lerp(a, b, 0.2f + k * 0.17f) + new Vector3(0, 0.06f, 0);
                    var chev = Prim(PrimitiveType.Cube, dynRoot, pos, new Vector3(0.22f, 0.03f, 0.06f), col).transform;
                    chev.localRotation = Quaternion.LookRotation((b - a).normalized) * Quaternion.Euler(0, 0, 0);
                    pulses.Add((Glow(dynRoot, pos, 0.5f, new Color(col.r, col.g, col.b, 0.5f)), k * 0.5f));
                }
            }

            // 棋子（持久的，走路时平滑移动）
            var alive = new HashSet<string>();
            SetPawn("me", pts[s.node], new Color(0.3f, 0.95f, 0.85f), 2.0f, alive, true);
            for (int i = 0; i < s.hunters.Count; i++)
            {
                var h = s.hunters[i]; if (!gm.Visible(h)) continue;
                int k = s.hunters.Take(i).Count(o => gm.Visible(o) && o.at == h.at);
                int share = k + (h.at == s.node ? 1 : 0);
                var off = share == 0 ? Vector3.zero : Quaternion.Euler(0, 120f * share, 0) * new Vector3(0.38f, 0, 0);
                var col = h.stun > 0 ? new Color(0.5f, 0.5f, 0.55f) : h.alert ? new Color(1f, 0.2f, 0.28f) : new Color(0.95f, 0.5f, 0.35f);
                if (h.type == "pozhazu") col = h.stun > 0 ? col : new Color(0.35f, 0.35f, 0.4f);
                SetPawn("h" + i + h.type, pts[h.at] + off, col, h.type == "laogui" ? 2.1f : 1.7f, alive, false, h);
            }
            foreach (var k in pawns.Keys.ToList()) if (!alive.Contains(k)) { Destroy(pawns[k].gameObject); pawns.Remove(k); pawnTarget.Remove(k); }
            if (snap) foreach (var kv in pawns) kv.Value.localPosition = pawnTarget[kv.Key];
        }

        void SetPawn(string key, Vector3 pos, Color col, float size, HashSet<string> alive, bool player, Hunter h = null)
        {
            alive.Add(key);
            string sig = key + col.ToString() + size;
            if (pawns.TryGetValue(key, out var tr) && tr.name != sig) { Destroy(tr.gameObject); pawns.Remove(key); }
            if (!pawns.ContainsKey(key))
            {
                var t0 = Pawn(root, pos, col, size, player, h); t0.name = sig;
                pawns[key] = t0;
            }
            pawnTarget[key] = pos;
        }

        Transform Pawn(Transform parent, Vector3 pos, Color col, float size, bool player = false, Hunter h = null)
        {
            var go = new GameObject("Pawn"); go.layer = Layer; go.transform.SetParent(parent, false); go.transform.localPosition = pos;
            var tr = go.transform;
            Glow(tr, new Vector3(0, 0.02f, 0), 0.8f * size, new Color(0, 0, 0, 0.9f), shadowTex);
            Glow(tr, new Vector3(0, 0.15f, 0), 1.3f * size, new Color(col.r, col.g, col.b, player ? 0.75f : 0.55f));
            var dark = col * 0.55f; dark.a = 1;
            Prim(PrimitiveType.Cylinder, tr, new Vector3(0, 0.08f * size, 0), new Vector3(0.36f, 0.06f, 0.36f) * size, dark);
            if (h != null && h.type == "agent")
                Prim(PrimitiveType.Cube, tr, new Vector3(0, 0.34f * size, 0), new Vector3(0.22f, 0.4f, 0.16f) * size, col);
            else Prim(PrimitiveType.Cylinder, tr, new Vector3(0, 0.32f * size, 0), new Vector3(0.18f, 0.2f, 0.18f) * size, col);
            Prim(PrimitiveType.Sphere, tr, new Vector3(0, 0.62f * size, 0), Vector3.one * 0.2f * size, col * 1.1f);
            if (h != null && h.type == "streamer") Prim(PrimitiveType.Cube, tr, new Vector3(0.14f, 0.7f, 0) * size, new Vector3(0.05f, 0.09f, 0.02f) * size, new Color(0.9f, 0.95f, 1f));
            if (h != null && h.type == "laogui") Prim(PrimitiveType.Cube, tr, new Vector3(0, 0.76f, 0) * size, new Vector3(0.26f, 0.05f, 0.26f) * size, new Color(0.15f, 0.12f, 0.1f));
            if (h != null && h.alert) Prim(PrimitiveType.Cube, tr, new Vector3(0, 0.95f, 0) * size, new Vector3(0.05f, 0.16f, 0.05f) * size, new Color(1f, 0.25f, 0.3f));
            if (player) { var halo = Glow(tr, new Vector3(0, 0.4f, 0), 1.6f, new Color(0.3f, 1f, 0.9f, 0.35f), glowTex, false); halo.gameObject.AddComponent<FaceCam>().cam = Cam.transform; }
            return tr;
        }

        void Update()
        {
            if (Cam == null || !Cam.enabled) return;
            t += Time.deltaTime;
            Cam.transform.localPosition = camBase + new Vector3(Mathf.Sin(t * 0.25f) * 0.12f, Mathf.Sin(t * 0.33f) * 0.05f, 0);
            foreach (var kv in pawns)
                if (pawnTarget.TryGetValue(kv.Key, out var target))
                {
                    var cur = kv.Value.localPosition;
                    var nx = Vector3.MoveTowards(cur, target, Time.deltaTime * 6f);
                    float hop = (cur - target).magnitude > 0.05f ? Mathf.Abs(Mathf.Sin(t * 14f)) * 0.08f : 0f;
                    kv.Value.localPosition = new Vector3(nx.x, hop, nx.z);
                }
            foreach (var tr in spinners) if (tr != null) tr.localRotation = Quaternion.Euler(45, t * 90f, 45);
            foreach (var (tr, ph) in pulses)
            {
                if (tr == null) continue;
                var pb = tr.GetComponent<PulseBase>(); if (pb == null) pb = tr.gameObject.AddComponent<PulseBase>();
                if (pb.k == 0) pb.k = tr.localScale.x;
                tr.localScale = Vector3.one * pb.k * (1f + Mathf.Sin(t * 3.2f + ph) * 0.12f);
            }
        }

        /// <summary>屏幕上一点（0..1，左下是 0,0）最接近哪个地点。</summary>
        public int Pick(Vector2 viewport, float maxDist = 0.09f)
        {
            if (map == null) return -1;
            int best = -1; float bd = maxDist;
            for (int i = 0; i < map.nodes.Length; i++)
            {
                var v = Cam.WorldToViewportPoint(root.TransformPoint(World(map.Node(i)) + new Vector3(0, 0.15f, 0)));
                var d = new Vector2((v.x - viewport.x) * Cam.aspect, v.y - viewport.y).magnitude;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        /// <summary>地点在画面上的位置（0..1）。给界面放地名用。</summary>
        public Vector2 Viewport(int node, float lift = 0f)
        {
            var v = Cam.WorldToViewportPoint(root.TransformPoint(World(map.Node(node)) + new Vector3(0, lift, 0)));
            return new Vector2(v.x, v.y);
        }
        public Vector2 ViewportCurrent(int node, float lift = 0f) => Viewport(node, lift);
    }

    public class PulseBase : MonoBehaviour { public float k; }

    /// <summary>永远面对镜头的光柱。</summary>
    public class FaceCam : MonoBehaviour
    {
        public Transform cam;
        void LateUpdate() { if (cam != null) { var f = transform.position - cam.position; f.y = 0; if (f.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(f); } }
    }
}
