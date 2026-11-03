using System.Collections.Generic;
using Legacies.Puzzle;
using UnityEditor;
using UnityEngine;

namespace Legacies.EditorSetup
{
    /// <summary>Material set used by the Osiris sanctuary graybox.</summary>
    public sealed class SanctuaryMaterialSet
    {
        public Material Sandstone, SandstoneCeiling, Column, Floor, Basalt, DartSlot,
                        Artifact, Linen, Bronze, Fresco, Flame, Papyrus, SocketPlate;
        public readonly Dictionary<GodSymbol, Material> Amulets = new Dictionary<GodSymbol, Material>();
    }

    /// <summary>
    /// Sprint 2: PBR materials (URP/Lit, falls back to Standard) built from the procedural textures in
    /// Assets/_Project/Art/Textures. Meshes get UVs in metres, so tiling = 1 / (metres covered by one tile).
    /// </summary>
    public static class SanctuaryMaterials
    {
        public const string TextureFolder = "Assets/_Project/Art/Textures";
        public const string MaterialFolder = "Assets/_Project/Art/Materials";

        static readonly string[] k_NormalMaps =
        {
            "T_Sandstone_Cracked_Normal", "T_AncientStone_Floor_Normal", "T_Basalt_Normal", "T_Artifact_Normal",
        };
        static readonly string[] k_LinearMaps = { "T_Sandstone_Cracked_AO", "T_AncientStone_Floor_AO" };

        public static void ConfigureTextureImporters()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TextureFolder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
                var name = System.IO.Path.GetFileNameWithoutExtension(path);

                bool isNormal = System.Array.IndexOf(k_NormalMaps, name) >= 0;
                bool isLinear = System.Array.IndexOf(k_LinearMaps, name) >= 0;

                ti.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.sRGBTexture = !isNormal && !isLinear;
                ti.mipmapEnabled = true;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.anisoLevel = 4;
                ti.maxTextureSize = 1024;
                ti.textureCompression = TextureImporterCompression.Compressed;
                ti.SaveAndReimport();
            }
            SetupState.Log("Texture import settings applied (normal maps, linear AO, 1024 max, mipmaps, aniso 4).");
        }

        public static SanctuaryMaterialSet CreateOrUpdate()
        {
            XRProjectConfigurator.EnsureFolder(MaterialFolder);
            var set = new SanctuaryMaterialSet
            {
                Sandstone = Make("M_Sandstone_Cracked", Color.white, "T_Sandstone_Cracked_Albedo", "T_Sandstone_Cracked_Normal", 1.0f,
                                 "T_Sandstone_Cracked_AO", 0.12f, 0f, 0.5f),
                SandstoneCeiling = Make("M_Sandstone_Ceiling", new Color(0.62f, 0.56f, 0.5f), "T_Sandstone_Cracked_Albedo", "T_Sandstone_Cracked_Normal", 0.8f,
                                 "T_Sandstone_Cracked_AO", 0.08f, 0f, 0.5f),
                Column = Make("M_Sandstone_Column", new Color(0.93f, 0.88f, 0.82f), "T_Sandstone_Cracked_Albedo", "T_Sandstone_Cracked_Normal", 0.7f,
                                 "T_Sandstone_Cracked_AO", 0.14f, 0f, 0.75f),
                Floor = Make("M_AncientStone_Floor", Color.white, "T_AncientStone_Floor_Albedo", "T_AncientStone_Floor_Normal", 1.0f,
                                 "T_AncientStone_Floor_AO", 0.24f, 0f, 0.5f),
                Basalt = Make("M_Basalt", Color.white, "T_Basalt_Albedo", "T_Basalt_Normal", 0.6f, null, 0.55f, 0f, 1f),
                Fresco = Make("M_Fresco_Faded", Color.white, "T_Fresco_Faded_Albedo", "T_Sandstone_Cracked_Normal", 0.35f,
                                 null, 0.06f, 0f, 0.625f),
                Artifact = Make("M_Artifact_RysunekPosrednika", Color.white, "T_Artifact_Albedo", "T_Artifact_Normal", 1.0f, null, 0.3f, 0f, 1f,
                                 "T_Artifact_Emission", new Color(0.35f, 0.65f, 1f) * 2.2f, new Vector2(2f, 1f)),
                DartSlot = Make("M_DartSlot_Dark", new Color(0.02f, 0.018f, 0.015f), null, null, 0f, null, 0.05f, 0f, 1f),
                Linen = Make("M_Linen_Rotten", new Color(0.62f, 0.55f, 0.42f), null, null, 0f, null, 0.04f, 0f, 1f),
                Bronze = Make("M_Bronze_Aged", new Color(0.45f, 0.31f, 0.17f), null, null, 0f, null, 0.45f, 0.85f, 1f),
                Flame = Make("M_Flame_Placeholder", Color.black, null, null, 0f, null, 0f, 0f, 1f,
                                 null, new Color(1f, 0.45f, 0.12f) * 4f),
                Papyrus = Make("M_Papyrus_Placeholder", new Color(0.82f, 0.72f, 0.5f), null, null, 0f, null, 0.05f, 0f, 1f),
                SocketPlate = Make("M_SocketPlate_Glow", new Color(0.2f, 0.18f, 0.15f), null, null, 0f, null, 0.4f, 0.6f, 1f,
                                 null, new Color(0.35f, 0.65f, 1f) * 0.6f),
            };
            // Placeholder amulet colours – one recognisable hue per god (final models come later).
            set.Amulets[GodSymbol.Anubis] = Make("M_Amulet_Anubis", new Color(0.08f, 0.08f, 0.09f), null, null, 0f, null, 0.7f, 0.8f, 1f, null, new Color(0.9f, 0.7f, 0.2f) * 0.25f);
            set.Amulets[GodSymbol.Sekhmet] = Make("M_Amulet_Sekhmet", new Color(0.7f, 0.12f, 0.08f), null, null, 0f, null, 0.6f, 0.6f, 1f);
            set.Amulets[GodSymbol.Set] = Make("M_Amulet_Set", new Color(0.75f, 0.42f, 0.18f), null, null, 0f, null, 0.6f, 0.8f, 1f);
            set.Amulets[GodSymbol.Sobek] = Make("M_Amulet_Sobek", new Color(0.12f, 0.45f, 0.3f), null, null, 0f, null, 0.65f, 0.5f, 1f);
            set.Amulets[GodSymbol.PharaohSeal] = Make("M_Amulet_PharaohSeal", new Color(0.95f, 0.75f, 0.25f), null, null, 0f, null, 0.8f, 1f, 1f);
            AssetDatabase.SaveAssets();
            SetupState.Log($"Materials ready in {MaterialFolder} (shader: {LitShader().name}).");
            return set;
        }

        static Shader LitShader() =>
            Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        static Texture2D Tex(string name) =>
            string.IsNullOrEmpty(name) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>($"{TextureFolder}/{name}.png");

        static Material Make(string name, Color color, string albedo, string normal, float normalScale, string ao,
                             float smoothness, float metallic, float tiling,
                             string emissionMap = null, Color emission = default, Vector2? tilingOverride = null)
        {
            var shader = LitShader();
            bool urp = shader.name.StartsWith("Universal");
            var path = $"{MaterialFolder}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            else m.shader = shader;

            string baseMap = urp ? "_BaseMap" : "_MainTex";
            var scale = tilingOverride ?? new Vector2(tiling, tiling);

            m.SetColor(urp ? "_BaseColor" : "_Color", color);
            m.SetTexture(baseMap, Tex(albedo));
            m.SetTextureScale(baseMap, scale);
            if (!urp) m.mainTextureScale = scale;

            var n = Tex(normal);
            m.SetTexture("_BumpMap", n);
            m.SetFloat("_BumpScale", normalScale);
            SetKeyword(m, "_NORMALMAP", n != null);

            var occ = Tex(ao);
            m.SetTexture("_OcclusionMap", occ);
            m.SetFloat("_OcclusionStrength", 1f);
            SetKeyword(m, "_OCCLUSIONMAP", occ != null);

            m.SetFloat(urp ? "_Smoothness" : "_Glossiness", smoothness);
            m.SetFloat("_Metallic", metallic);

            bool emissive = emission.maxColorComponent > 0.001f;
            SetKeyword(m, "_EMISSION", emissive);
            m.SetColor("_EmissionColor", emissive ? emission : Color.black);
            m.SetTexture("_EmissionMap", Tex(emissionMap));
            m.globalIlluminationFlags = emissive ? MaterialGlobalIlluminationFlags.RealtimeEmissive
                                                 : MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static void SetKeyword(Material m, string keyword, bool on)
        {
            if (on) m.EnableKeyword(keyword);
            else m.DisableKeyword(keyword);
        }
    }
}
