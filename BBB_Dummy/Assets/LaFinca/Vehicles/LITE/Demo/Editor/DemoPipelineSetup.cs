using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace LaFinca.Vehicles.Samples.Editor
{
    /// <summary>
    /// Pipeline Setup for the Midgard Drive demo scenes. The demo materials ship for URP (Lit and Particles/Unlit). This
    /// converts every material under <see cref="Root"/> (the LITE, PRO and Combat Kit demos) in place to the active render
    /// pipeline: Built-in Standard and Particles/Standard Unlit, URP, or HDRP Lit and Unlit. The material assets and their
    /// GUIDs stay, so scenes and prefabs keep working, and a conversion can be run again in either direction. The rest of the
    /// scene's render settings follow by themselves (Demo Render Setup). No render pipeline assembly is referenced.
    /// </summary>
    public static class DemoPipelineSetup
    {
        public const string Root = "Assets/LaFinca/Vehicles";
        public const string KindTag = "MidgardDriveKind";
        public enum Target { BuiltIn, Universal, HighDefinition }

        private const string UrpLit = "Universal Render Pipeline/Lit";
        private const string UrpParticles = "Universal Render Pipeline/Particles/Unlit";
        private const string HdrpLit = "HDRP/Lit";
        private const string HdrpUnlit = "HDRP/Unlit";
        private const string Standard = "Standard";
        private const string StandardParticles = "Particles/Standard Unlit";

        public static Target ActiveTarget()
        {
            RenderPipelineAsset asset = GraphicsSettings.currentRenderPipeline;
            if (asset == null) return Target.BuiltIn;
            return asset.GetType().FullName != null && asset.GetType().FullName.Contains("HighDefinition") ? Target.HighDefinition : Target.Universal;
        }

        [MenuItem("Tools/Midgard Drive/Demo/Pipeline Setup")]
        private static void Open() => EditorWindow.GetWindow<DemoPipelineSetupWindow>(true, "Midgard Drive Pipeline Setup");

        // The shaders of URP and HDRP by GUID: a material whose pipeline is not installed loads with the error shader, and its
        // file still names the shader it was made for.
        private static readonly Dictionary<string, string> KindByShaderGuid = new Dictionary<string, string>
        {
            { "933532a4fcc9baf4fa0491de14d08ed7", "lit" },        // URP Lit
            { "0406db5a14f94604a8c57ccfbc9f3b46", "particles" },  // URP Particles/Unlit
            { "6e4ae4064600d784cac1e41a9e6f2e59", "lit" },        // HDRP Lit
            { "c4edd00ff2db5b24391a4fcb1762e459", "particles" },  // HDRP Unlit
        };

        /// <summary>The kind of a demo material ("lit" or "particles"), from its tag, its shader or the shader its file
        /// names; null when unknown.</summary>
        public static string KindOf(Material material)
        {
            // the tag comes back capitalised ("Lit") once the material is saved, so it is read without case
            string stored = material.GetTag(KindTag, false, "");
            if (!string.IsNullOrEmpty(stored)) return stored.ToLowerInvariant();
            string shader = material.shader != null ? material.shader.name : "";
            if (shader == UrpLit || shader == Standard || shader == HdrpLit) return "lit";
            if (shader == UrpParticles || shader == StandardParticles || shader == HdrpUnlit) return "particles";
            string path = AssetDatabase.GetAssetPath(material);
            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) return null;
            var match = System.Text.RegularExpressions.Regex.Match(System.IO.File.ReadAllText(path), @"m_Shader: \{fileID: -?\d+, guid: ([0-9a-f]{32})");
            return match.Success && KindByShaderGuid.TryGetValue(match.Groups[1].Value, out string kind) ? kind : null;
        }

        /// <summary>The shader a kind uses in a pipeline.</summary>
        public static string ShaderFor(string kind, Target target) => target switch
        {
            Target.BuiltIn => kind == "lit" ? Standard : StandardParticles,
            Target.Universal => kind == "lit" ? UrpLit : UrpParticles,
            _ => kind == "lit" ? HdrpLit : HdrpUnlit,
        };

        /// <summary>Whether the demo materials already use the shaders of a pipeline (all of the kinds found).</summary>
        public static bool Matches(Target target, string root = Root) =>
            Materials(root).All(m => KindOf(m) == null || (m.shader != null && m.shader.name == ShaderFor(KindOf(m), target)));

        private static IEnumerable<Material> Materials(string root) => AssetDatabase.FindAssets("t:Material", new[] { root })
            .Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<Material>).Where(m => m != null);

        /// <summary>Converts the demo materials under <paramref name="root"/>; returns how many changed. Anything not converted
        /// is added to <paramref name="problems"/>.</summary>
        public static int Convert(Target target, List<string> problems, string root = Root)
        {
            int changed = 0;
            foreach (Material material in Materials(root).ToList())
            {
                string path = AssetDatabase.GetAssetPath(material);
                string kind = KindOf(material);
                if (kind == null)
                {
                    // the sky (Skybox/Cubemap) and other built-in shaders render in every pipeline that uses them
                    if (material.shader == null || !material.shader.name.StartsWith("Skybox/")) problems.Add("not converted (" + (material.shader != null ? material.shader.name : "no shader") + "): " + path);
                    continue;
                }
                try
                {
                    if (!Apply(material, kind, target)) continue;
                    EditorUtility.SetDirty(material);
                    changed++;
                }
                catch (Exception e) { problems.Add(path + ": " + e.Message); }
            }
            AssetDatabase.SaveAssets();
            return changed;
        }

        // ---- one material ----------------------------------------------------------------------------------------------

        private sealed class Values
        {
            public Texture main, normal, emissionMap, detail, detailNormal;
            public Vector2 scale = Vector2.one, offset, detailScale = Vector2.one, detailOffset;
            public Color color = Color.white, emission = Color.black;
            public float smoothness = 0.5f, metallic, normalScale = 1f, detailNormalScale = 1f, cutoff = 0.5f;
            public bool transparent, alphaClip, additive, emissive, hasDetail;
        }

        // The values a material file holds, whatever its shader: a material whose pipeline is not installed loads with the
        // error shader, which has none of its properties, but the file keeps them all.
        private sealed class SavedProperties
        {
            public readonly Dictionary<string, (Texture texture, Vector2 scale, Vector2 offset)> Textures = new Dictionary<string, (Texture, Vector2, Vector2)>();
            public readonly Dictionary<string, float> Floats = new Dictionary<string, float>();
            public readonly Dictionary<string, Color> Colors = new Dictionary<string, Color>();
            public readonly HashSet<string> Keywords = new HashSet<string>();

            public SavedProperties(Material m)
            {
                var so = new SerializedObject(m);
                SerializedProperty envs = so.FindProperty("m_SavedProperties.m_TexEnvs");
                for (int i = 0; envs != null && i < envs.arraySize; i++)
                {
                    SerializedProperty e = envs.GetArrayElementAtIndex(i), v = e.FindPropertyRelative("second");
                    Textures[e.FindPropertyRelative("first").stringValue] = (v.FindPropertyRelative("m_Texture").objectReferenceValue as Texture,
                        v.FindPropertyRelative("m_Scale").vector2Value, v.FindPropertyRelative("m_Offset").vector2Value);
                }
                SerializedProperty floats = so.FindProperty("m_SavedProperties.m_Floats");
                for (int i = 0; floats != null && i < floats.arraySize; i++)
                    Floats[floats.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue] = floats.GetArrayElementAtIndex(i).FindPropertyRelative("second").floatValue;
                SerializedProperty colors = so.FindProperty("m_SavedProperties.m_Colors");
                for (int i = 0; colors != null && i < colors.arraySize; i++)
                    Colors[colors.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue] = colors.GetArrayElementAtIndex(i).FindPropertyRelative("second").colorValue;
                foreach (string list in new[] { "m_ValidKeywords", "m_InvalidKeywords" })
                {
                    SerializedProperty keywords = so.FindProperty(list);
                    for (int i = 0; keywords != null && keywords.isArray && i < keywords.arraySize; i++) Keywords.Add(keywords.GetArrayElementAtIndex(i).stringValue);
                }
                SerializedProperty legacy = so.FindProperty("m_ShaderKeywords");
                if (legacy != null && legacy.propertyType == SerializedPropertyType.String)
                    foreach (string keyword in legacy.stringValue.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) Keywords.Add(keyword);
            }

            public (Texture texture, Vector2 scale, Vector2 offset) Texture(params string[] names)
            {
                foreach (string n in names) if (Textures.TryGetValue(n, out var t) && t.texture != null) return t;
                foreach (string n in names) if (Textures.TryGetValue(n, out var t)) return t;
                return (null, Vector2.one, Vector2.zero);
            }

            public float Float(float fallback, params string[] names) { foreach (string n in names) if (Floats.TryGetValue(n, out float f)) return f; return fallback; }
            public Color Color(Color fallback, params string[] names) { foreach (string n in names) if (Colors.TryGetValue(n, out Color c)) return c; return fallback; }
        }

        // "urp", "hdrp" or "builtin": the shader family the material is in now (by name, or by the GUID its file names)
        private static string Family(Material m)
        {
            string shader = m.shader != null ? m.shader.name : "";
            if (shader == UrpLit || shader == UrpParticles) return "urp";
            if (shader == HdrpLit || shader == HdrpUnlit) return "hdrp";
            if (shader == Standard || shader == StandardParticles) return "builtin";
            string path = AssetDatabase.GetAssetPath(m);
            string text = System.IO.File.Exists(path) ? System.IO.File.ReadAllText(path) : "";
            return text.Contains("933532a4fcc9baf4fa0491de14d08ed7") || text.Contains("0406db5a14f94604a8c57ccfbc9f3b46") ? "urp" : "hdrp";
        }

        private static Values Read(Material m)
        {
            string family = Family(m);
            bool urp = family == "urp", hdrp = family == "hdrp";
            var s = new SavedProperties(m);
            var v = new Values();
            var main = s.Texture(urp ? new[] { "_BaseMap", "_MainTex" } : hdrp ? new[] { "_BaseColorMap", "_UnlitColorMap" } : new[] { "_MainTex" });
            (v.main, v.scale, v.offset) = main;
            v.color = s.Color(Color.white, urp ? new[] { "_BaseColor", "_Color" } : hdrp ? new[] { "_BaseColor", "_UnlitColor" } : new[] { "_Color" });
            v.smoothness = s.Float(0.5f, family == "builtin" ? "_Glossiness" : "_Smoothness");
            v.metallic = s.Float(0f, "_Metallic");
            v.normal = s.Texture(hdrp ? "_NormalMap" : "_BumpMap").texture;
            v.normalScale = s.Float(1f, hdrp ? "_NormalScale" : "_BumpScale");
            v.cutoff = s.Float(0.5f, hdrp ? "_AlphaCutoff" : "_Cutoff");
            v.emission = s.Color(Color.black, hdrp ? "_EmissiveColor" : "_EmissionColor");
            v.emissionMap = s.Texture(hdrp ? "_EmissiveColorMap" : "_EmissionMap").texture;
            v.emissive = hdrp ? v.emission.maxColorComponent > 0f : s.Keywords.Contains("_EMISSION");
            // the detail maps are kept in the material file even where the shader has none (HDRP packs its own)
            (v.detail, v.detailScale, v.detailOffset) = s.Texture("_DetailAlbedoMap");
            v.detailNormal = s.Texture("_DetailNormalMap").texture;
            v.detailNormalScale = s.Float(1f, "_DetailNormalMapScale");
            v.hasDetail = v.detail != null;
            bool particles = KindOf(m) == "particles";
            if (urp)
            {
                v.transparent = s.Float(0f, "_Surface") > 0.5f;
                v.additive = particles && s.Float(0f, "_Blend") > 1.5f;
                v.alphaClip = s.Float(0f, "_AlphaClip") > 0.5f;
            }
            else if (family == "builtin")
            {
                float mode = s.Float(0f, "_Mode");
                v.transparent = mode >= 2f;
                v.alphaClip = !particles && Mathf.Approximately(mode, 1f);
                v.additive = particles && Mathf.Approximately(mode, 4f);
            }
            else
            {
                v.transparent = s.Float(0f, "_SurfaceType") > 0.5f;
                v.additive = Mathf.Approximately(s.Float(0f, "_BlendMode"), 1f);
                v.alphaClip = s.Float(0f, "_AlphaCutoffEnable") > 0.5f;
            }
            return v;
        }

        private static bool Apply(Material m, string kind, Target target)
        {
            string shaderName = ShaderFor(kind, target);
            Shader shader = Shader.Find(shaderName);
            if (shader == null) throw new InvalidOperationException(shaderName + " not found; is the " + target + " pipeline installed?");
            if (m.shader == shader) return false;

            Values v = Read(m);
            int queue = m.renderQueue;
            m.shader = shader;
            m.shaderKeywords = Array.Empty<string>();
            m.renderQueue = -1;
            m.SetOverrideTag(KindTag, kind);
            switch (target)
            {
                case Target.BuiltIn: WriteBuiltIn(m, kind, v); break;
                case Target.Universal: WriteUniversal(m, kind, v); break;
                default: WriteHighDefinition(m, kind, v); break;
            }
            // the detail maps survive in the file for the next conversion
            if (v.detail != null) Keep(m, "_DetailAlbedoMap", v.detail, v.detailScale, v.detailOffset);
            if (v.detailNormal != null) Keep(m, "_DetailNormalMap", v.detailNormal, v.detailScale, v.detailOffset);
            return true;
        }

        private static void WriteBuiltIn(Material m, string kind, Values v)
        {
            SetTex(m, v.main, v.scale, v.offset, "_MainTex");
            SetCol(m, v.color, "_Color");
            if (kind == "particles")
            {
                // Particles/Standard Unlit: 2 Fade, 4 Additive
                SetFlt(m, "_Mode", v.additive ? 4 : 2);
                SetFlt(m, "_SrcBlend", (float)BlendMode.SrcAlpha); SetFlt(m, "_DstBlend", (float)(v.additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
                SetFlt(m, "_ZWrite", 0);
                m.EnableKeyword("_ALPHABLEND_ON");
                m.renderQueue = (int)RenderQueue.Transparent;
                return;
            }
            SetFlt(m, "_Glossiness", v.smoothness);
            SetFlt(m, "_Metallic", v.metallic);
            if (v.normal != null) { SetTex(m, v.normal, Vector2.one, Vector2.zero, "_BumpMap"); SetFlt(m, "_BumpScale", v.normalScale); m.EnableKeyword("_NORMALMAP"); }
            if (v.detail != null)
            {
                SetTex(m, v.detail, v.detailScale, v.detailOffset, "_DetailAlbedoMap");
                if (v.detailNormal != null) { SetTex(m, v.detailNormal, v.detailScale, v.detailOffset, "_DetailNormalMap"); SetFlt(m, "_DetailNormalMapScale", v.detailNormalScale); }
                m.EnableKeyword("_DETAIL_MULX2");
            }
            if (v.emissive)
            {
                SetCol(m, v.emission, "_EmissionColor");
                if (v.emissionMap != null) SetTex(m, v.emissionMap, Vector2.one, Vector2.zero, "_EmissionMap");
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            if (v.transparent)
            {
                // Fade: the whole surface takes the alpha, as URP's Transparent Alpha does
                SetFlt(m, "_Mode", 2);
                SetFlt(m, "_SrcBlend", (float)BlendMode.SrcAlpha); SetFlt(m, "_DstBlend", (float)BlendMode.OneMinusSrcAlpha); SetFlt(m, "_ZWrite", 0);
                m.EnableKeyword("_ALPHABLEND_ON");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            else if (v.alphaClip)
            {
                SetFlt(m, "_Mode", 1); SetFlt(m, "_Cutoff", v.cutoff);
                m.EnableKeyword("_ALPHATEST_ON");
                m.renderQueue = (int)RenderQueue.AlphaTest;
            }
            else
            {
                SetFlt(m, "_Mode", 0); SetFlt(m, "_SrcBlend", 1); SetFlt(m, "_DstBlend", 0); SetFlt(m, "_ZWrite", 1);
            }
        }

        private static void WriteUniversal(Material m, string kind, Values v)
        {
            SetTex(m, v.main, v.scale, v.offset, "_BaseMap", "_MainTex");
            SetCol(m, v.color, "_BaseColor", "_Color");
            if (kind == "particles")
            {
                SetFlt(m, "_Surface", 1); SetFlt(m, "_Blend", v.additive ? 2 : 0);
                SetFlt(m, "_SrcBlend", (float)BlendMode.SrcAlpha); SetFlt(m, "_DstBlend", (float)(v.additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
                SetFlt(m, "_ZWrite", 0);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
                return;
            }
            SetFlt(m, "_Smoothness", v.smoothness);
            SetFlt(m, "_Metallic", v.metallic);
            if (v.normal != null) { SetTex(m, v.normal, Vector2.one, Vector2.zero, "_BumpMap"); SetFlt(m, "_BumpScale", v.normalScale); m.EnableKeyword("_NORMALMAP"); }
            if (v.detail != null)
            {
                SetTex(m, v.detail, v.detailScale, v.detailOffset, "_DetailAlbedoMap"); SetFlt(m, "_DetailAlbedoMapScale", 1);
                if (v.detailNormal != null) { SetTex(m, v.detailNormal, v.detailScale, v.detailOffset, "_DetailNormalMap"); SetFlt(m, "_DetailNormalMapScale", v.detailNormalScale); }
                m.EnableKeyword("_DETAIL_MULX2");
            }
            if (v.emissive)
            {
                SetCol(m, v.emission, "_EmissionColor");
                if (v.emissionMap != null) SetTex(m, v.emissionMap, Vector2.one, Vector2.zero, "_EmissionMap");
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            if (v.transparent)
            {
                SetFlt(m, "_Surface", 1); SetFlt(m, "_Blend", 0);
                SetFlt(m, "_SrcBlend", (float)BlendMode.SrcAlpha); SetFlt(m, "_DstBlend", (float)BlendMode.OneMinusSrcAlpha); SetFlt(m, "_ZWrite", 0);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            else
            {
                SetFlt(m, "_Surface", 0); SetFlt(m, "_SrcBlend", 1); SetFlt(m, "_DstBlend", 0); SetFlt(m, "_ZWrite", 1);
                if (v.alphaClip) { SetFlt(m, "_AlphaClip", 1); SetFlt(m, "_Cutoff", v.cutoff); m.EnableKeyword("_ALPHATEST_ON"); }
            }
        }

        private static void WriteHighDefinition(Material m, string kind, Values v)
        {
            SetTex(m, v.main, v.scale, v.offset, "_BaseColorMap", "_UnlitColorMap");
            SetCol(m, v.color, "_BaseColor", "_UnlitColor");
            if (kind == "particles")
            {
                SetFlt(m, "_SurfaceType", 1); SetFlt(m, "_BlendMode", v.additive ? 1 : 0);
                SetFlt(m, "_ZWrite", 0); SetFlt(m, "_TransparentZWrite", 0); SetFlt(m, "_DoubleSidedEnable", 1); SetFlt(m, "_CullMode", 0);
                SetFlt(m, "_EnableFogOnTransparent", 1);
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            else
            {
                SetFlt(m, "_Smoothness", v.smoothness);
                SetFlt(m, "_Metallic", v.metallic);
                if (v.normal != null) { SetTex(m, v.normal, Vector2.one, Vector2.zero, "_NormalMap"); SetFlt(m, "_NormalScale", v.normalScale); }
                if (v.emissive)
                {
                    SetCol(m, v.emission, "_EmissiveColor");
                    if (v.emissionMap != null) SetTex(m, v.emissionMap, Vector2.one, Vector2.zero, "_EmissiveColorMap");
                    SetFlt(m, "_UseEmissiveIntensity", 0);
                }
                if (v.transparent)
                {
                    SetFlt(m, "_SurfaceType", 1); SetFlt(m, "_BlendMode", 0);
                    SetFlt(m, "_ZWrite", 0); SetFlt(m, "_TransparentZWrite", 0); SetFlt(m, "_EnableFogOnTransparent", 1);
                    m.renderQueue = (int)RenderQueue.Transparent;
                }
                else if (v.alphaClip) { SetFlt(m, "_AlphaCutoffEnable", 1); SetFlt(m, "_AlphaCutoff", v.cutoff); }
            }
            ResetHighDefinitionKeywords(m);
        }

        private static void ResetHighDefinitionKeywords(Material m)
        {
            Type utils = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("UnityEditor.Rendering.HighDefinition.HDShaderUtils", false)).FirstOrDefault(t => t != null);
            MethodInfo reset = utils?.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                .FirstOrDefault(x => x.Name == "ResetMaterialKeywords" && x.GetParameters().Length >= 1 && x.GetParameters()[0].ParameterType == typeof(Material));
            if (reset == null) { Debug.LogWarning("Midgard Drive Pipeline Setup: HDRP keyword reset not found; select the material once to refresh it."); return; }
            reset.Invoke(null, reset.GetParameters().Select((p, i) => i == 0 ? m : p.DefaultValue).ToArray());
        }

        // ---- material property helpers -------------------------------------------------------------------------------

        private static void SetTex(Material m, Texture t, Vector2 scale, Vector2 offset, params string[] names) { foreach (string n in names) if (m.HasProperty(n)) { m.SetTexture(n, t); m.SetTextureScale(n, scale); m.SetTextureOffset(n, offset); } }
        private static void SetCol(Material m, Color c, params string[] names) { foreach (string n in names) if (m.HasProperty(n)) m.SetColor(n, c); }
        private static void SetFlt(Material m, string name, float value) { if (m.HasProperty(name)) m.SetFloat(name, value); }

        private static void Keep(Material m, string name, Texture texture, Vector2 scale, Vector2 offset)
        {
            if (m.HasProperty(name)) return;
            var so = new SerializedObject(m);
            SerializedProperty envs = so.FindProperty("m_SavedProperties.m_TexEnvs");
            for (int i = 0; i < envs.arraySize; i++)
                if (envs.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue == name)
                {
                    SerializedProperty existing = envs.GetArrayElementAtIndex(i).FindPropertyRelative("second");
                    existing.FindPropertyRelative("m_Texture").objectReferenceValue = texture;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    return;
                }
            envs.arraySize++;
            SerializedProperty e = envs.GetArrayElementAtIndex(envs.arraySize - 1);
            e.FindPropertyRelative("first").stringValue = name;
            SerializedProperty value = e.FindPropertyRelative("second");
            value.FindPropertyRelative("m_Texture").objectReferenceValue = texture;
            value.FindPropertyRelative("m_Scale").vector2Value = scale;
            value.FindPropertyRelative("m_Offset").vector2Value = offset;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Batch: -executeMethod LaFinca.Vehicles.Samples.Editor.DemoPipelineSetup.RunFromCommandLine converts the demo
        /// materials to the project's render pipeline and logs MIDGARDPIPELINE lines.</summary>
        public static void RunFromCommandLine()
        {
            Target target = ActiveTarget();
            var problems = new List<string>();
            int changed = Convert(target, problems);
            Debug.Log($"MIDGARDPIPELINE target={target} changed={changed} problems={problems.Count}");
            foreach (string problem in problems) Debug.Log("MIDGARDPIPELINE problem " + problem);
        }
    }

    /// <summary>The Pipeline Setup window.</summary>
    public sealed class DemoPipelineSetupWindow : EditorWindow
    {
        private string _log = "";

        private void OnGUI()
        {
            DemoPipelineSetup.Target active = DemoPipelineSetup.ActiveTarget();
            EditorGUILayout.LabelField("Midgard Drive - Pipeline Setup", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Render pipeline of this project: " + Label(active) + ".\nThe demo materials ship for URP. Convert them " +
                "to the pipeline of your project; the camera, Volume, sky and lights of the demo scenes follow by themselves.", MessageType.Info);
            foreach (DemoPipelineSetup.Target target in Enum.GetValues(typeof(DemoPipelineSetup.Target)))
            {
                bool matches = DemoPipelineSetup.Matches(target);
                string label = "Convert demo materials to " + Label(target) + (target == active ? "  (this project)" : "") + (matches ? "  - done" : "");
                using (new EditorGUI.DisabledScope(matches))
                    if (GUILayout.Button(label, GUILayout.Height(28)))
                    {
                        var problems = new List<string>();
                        int changed = DemoPipelineSetup.Convert(target, problems);
                        _log = changed + " materials converted to " + Label(target) + (problems.Count > 0 ? "\n" + string.Join("\n", problems.Take(20)) : "");
                    }
            }
            if (!string.IsNullOrEmpty(_log)) EditorGUILayout.HelpBox(_log, MessageType.None);
        }

        private static string Label(DemoPipelineSetup.Target target) => target switch
        {
            DemoPipelineSetup.Target.BuiltIn => "Built-in",
            DemoPipelineSetup.Target.Universal => "URP",
            _ => "HDRP",
        };
    }

    /// <summary>Once per Editor session: when the demo materials do not match the project's render pipeline, offer the
    /// Pipeline Setup. Never in batch mode; it changes nothing by itself. "Don't ask again" writes
    /// <see cref="OptOutFile"/>, which turns the offer off for this project (delete the file to have it back).</summary>
    [InitializeOnLoad]
    internal static class DemoPipelinePrompt
    {
        public const string OptOutFile = "ProjectSettings/MidgardDrivePipelinePrompt.txt";

        static DemoPipelinePrompt()
        {
            if (!Application.isBatchMode) EditorApplication.delayCall += Check;
        }

        private static void Check()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool("MidgardDrivePipelinePrompt", false)) return;
            SessionState.SetBool("MidgardDrivePipelinePrompt", true);
            if (System.IO.File.Exists(OptOutFile)) return;
            DemoPipelineSetup.Target active = DemoPipelineSetup.ActiveTarget();
            if (DemoPipelineSetup.Matches(active)) return;
            int answer = EditorUtility.DisplayDialogComplex("Midgard Drive", "The Midgard Drive demo materials are set up for another render pipeline and may show pink in this project.\n\n" +
                "Open Pipeline Setup to convert them?", "Open Pipeline Setup", "Later", "Don't ask again");
            if (answer == 0) EditorWindow.GetWindow<DemoPipelineSetupWindow>(true, "Midgard Drive Pipeline Setup");
            else if (answer == 2) System.IO.File.WriteAllText(OptOutFile, "The Midgard Drive Pipeline Setup offer is off for this project. Delete this file to have it back.\n");
        }
    }
}
