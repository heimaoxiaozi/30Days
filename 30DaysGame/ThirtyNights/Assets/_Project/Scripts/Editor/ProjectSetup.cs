using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ThirtyNights.EditorTools
{
    /// <summary>
    /// 打开项目时自动：把 D:\30Days\Data\KL 的表格同步进 Resources/Data，并把手机设置成竖屏。
    /// 也可以从菜单「三十夜」手动执行。
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectSetup
    {
        static ProjectSetup()
        {
            EditorApplication.delayCall += () => { SyncData(false); ApplyPlayerSettings(false); };
        }

        // 往上找 Data\KL（项目可能在 D:\30Days\ThirtyNights 或 D:\30Days\30DaysGame\ThirtyNights）
        static string SourceDir
        {
            get
            {
                var dir = new DirectoryInfo(Application.dataPath);
                for (int i = 0; i < 5 && dir != null; i++, dir = dir.Parent)
                {
                    var candidate = Path.Combine(dir.FullName, "Data", "KL");
                    if (Directory.Exists(candidate)) return candidate;
                }
                return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Data", "KL"));
            }
        }
        static string TargetDir => Path.Combine(Application.dataPath, "_Project", "Resources", "Data");

        [MenuItem("三十夜/同步数据表（Data/KL → Resources）")]
        static void SyncDataMenu() => SyncData(true);

        static void SyncData(bool verbose)
        {
            if (!Directory.Exists(SourceDir))
            {
                if (verbose) Debug.LogWarning($"[三十夜] 找不到数据文件夹：{SourceDir}");
                return;
            }
            Directory.CreateDirectory(TargetDir);
            int changed = 0;
            foreach (var src in Directory.GetFiles(SourceDir, "*.csv"))
            {
                var dst = Path.Combine(TargetDir, Path.GetFileName(src));
                if (File.Exists(dst) && File.ReadAllBytes(dst).AsSpan().SequenceEqual(File.ReadAllBytes(src))) continue;
                File.Copy(src, dst, true);
                changed++;
            }
            if (changed > 0) { AssetDatabase.Refresh(); Debug.Log($"[三十夜] 同步了 {changed} 个数据表"); }
            else if (verbose) Debug.Log("[三十夜] 数据表已经是最新的");
        }

        [MenuItem("三十夜/设置手机竖屏与包名")]
        static void ApplyMenu() => ApplyPlayerSettings(true);

        static void ApplyPlayerSettings(bool verbose)
        {
            if (PlayerSettings.defaultInterfaceOrientation == UIOrientation.Portrait && !verbose) return;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.productName = "三十夜";
            PlayerSettings.companyName = "Alvin";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.alvin.thirtynights");
            Debug.Log("[三十夜] 已设置：竖屏、产品名「三十夜」、包名 com.alvin.thirtynights");
        }
    }
}
