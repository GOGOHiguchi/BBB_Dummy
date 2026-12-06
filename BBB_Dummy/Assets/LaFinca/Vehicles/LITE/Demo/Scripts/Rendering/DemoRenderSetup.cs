using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace LaFinca.Vehicles.Samples
{
    /// <summary>
    /// The render settings of a demo scene that depend on the render pipeline, made when the scene opens instead of being
    /// saved in it, so the scene has no URP or HDRP component and opens without missing scripts in Built-in, URP and HDRP.
    /// <list type="bullet">
    /// <item>URP: a global Volume with the colour grade below, and post-processing with SMAA on the scene's cameras.</item>
    /// <item>HDRP: the same grade, a fixed exposure, the sky (the cubemap, or a gradient), the scene's fog, and the scene's
    /// lights in physical units, converted from the intensities recorded here.</item>
    /// <item>Built-in: nothing; the skybox, fog and lights of the scene are already Built-in settings.</item>
    /// </list>
    /// No render pipeline assembly is referenced: types are found by name, so the demo compiles in every pipeline. What it
    /// creates is hidden and never saved. Demo code: the vehicle packages themselves do not depend on a render pipeline.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Midgard Drive/Demo/Render Setup")]
    public sealed class DemoRenderSetup : MonoBehaviour
    {
        /// <summary>One override of the colour grade: a Volume component (by class name, the same in URP and HDRP), one of
        /// its parameters and its value (a number in x; a colour or vector in xyzw).</summary>
        [Serializable]
        public sealed class GradeValue
        {
            public string component;
            public string parameter;
            public Vector4 value;
        }

        /// <summary>A light of the scene with its intensity in Built-in units, the base of the HDRP conversion.</summary>
        [Serializable]
        public sealed class LightRecord
        {
            public Light light;
            public float intensity;
        }

        public enum Pipeline { BuiltIn, Universal, HighDefinition }

        [SerializeField, Tooltip("Colour grade applied by a global Volume in URP and HDRP.")]
        private List<GradeValue> grade = new List<GradeValue>();
        [SerializeField, Tooltip("URP: render post-processing (the grade) on the scene's cameras.")]
        private bool postProcessing = true;
        [SerializeField, Tooltip("URP: anti-aliasing of the scene's cameras (0 none, 1 FXAA, 2 SMAA).")]
        private int antialiasing = 2;
        [SerializeField, Tooltip("URP: SMAA quality (0 low, 1 medium, 2 high).")]
        private int antialiasingQuality = 2;
        [SerializeField, Tooltip("HDRP: the sky cubemap. Empty: a gradient from the three colours below.")]
        private Cubemap skyCubemap;
        [SerializeField, Tooltip("HDRP gradient sky, top.")] private Color skyTop = new Color(0.33f, 0.5f, 0.78f);
        [SerializeField, Tooltip("HDRP gradient sky, horizon.")] private Color skyHorizon = new Color(0.72f, 0.78f, 0.86f);
        [SerializeField, Tooltip("HDRP gradient sky, below the horizon.")] private Color skyBottom = new Color(0.36f, 0.34f, 0.32f);
        [SerializeField, Tooltip("HDRP: fixed exposure (EV100). -0.263 shows a Built-in intensity of 1 as 1.")]
        private float fixedExposure = -0.263f;
        [SerializeField, Tooltip("HDRP: the scene's lights and their Built-in intensities.")]
        private List<LightRecord> lights = new List<LightRecord>();
        [SerializeField, Min(0f), Tooltip("HDRP: strength of a shadowless fill light, opposite the sun, in the scene's ambient colour. " +
                                          "It stands in for the ambient light that Built-in and URP add to the shaded sides. 0: none.")]
        private float ambientFill = 3f;

        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();
        private readonly List<Component> _added = new List<Component>();
        private readonly Dictionary<Light, float> _changedIntensity = new Dictionary<Light, float>();

        public IList<GradeValue> Grade => grade;
        public IList<LightRecord> Lights => lights;
        public Cubemap SkyCubemap { get => skyCubemap; set => skyCubemap = value; }
        public bool PostProcessing { get => postProcessing; set => postProcessing = value; }

        /// <summary>The render pipeline of the project (or of the current quality level).</summary>
        public static Pipeline ActivePipeline()
        {
            RenderPipelineAsset asset = GraphicsSettings.currentRenderPipeline;
            if (asset == null) return Pipeline.BuiltIn;
            return asset.GetType().FullName != null && asset.GetType().FullName.Contains("HighDefinition") ? Pipeline.HighDefinition : Pipeline.Universal;
        }

        private void OnEnable() => Build();

        private void OnDisable() => Teardown();

        private void Build()
        {
            Teardown();
            Pipeline pipeline = ActivePipeline();
            if (pipeline == Pipeline.BuiltIn) return;
            string ns = pipeline == Pipeline.Universal ? "UnityEngine.Rendering.Universal." : "UnityEngine.Rendering.HighDefinition.";
            object profile = BuildProfile(ns, pipeline);
            if (profile != null) AddVolume(profile);
            if (pipeline == Pipeline.Universal) SetUpUniversalCameras(ns);
            else SetUpHighDefinitionLights(ns);
        }

        private void Teardown()
        {
            foreach (var pair in _changedIntensity) if (pair.Key != null) pair.Key.intensity = pair.Value;
            _changedIntensity.Clear();
            foreach (Component component in _added) if (component != null) DestroyNow(component);
            _added.Clear();
            for (int i = _created.Count - 1; i >= 0; i--) if (_created[i] != null) DestroyNow(_created[i]);
            _created.Clear();
        }

        private object BuildProfile(string ns, Pipeline pipeline)
        {
            Type profileType = Find("UnityEngine.Rendering.VolumeProfile");
            MethodInfo add = profileType?.GetMethod("Add", new[] { typeof(Type), typeof(bool) });
            if (add == null) return null;
            var profile = ScriptableObject.CreateInstance(profileType);
            profile.hideFlags = HideFlags.HideAndDontSave;
            _created.Add(profile);
            var components = new Dictionary<string, object>();
            object Component(string name)
            {
                if (components.TryGetValue(name, out object existing)) return existing;
                Type type = Find(ns + name);
                object created = type == null ? null : add.Invoke(profile, new object[] { type, false });
                if (created is UnityEngine.Object asset) { asset.hideFlags = HideFlags.HideAndDontSave; _created.Add(asset); }
                return components[name] = created;
            }

            foreach (GradeValue value in grade)
            {
                object component = Component(value.component);
                if (component != null) SetParameter(component, value.parameter, value.value);
            }

            if (pipeline == Pipeline.HighDefinition)
            {
                object exposure = Component("Exposure");
                if (exposure != null) { SetParameter(exposure, "mode", Vector4.zero); SetParameter(exposure, "fixedExposure", new Vector4(fixedExposure, 0, 0, 0)); }
                object environment = Component("VisualEnvironment");
                object sky = skyCubemap != null ? Component("HDRISky") : Component("GradientSky");
                if (sky != null && skyCubemap != null) SetParameterObject(sky, "hdriSky", skyCubemap);
                else if (sky != null) { SetParameter(sky, "top", skyTop); SetParameter(sky, "middle", skyHorizon); SetParameter(sky, "bottom", skyBottom); }
                if (sky != null)
                {
                    // the texture's own values, as the Built-in and URP skybox shows them (the HDRI sky defaults to a
                    // physical brightness that the fixed exposure above would show white)
                    SetParameter(sky, "skyIntensityMode", Vector4.zero); // SkyIntensityMode.Exposure
                    SetParameter(sky, "exposure", Vector4.zero);
                    SetParameter(sky, "multiplier", new Vector4(1, 0, 0, 0));
                }
                if (environment != null && sky != null)
                {
                    MethodInfo id = Find(ns + "SkySettings")?.GetMethods(BindingFlags.Public | BindingFlags.Static)
                        .FirstOrDefault(m => m.Name == "GetUniqueID" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0);
                    if (id != null) SetParameter(environment, "skyType", new Vector4((int)id.MakeGenericMethod(sky.GetType()).Invoke(null, null), 0, 0, 0));
                    SetParameter(environment, "skyAmbientMode", new Vector4(1, 0, 0, 0)); // dynamic: ambient light from the sky
                }
                object fog = Component("Fog");
                if (fog != null)
                {
                    SetParameter(fog, "enabled", new Vector4(RenderSettings.fog ? 1 : 0, 0, 0, 0));
                    SetParameter(fog, "colorMode", Vector4.zero); // FogColorMode.ConstantColor: the scene's fog colour
                    SetParameter(fog, "color", RenderSettings.fogColor);
                    SetParameter(fog, "meanFreePath", new Vector4(Mathf.Max(5f, 1f / Mathf.Max(1e-5f, RenderSettings.fogDensity)), 0, 0, 0));
                    SetParameter(fog, "maxFogDistance", new Vector4(Mathf.Max(5000f, RenderSettings.fogEndDistance), 0, 0, 0));
                }
            }
            return profile;
        }

        private void AddVolume(object profile)
        {
            Type volumeType = Find("UnityEngine.Rendering.Volume");
            if (volumeType == null) return;
            var go = new GameObject("Demo Render Volume") { hideFlags = HideFlags.HideAndDontSave };
            _created.Add(go);
            // OnEnable can run while the scene is still loading; a global Volume works from any scene
            if (gameObject.scene.isLoaded) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, gameObject.scene);
            Component volume = go.AddComponent(volumeType);
            SetMember(volume, "isGlobal", true);
            SetMember(volume, "priority", 10f);
            SetMember(volume, "sharedProfile", profile);
        }

        // the scene's cameras; found by type because OnEnable can run before the scene counts as loaded
        private IEnumerable<Camera> SceneCameras() =>
            FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(camera => camera.gameObject.scene == gameObject.scene);

        private void SetUpUniversalCameras(string ns)
        {
            Type dataType = Find(ns + "UniversalAdditionalCameraData");
            if (dataType == null) return;
            foreach (Camera camera in SceneCameras())
            {
                Component data = camera.GetComponent(dataType);
                if (data == null)
                {
                    data = camera.gameObject.AddComponent(dataType);
                    data.hideFlags = HideFlags.DontSave;
                    _added.Add(data);
                }
                SetMember(data, "renderPostProcessing", postProcessing);
                Type modeType = dataType.GetProperty("antialiasing")?.PropertyType;
                Type qualityType = dataType.GetProperty("antialiasingQuality")?.PropertyType;
                if (modeType != null) SetMember(data, "antialiasing", Enum.ToObject(modeType, antialiasing));
                if (qualityType != null) SetMember(data, "antialiasingQuality", Enum.ToObject(qualityType, antialiasingQuality));
            }
        }

        private void SetUpHighDefinitionLights(string ns)
        {
            Type dataType = Find(ns + "HDAdditionalLightData");
            Type unit = Find(ns + "LightUnit") ?? Find("UnityEngine.Rendering.LightUnit"); // moved to the core package in HDRP 17
            MethodInfo setIntensity = unit == null ? null : dataType?.GetMethod("SetIntensity", new[] { typeof(float), unit });
            foreach (LightRecord record in lights)
            {
                if (record.light == null) continue;
                Light light = record.light;
                _changedIntensity[light] = light.intensity;
                Component data = light.GetComponent(dataType);
                if (data == null && dataType != null)
                {
                    data = light.gameObject.AddComponent(dataType);
                    data.hideFlags = HideFlags.DontSave;
                    _added.Add(data);
                }
                // with the fixed exposure above, a Built-in directional intensity I reads as I * pi lux; a point or spot light
                // keeps its brightness at a third of its range (Built-in attenuation against inverse square)
                float value = light.type == LightType.Directional
                    ? record.intensity * Mathf.PI
                    : record.intensity * Mathf.PI * 0.265f * Mathf.Pow(Mathf.Max(0.1f, light.range) / 3f, 2f);
                string unitName = light.type == LightType.Directional ? "Lux" : "Candela";
                if (setIntensity != null && data != null) setIntensity.Invoke(data, new object[] { value, Enum.Parse(unit, unitName) });
                else light.intensity = value;
            }
            AddAmbientFill(dataType, unit, setIntensity);
        }

        // Measured in the r15 matrix: the shaded sides that the Built-in and URP ambient light shows were near black in
        // HDRP. A shadowless directional light from the side away from the sun, in the ambient colour, brings them back.
        private void AddAmbientFill(Type dataType, Type unit, MethodInfo setIntensity)
        {
            Color ambient = RenderSettings.ambientSkyColor.linear;
            float luminance = ambient.r * 0.2126f + ambient.g * 0.7152f + ambient.b * 0.0722f;
            if (ambientFill <= 0f || luminance <= 0f) return;
            Light sun = RenderSettings.sun != null ? RenderSettings.sun : lights.Select(r => r.light).FirstOrDefault(l => l != null && l.type == LightType.Directional);
            var go = new GameObject("Demo Ambient Fill") { hideFlags = HideFlags.HideAndDontSave };
            _created.Add(go);
            if (gameObject.scene.isLoaded) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, gameObject.scene);
            go.transform.rotation = Quaternion.Euler(50f, (sun != null ? sun.transform.eulerAngles.y : 0f) + 180f, 0f);
            Light fill = go.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.shadows = LightShadows.None;
            float peak = Mathf.Max(ambient.maxColorComponent, 1e-4f);
            fill.color = new Color(ambient.r / peak, ambient.g / peak, ambient.b / peak);
            Component data = dataType == null ? null : go.GetComponent(dataType) ?? go.AddComponent(dataType);
            float lux = luminance * Mathf.PI * ambientFill;
            if (setIntensity != null && data != null) setIntensity.Invoke(data, new object[] { lux, Enum.Parse(unit, "Lux") });
            else fill.intensity = lux;
            if (data != null) SetMember(data, "affectSpecular", false);
        }

        // ---- reflection helpers -----------------------------------------------------------------------------------------

        private static readonly Dictionary<string, Type> Types = new Dictionary<string, Type>();

        private static Type Find(string fullName)
        {
            if (Types.TryGetValue(fullName, out Type cached)) return cached;
            Type found = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(fullName, false)).FirstOrDefault(t => t != null);
            Types[fullName] = found;
            return found;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetTypeCache() => Types.Clear();

        /// <summary>Sets a VolumeParameter (field of a Volume component) from a number, colour or vector; true when set.</summary>
        public static bool SetParameter(object component, string name, Vector4 value)
        {
            object parameter = component.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance)?.GetValue(component);
            PropertyInfo valueProperty = parameter?.GetType().GetProperty("value");
            if (valueProperty == null) return false;
            object converted = Convert(valueProperty.PropertyType, value);
            if (converted == null) return false;
            parameter.GetType().GetProperty("overrideState")?.SetValue(parameter, true);
            valueProperty.SetValue(parameter, converted);
            return true;
        }

        private static void SetParameterObject(object component, string name, UnityEngine.Object value)
        {
            object parameter = component.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance)?.GetValue(component);
            PropertyInfo valueProperty = parameter?.GetType().GetProperty("value");
            if (valueProperty == null || !valueProperty.PropertyType.IsInstanceOfType(value)) return;
            parameter.GetType().GetProperty("overrideState")?.SetValue(parameter, true);
            valueProperty.SetValue(parameter, value);
        }

        /// <summary>A Vector4 as the parameter's value type (float, int, bool, enum, Color, Vector2/3/4); null when not one.</summary>
        public static object Convert(Type type, Vector4 value)
        {
            if (type == typeof(float)) return value.x;
            if (type == typeof(int)) return Mathf.RoundToInt(value.x);
            if (type == typeof(bool)) return value.x > 0.5f;
            if (type.IsEnum) return Enum.ToObject(type, Mathf.RoundToInt(value.x));
            if (type == typeof(Color)) return new Color(value.x, value.y, value.z, value.w);
            if (type == typeof(Vector4)) return value;
            if (type == typeof(Vector3)) return (Vector3)value;
            if (type == typeof(Vector2)) return (Vector2)value;
            return null;
        }

        private static void SetMember(object target, string name, object value)
        {
            Type type = target.GetType();
            PropertyInfo property = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            if (property != null && property.CanWrite) { property.SetValue(target, value); return; }
            FieldInfo field = type.GetField(name, BindingFlags.Public | BindingFlags.Instance);
            if (field != null) field.SetValue(target, value);
        }

        private static void DestroyNow(UnityEngine.Object target)
        {
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }
    }
}
