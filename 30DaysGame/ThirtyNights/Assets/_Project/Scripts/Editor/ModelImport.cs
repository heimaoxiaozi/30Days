using UnityEditor;

namespace ThirtyNights.EditorTools
{
    /// <summary>
    /// Resources/Models 里的 Kenney 人物：用旧版动画（Legacy），运行时直接播 idle、walk；
    /// 不导入材质（运行时换成棋盘用的不受光材质）；颜色贴图用点采样，保持方块的硬边。
    /// </summary>
    public class ModelImport : AssetPostprocessor
    {
        public override uint GetVersion() => 1;

        void OnPreprocessModel()
        {
            if (!assetPath.Replace('\\', '/').Contains("/Resources/Models/")) return;
            var mi = (ModelImporter)assetImporter;
            mi.animationType = ModelImporterAnimationType.Legacy;
            mi.importAnimation = true;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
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
