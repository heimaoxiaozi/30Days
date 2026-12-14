using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ThirtyNights.EditorTools
{
    /// <summary>
    /// 菜单「三十夜 → 打包网页版」：用适合 Cloudflare Pages 的设定打包 WebGL，输出到 D:\30Days\WebBuild。
    /// gzip 压缩 + 浏览器端解压（Decompression Fallback），不需要服务器额外设定。
    /// </summary>
    public static class WebBuildTool
    {
        static string OutputDir
        {
            get
            {
                // 往上找到 D:\30Days（有 Data 文件夹的那一层）
                var dir = new DirectoryInfo(Application.dataPath);
                for (int i = 0; i < 5 && dir != null; i++, dir = dir.Parent)
                    if (Directory.Exists(Path.Combine(dir.FullName, "Data"))) return Path.Combine(dir.FullName, "WebBuild");
                return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "WebBuild"));
            }
        }

        [MenuItem("三十夜/打包网页版（WebGL → WebBuild）")]
        static void Build()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
            {
                EditorUtility.DisplayDialog("三十夜", "还没有安装 Web Build Support。\n请在 Unity Hub → Installs → 6000.6.12f1 → Add modules 里勾选 Web Build Support。", "好");
                return;
            }

            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.nameFilesAsHashes = false;
            PlayerSettings.WebGL.template = "PROJECT:ThirtyNights"; // 自适应竖屏的网页模板
            PlayerSettings.defaultWebScreenWidth = 540;
            PlayerSettings.defaultWebScreenHeight = 960;
            PlayerSettings.productName = "三十夜";

            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) scenes = new[] { "Assets/Scenes/SampleScene.unity" };

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = OutputDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            });

            if (report.summary.result == BuildResult.Succeeded)
            {
                Debug.Log($"[三十夜] 网页版打包完成：{OutputDir}（{report.summary.totalSize / 1024 / 1024} MB）");
                EditorUtility.RevealInFinder(OutputDir);
            }
            else Debug.LogError($"[三十夜] 网页版打包失败：{report.summary.result}，错误 {report.summary.totalErrors} 个");
        }
    }
}
