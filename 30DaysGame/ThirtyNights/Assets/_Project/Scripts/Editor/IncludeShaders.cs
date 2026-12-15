using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ThirtyNights.EditorTools
{
    /// <summary>
    /// 3D 棋盘在运行时用 Shader.Find 找着色器。没被任何材质引用的着色器打包时会被删掉，
    /// 所以打包前把它们加进「一定要包含的着色器」。
    /// </summary>
    public class IncludeShaders : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;
        static readonly string[] Names = { "Universal Render Pipeline/Unlit", "Sprites/Default" };

        public void OnPreprocessBuild(BuildReport report) => Apply();

        [MenuItem("三十夜/加入 3D 棋盘用的着色器")]
        public static void Apply()
        {
            var gs = AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset");
            if (gs == null) return;
            var so = new SerializedObject(gs);
            var arr = so.FindProperty("m_AlwaysIncludedShaders");
            foreach (var n in Names)
            {
                var sh = Shader.Find(n); if (sh == null) { Debug.LogWarning("[三十夜] 找不到着色器 " + n); continue; }
                bool has = false;
                for (int i = 0; i < arr.arraySize; i++) if (arr.GetArrayElementAtIndex(i).objectReferenceValue == sh) has = true;
                if (has) continue;
                arr.InsertArrayElementAtIndex(arr.arraySize);
                arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = sh;
            }
            so.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
        }
    }
}
