using UnityEditor;

namespace ThirtyNights.EditorTools
{
    /// <summary>
    /// 网页版有大小限制（Cloudflare 单个文件不能超过 25 MB）。
    /// Resources/Images 里的图一律压缩：最大 1024、不要 mipmap、用 Crunch 压缩。
    /// </summary>
    public class ImageImport : AssetPostprocessor
    {
        public override uint GetVersion() => 2;

        void OnPreprocessTexture()
        {
            if (!assetPath.Replace('\\', '/').Contains("/Resources/Images/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.mipmapEnabled = false;
            ti.maxTextureSize = 1024;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.textureCompression = TextureImporterCompression.Compressed;
            ti.crunchedCompression = true;
            ti.compressionQuality = 50;
        }
    }
}
