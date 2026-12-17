using UnityEditor;

namespace ThirtyNights.EditorTools
{
    /// <summary>
    /// Resources/Models 里的 Kenney 人物：用旧版动画（Legacy），运行时直接播 idle、walk；
    /// 不导入材质（运行时换成棋盘用的不受光材质）；颜色贴图用点采样，保持方块的硬边。
    /// </summary>
    public class ModelImport : AssetPostprocessor
    {
        public override uint GetVersion() => 3;

        void OnPreprocessModel()
        {
            if (!assetPath.Replace('\\', '/').Contains("/Resources/Models/")) return;
            var mi = (ModelImporter)assetImporter;
            mi.animationType = ModelImporterAnimationType.Legacy;
            mi.importAnimation = true;
            // 自然包（树、石头）、Quaternius 的枪和街道小物没有贴图，颜色存在材质里：保留材质，运行时读它的颜色
            mi.materialImportMode = (assetPath.Replace('\\', '/').Contains("/Models/Nature/") || assetPath.Replace('\\', '/').Contains("/Models/Guns/") || assetPath.Replace('\\', '/').Contains("/Models/Street/")) ? ModelImporterMaterialImportMode.ImportViaMaterialDescription : ModelImporterMaterialImportMode.None;
            mi.importCameras = false; mi.importLights = false;
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.Replace('\\', '/').Contains("/Resources/Models/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.filterMode = UnityEngine.FilterMode.Point;
            ti.mipmapEnabled = false;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
        }
    }
}
