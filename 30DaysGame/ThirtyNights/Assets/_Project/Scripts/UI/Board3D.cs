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
        string builtMap, builtKey;
        int darkTier; string weather = "";
        Material opaque, glow;
        static Texture2D glowTex, ringTex, windowTex, groundTex, shadowTex;
        static Texture2D smokeBlack, smokeWhite;
        static Texture2D SmokeBlack => smokeBlack != null ? smokeBlack : (smokeBlack = Resources.Load<Texture2D>("FX/blackSmoke05")) ?? glowTex;
        static Texture2D fwSpark, fwFlash, fwTrail;
        static Texture2D FwSpark => fwSpark != null ? fwSpark : (fwSpark = Resources.Load<Texture2D>("FX/fw_spark")) ?? glowTex;
        static Texture2D FwFlash => fwFlash != null ? fwFlash : (fwFlash = Resources.Load<Texture2D>("FX/fw_flash")) ?? glowTex;
        static Texture2D FwTrail => fwTrail != null ? fwTrail : (fwTrail = Resources.Load<Texture2D>("FX/fw_trail")) ?? glowTex;
        static Texture2D SmokeWhite => smokeWhite != null ? smokeWhite : (smokeWhite = Resources.Load<Texture2D>("FX/whitePuff05")) ?? glowTex;
        /// <summary>样图开关：网址带 ?clean 时用减法版画面（背景压暗、少光点、只有能走的路会亮）。</summary>
        public static bool Clean;
        readonly Dictionary<string, Transform> pawns = new Dictionary<string, Transform>();
        readonly Dictionary<string, Vector3> pawnTarget = new Dictionary<string, Vector3>();
        readonly List<(Transform t, float phase)> pulses = new List<(Transform, float)>();
        readonly List<Transform> spinners = new List<Transform>();
        MapDef map;
        const float Scale = 10f; // 地图 0..1 → 世界 0..10
        Vector3 camBase, focusBase, pan, panMin = new Vector3(-4.5f, 0, -5.5f), panMax = new Vector3(4.5f, 0, 5.5f); float t, camDist = 14f;
        /// <summary>手指拖地图：镜头跟着平移（有边界）。</summary>
        public void Pan(Vector2 viewportDelta)
        {
            if (Cam == null) return;
            float viewH = 2f * camDist * Mathf.Tan(Cam.fieldOfView * 0.5f * Mathf.Deg2Rad), viewW = viewH * Cam.aspect;
            pan -= new Vector3(viewportDelta.x * viewW, 0, viewportDelta.y * viewH / Mathf.Sin(54f * Mathf.Deg2Rad));
            pan.x = Mathf.Clamp(pan.x, panMin.x, panMax.x); pan.z = Mathf.Clamp(pan.z, panMin.z, panMax.z);
            Cam.transform.localPosition = camBase + pan;
        }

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
                float lit = win && rnd.NextDouble() < 0.035 ? 1f : 0f;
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

            var pts = m.nodes.Select(World).ToArray();
            // 地面跟着地图大小：地图越长越大，地面也跟着变大
            float gx0 = Mathf.Min(-Scale * 0.8f, pts.Min(q => q.x) - 3f), gx1 = Mathf.Max(Scale * 0.8f, pts.Max(q => q.x) + 3f);
            float gz0 = Mathf.Min(-Scale * 0.8f, pts.Min(q => q.z) - 3f), gz1 = Mathf.Max(Scale * 0.8f, pts.Max(q => q.z) + 3f);
            Prim(PrimitiveType.Cube, staticRoot, new Vector3((gx0 + gx1) / 2, -0.06f, (gz0 + gz1) / 2), new Vector3(gx1 - gx0, 0.1f, gz1 - gz0), new Color(0.7f, 0.75f, 0.9f), groundTex, new Vector2((gx1 - gx0) / 2f, (gz1 - gz0) / 2f));
            var activePts = Enumerable.Range(0, pts.Length).Where(i => m.On(i)).Select(i => pts[i]).ToArray();
            var roads = m.edges.Where(e => !m.extra.Contains(e)).Concat(m.closed).ToArray();
            float lightK = weather == "blackout" ? 0f : darkTier == 2 ? 0.3f : darkTier == 1 ? 0.6f : 1f;
            // 路：Kenney City Kit 的马路，一段一段铺过去；地点底下是十字路口
            var rndL = new System.Random(m.id.GetHashCode() + 7);
            var roadTint = Clean ? new Color(0.27f, 0.28f, 0.34f) : new Color(0.46f, 0.48f, 0.58f);
            foreach (var e in roads)
            {
                Vector3 a = pts[e[0]], b = pts[e[1]]; var dir = (b - a).normalized; float len = (b - a).magnitude;
                if (m.closed.Contains(e)) RoadBlock(staticRoot, (a + b) / 2, dir);
                int n = Mathf.Max(1, Mathf.RoundToInt(len / 0.7f)); float seg = len / n;
                bool ok = true;
                for (int k = 0; k < n && ok; k++)
                    ok = CityModel("road-straight", staticRoot, a + dir * (seg * (k + 0.5f)), Quaternion.FromToRotation(Vector3.right, dir), new Vector3(seg * 1.02f, 1f, 0.48f), roadTint) != null;
                if (!ok) Road(staticRoot, a, b, 0.16f, new Color(0.20f, 0.22f, 0.28f), 0.005f);
                // 路灯：每条路中间一支，灯下有一圈暖光
                if (rndL.NextDouble() < (Clean ? 0.18 : 0.5) * lightK && len > 1.4f)
                {
                    var perp = Vector3.Cross(Vector3.up, dir).normalized * (rndL.NextDouble() < 0.5 ? 1f : -1f);
                    var lp = (a + b) / 2 + perp * 0.36f;
                    if (CityModel("light-curved", staticRoot, lp, Quaternion.LookRotation(perp), Vector3.one * 1.4f, new Color(0.7f, 0.72f, 0.85f)) != null)
                    {
                        var head = lp - perp * 0.26f + Vector3.up * 0.9f;
                        Glow(staticRoot, head, 0.38f, new Color(1f, 0.8f, 0.45f, Clean ? 0.35f : 0.8f), glowTex, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
                        if (!Clean) Glow(staticRoot, lp - perp * 0.3f + Vector3.up * 0.025f, 0.8f, new Color(1f, 0.75f, 0.4f, 0.18f));
                    }
                }
            }
            for (int i = 0; i < pts.Length; i++)
            {
                if (!m.On(i)) continue;
                CityModel("road-crossroad", staticRoot, pts[i] + new Vector3(0, 0.002f, 0), Quaternion.identity, new Vector3(0.8f, 1f, 0.8f), roadTint);
                double r = Clean ? 1.0 : rndL.NextDouble();
                var side = new Vector3(0.5f, 0, -0.45f);
                if (r < 0.18) CityModel("traffic-light", staticRoot, pts[i] + side, Quaternion.Euler(0, 200, 0), Vector3.one * 1.5f, new Color(0.8f, 0.8f, 0.9f));
                else if (r < 0.32) CityModel("dumpster", staticRoot, pts[i] + new Vector3(-0.55f, 0, 0.45f), Quaternion.Euler(0, rndL.Next(360), 0), Vector3.one * 1.3f, new Color(0.7f, 0.75f, 0.8f));
                else if (r < 0.42) { CityModel("construction-cone", staticRoot, pts[i] + new Vector3(0.5f, 0, 0.42f), Quaternion.identity, Vector3.one * 1.6f, Color.white); CityModel("construction-barrier", staticRoot, pts[i] + new Vector3(0.62f, 0, 0.25f), Quaternion.Euler(0, 70, 0), Vector3.one * 1.3f, Color.white); }
                else if (r < 0.5) CityModel("electricity-pole", staticRoot, pts[i] + new Vector3(-0.55f, 0, -0.4f), Quaternion.Euler(0, 30, 0), Vector3.one * 1.5f, new Color(0.7f, 0.65f, 0.6f));
            }

            // 大楼：Kenney City Kit (Commercial) 的建筑；市中心（KLCC 一带）放高楼，其他地方放矮楼；正面朝最近的路
            var rnd = new System.Random(m.id.GetHashCode());
            string[] low = { "building-a", "building-b", "building-c", "building-d", "building-e", "building-h", "building-k" };
            string[] mid = { "building-f", "building-g", "building-i", "building-j", "building-l", "building-n" };
            string[] tall = { "building-m", "building-skyscraper-a", "building-skyscraper-b", "building-skyscraper-c", "building-skyscraper-d", "building-skyscraper-e" };
            Vector3 hub = m.id == "kl" ? World(m.Node(5)) : (m.id == "penang" ? World(m.Node(1)) : new Vector3(0, 0, Scale * 0.6f));
            int placed = 0; var spots = new List<(Vector3 p, float r)>();
            var hull = Hull(activePts);
            float bx0 = activePts.Min(q => q.x) - 2.5f, bx1 = activePts.Max(q => q.x) + 2.5f, bz0 = activePts.Min(q => q.z) - 2.5f, bz1 = activePts.Max(q => q.z) + 2.5f;
            float areaK = Mathf.Max(1f, (bx1 - bx0) * (bz1 - bz0) / (Scale * 1.55f * Scale * 1.6f));
            int want = Mathf.RoundToInt((m.id == "kl" ? (Clean ? 55 : 95) : (Clean ? 35 : 60)) * areaK);
            for (int tries = 0; tries < 1400 * areaK && placed < want; tries++)
            {
                var p = new Vector3(Mathf.Lerp(bx0, bx1, (float)rnd.NextDouble()), 0, Mathf.Lerp(bz0, bz1, (float)rnd.NextDouble()));
                float near = (p - hub).magnitude;
                string[] set = near < 2.6f ? (rnd.NextDouble() < 0.7 ? tall : mid) : near < 5f ? (rnd.NextDouble() < 0.55 ? mid : low) : low;
                string name = set[rnd.Next(set.Length)];
                float sc = 0.55f + (float)rnd.NextDouble() * 0.15f;
                float rad = (name.StartsWith("building-skyscraper") || name == "building-m" ? 0.68f : name == "building-j" || name == "building-k" || name == "building-n" || name == "building-e" ? 1.0f : 0.55f) * sc;
                if (InsideHull(hull, p, rad + 0.25f)) continue;   // 路网里面不放房子，楼只围在外圈
                if (activePts.Any(q => (q - p).magnitude < rad + 0.55f)) continue;
                if (roads.Any(e => DistSeg(p, pts[e[0]], pts[e[1]]) < rad + 0.32f)) continue;
                if (spots.Any(o => (o.p - p).magnitude < o.r + rad + 0.05f)) continue;
                // 正面朝最近的路
                Vector3 best = p + Vector3.back; float bd = 999;
                foreach (var e in roads)
                {
                    var a = pts[e[0]]; var ab = pts[e[1]] - a; float k = Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
                    var q = a + ab * k; float d = (q - p).magnitude; if (d < bd) { bd = d; best = q; }
                }
                var face = best - p; face.y = 0; if (face.sqrMagnitude < 0.0001f) face = Vector3.back;
                float yaw = Mathf.Round(Quaternion.LookRotation(face.normalized).eulerAngles.y / 90f) * 90f;
                float shade = Clean ? 0.2f + (float)rnd.NextDouble() * 0.07f : 0.36f + (float)rnd.NextDouble() * 0.1f;
                // 外州：很多地方是树林、石头，不是楼
                string nat = NaturePick(m.id, rnd);
                if (nat != null)
                {
                    float ns = 0.55f + (float)rnd.NextDouble() * 0.35f;
                    if (CityModel("Nature/" + nat, staticRoot, p, Quaternion.Euler(0, rnd.Next(360), 0), Vector3.one * ns, new Color(0.42f, 0.48f, 0.55f)) != null) { spots.Add((p, rad)); placed++; continue; }
                }
                var bgo = CityModel("Commercial/" + name, staticRoot, p, Quaternion.Euler(0, yaw, 0), Vector3.one * sc, Clean ? new Color(shade, shade * 1.02f, shade * 1.12f) : new Color(shade, shade * 1.03f, shade * 1.25f));
                if (bgo == null)
                {
                    float h = 0.3f + (float)rnd.NextDouble() * 1.6f; float w = rad * 1.4f;
                    Prim(PrimitiveType.Cube, staticRoot, p + new Vector3(0, h / 2, 0), new Vector3(w, h, w), new Color(0.8f, 0.8f, 0.9f), windowTex, new Vector2(1, Mathf.Max(1, Mathf.Round(h))));
                }
                else if (!Clean && rnd.NextDouble() < 0.35)
                {
                    // 有些窗户还亮着灯
                    var fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                    Glow(staticRoot, p + fwd * (rad * 0.85f) + Vector3.up * (0.25f + (float)rnd.NextDouble() * 0.5f), 0.35f, rnd.NextDouble() < 0.3 ? new Color(1f, 0.3f, 0.35f, 0.55f) : new Color(1f, 0.8f, 0.45f, 0.5f), glowTex, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
                }
                spots.Add((p, rad)); placed++;
            }
            if (m.id == "kl") // 双峰塔
            {
                var kp = World(m.Node(5)) + new Vector3(1.1f, 0, 0.9f);
                foreach (var off in new[] { -0.28f, 0.28f })
                {
                    var tw = CityModel("Commercial/building-skyscraper-d", staticRoot, kp + new Vector3(off, 0, 0), Quaternion.identity, new Vector3(0.42f, 0.8f, 0.42f), Clean ? new Color(0.34f, 0.36f, 0.45f) : new Color(0.6f, 0.65f, 0.8f));
                    if (tw == null) Prim(PrimitiveType.Cylinder, staticRoot, kp + new Vector3(off, 2.2f, 0), new Vector3(0.36f, 2.2f, 0.36f), new Color(0.75f, 0.8f, 0.95f), windowTex, new Vector2(2, 8));
                    Prim(PrimitiveType.Cylinder, staticRoot, kp + new Vector3(off, 4.75f, 0), new Vector3(0.05f, 0.4f, 0.05f), new Color(0.9f, 0.9f, 1f));
                    Glow(staticRoot, kp + new Vector3(off, 5.1f, 0), 0.35f, new Color(1f, 0.3f, 0.3f, 0.8f), glowTex, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
                }
                Prim(PrimitiveType.Cube, staticRoot, kp + new Vector3(0, 2.6f, 0), new Vector3(0.5f, 0.06f, 0.1f), new Color(0.8f, 0.85f, 1f));
            }

            // 路边停着的车
            var rndC = new System.Random(m.id.GetHashCode() + 11);
            string[] cars = { "taxi", "sedan", "van", "truck", "sedan", "taxi" };
            int carN = m.id == "kl" ? 7 : m.id == "pahang" ? 1 : 3;
            foreach (var e in roads.OrderBy(_ => rndC.Next()).Take(carN))
            {
                Vector3 a = pts[e[0]], b = pts[e[1]]; var dir = (b - a).normalized; if ((b - a).magnitude < 1.4f) continue;
                var perp = Vector3.Cross(Vector3.up, dir).normalized * (rndC.Next(2) == 0 ? 1f : -1f);
                var cp = Vector3.Lerp(a, b, 0.3f + (float)rndC.NextDouble() * 0.4f) + perp * 0.17f;
                CityModel("Cars/" + cars[rndC.Next(cars.Length)], staticRoot, cp, Quaternion.LookRotation(dir), Vector3.one * 0.28f, new Color(0.5f, 0.52f, 0.6f));
            }
            // 路口的红绿灯、路牌（Quaternius Street Pack）
            var rndS = new System.Random(m.id.GetHashCode() + 23);
            for (int i = 0; i < pts.Length; i++)
            {
                if (!m.On(i)) continue;
                var adj = m.Adj(i).Where(j => m.On(j)).ToList();
                if (adj.Count < 2 || rndS.NextDouble() < 0.45) continue;
                var d1 = (pts[adj[0]] - pts[i]).normalized; var d2 = (pts[adj[1]] - pts[i]).normalized;
                var corner = (d1 + d2); if (corner.sqrMagnitude < 0.01f) corner = Vector3.Cross(Vector3.up, d1); corner = -corner.normalized;   // 放在两条路的外角，不挡路
                var pos = pts[i] + corner * 0.62f;
                string what = adj.Count >= 3 ? (rndS.Next(2) == 0 ? "Street/TrafficLight" : "Street/TrafficLight_2") : new[] { "Street/Sign_Stop", "Street/Sign_NoParking", "Street/Sign_Triangle" }[rndS.Next(3)];
                var go = CityModel(what, staticRoot, pos, Quaternion.LookRotation(-corner), Vector3.one, Clean ? new Color(0.55f, 0.57f, 0.66f) : new Color(0.8f, 0.8f, 0.85f));
                if (go != null) FitHeight(go, what.Contains("Traffic") ? 0.95f : 0.55f);
                if (go != null && what.Contains("Traffic")) Glow(staticRoot, pos + Vector3.up * 0.85f, 0.22f, rndS.Next(2) == 0 ? new Color(1f, 0.25f, 0.3f, 0.85f) : new Color(0.3f, 1f, 0.5f, 0.85f), glowTex, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
            }
            if (weather == "blackout" && m.id == "kl")
            {
                var e0 = roads[rndC.Next(roads.Length)]; var d0 = (pts[e0[1]] - pts[e0[0]]).normalized;
                CityModel("Cars/ambulance", staticRoot, (pts[e0[0]] + pts[e0[1]]) / 2 + Vector3.Cross(Vector3.up, d0) * 0.18f, Quaternion.LookRotation(d0), Vector3.one * 0.3f, new Color(0.8f, 0.8f, 0.85f));
            }
            // 马六甲三宝山：一片旧坟
            if (m.id == "melaka")
            {
                var hp = pts[1]; string[] graves = { "gravestone-round", "gravestone-broken", "gravestone-bevel", "gravestone-wide" };
                for (int k = 0; k < 9; k++)
                {
                    float ang = k * 0.7f + 0.3f, rr = 0.55f + (k % 3) * 0.22f;
                    var gp = hp + new Vector3(Mathf.Cos(ang) * rr, 0, Mathf.Sin(ang) * rr);
                    if (roads.Any(e => DistSeg(gp, pts[e[0]], pts[e[1]]) < 0.22f)) continue;
                    CityModel("Graveyard/" + graves[k % graves.Length], staticRoot, gp, Quaternion.Euler(0, 180 + k * 17, 0), Vector3.one * 0.32f, new Color(0.55f, 0.55f, 0.62f));
                }
                CityModel("Graveyard/pine-crooked", staticRoot, hp + new Vector3(-0.9f, 0, 0.6f), Quaternion.identity, Vector3.one * 0.6f, new Color(0.45f, 0.45f, 0.5f));
                CityModel("Graveyard/lantern-candle", staticRoot, hp + new Vector3(0.45f, 0, -0.4f), Quaternion.identity, Vector3.one * 0.4f, new Color(1f, 0.9f, 0.8f));
                Glow(staticRoot, hp + new Vector3(0.45f, 0.35f, -0.4f), 0.5f, new Color(1f, 0.7f, 0.3f, 0.7f), glowTex, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
            }
            // 云顶的雾：几团很淡的白烟贴着地面
            if (m.id == "pahang")
                for (int k = 0; k < 10; k++)
                {
                    var fp = new Vector3((float)(rndC.NextDouble() - 0.5) * Scale * 1.2f, 0.35f + (float)rndC.NextDouble() * 0.4f, (float)(rndC.NextDouble() - 0.5) * Scale * 1.3f);
                    Glow(staticRoot, fp, 3f + (float)rndC.NextDouble() * 2f, new Color(0.75f, 0.8f, 0.9f, 0.18f), SmokeWhite, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
                }

            // 地点：两层圆台
            for (int i = 0; i < pts.Length; i++)
            {
                if (!m.On(i)) continue;
                var n = m.Node(i);
                Glow(staticRoot, pts[i] + new Vector3(0, 0.01f, 0), 1.3f, new Color(0, 0, 0, 0.8f), shadowTex);
                Prim(PrimitiveType.Cylinder, staticRoot, pts[i] + new Vector3(0, 0.05f, 0), new Vector3(0.78f, 0.05f, 0.78f), new Color(0.24f, 0.26f, 0.33f));
                Prim(PrimitiveType.Cylinder, staticRoot, pts[i] + new Vector3(0, 0.11f, 0), new Vector3(0.6f, 0.03f, 0.6f), new Color(0.38f, 0.41f, 0.50f));
                if (n.kind == "station") Prim(PrimitiveType.Cube, staticRoot, pts[i] + new Vector3(0.38f, 0.3f, 0.2f), new Vector3(0.08f, 0.6f, 0.08f), new Color(0.35f, 0.7f, 1f));
            }
            FrameCamera();
        }

        static readonly Dictionary<string, Texture2D> texCache = new Dictionary<string, Texture2D>();
        /// <summary>放一个 Kenney 城市模型（换成不受光材质、加颜色）。没有这个模型时回传 null。</summary>
        GameObject CityModel(string name, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Color tint)
        {
            string path = name.Contains("/") ? name : "City/" + name;
            string folder = path.Substring(0, path.IndexOf('/'));
            if (!modelCache.TryGetValue(path, out var pf)) { pf = Resources.Load<GameObject>("Models/" + path); modelCache[path] = pf; }
            if (pf == null) return null;
            if (!texCache.TryGetValue(folder, out var cityTex)) { cityTex = Resources.Load<Texture2D>("Models/" + folder + "/Textures/colormap"); texCache[folder] = cityTex; }
            var go = Instantiate(pf, parent); SetLayer(go);
            go.transform.localPosition = pos; go.transform.localRotation = folder == "Street" ? rot * pf.transform.localRotation : rot;   // Quaternius 的 FBX 靠自带的旋转站起来
            go.transform.localScale = Vector3.Scale(go.transform.localScale, scale);
            var mpb = new MaterialPropertyBlock();
            mpb.SetColor("_BaseColor", tint); mpb.SetColor("_Color", tint);
            if (cityTex != null) { mpb.SetTexture("_BaseMap", cityTex); mpb.SetTexture("_MainTex", cityTex); }
            mpb.SetVector("_BaseMap_ST", new Vector4(1, 1, 0, 0)); mpb.SetVector("_MainTex_ST", new Vector4(1, 1, 0, 0));
            if (cityTex == null)
            {
                // 自然包：每一块（树叶、树干）用它原本材质的颜色，再乘上夜色
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                {
                    var src = r.sharedMaterials;
                    var mats = new Material[Mathf.Max(1, src.Length)];
                    for (int k = 0; k < mats.Length; k++) mats[k] = opaque;
                    r.sharedMaterials = mats;
                    for (int k = 0; k < mats.Length; k++)
                    {
                        var m0 = k < src.Length ? src[k] : null;
                        Color c = m0 == null ? Color.white : m0.HasProperty("_BaseColor") ? m0.GetColor("_BaseColor") : m0.HasProperty("_Color") ? m0.color : Color.white;
                        var mk = new MaterialPropertyBlock();
                        var cc = new Color(c.r * tint.r, c.g * tint.g, c.b * tint.b, 1f);
                        mk.SetColor("_BaseColor", cc); mk.SetColor("_Color", cc);
                        mk.SetTexture("_BaseMap", Texture2D.whiteTexture); mk.SetTexture("_MainTex", Texture2D.whiteTexture);
                        r.SetPropertyBlock(mk, k);
                    }
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                return go;
            }
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                for (int k = 0; k < mats.Length; k++) mats[k] = opaque;
                r.sharedMaterials = mats; r.SetPropertyBlock(mpb);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return go;
        }

        /// <summary>模型在 root 自己坐标里的范围（不受 root 旋转影响）。</summary>
        static Bounds LocalBounds(Transform root)
        {
            bool any = false; var b = new Bounds();
            var w2l = root.worldToLocalMatrix;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                var mb = mf.sharedMesh.bounds; var mx = w2l * mf.transform.localToWorldMatrix;
                for (int k = 0; k < 8; k++)
                {
                    var c = mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                    var w = mx.MultiplyPoint3x4(c);
                    if (!any) { b = new Bounds(w, Vector3.zero); any = true; } else b.Encapsulate(w);
                }
            }
            return b;
        }
        /// <summary>把模型缩放到指定高度，脚底贴地（在父物体的坐标里量，模型自带的旋转、缩放都算进去）。</summary>
        static void FitHeight(GameObject go, float h)
        {
            var t = go.transform; var space = t.parent;
            var b = BoundsIn(t, space); if (b.size.y < 0.0001f && b.size.x < 0.0001f) return;
            // 还是躺着的话（高度比宽度小很多），试着把它转起来：挑站得最高的那个方向
            if (Mathf.Max(b.size.x, b.size.z) > b.size.y * 1.3f)
            {
                var r0 = t.localRotation; Quaternion best = r0; float bestH = b.size.y;
                foreach (var e in new[] { new Vector3(-90, 0, 0), new Vector3(90, 0, 0), new Vector3(0, 0, 90), new Vector3(0, 0, -90) })
                {
                    t.localRotation = r0 * Quaternion.Euler(e); float hh = BoundsIn(t, space).size.y;
                    if (hh > bestH * 1.05f) { bestH = hh; best = t.localRotation; }
                }
                t.localRotation = best; b = BoundsIn(t, space);
            }
            if (b.size.y < 0.0001f) return;
            t.localScale *= h / b.size.y;
            b = BoundsIn(t, space);
            t.localPosition += new Vector3(0, t.localPosition.y - b.min.y, 0);
        }
        static Bounds BoundsIn(Transform root, Transform space)
        {
            bool any = false; var b = new Bounds();
            var w2l = space != null ? space.worldToLocalMatrix : Matrix4x4.identity;
            var meshes = root.GetComponentsInChildren<MeshFilter>().Where(mf => mf.sharedMesh != null).Select(mf => (mf.sharedMesh, mf.transform))
                .Concat(root.GetComponentsInChildren<SkinnedMeshRenderer>().Where(sk => sk.sharedMesh != null).Select(sk => (sk.sharedMesh, sk.transform)));
            foreach (var (mesh, mt) in meshes)
            {
                var mb = mesh.bounds; var mx = w2l * mt.localToWorldMatrix;
                for (int k = 0; k < 8; k++)
                {
                    var c = mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                    var w = mx.MultiplyPoint3x4(c);
                    if (!any) { b = new Bounds(w, Vector3.zero); any = true; } else b.Encapsulate(w);
                }
            }
            return b;
        }
        /// <summary>拿在手上的枪（Quaternius Gun Pack）：最长的那一边朝前，缩到指定长度。</summary>
        void HoldGun(Transform hand, string name, float length, Vector3 lp)
        {
            if (hand == null) return;
            var pf = Resources.Load<GameObject>("Models/Guns/" + name); if (pf == null) return;
            var holder = new GameObject("Gun").transform; holder.SetParent(hand, false); holder.gameObject.layer = Layer;
            holder.position = hand.position + hand.rotation * lp; holder.rotation = hand.rotation;
            var ps = hand.lossyScale; holder.localScale = new Vector3(1f / Mathf.Max(0.0001f, ps.x), 1f / Mathf.Max(0.0001f, ps.y), 1f / Mathf.Max(0.0001f, ps.z));
            var gun = Instantiate(pf, holder); SetLayer(gun.gameObject); gun.transform.localPosition = Vector3.zero; gun.transform.localRotation = Quaternion.identity;
            var b = LocalBounds(holder);
            var sz = b.size; Quaternion turn = sz.x >= sz.y && sz.x >= sz.z ? Quaternion.Euler(0, -90, 0) : sz.y >= sz.z ? Quaternion.Euler(90, 0, 0) : Quaternion.identity;
            gun.transform.localRotation = turn;
            b = LocalBounds(holder); float L = Mathf.Max(0.0001f, b.size.z);
            gun.transform.localScale *= length / L;
            b = LocalBounds(holder); gun.transform.localPosition -= new Vector3(b.center.x, b.center.y, b.min.z + b.size.z * 0.3f);
            foreach (var r in gun.GetComponentsInChildren<Renderer>())
            {
                var src = r.sharedMaterials; var mats = new Material[Mathf.Max(1, src.Length)];
                for (int k = 0; k < mats.Length; k++) mats[k] = opaque;
                r.sharedMaterials = mats;
                for (int k = 0; k < mats.Length; k++)
                {
                    var m0 = k < src.Length ? src[k] : null;
                    Color c = m0 == null ? new Color(0.2f, 0.2f, 0.22f) : m0.HasProperty("_BaseColor") ? m0.GetColor("_BaseColor") : m0.HasProperty("_Color") ? m0.color : Color.gray;
                    var mk = new MaterialPropertyBlock(); mk.SetColor("_BaseColor", c); mk.SetColor("_Color", c);
                    mk.SetTexture("_BaseMap", Texture2D.whiteTexture); mk.SetTexture("_MainTex", Texture2D.whiteTexture);
                    r.SetPropertyBlock(mk, k);
                }
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        /// <summary>所有地点围起来的凸包（XZ 平面，逆时针）。</summary>
        static List<Vector3> Hull(Vector3[] pts)
        {
            var ps = pts.OrderBy(p => p.x).ThenBy(p => p.z).ToList();
            if (ps.Count < 3) return ps;
            float Cross(Vector3 o, Vector3 a, Vector3 b) => (a.x - o.x) * (b.z - o.z) - (a.z - o.z) * (b.x - o.x);
            var lower = new List<Vector3>(); var upper = new List<Vector3>();
            foreach (var p in ps) { while (lower.Count >= 2 && Cross(lower[lower.Count - 2], lower[lower.Count - 1], p) <= 0) lower.RemoveAt(lower.Count - 1); lower.Add(p); }
            for (int i = ps.Count - 1; i >= 0; i--) { var p = ps[i]; while (upper.Count >= 2 && Cross(upper[upper.Count - 2], upper[upper.Count - 1], p) <= 0) upper.RemoveAt(upper.Count - 1); upper.Add(p); }
            lower.RemoveAt(lower.Count - 1); upper.RemoveAt(upper.Count - 1); lower.AddRange(upper); return lower;
        }

        /// <summary>点在凸包里面，或离凸包边不到 margin。</summary>
        static bool InsideHull(List<Vector3> h, Vector3 p, float margin)
        {
            if (h.Count < 3) return false;
            bool inside = true;
            for (int i = 0; i < h.Count; i++)
            {
                var a = h[i]; var b = h[(i + 1) % h.Count];
                if ((b.x - a.x) * (p.z - a.z) - (b.z - a.z) * (p.x - a.x) < 0) { inside = false; break; }
            }
            if (inside) return true;
            for (int i = 0; i < h.Count; i++) if (DistSeg(p, h[i], h[(i + 1) % h.Count]) < margin) return true;
            return false;
        }

        /// <summary>外州要放树或石头的机会（吉隆坡不放）。</summary>
        static string NaturePick(string map, System.Random r)
        {
            double x = r.NextDouble();
            switch (map)
            {
                case "pahang": return x < 0.85 ? (r.Next(2) == 0 ? "tree_pineTallA" : "tree_pineRoundB") : null;
                case "perak": return x < 0.35 ? (r.Next(2) == 0 ? "rock_tallB" : "rock_largeA") : x < 0.6 ? "tree_default_dark" : null;
                case "johor": return x < 0.5 ? (r.Next(3) == 0 ? "plant_bushLarge" : r.Next(2) == 0 ? "tree_fat_darkh" : "tree_palmBend") : null;
                case "melaka": return x < 0.35 ? (r.Next(2) == 0 ? "tree_palmTall" : "tree_thin_dark") : null;
                case "penang": return x < 0.35 ? (r.Next(2) == 0 ? "tree_palmTall" : "tree_palmBend") : x < 0.42 ? "rock_largeC" : null;
                default: return null;
            }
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

        /// <summary>把所有地点放进画面正中间、尽量放大（留一点边给地名和棋子）。</summary>
        void FrameCamera()
        {
            if (Cam == null || map == null) return;
            var all = Enumerable.Range(0, map.nodes.Length).Where(i => map.On(i)).Select(i => World(map.Node(i))).ToArray();
            // 镜头只框住城市中心那一块；长出来的外围地点要拖地图去看
            var pts = Enumerable.Range(0, map.nodes.Length).Where(i => map.On(i) && map.Node(i).x >= -0.05f && map.Node(i).x <= 1.05f && map.Node(i).y >= -0.05f && map.Node(i).y <= 1.05f).Select(i => World(map.Node(i))).ToArray();
            if (pts.Length < 3) pts = all;
            var c = new Vector3(pts.Average(p => p.x), 0, pts.Average(p => p.z));
            var rot = Quaternion.Euler(54f, 0, 0);
            Cam.transform.localRotation = rot;
            float dist = 14f; var focus = c;
            var check = new List<Vector3>();
            foreach (var p in pts) { check.Add(p + new Vector3(0, 1.1f, 0)); check.Add(p + new Vector3(0, 0, -0.35f)); check.Add(p + new Vector3(-0.5f, 0, 0)); check.Add(p + new Vector3(0.5f, 0, 0)); }
            for (int it = 0; it < 12; it++)
            {
                Cam.transform.localPosition = focus - rot * Vector3.forward * dist;
                float minX = 9, maxX = -9, minY = 9, maxY = -9;
                foreach (var q in check)
                {
                    var v = Cam.WorldToViewportPoint(root.TransformPoint(q));
                    minX = Mathf.Min(minX, v.x); maxX = Mathf.Max(maxX, v.x); minY = Mathf.Min(minY, v.y); maxY = Mathf.Max(maxY, v.y);
                }
                float viewH = 2f * dist * Mathf.Tan(Cam.fieldOfView * 0.5f * Mathf.Deg2Rad), viewW = viewH * Cam.aspect;
                float dx = (minX + maxX) / 2f - 0.5f, dy = (minY + maxY) / 2f - 0.44f;
                focus += rot * Vector3.right * dx * viewW + rot * Vector3.up * dy * viewH;
                float fill = Mathf.Max((maxX - minX) / 0.92f, (maxY - minY) / 0.80f);
                dist *= Mathf.Lerp(1f, fill, 0.8f);
            }
            camBase = focus - rot * Vector3.forward * dist; camDist = dist; pan = Vector3.zero; focusBase = focus;
            float mx = all.Min(p => p.x), Mx = all.Max(p => p.x), mz = all.Min(p => p.z), Mz = all.Max(p => p.z);
            float px = pts.Min(p => p.x), Px = pts.Max(p => p.x), pz = pts.Min(p => p.z), Pz = pts.Max(p => p.z);
            panMin = new Vector3(Mathf.Min(-1.5f, mx - px - 1f), 0, Mathf.Min(-2f, mz - pz - 1.5f));
            panMax = new Vector3(Mathf.Max(1.5f, Mx - Px + 1f), 0, Mathf.Max(2f, Mz - Pz + 1.5f));
            Cam.transform.localPosition = camBase;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = dist * 0.9f; RenderSettings.fogEndDistance = dist * 2.2f;
        }

        // ---------------- 动态：棋子、光圈、箭头 ----------------

        int lastNight = -1;
        public void Refresh(GameManager gm)
        {
            var s = gm.S; var m = gm.Map;
            bool snap = s.night != lastNight; lastNight = s.night;
            darkTier = gm.DarkTier; weather = s.weather ?? "";
            if (builtKey != gm.MapKey || staticRoot == null) { BuildStatic(m); builtKey = gm.MapKey; }
            Clear(dynRoot); pulses.Clear(); spinners.Clear(); flows.Clear();
            var pts = m.nodes.Select(World).ToArray();
            bool eye = s.eye;
            Cam.backgroundColor = eye ? new Color(0.09f, 0.01f, 0.02f) : weather == "blackout" || darkTier == 2 ? new Color(0.012f, 0.014f, 0.025f) : new Color(0.025f, 0.03f, 0.05f);
            RenderSettings.fogColor = Cam.backgroundColor;

            // 今晚多出来的路：一串发光的虚线
            foreach (var e in m.extra)
            {
                Vector3 a = pts[e[0]], b = pts[e[1]]; float len = (b - a).magnitude; int n = Mathf.Max(3, Mathf.RoundToInt(len / 0.28f));
                for (int k = 1; k < n; k++)
                {
                    var q = Vector3.Lerp(a, b, k / (float)n) + new Vector3(0, 0.05f, 0);
                    var dash = Prim(PrimitiveType.Cube, dynRoot, q, new Vector3(0.08f, 0.02f, 0.14f), new Color(0.4f, 0.9f, 1f)).transform;
                    dash.localRotation = Quaternion.LookRotation((b - a).normalized);
                    if (k % 2 == 0) pulses.Add((Glow(dynRoot, q, 0.4f, new Color(0.3f, 0.85f, 1f, 0.45f)), k * 0.6f));
                }
            }
            // 雨、烟花
            SetWeather(weather);

            // 降头陷阱：路中间埋着的降头瓮
            foreach (var e in m.edges)
            {
                int key = GameState.TrapKey(e[0], e[1]);
                if (s.traps.Contains(key) && !s.cut.Contains(key) && gm.TrapVisible(key))
                    Trap(dynRoot, (pts[e[0]] + pts[e[1]]) / 2, pts[e[1]] - pts[e[0]]);
                // 执剑破煞官的符网：紫色的网格横在路上
                if (s.nets.Contains(key))
                {
                    var mid = (pts[e[0]] + pts[e[1]]) / 2; var dir = (pts[e[1]] - pts[e[0]]).normalized; var side = Vector3.Cross(Vector3.up, dir);
                    for (int k = -1; k <= 1; k++)
                        Prim(PrimitiveType.Cube, dynRoot, mid + dir * (k * 0.12f) + new Vector3(0, 0.06f, 0), new Vector3(0.02f, 0.02f, 0.5f), new Color(0.75f, 0.45f, 1f)).transform.rotation = Quaternion.LookRotation(side);
                    pulses.Add((Glow(dynRoot, mid + new Vector3(0, 0.04f, 0), 0.9f, new Color(0.7f, 0.4f, 1f, 0.5f)), mid.x));
                }
            }
            // 封域小组布好的符阵：紫色的圈
            foreach (var sn in s.sealedNodes) if (sn < pts.Length) { pulses.Add((Glow(dynRoot, pts[sn] + new Vector3(0, 0.05f, 0), 1.8f, new Color(0.7f, 0.35f, 1f, 0.6f), ringTex), sn * 0.3f)); }
            // 钉枪手在瞄准：一条红线从他指到你
            foreach (var ah in s.hunters.Where(x => x.alive && x.aim && x.stun == 0 && gm.Visible(x)))
            {
                var a0 = pts[ah.at] + new Vector3(0, 0.5f, 0); var b0 = pts[s.node] + new Vector3(0, 0.5f, 0); var mid = (a0 + b0) / 2;
                var ln = Prim(PrimitiveType.Cube, dynRoot, mid, new Vector3(0.03f, 0.03f, (b0 - a0).magnitude), new Color(1f, 0.1f, 0.15f)).transform;
                ln.rotation = Quaternion.LookRotation(b0 - a0);
            }
            // 无人机看得到的范围：3 格内的地点亮一圈淡红
            foreach (var dr in s.hunters.Where(x => x.alive && x.type == "drone" && x.stun == 0 && gm.Visible(x) && s.weather != "rain"))
            {
                var dd = gm.Bfs(dr.at, null);
                for (int i = 0; i < pts.Length; i++) if (m.On(i) && dd[i] >= 0 && dd[i] <= 3) Glow(dynRoot, pts[i] + new Vector3(0, 0.03f, 0), 1.3f, new Color(1f, 0.15f, 0.2f, 0.22f), ringTex);
            }

            for (int i = 0; i < pts.Length; i++)
            {
                var p = pts[i];
                if (!m.On(i)) continue;
                if (s.safes.Contains(i))
                {
                    House(dynRoot, p);
                    // 门：锁着是红灯，开了是绿灯
                    bool open = gm.DoorOpen(i);
                    // 门口上方一盏小灯（不再是一大圈光，免得被看成范围）
                    Glow(dynRoot, p + new Vector3(0, 0.62f, -0.42f), 0.16f, open ? new Color(0.3f, 1f, 0.5f, 0.95f) : new Color(1f, 0.25f, 0.3f, 0.95f), glowTex, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
                }
                if (gm.IsLair(i)) Lair(dynRoot, p);
                if (gm.Burnt(i)) Burnt(dynRoot, p);
                string who = gm.PersonAt(i);
                if (who != null && gm.SceneAt(i) != null)
                    pulses.Add((Glow(dynRoot, p + new Vector3(0.42f, 0.12f, 0.18f), 1.1f, new Color(1f, 0.55f, 0.75f, 0.75f)), i * 0.4f));
                if ((i == gm.JobNode || (i == s.sideNode && !s.sideDone && !string.IsNullOrEmpty(s.sideText))) && who == null) Lantern(dynRoot, p);
                if (s.qnodes.Contains(i))
                {
                    // 浮在空中、慢慢转的金色问号（用小方块拼）
                    var q = new GameObject("Question").transform; q.SetParent(dynRoot, false); q.localPosition = p + new Vector3(0, 0.95f, 0); q.gameObject.layer = Layer;
                    string[] rows = { ".###.", "#...#", "....#", "...#.", "..#..", ".....", "..#.." };
                    const float v = 0.075f;
                    for (int r = 0; r < rows.Length; r++)
                        for (int cI = 0; cI < 5; cI++)
                            if (rows[r][cI] == '#')
                                Prim(PrimitiveType.Cube, q, new Vector3((cI - 2) * v, (3 - r) * v, 0), new Vector3(v * 0.96f, v * 0.96f, v * 1.6f), QColor(gm.QKind(i)));
                    spinners.Add(q);
                    Glow(dynRoot, p + new Vector3(0, 0.95f, 0), 0.9f, new Color(1f, 0.75f, 0.25f, 0.45f), glowTex, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
                    Glow(dynRoot, p + new Vector3(0, 0.14f, 0), 1.2f, new Color(1f, 0.75f, 0.2f, 0.6f));
                }
                if (i == s.blocked) Prim(PrimitiveType.Cube, dynRoot, p + new Vector3(0, 0.3f, 0), new Vector3(0.7f, 0.4f, 0.05f), new Color(1f, 0.85f, 0.3f));
                if (i == s.decoy) Pawn(dynRoot, p + new Vector3(-0.4f, 0, 0), new Color(0.9f, 0.85f, 0.7f), 1.5f);
                if (gm.CanMoveTo(i))
                {
                    var ring = Glow(dynRoot, p + new Vector3(0, 0.16f, 0), Clean ? 1.1f : 1.25f, Clean ? new Color(0.3f, 0.95f, 0.85f, 0.95f) : new Color(1f, 0.78f, 0.3f, 0.95f), ringTex);   // 能走的地方：青色圈（跟你同一个颜色）
                    pulses.Add((ring, i * 0.7f));
                    // 减法版：只有这一步走得到的路才亮
                    if (Clean && m.edges.Any(e => (e[0] == s.node && e[1] == i) || (e[1] == s.node && e[0] == i)))
                        FlowArrows(pts[s.node], pts[i], new Color(0.3f, 0.95f, 0.85f), 2, 1.25f);   // 你能走的路：青色箭头往外流
                }
            }

            // 彭亨的雾：看不见的猎人，只看得到脚步声的涟漪
            foreach (var h in s.hunters.Where(x => gm.Heard(x)))
                pulses.Add((Glow(dynRoot, pts[h.at] + new Vector3(0, 0.13f, 0), 1.0f, new Color(0.75f, 0.78f, 0.85f, 0.55f), ringTex), h.at * 0.5f));

            // 猎人的下一步（地上的箭头）
            foreach (var h in s.hunters.Where(x => gm.Visible(x)))
            {
                if (h.next < 0 || h.next == h.at || h.stun > 0) continue;
                var a = pts[h.at]; var b = pts[h.next];
                var col = h.alert ? new Color(1f, 0.2f, 0.28f) : new Color(0.75f, 0.75f, 0.8f);
                // 会动的箭头：一个个「>」从猎人身上流向他下一步要去的地方
                FlowArrows(a, b, col, 3, 1.5f);
                // 要冲刺了：第二段也画出来，箭头更大
                if (h.next2 >= 0 && h.next2 != h.next && !gm.Deaf) FlowArrows(b, pts[h.next2], new Color(1f, 0.1f, 0.15f), 3, 1.9f);
                // 听觉失去：再画一个假的箭头，跟真的一模一样
                if (gm.Deaf && h.fake >= 0) FlowArrows(a, pts[h.fake], col, 3, 1.5f);
                // 献出听觉的那一晚：连第二步也看得到
                int p2 = gm.Peek2(h);
                if (p2 >= 0 && p2 != h.next && h.next2 < 0) FlowArrows(b, pts[p2], new Color(col.r, col.g, col.b, 0.6f), 2, 1.1f);
            }

            // 棋子（持久的，走路时平滑移动）
            var alive = new HashSet<string>();
            SetPawn("me", pts[s.node], new Color(0.3f, 0.95f, 0.85f), 1.6f, alive, true);
            // 你走到画面边缘：镜头自动跟过去
            if (Cam != null)
            {
                Cam.transform.localPosition = camBase + pan;
                var v = Cam.WorldToViewportPoint(root.TransformPoint(pts[s.node]));
                if (v.x < 0.12f || v.x > 0.88f || v.y < 0.18f || v.y > 0.85f)
                {
                    pan.x = Mathf.Clamp(pts[s.node].x - focusBase.x, panMin.x, panMax.x);
                    pan.z = Mathf.Clamp(pts[s.node].z - focusBase.z, panMin.z, panMax.z);
                    Cam.transform.localPosition = camBase + pan;
                }
            }
            if (s.ghost >= 15) SetPawn("echo", pts[s.node] + new Vector3(-0.12f, 0, 0.12f), new Color(0.3f, 0.95f, 0.85f), 1.6f, alive, true, null, true);
            for (int i = 0; i < s.hunters.Count; i++)
            {
                var h = s.hunters[i]; if (!gm.Visible(h)) continue;
                int k = s.hunters.Take(i).Count(o => gm.Visible(o) && o.at == h.at);
                int share = k + (h.at == s.node ? 1 : 0);
                var off = share == 0 ? Vector3.zero : Quaternion.Euler(0, 120f * share, 0) * new Vector3(0.38f, 0, 0);
                var col = h.stun > 0 ? new Color(0.5f, 0.5f, 0.55f) : h.alert ? new Color(1f, 0.2f, 0.28f) : new Color(0.95f, 0.5f, 0.35f);
                if (h.type == "pozhazu") col = h.stun > 0 ? col : new Color(0.35f, 0.35f, 0.4f);
                SetPawn("h" + i + h.type, pts[h.at] + off, col, h.type == "laogui" ? 1.7f : 1.4f, alive, false, h);
                // 猎人面向他下一步要去的方向；原地不动的，就背对着你
                var face = h.next >= 0 && h.next != h.at && h.next < pts.Length ? pts[h.next] - pts[h.at] : pts[h.at] - pts[s.node];
                if (h.alert && h.next == h.at) face = pts[s.node] - pts[h.at];
                if (pawns.TryGetValue("h" + i + h.type, out var ptr) && ptr.GetComponent<PawnRig>() is PawnRig pr) { face.y = 0; pr.face = face.sqrMagnitude > 0.0001f ? face.normalized : Vector3.zero; }
            }
            // 住在地图上的人
            for (int i = 0; i < pts.Length; i++)
            {
                string who = gm.PersonAt(i); if (who == null) continue;
                SetPawn("npc" + who, pts[i] + new Vector3(0.42f, 0, 0.18f), new Color(1f, 0.6f, 0.78f), 1.4f, alive, false, null, false, NpcModel(who));
            }
            // 鬼化 70 以上的幻影：远远站着一个人，走近就消失
            if (gm.Phantom >= 0 && gm.Phantom < pts.Length) SetPawn("phantom", pts[gm.Phantom], new Color(0.12f, 0.02f, 0.04f), 1.3f, alive, false, null, false, "character-male-c");
            // 护送：跟在你后面一步的人
            if (gm.EscortAt >= 0 && gm.EscortAt < pts.Length) SetPawn("escort", pts[gm.EscortAt] + new Vector3(-0.38f, 0, -0.2f), new Color(0.6f, 0.9f, 1f), 1.3f, alive, false, null, false, gm.EscortWho != "" ? NpcModel(gm.EscortWho) : "character-female-b");
            foreach (var k in pawns.Keys.ToList()) if (!alive.Contains(k)) { Destroy(pawns[k].gameObject); pawns.Remove(k); pawnTarget.Remove(k); }
            if (snap) foreach (var kv in pawns) kv.Value.localPosition = pawnTarget[kv.Key];
            if (snap && pawns.TryGetValue("me", out var meT)) YouMarker(meT);
        }

        static string NpcModel(string who) => who switch
        {
            "苏棠" => "character-female-f",
            "陈砚" => "character-female-d",
            "老鬼" => "character-male-b",
            "父亲" => "character-male-a",
            _ => "character-female-b",
        };

        void SetPawn(string key, Vector3 pos, Color col, float size, HashSet<string> alive, bool player, Hunter h = null, bool echo = false, string model = null)
        {
            alive.Add(key);
            string sig = key + col.ToString() + size + (h != null && h.alert) + (h != null ? h.stun : 0);
            if (pawns.TryGetValue(key, out var tr) && tr.name != sig) { Destroy(tr.gameObject); pawns.Remove(key); }
            if (!pawns.ContainsKey(key))
            {
                var t0 = Pawn(root, pos, col, size, player, h, echo, model); t0.name = sig;
                pawns[key] = t0;
            }
            pawnTarget[key] = pos;
        }

        static readonly Dictionary<string, GameObject> modelCache = new Dictionary<string, GameObject>();
        static Texture2D colormap; static readonly Dictionary<string, Texture2D> kitMaps = new Dictionary<string, Texture2D>();

        static string ModelFor(bool player, Hunter h)
        {
            if (player || h == null) return "character-male-f";
            switch (h.type)
            {
                case "streamer": return "character-male-e";
                case "agent": return "character-male-c";
                case "pozhazu": return "character-soldier";
                case "laogui": return "character-male-b";
                case "dog": return "Proto/animal-dog";
                case "drone": return "Tower/enemy-ufo-a";
                case "thermal": return "character-female-f";
                case "sword": return "character-soldier";
                case "compass": return "character-female-d";
                case "nailgun": return "character-male-c";
                case "radar": return "Cars/van";
                case "sealer": return "character-female-b";
                case "aqi": return "character-male-a";
                default: return "character-male-g";
            }
        }

        static Color TintFor(bool player, Hunter h, bool echo)
        {
            if (echo) return new Color(0.15f, 0.75f, 0.7f);
            if (player) return Color.white;
            if (h == null) return new Color(1f, 0.95f, 0.8f);
            if (h.stun > 0) return new Color(0.45f, 0.45f, 0.5f);
            switch (h.type)
            {
                case "bounty": return new Color(0.85f, 0.68f, 0.52f);
                case "agent": return new Color(0.8f, 0.85f, 1f);
                case "pozhazu": return new Color(0.26f, 0.26f, 0.3f);
                case "laogui": return new Color(0.62f, 0.5f, 0.45f);
                case "dog": return new Color(0.75f, 0.6f, 0.45f);
                case "drone": return new Color(0.75f, 0.78f, 0.85f);
                case "thermal": return new Color(0.7f, 0.85f, 1f);
                case "sword": return new Color(0.85f, 0.7f, 0.35f);
                case "compass": return new Color(0.75f, 0.55f, 0.95f);
                case "nailgun": return new Color(0.45f, 0.5f, 0.75f);
                case "radar": return new Color(0.95f, 0.95f, 1f);
                case "sealer": return new Color(0.8f, 0.6f, 1f);
                case "aqi": return new Color(1f, 0.6f, 0.45f);
                default: return Color.white;
            }
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var r = FindDeep(c, name); if (r != null) return r; }
            return null;
        }

        void SetLayer(GameObject go) { go.layer = Layer; foreach (Transform c in go.transform) SetLayer(c.gameObject); }

        /// <summary>人物棋子：Kenney 的人物模型 + 各自的道具；没有模型时退回简单的方块小人。</summary>
        Transform Pawn(Transform parent, Vector3 pos, Color col, float size, bool player = false, Hunter h = null, bool echo = false, string model = null)
        {
            var go = new GameObject("Pawn"); go.layer = Layer; go.transform.SetParent(parent, false); go.transform.localPosition = pos;
            var tr = go.transform;
            Glow(tr, new Vector3(0, 0.02f, 0), 0.8f * size, new Color(0, 0, 0, echo ? 0.3f : 0.9f), shadowTex);
            if (!echo) Glow(tr, new Vector3(0, 0.15f, 0), 1.2f * size, new Color(col.r, col.g, col.b, player ? 0.7f : 0.5f));

            string id = model ?? ModelFor(player, h);
            if (!modelCache.TryGetValue(id, out var prefab)) { prefab = Resources.Load<GameObject>("Models/" + id); modelCache[id] = prefab; }
            if (colormap == null) colormap = Resources.Load<Texture2D>("Models/Textures/colormap");
            Texture2D cmap = colormap;
            bool kit = id.Contains("/");   // 别的素材包：用自己文件夹的 colormap，不挂道具
            if (kit)
            {
                string folder = id.Substring(0, id.IndexOf('/'));
                if (!kitMaps.TryGetValue(folder, out cmap)) { cmap = Resources.Load<Texture2D>("Models/" + folder + "/Textures/colormap"); kitMaps[folder] = cmap; }
            }
            var rig = go.AddComponent<PawnRig>();
            float height = 0.78f * size * (h != null && h.type == "laogui" ? 1.15f : h != null && h.type == "dog" ? 0.5f : h != null && h.type == "drone" ? 1.05f : h != null && h.type == "radar" ? 0.6f : 1f);

            if (h != null && h.type == "drone")
            {
                rig.body = DroneModel(tr, echo);
            }
            else if (prefab != null)
            {
                var body = Instantiate(prefab, tr);
                body.name = "Body"; SetLayer(body);
                body.transform.localPosition = Vector3.zero; body.transform.localRotation = Quaternion.Euler(0, 180f, 0);
                var tint = model != null ? new Color(0.95f, 0.9f, 0.92f) : TintFor(player, h, echo);
                var mpb = new MaterialPropertyBlock();
                mpb.SetColor("_BaseColor", tint); mpb.SetColor("_Color", tint);
                if (cmap != null) { mpb.SetTexture("_BaseMap", cmap); mpb.SetTexture("_MainTex", cmap); }
                mpb.SetVector("_BaseMap_ST", new Vector4(1, 1, 0, 0)); mpb.SetVector("_MainTex_ST", new Vector4(1, 1, 0, 0));
                float top = 0f;
                foreach (var r in body.GetComponentsInChildren<Renderer>())
                {
                    var mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                    for (int k = 0; k < mats.Length; k++) mats[k] = opaque;
                    r.sharedMaterials = mats; r.SetPropertyBlock(mpb);
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
                    if (r is SkinnedMeshRenderer sk && sk.sharedMesh != null) top = Mathf.Max(top, sk.sharedMesh.bounds.max.y * sk.transform.lossyScale.y);
                    else if (r.GetComponent<MeshFilter>() is MeshFilter mf && mf.sharedMesh != null) top = Mathf.Max(top, mf.sharedMesh.bounds.max.y * r.transform.lossyScale.y);
                }
                float k0 = top > 0.0001f ? height / top : 1f;
                if (k0 > 0.001f && k0 < 1000f) body.transform.localScale *= k0;
                if (h != null && h.type == "dog")
                {
                    // 狗的模型是侧着做的（头朝 +X）：把里面转 -90 度，让它跟人一样朝前；高度用整只狗实际的大小再量一次
                    var fix = Quaternion.Euler(0, -90f, 0);
                    foreach (Transform c in body.transform) { c.localPosition = fix * c.localPosition; c.localRotation = fix * c.localRotation; }
                    var db = BoundsIn(body.transform, tr);
                    if (db.size.y > 0.0001f) body.transform.localScale *= height / db.size.y;
                    db = BoundsIn(body.transform, tr);
                    body.transform.localPosition += new Vector3(0, -db.min.y, 0);
                }
                rig.body = body.transform;
                rig.anim = body.GetComponent<Animation>(); if (rig.anim == null) rig.anim = body.GetComponentInChildren<Animation>();
                if (rig.anim != null) { foreach (AnimationState st in rig.anim) st.wrapMode = WrapMode.Loop; if (rig.anim.GetClip("idle") != null) rig.anim.Play("idle"); }

                // 各自的道具：挂在右手上，跟着动作一起动
                var hand = FindDeep(body.transform, "arm-right");
                var head = FindDeep(body.transform, "head");
                if (!echo && model == null && !kit) Props(hand, head, body.transform, player, h, height);
                if (h != null && h.type == "drone")
                {
                    body.transform.localPosition = new Vector3(0, 1.0f, 0);
                    Glow(tr, new Vector3(0, 0.95f, 0), 0.5f, new Color(1f, 0.2f, 0.25f, 0.9f), glowTex, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
                }
            }
            else
            {
                var dark = col * 0.55f; dark.a = 1;
                var body = new GameObject("Body").transform; body.SetParent(tr, false); body.gameObject.layer = Layer;
                Prim(PrimitiveType.Cylinder, body, new Vector3(0, 0.32f * size, 0), new Vector3(0.18f, 0.2f, 0.18f) * size, col);
                Prim(PrimitiveType.Sphere, body, new Vector3(0, 0.62f * size, 0), Vector3.one * 0.2f * size, col);
                rig.body = body;
            }

            if (h != null && h.alert && h.stun == 0)
            {
                Prim(PrimitiveType.Cube, tr, new Vector3(0, height + 0.22f, 0), new Vector3(0.07f, 0.2f, 0.07f), new Color(1f, 0.2f, 0.28f));
                Prim(PrimitiveType.Cube, tr, new Vector3(0, height + 0.05f, 0), new Vector3(0.07f, 0.07f, 0.07f), new Color(1f, 0.2f, 0.28f));
                Glow(tr, new Vector3(0, height + 0.15f, 0), 0.6f, new Color(1f, 0.2f, 0.28f, 0.6f), glowTex, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
            }
            if (player && !echo) { var halo = Glow(tr, new Vector3(0, height * 0.5f, 0), 1.4f, new Color(0.3f, 1f, 0.9f, 0.25f), glowTex, false); halo.gameObject.AddComponent<FaceCam>().cam = Cam.transform; }
            return tr;
        }

        /// <summary>无人机：方块拼的四旋翼。机身、四只手臂、会转的螺旋桨、底下一盏红色摄像灯，在半空上下浮。</summary>
        Transform DroneModel(Transform tr, bool echo)
        {
            var body = new GameObject("Body").transform; body.SetParent(tr, false); body.gameObject.layer = Layer;
            var frame = new GameObject("Frame").transform; frame.SetParent(body, false); frame.gameObject.layer = Layer; frame.localPosition = new Vector3(0, 1.05f, 0);
            var dark = new Color(0.22f, 0.24f, 0.28f); var mid = new Color(0.55f, 0.58f, 0.64f);
            Prim(PrimitiveType.Cube, frame, Vector3.zero, new Vector3(0.3f, 0.1f, 0.38f), mid);
            Prim(PrimitiveType.Cube, frame, new Vector3(0, 0.07f, -0.02f), new Vector3(0.2f, 0.05f, 0.22f), dark);
            var spin = frame.gameObject.AddComponent<DroneSpin>();
            for (int k = 0; k < 4; k++)
            {
                float ang = 45f + 90f * k; var dir = Quaternion.Euler(0, ang, 0) * Vector3.forward;
                var arm = Prim(PrimitiveType.Cube, frame, dir * 0.24f, new Vector3(0.05f, 0.04f, 0.42f), dark).transform; arm.localRotation = Quaternion.Euler(0, ang, 0);
                var tip = dir * 0.44f;
                Prim(PrimitiveType.Cylinder, frame, tip + new Vector3(0, 0.03f, 0), new Vector3(0.09f, 0.04f, 0.09f), dark);
                var rotor = new GameObject("Rotor").transform; rotor.SetParent(frame, false); rotor.gameObject.layer = Layer; rotor.localPosition = tip + new Vector3(0, 0.08f, 0);
                Prim(PrimitiveType.Cube, rotor, Vector3.zero, new Vector3(0.34f, 0.012f, 0.045f), new Color(0.85f, 0.88f, 0.92f));
                Prim(PrimitiveType.Cube, rotor, Vector3.zero, new Vector3(0.045f, 0.012f, 0.34f), new Color(0.85f, 0.88f, 0.92f));
                spin.rotors.Add(rotor);
                // 每只手臂末端一颗小灯：前面白、后面红
                Glow(frame, tip + new Vector3(0, -0.02f, 0), 0.16f, k < 2 ? new Color(1f, 0.25f, 0.3f, 0.9f) : new Color(0.85f, 0.95f, 1f, 0.9f), glowTex, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
            }
            // 起落架
            Prim(PrimitiveType.Cube, frame, new Vector3(0.11f, -0.1f, 0), new Vector3(0.025f, 0.12f, 0.3f), dark);
            Prim(PrimitiveType.Cube, frame, new Vector3(-0.11f, -0.1f, 0), new Vector3(0.025f, 0.12f, 0.3f), dark);
            // 摄像头：一颗红灯往下照
            Prim(PrimitiveType.Sphere, frame, new Vector3(0, -0.08f, 0.12f), Vector3.one * 0.1f, new Color(0.1f, 0.1f, 0.12f));
            Glow(frame, new Vector3(0, -0.1f, 0.14f), 0.35f, new Color(1f, 0.15f, 0.2f, 0.95f), glowTex, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
            if (!echo) Glow(tr, new Vector3(0, 0.03f, 0), 0.7f, new Color(1f, 0.15f, 0.2f, 0.35f));   // 照在地上的一小块红光
            return body;
        }

        /// <summary>道具。尺寸都按模型的世界大小（棋子大约 1.5 高）。</summary>
        void Props(Transform hand, Transform head, Transform body, bool player, Hunter h, float height)
        {
            Transform P(Transform parent, PrimitiveType t, Vector3 lp, Vector3 ls, Color c)
            {
                if (parent == null) return null;
                var g = Prim(t, parent, Vector3.zero, Vector3.one, c).transform;
                g.position = parent.position + parent.rotation * lp; g.rotation = parent.rotation;
                var ps = parent.lossyScale; g.localScale = new Vector3(ls.x / Mathf.Max(0.0001f, ps.x), ls.y / Mathf.Max(0.0001f, ps.y), ls.z / Mathf.Max(0.0001f, ps.z));
                return g;
            }
            float u = height / 1.5f; // 1.5 高的棋子是基准
            if (player)
            {
                P(hand, PrimitiveType.Cube, new Vector3(0, -0.2f, 0.12f) * u, new Vector3(0.1f, 0.18f, 0.03f) * u, new Color(0.55f, 1f, 0.95f));
                return;
            }
            if (h == null) return;
            switch (h.type)
            {
                case "bounty":
                    P(hand, PrimitiveType.Cylinder, new Vector3(0, -0.1f, 0.1f) * u, new Vector3(0.04f, 0.55f, 0.04f) * u, new Color(0.85f, 0.8f, 0.7f));
                    P(hand, PrimitiveType.Cube, new Vector3(0, 0.42f, 0.22f) * u, new Vector3(0.04f, 0.04f, 0.2f) * u, new Color(0.85f, 0.8f, 0.7f));
                    if (head != null) P(head.parent, PrimitiveType.Sphere, new Vector3(0, 0.35f, -0.28f) * u, new Vector3(0.42f, 0.42f, 0.3f) * u, new Color(0.55f, 0.42f, 0.28f));
                    break;
                case "streamer":
                    P(hand, PrimitiveType.Cylinder, new Vector3(0, 0.2f, 0.1f) * u, new Vector3(0.025f, 0.45f, 0.025f) * u, new Color(0.7f, 0.7f, 0.75f));
                    P(hand, PrimitiveType.Cube, new Vector3(0, 0.68f, 0.12f) * u, new Vector3(0.14f, 0.2f, 0.03f) * u, new Color(0.9f, 0.95f, 1f));
                    var ring = Glow(hand, Vector3.zero, 0.5f * u, new Color(1f, 0.85f, 0.45f, 0.9f), ringTex, false);
                    ring.position = hand.position + hand.rotation * (new Vector3(0, 0.68f, 0.14f) * u); ring.gameObject.AddComponent<FaceCam>().cam = Cam.transform;
                    break;
                case "agent":
                    HoldGun(hand, "Pistol_1", 0.26f * u, new Vector3(0, -0.22f, 0.1f) * u);
                    var beam = Glow(body.parent, Vector3.zero, 1f, new Color(1f, 0.9f, 0.55f, 0.35f), glowTex, true);
                    beam.localScale = new Vector3(0.7f, 1.8f, 1f) * u;
                    beam.position = body.position + body.forward * 1.0f * u + Vector3.up * 0.04f;
                    beam.rotation = Quaternion.LookRotation(body.forward) * Quaternion.Euler(90, 0, 0);
                    beam.SetParent(body, true);
                    break;
                case "pozhazu":
                    if (head != null) P(head, PrimitiveType.Cube, new Vector3(0, 0.12f, 0.22f) * u, new Vector3(0.3f, 0.06f, 0.04f) * u, new Color(1f, 0.15f, 0.2f));
                    if (head != null) for (int k = 0; k < 5; k++) P(head.parent, PrimitiveType.Cylinder, new Vector3(-0.16f + k * 0.08f, 0.32f - Mathf.Abs(k - 2) * 0.04f, 0.17f) * u, new Vector3(0.06f, 0.01f, 0.06f) * u, new Color(1f, 0.8f, 0.3f));
                    break;
                case "laogui":
                    HoldGun(hand, "Shotgun_SawedOff", 0.42f * u, new Vector3(0, -0.22f, 0.12f) * u);
                    if (head != null) { P(head, PrimitiveType.Cylinder, new Vector3(0, 0.3f, 0) * u, new Vector3(0.62f, 0.02f, 0.62f) * u, new Color(0.12f, 0.1f, 0.08f)); P(head, PrimitiveType.Cylinder, new Vector3(0, 0.38f, 0) * u, new Vector3(0.34f, 0.1f, 0.34f) * u, new Color(0.12f, 0.1f, 0.08f)); }
                    if (head != null) P(head, PrimitiveType.Cube, new Vector3(0.1f, 0.05f, 0.24f) * u, new Vector3(0.03f, 0.03f, 0.12f) * u, new Color(1f, 0.3f, 0.2f));
                    break;
                case "sword":   // 铜钱剑
                    P(hand, PrimitiveType.Cube, new Vector3(0, 0.15f, 0.12f) * u, new Vector3(0.05f, 0.75f, 0.02f) * u, new Color(0.95f, 0.75f, 0.3f));
                    break;
                case "compass": // 罗盘
                    P(hand, PrimitiveType.Cylinder, new Vector3(0, -0.15f, 0.16f) * u, new Vector3(0.22f, 0.015f, 0.22f) * u, new Color(0.8f, 0.6f, 0.3f));
                    P(hand, PrimitiveType.Cube, new Vector3(0, -0.13f, 0.16f) * u, new Vector3(0.02f, 0.01f, 0.16f) * u, new Color(1f, 0.25f, 0.3f));
                    break;
                case "thermal": // 热成像镜 + 步枪
                    if (head != null) P(head, PrimitiveType.Cube, new Vector3(0, 0.12f, 0.22f) * u, new Vector3(0.32f, 0.08f, 0.06f) * u, new Color(0.2f, 1f, 0.6f));
                    HoldGun(hand, "AssaultRifle_1", 0.6f * u, new Vector3(0, -0.22f, 0.12f) * u);
                    break;
                case "nailgun": // 钉枪
                    HoldGun(hand, "SubmachineGun_2", 0.4f * u, new Vector3(0, -0.22f, 0.12f) * u);
                    break;
            }
        }

        /// <summary>降头陷阱：路中间一个封着红符的黑瓮，两边插着小红旗，地上一圈红光。</summary>
        void Trap(Transform parent, Vector3 p, Vector3 dir)
        {
            var g = new GameObject("Trap").transform; g.SetParent(parent, false); g.localPosition = p; g.gameObject.layer = Layer;
            dir.y = 0; if (dir.sqrMagnitude > 0.0001f) g.localRotation = Quaternion.LookRotation(dir.normalized);
            g.localScale = Vector3.one * 1.7f;
            pulses.Add((Glow(g, new Vector3(0, 0.04f, 0), 0.95f, new Color(1f, 0.08f, 0.15f, 0.75f)), 0f));
            var jar = new Color(0.13f, 0.09f, 0.08f);
            Prim(PrimitiveType.Sphere, g, new Vector3(0, 0.14f, 0), new Vector3(0.28f, 0.26f, 0.28f), jar);
            Prim(PrimitiveType.Cylinder, g, new Vector3(0, 0.29f, 0), new Vector3(0.14f, 0.04f, 0.14f), jar);
            var red = new Color(0.95f, 0.12f, 0.16f);
            Prim(PrimitiveType.Cube, g, new Vector3(0, 0.31f, 0), new Vector3(0.05f, 0.02f, 0.26f), red);
            var x = Prim(PrimitiveType.Cube, g, new Vector3(0, 0.31f, 0), new Vector3(0.26f, 0.02f, 0.05f), red).transform;
            Prim(PrimitiveType.Cube, g, new Vector3(0, 0.17f, 0.14f), new Vector3(0.09f, 0.14f, 0.01f), new Color(1f, 0.85f, 0.3f)); // 黄符
            for (int k = -1; k <= 1; k += 2)
            {
                Prim(PrimitiveType.Cylinder, g, new Vector3(k * 0.32f, 0.16f, 0), new Vector3(0.025f, 0.16f, 0.025f), new Color(0.3f, 0.22f, 0.15f));
                Prim(PrimitiveType.Cube, g, new Vector3(k * 0.32f + k * 0.05f, 0.27f, 0), new Vector3(0.1f, 0.07f, 0.01f), red);
            }
            Prim(PrimitiveType.Cube, g, new Vector3(0, 0.09f, 0), new Vector3(0.64f, 0.012f, 0.012f), red); // 红线
            CityModel("Graveyard/candle-multiple", g, new Vector3(0.18f, 0, 0.12f), Quaternion.identity, Vector3.one * 0.35f, new Color(1f, 0.9f, 0.85f));
            Glow(g, new Vector3(0, 0.42f, 0), 0.5f, new Color(1f, 0.15f, 0.2f, 0.45f), glowTex, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
        }

        /// <summary>封路：路中间两块路障、一个雪糕筒、红蓝警灯。</summary>
        void RoadBlock(Transform parent, Vector3 p, Vector3 dir)
        {
            var perp = Vector3.Cross(Vector3.up, dir).normalized;
            var rot = Quaternion.LookRotation(perp);
            if (CityModel("construction-barrier", parent, p + perp * 0.1f, rot, Vector3.one * 1.5f, new Color(1f, 0.9f, 0.85f)) == null)
                Prim(PrimitiveType.Cube, parent, p + new Vector3(0, 0.12f, 0), new Vector3(0.5f, 0.2f, 0.06f), new Color(1f, 0.85f, 0.3f)).transform.localRotation = rot;
            CityModel("construction-barrier", parent, p - perp * 0.12f, rot, Vector3.one * 1.5f, new Color(1f, 0.9f, 0.85f));
            CityModel("construction-cone", parent, p + dir * 0.2f, Quaternion.identity, Vector3.one * 1.6f, Color.white);
            CityModel("Cars/police", parent, p + dir * 0.5f + perp * 0.18f, Quaternion.LookRotation(perp), Vector3.one * 0.32f, new Color(0.85f, 0.85f, 0.95f));
            Glow(parent, p + perp * 0.22f + Vector3.up * 0.4f, 0.4f, new Color(1f, 0.2f, 0.25f, 0.8f), glowTex, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
            Glow(parent, p - perp * 0.22f + Vector3.up * 0.4f, 0.4f, new Color(0.25f, 0.45f, 1f, 0.8f), glowTex, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
            Glow(parent, p + Vector3.up * 0.02f, 1.0f, new Color(1f, 0.25f, 0.3f, 0.25f));
        }

        /// <summary>猎人窝：地上一圈暗红，插着几根黑色的木桩。</summary>
        void Lair(Transform parent, Vector3 p)
        {
            pulses.Add((Glow(parent, p + new Vector3(0, 0.03f, 0), 1.6f, new Color(0.7f, 0.05f, 0.08f, 0.6f)), p.x));
            CityModel("Graveyard/fire-basket", parent, p + new Vector3(-0.5f, 0, 0.3f), Quaternion.identity, Vector3.one * 0.5f, new Color(0.9f, 0.7f, 0.6f));
            Glow(parent, p + new Vector3(-0.5f, 0.35f, 0.3f), 0.45f, new Color(1f, 0.45f, 0.15f, 0.8f), glowTex, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
            CityModel("Graveyard/fence-damaged", parent, p + new Vector3(0.45f, 0, -0.35f), Quaternion.Euler(0, 30, 0), Vector3.one * 0.45f, new Color(0.6f, 0.5f, 0.5f));
            Glow(parent, p + new Vector3(-0.5f, 0.9f, 0.3f), 0.9f, new Color(1f, 1f, 1f, 0.5f), SmokeBlack, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
            for (int k = 0; k < 4; k++)
            {
                var a = k * Mathf.PI / 2 + 0.4f; var q = p + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.5f;
                Prim(PrimitiveType.Cube, parent, q + new Vector3(0, 0.14f, 0), new Vector3(0.05f, 0.28f, 0.05f), new Color(0.08f, 0.06f, 0.06f)).transform.localRotation = Quaternion.Euler(12f, a * Mathf.Rad2Deg, 0);
                Prim(PrimitiveType.Cube, parent, q + new Vector3(0, 0.3f, 0), new Vector3(0.06f, 0.05f, 0.06f), new Color(0.9f, 0.1f, 0.15f));
            }
        }

        /// <summary>烧掉的店：黑烟往上飘，地上还有火星。</summary>
        void Burnt(Transform parent, Vector3 p)
        {
            Prim(PrimitiveType.Cube, parent, p + new Vector3(-0.45f, 0.18f, 0.35f), new Vector3(0.5f, 0.36f, 0.4f), new Color(0.06f, 0.05f, 0.05f));
            for (int k = 0; k < 4; k++)
                Glow(parent, p + new Vector3(-0.45f + k * 0.06f, 0.55f + k * 0.4f, 0.35f), 0.6f + k * 0.3f, new Color(1f, 1f, 1f, 0.75f - k * 0.15f), SmokeBlack, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
            pulses.Add((Glow(parent, p + new Vector3(-0.45f, 0.03f, 0.35f), 0.9f, new Color(1f, 0.4f, 0.1f, 0.5f)), 0.7f));
        }

        // 每夜开始时，头上一个往下指的青色箭头闪几下：「这是你」
        Transform youMark; float youT0;
        void YouMarker(Transform me)
        {
            if (youMark != null) Destroy(youMark.gameObject);
            youMark = new GameObject("YouMark").transform; youMark.SetParent(me, false); youMark.localPosition = new Vector3(0, 1.75f, 0); youMark.gameObject.layer = Layer;
            var col = new Color(0.3f, 0.95f, 0.85f);
            var shape = new GameObject("Shape").transform; shape.SetParent(youMark, false); shape.gameObject.layer = Layer;
            for (int side = -1; side <= 1; side += 2)
            {
                var arm = Prim(PrimitiveType.Cube, shape, new Vector3(side * 0.11f, 0.1f, 0), new Vector3(0.09f, 0.32f, 0.09f), col).transform;
                arm.localRotation = Quaternion.Euler(0, 0, side * 35f);
            }
            Prim(PrimitiveType.Cube, shape, new Vector3(0, 0.38f, 0), new Vector3(0.09f, 0.3f, 0.09f), col);
            Glow(youMark, new Vector3(0, 0.2f, 0), 1.1f, new Color(0.3f, 0.95f, 0.85f, 0.6f), glowTex, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
            shape.gameObject.AddComponent<FaceCam>().cam = Cam.transform;
            youT0 = Time.time;
        }
        void YouMarkerUpdate()
        {
            if (youMark == null) return;
            float a = Time.time - youT0;
            if (a > 4f) { Destroy(youMark.gameObject); youMark = null; return; }
            youMark.localPosition = new Vector3(0, 1.75f + Mathf.Abs(Mathf.Sin(a * 5f)) * 0.3f, 0);     // 上下弹跳
            youMark.gameObject.SetActive(a > 3.2f || Mathf.Repeat(a, 0.5f) < 0.36f);                    // 闪几下
        }

        /// <summary>一串会流动的「>」箭头，从 a 流向 b。</summary>
        void FlowArrows(Vector3 a, Vector3 b, Color col, int count, float size)
        {
            var rot = Quaternion.LookRotation((b - a).normalized);
            for (int k = 0; k < count; k++)
            {
                var arrow = new GameObject("Arrow").transform; arrow.SetParent(dynRoot, false); arrow.gameObject.layer = Layer; arrow.localRotation = rot;
                var body = new GameObject("Shape").transform; body.SetParent(arrow, false); body.localScale = Vector3.one * size; body.gameObject.layer = Layer;
                for (int side = -1; side <= 1; side += 2)
                {
                    var arm = Prim(PrimitiveType.Cube, body, new Vector3(side * 0.07f, 0, -0.05f), new Vector3(0.06f, 0.03f, 0.22f), col).transform;
                    arm.localRotation = Quaternion.Euler(0, -side * 40f, 0);
                }
                var gl = Glow(body, Vector3.zero, 0.55f, new Color(col.r, col.g, col.b, 0.55f)); gl.localRotation = Quaternion.Euler(90, 0, 0);
                flows.Add((arrow, a + new Vector3(0, 0.08f, 0), b + new Vector3(0, 0.08f, 0), k / (float)count));
            }
        }

        readonly List<(Transform tr, Vector3 a, Vector3 b, float ph)> flows = new List<(Transform, Vector3, Vector3, float)>();

        // 雨和烟花
        Transform fxRoot; string fxKind = ""; readonly List<Transform> drops = new List<Transform>(); readonly List<(Transform tr, float t0)> bursts = new List<(Transform, float)>(); float nextBurst;
        void SetWeather(string w)
        {
            if (w == fxKind && fxRoot != null) return;
            if (fxRoot != null) Destroy(fxRoot.gameObject);
            drops.Clear(); bursts.Clear(); fxKind = w;
            fxRoot = new GameObject("Weather").transform; fxRoot.SetParent(root, false);
            if (w == "rain")
            {
                var r = new System.Random(3);
                for (int i = 0; i < 160; i++)
                {
                    var d = Prim(PrimitiveType.Cube, fxRoot, new Vector3((float)(r.NextDouble() - 0.5) * Scale * 1.4f, (float)r.NextDouble() * 6f, (float)(r.NextDouble() - 0.5) * Scale * 1.4f),
                        new Vector3(0.015f, 0.35f, 0.015f), new Color(0.55f, 0.65f, 0.85f)).transform;
                    drops.Add(d);
                }
            }
        }
        void WeatherUpdate()
        {
            foreach (var d in drops)
            {
                if (d == null) continue;
                var lp = d.localPosition; lp.y -= Time.deltaTime * 9f; if (lp.y < 0) lp.y += 6f; d.localPosition = lp;
            }
            if (fxKind == "fireworks" && fxRoot != null)
            {
                if (Time.time > nextBurst)
                {
                    nextBurst = Time.time + 0.9f + UnityEngine.Random.value * 1.1f;
                    var cols = new[] { new Color(1f, 0.3f, 0.4f, 0.8f), new Color(0.4f, 0.8f, 1f, 0.8f), new Color(1f, 0.85f, 0.3f, 0.8f), new Color(0.6f, 1f, 0.5f, 0.8f) };
                    var pos = new Vector3((UnityEngine.Random.value - 0.5f) * Scale, 4f + UnityEngine.Random.value * 2f, (UnityEngine.Random.value - 0.2f) * Scale * 0.8f);
                    // 烟花（Kenney Particle Pack）：先一道光从地上升起，到顶闪一下，再炸开一圈星星往下落
                    var g = new GameObject("Firework").transform; g.SetParent(fxRoot, false); g.localPosition = pos;
                    var col = cols[UnityEngine.Random.Range(0, cols.Length)]; col.a = 1f;
                    Glow(g, Vector3.zero, 0.5f, Color.Lerp(col, Color.white, 0.5f), FwTrail, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
                    Glow(g, Vector3.zero, 1.6f, Color.Lerp(col, Color.white, 0.6f), FwFlash, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
                    for (int k = 0; k < 18; k++) Glow(g, Vector3.zero, 0.35f, k % 4 == 0 ? Color.white : col, FwSpark, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
                    bursts.Add((g, Time.time));
                }
                for (int i = bursts.Count - 1; i >= 0; i--)
                {
                    var (tr, t0) = bursts[i]; float a = Time.time - t0;
                    if (tr == null || a > 2.3f) { if (tr != null) Destroy(tr.gameObject); bursts.RemoveAt(i); continue; }
                    const float rise = 0.6f; float t2 = a - rise;
                    var trail = tr.GetChild(0); var flash = tr.GetChild(1);
                    if (t2 < 0f)
                    {
                        trail.localPosition = Vector3.down * (3.5f * (1f - a / rise)); trail.localScale = new Vector3(0.25f, 1.1f, 1f);
                        flash.localScale = Vector3.zero;
                        for (int k = 2; k < tr.childCount; k++) tr.GetChild(k).localScale = Vector3.zero;
                        continue;
                    }
                    trail.localScale = Vector3.zero;
                    flash.localScale = Vector3.one * (t2 < 0.12f ? t2 / 0.12f * 2.2f : Mathf.Max(0f, 2.2f * (1f - (t2 - 0.12f) / 0.35f)));
                    float rad = 1.7f * (1f - Mathf.Pow(1f - Mathf.Min(1f, t2 / 0.7f), 2f)), fade = t2 < 1.0f ? 1f : Mathf.Max(0f, (1.7f - t2) / 0.7f);
                    int n = tr.childCount - 2;
                    for (int k = 0; k < n; k++)
                    {
                        float ang = k * Mathf.PI * 2f / n, el = ((k * 7) % 5 - 2) * 0.35f;
                        var dir = new Vector3(Mathf.Cos(ang) * Mathf.Cos(el), Mathf.Sin(el) + Mathf.Sin(ang) * 0.5f, Mathf.Sin(ang) * Mathf.Cos(el) * 0.6f);
                        var c = tr.GetChild(k + 2); c.localPosition = dir * rad + Vector3.down * (t2 * t2 * 0.7f);
                        c.localScale = Vector3.one * 0.38f * fade * (0.8f + 0.2f * Mathf.Sin(Time.time * 25f + k));
                    }
                }
            }
        }

        /// <summary>今晚的委托：一盏浮在空中的红灯笼，下面一道橙色的光柱。</summary>
        void Lantern(Transform parent, Vector3 p)
        {
            pulses.Add((Glow(parent, p + new Vector3(0, 0.15f, 0), 1.5f, new Color(1f, 0.6f, 0.2f, 0.85f), ringTex), 0.3f));
            var beam = Glow(parent, p + new Vector3(0, 1.0f, 0), 1f, new Color(1f, 0.6f, 0.2f, 0.32f), glowTex, false);
            beam.localScale = new Vector3(0.45f, 2.0f, 1f); beam.gameObject.AddComponent<FaceCam>().cam = Cam.transform;
            var l = new GameObject("Lantern").transform; l.SetParent(parent, false); l.localPosition = p + new Vector3(0, 0.95f, 0); l.gameObject.layer = Layer;
            Prim(PrimitiveType.Sphere, l, Vector3.zero, new Vector3(0.26f, 0.32f, 0.26f), new Color(1f, 0.32f, 0.2f));
            Prim(PrimitiveType.Cylinder, l, new Vector3(0, 0.17f, 0), new Vector3(0.12f, 0.02f, 0.12f), new Color(0.25f, 0.15f, 0.08f));
            Prim(PrimitiveType.Cylinder, l, new Vector3(0, -0.17f, 0), new Vector3(0.12f, 0.02f, 0.12f), new Color(0.25f, 0.15f, 0.08f));
            Prim(PrimitiveType.Cube, l, new Vector3(0, -0.27f, 0), new Vector3(0.02f, 0.14f, 0.02f), new Color(1f, 0.8f, 0.3f));
            Glow(l, Vector3.zero, 0.8f, new Color(1f, 0.55f, 0.25f, 0.55f), glowTex, false).gameObject.AddComponent<FaceCam>().cam = Cam.transform;
            spinners.Add(l);
        }

        /// <summary>安全屋：一间老店屋，斜屋顶、红招牌、亮着的窗、紫色的门。</summary>
        /// <summary>「？」的颜色跟着类型：鞋绿、钥匙金、口罩白、眼睛青、信粉。</summary>
        static Color QColor(string k) => k switch
        {
            "shoe" => new Color(0.45f, 1f, 0.5f),
            "key" => new Color(1f, 0.82f, 0.25f),
            "mask" => new Color(0.92f, 0.95f, 1f),
            "eye" => new Color(0.35f, 0.9f, 1f),
            _ => new Color(1f, 0.55f, 0.75f),
        };

        void House(Transform parent, Vector3 p)
        {
            Glow(parent, p + new Vector3(0, 0.14f, 0), 1.6f, new Color(0.7f, 0.4f, 1f, 0.7f));
            var col = new Color(0.42f, 0.36f, 0.52f);
            Prim(PrimitiveType.Cube, parent, p + new Vector3(0, 0.38f, 0), new Vector3(0.62f, 0.5f, 0.5f), col);
            var roof = Prim(PrimitiveType.Cube, parent, p + new Vector3(0, 0.63f, 0), new Vector3(0.48f, 0.48f, 0.56f), new Color(0.55f, 0.3f, 0.75f)).transform;
            roof.localRotation = Quaternion.Euler(0, 0, 45); roof.localScale = new Vector3(0.36f, 0.36f, 0.56f);
            Prim(PrimitiveType.Cube, parent, p + new Vector3(0, 0.52f, -0.26f), new Vector3(0.36f, 0.08f, 0.02f), new Color(1f, 0.25f, 0.3f));
            Prim(PrimitiveType.Cube, parent, p + new Vector3(-0.18f, 0.36f, -0.26f), new Vector3(0.12f, 0.1f, 0.02f), new Color(1f, 0.85f, 0.5f));
            Prim(PrimitiveType.Cube, parent, p + new Vector3(0.18f, 0.36f, -0.26f), new Vector3(0.12f, 0.1f, 0.02f), new Color(1f, 0.85f, 0.5f));
            Prim(PrimitiveType.Cube, parent, p + new Vector3(0, 0.25f, -0.26f), new Vector3(0.14f, 0.24f, 0.02f), new Color(0.75f, 0.45f, 1f));
            var beacon = Glow(parent, p + new Vector3(0, 1.1f, 0), 1f, new Color(0.7f, 0.4f, 1f, 0.3f), glowTex, false);
            beacon.localScale = new Vector3(0.5f, 1.6f, 1f); beacon.gameObject.AddComponent<FaceCam>().cam = Cam.transform;
        }

        // ---------------- 屏息：小巷里的 3D 场景 ----------------

        // ---------- 图鉴、人物用的模型小图：在看不见的地方摆一个人，拍一张 ----------
        readonly Dictionary<string, RenderTexture> portraits = new Dictionary<string, RenderTexture>();
        Camera portraitCam;
        public Texture Portrait(string key)
        {
            if (portraits.TryGetValue(key, out var have) && have != null && have.IsCreated()) return have;
            var root = new GameObject("Portrait").transform; root.position = new Vector3(0, -1600, 0);
            Transform pawn;
            if (key.StartsWith("h:")) pawn = Pawn(root, Vector3.zero, new Color(1f, 0.3f, 0.3f), 1.6f, false, new Hunter { type = key.Substring(2), alert = false });
            else pawn = Pawn(root, Vector3.zero, new Color(0.9f, 0.9f, 0.95f), 1.6f, false, null, false, NpcModel(key.Substring(2)));
            var rig = pawn.GetComponent<PawnRig>();
            if (rig != null && rig.body != null) rig.body.localRotation = Quaternion.Euler(0, 200f, 0);   // 微微侧身对着镜头
            if (rig != null) Destroy(rig);
            Glow(root, new Vector3(0, 0.02f, 0), 1.6f, key.StartsWith("h:") ? new Color(1f, 0.2f, 0.25f, 0.4f) : new Color(1f, 0.55f, 0.75f, 0.35f));
            if (portraitCam == null)
            {
                var cg = new GameObject("PortraitCam"); portraitCam = cg.AddComponent<Camera>();
                portraitCam.clearFlags = CameraClearFlags.SolidColor; portraitCam.backgroundColor = new Color(0.06f, 0.05f, 0.08f, 1f);
                portraitCam.cullingMask = 1 << Layer; portraitCam.fieldOfView = 30f; portraitCam.nearClipPlane = 0.1f; portraitCam.farClipPlane = 20f; portraitCam.enabled = false;
            }
            float top = key == "h:drone" ? 1.6f : 1.35f;
            portraitCam.transform.position = root.position + new Vector3(0, top * 0.62f, -3.4f);
            portraitCam.transform.LookAt(root.position + new Vector3(0, top * 0.5f, 0));
            var rt = new RenderTexture(256, 256, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            portraitCam.targetTexture = rt; portraitCam.aspect = 1f;
            portraitCam.Render();
            portraitCam.targetTexture = null;
            root.gameObject.SetActive(false); Destroy(root.gameObject);
            portraits[key] = rt;
            return rt;
        }

        Camera stageCam; Transform stageRoot, stageHunter, stageBeam; public RenderTexture StageRT;
        float stageZ, stageX, stageT0; int stageEnd; // 0 进行中 / 1 走过去了 / 2 被发现

        /// <summary>开一个小巷场景：你蹲在垃圾桶后面，猎人拿着手电筒慢慢走过来。</summary>
        public RenderTexture StageStart(string hunterType)
        {
            if (stageRoot != null) Destroy(stageRoot.gameObject);
            stageRoot = new GameObject("BreathStage").transform; stageRoot.position = new Vector3(0, -900, 0);
            if (stageCam == null)
            {
                var cg = new GameObject("StageCam"); stageCam = cg.AddComponent<Camera>();
                stageCam.clearFlags = CameraClearFlags.SolidColor; stageCam.backgroundColor = new Color(0.02f, 0.015f, 0.03f);
                stageCam.cullingMask = 1 << Layer; stageCam.fieldOfView = 40f; stageCam.nearClipPlane = 0.2f; stageCam.farClipPlane = 30f;
                StageRT = new RenderTexture(1000, 740, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
                stageCam.targetTexture = StageRT; stageCam.aspect = 1000f / 740f;
            }
            stageCam.transform.SetParent(stageRoot, false);
            stageCam.transform.localPosition = new Vector3(0.9f, 2.1f, -3.0f);
            stageCam.transform.LookAt(stageRoot.TransformPoint(new Vector3(-0.1f, 0.4f, 3.2f)));
            stageCam.enabled = true; stageCamHome = stageCam.transform.localPosition; stageShake = 0; stageSweep = 0;
            var sr = stageRoot;
            // 地面、两边的墙、远处的街灯
            Prim(PrimitiveType.Cube, sr, new Vector3(0, -0.05f, 4), new Vector3(5f, 0.1f, 14f), new Color(0.55f, 0.55f, 0.7f), groundTex, new Vector2(3, 8));
            // 两边：一排老楼（Kenney City Kit），没有模型时退回深色的墙
            string[] row = { "building-a", "building-c", "building-b", "building-h", "building-d", "building-a", "building-c", "building-b", "building-d", "building-h" };
            for (int k = -1; k <= 1; k += 2)
                for (int z = 0; z < row.Length; z++)
                {
                    var bgo = CityModel("Commercial/" + row[(z + (k > 0 ? 3 : 0)) % row.Length], sr, new Vector3(k * 2.0f, 0, -1.5f + z * 1.05f), Quaternion.Euler(0, k > 0 ? -90f : 90f, 0), new Vector3(1.1f, 1.5f, 1.1f), new Color(0.36f, 0.37f, 0.48f));
                    if (bgo == null) Prim(PrimitiveType.Cube, sr, new Vector3(k * 2.0f, 1.2f, -1.5f + z * 1.05f), new Vector3(0.9f, 2.4f, 1.0f), new Color(0.12f, 0.12f, 0.16f));
                }
            CityModel("dumpster", sr, new Vector3(0.7f, 0, 1.35f), Quaternion.Euler(0, 90, 0), Vector3.one * 1.1f, new Color(0.45f, 0.5f, 0.45f));
            CityModel("light-curved", sr, new Vector3(-1.5f, 0, 6.5f), Quaternion.Euler(0, 90, 0), Vector3.one * 1.6f, new Color(0.5f, 0.5f, 0.55f));
            Glow(sr, new Vector3(-1.0f, 2.2f, 6.5f), 2.2f, new Color(1f, 0.25f, 0.3f, 0.35f), glowTex, false);
            Glow(sr, new Vector3(-0.9f, 0.02f, 6.5f), 2.6f, new Color(1f, 0.3f, 0.3f, 0.35f));
            // 你：蹲在垃圾桶后面
            var me = Pawn(sr, new Vector3(0.95f, 0, 0.55f), new Color(0.3f, 0.95f, 0.85f), 1.1f, true);
            me.localScale = new Vector3(1f, 0.78f, 1f);
            var rig = me.GetComponent<PawnRig>(); if (rig != null && rig.body != null) rig.body.localRotation = Quaternion.Euler(0, 20f, 0);
            Destroy(rig);
            // 猎人
            var h = new Hunter { type = hunterType ?? "bounty", alert = false };
            stageHunter = Pawn(sr, new Vector3(-0.2f, 0, 6f), new Color(1f, 0.3f, 0.3f), 1.9f, false, h);
            var hr = stageHunter.GetComponent<PawnRig>(); if (hr != null) { if (hr.anim != null && hr.anim.GetClip("walk") != null) hr.anim.Play("walk"); hr.body.localRotation = Quaternion.Euler(0, 180f, 0); Destroy(hr); }
            stageBeam = Glow(sr, new Vector3(0, 0.03f, 4.6f), 1f, new Color(1f, 0.9f, 0.6f, 0.4f));
            stageBeam.localScale = new Vector3(1.3f, 2.4f, 1f);
            stageZ = 6f; stageX = -0.2f; stageEnd = 0; stageT0 = Time.unscaledTime;
            return StageRT;
        }

        /// <summary>每按一次：失误越多，猎人越近。</summary>
        public void StageStep(int hits, int misses, int maxMiss)
        {
            stageZ = 6f - 4.2f * misses / Mathf.Max(1, maxMiss) - 0.5f * hits;
        }

        public void StageFinish(bool ok) { stageEnd = ok ? 1 : 2; }
        float stageShake, stageSweep; Vector3 stageCamHome;
        /// <summary>按对：手电筒往别处扫开；按错：镜头一震，手电筒扫向你。</summary>
        public void StageHit(bool hit) { if (hit) stageSweep = 60f; else { stageShake = 0.35f; stageSweep = -40f; } }
        public void StageStop() { if (stageCam != null) stageCam.enabled = false; if (stageRoot != null) Destroy(stageRoot.gameObject); stageRoot = null; }

        void StageUpdate()
        {
            if (stageRoot == null || stageHunter == null) return;
            float tt = Time.unscaledTime - stageT0;
            if (stageCam != null)
            {
                stageShake = Mathf.Max(0, stageShake - Time.unscaledDeltaTime);
                stageCam.transform.localPosition = stageCamHome + (stageShake > 0 ? (Vector3)(UnityEngine.Random.insideUnitCircle * stageShake * 0.25f) : Vector3.zero);
            }
            stageSweep = Mathf.MoveTowards(stageSweep, 0, Time.unscaledDeltaTime * 60f);
            Vector3 target;
            if (stageEnd == 1) target = new Vector3(-0.9f, 0, -3f);           // 走过去了
            else if (stageEnd == 2) target = new Vector3(0.55f, 0, 0.35f);    // 扑过来
            else target = new Vector3(stageX + Mathf.Sin(tt * 0.9f) * 0.25f, 0, stageZ - Mathf.Min(1.2f, tt * 0.06f));
            var cur = stageHunter.localPosition;
            stageHunter.localPosition = Vector3.MoveTowards(cur, target, Time.unscaledDeltaTime * (stageEnd == 2 ? 6f : stageEnd == 1 ? 2.2f : 0.9f));
            var body = stageHunter.Find("Body");
            if (body != null)
            {
                var d = target - cur; d.y = 0;
                if (d.sqrMagnitude > 0.0004f) body.localRotation = Quaternion.Slerp(body.localRotation, Quaternion.LookRotation(d.normalized), Time.unscaledDeltaTime * 6f);
            }
            if (stageBeam != null)
            {
                float sweep = stageEnd == 2 ? 0f : Mathf.Sin(tt * 1.3f) * 35f + stageSweep;
                var hp = stageHunter.localPosition;
                var dir = Quaternion.Euler(0, 180f + sweep, 0) * Vector3.forward;
                stageBeam.localPosition = hp + dir * 1.4f + new Vector3(0, 0.03f, 0);
                stageBeam.localRotation = Quaternion.LookRotation(dir) * Quaternion.Euler(90, 0, 0);
            }
        }

        void Update()
        {
            StageUpdate();
            if (Cam == null || !Cam.enabled) return;
            WeatherUpdate();
            YouMarkerUpdate();
            foreach (var (tr, fa, fb, ph) in flows)
            {
                if (tr == null) continue;
                float f = Mathf.Repeat(t * 0.7f + ph, 1f);
                tr.localPosition = Vector3.Lerp(fa, fb, 0.15f + f * 0.7f);
                tr.localScale = Vector3.one * Mathf.Sin(f * Mathf.PI);   // 头尾淡出
            }
            t += Time.deltaTime;
            Cam.transform.localPosition = camBase + pan + new Vector3(Mathf.Sin(t * 0.25f) * 0.03f, Mathf.Sin(t * 0.33f) * 0.015f, 0);
            foreach (var kv in pawns)
                if (pawnTarget.TryGetValue(kv.Key, out var target))
                {
                    var cur = kv.Value.localPosition;
                    float spd = kv.Key == "echo" ? 1.6f : 3.2f;
                    kv.Value.localPosition = Vector3.MoveTowards(new Vector3(cur.x, 0, cur.z), target, Time.deltaTime * spd);
                    var rig = kv.Value.GetComponent<PawnRig>();
                    if (rig != null) rig.Tick(target - new Vector3(cur.x, 0, cur.z));
                }
            foreach (var tr in spinners) if (tr != null) { tr.localRotation = Quaternion.Euler(0, t * 70f, 0); var lp = tr.localPosition; tr.localPosition = new Vector3(lp.x, 0.95f + Mathf.Sin(t * 2f + lp.x) * 0.06f, lp.z); }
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
                if (!map.On(i)) continue;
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

    /// <summary>人物棋子：走路时播 walk、面向前进方向；停下来播 idle、慢慢转回来面对镜头。</summary>
    public class PawnRig : MonoBehaviour
    {
        public Animation anim; public Transform body; string playing; public Vector3 face;
        public void Tick(Vector3 delta)
        {
            bool moving = delta.sqrMagnitude > 0.0004f;
            string want = moving ? "walk" : "idle";
            if (anim != null && playing != want && anim.GetClip(want) != null)
            {
                anim[want].wrapMode = WrapMode.Loop; anim.CrossFade(want, 0.15f); playing = want;
            }
            if (body == null) return;
            var rot = moving ? Quaternion.LookRotation(new Vector3(delta.x, 0, delta.z).normalized) : face != Vector3.zero ? Quaternion.LookRotation(face) : Quaternion.Euler(0, 180f, 0);
            body.localRotation = Quaternion.Slerp(body.localRotation, rot, Time.deltaTime * (moving ? 12f : 5f));
            if (anim == null) body.localPosition = new Vector3(0, moving ? Mathf.Abs(Mathf.Sin(Time.time * 14f)) * 0.08f : 0f, 0);
        }
    }

    /// <summary>无人机：螺旋桨转、机身轻轻上下浮。</summary>
    public class DroneSpin : MonoBehaviour
    {
        public List<Transform> rotors = new List<Transform>(); float y0 = -1f;
        void Update()
        {
            foreach (var r in rotors) if (r != null) r.Rotate(0, 1500f * Time.deltaTime, 0, Space.Self);
            if (y0 < 0) y0 = transform.localPosition.y;
            var p = transform.localPosition; p.y = y0 + Mathf.Sin(Time.time * 2.2f) * 0.06f; transform.localPosition = p;
        }
    }

    /// <summary>永远面对镜头的光柱。</summary>
    public class FaceCam : MonoBehaviour
    {
        public Transform cam;
        void LateUpdate() { if (cam != null) { var f = transform.position - cam.position; f.y = 0; if (f.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(f); } }
    }
}
