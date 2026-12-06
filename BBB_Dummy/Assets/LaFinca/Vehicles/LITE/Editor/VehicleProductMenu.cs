using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>The product's menu: everything under Tools/Midgard Drive.</summary>
    internal static class VehicleProductMenu
    {
        internal const string Root = "Tools/Midgard Drive/";

        /// <summary>File name of the documentation each package ships in its root folder.</summary>
        internal const string DocumentationFileName = "Documentation.pdf";

        // The menu opens the Documentation.pdf the package ships. The site address stays the fallback (and the
        // components' help links) until a documentation site exists.
        [MenuItem(Root + "Documentation", priority = 1)]
        internal static void OpenShippedDocumentation()
        {
            string path = ShippedDocumentationPath();
            if (path == null)
            {
                OpenDocumentation();
                return;
            }

            EditorUtility.OpenWithDefaultApp(Path.GetFullPath(path));
        }

        private static void OpenDocumentation() => Application.OpenURL(VehicleDocumentationLinks.BaseUrl);

        /// <summary>
        /// Project path of the Documentation.pdf in the LITE package folder, found from the runtime assembly's location so it
        /// works wherever the buyer keeps the package; null when the file is not there.
        /// </summary>
        internal static string ShippedDocumentationPath()
        {
            string asmdef = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName("LaFinca.Vehicles");
            if (string.IsNullOrEmpty(asmdef)) return null;
            string runtimeFolder = Path.GetDirectoryName(asmdef);
            string packageFolder = string.IsNullOrEmpty(runtimeFolder) ? null : Path.GetDirectoryName(runtimeFolder);
            if (string.IsNullOrEmpty(packageFolder)) return null;
            string path = (packageFolder + "/" + DocumentationFileName).Replace('\\', '/');
            return File.Exists(path) ? path : null;
        }

        [MenuItem(Root + "Validate Selected Vehicles", priority = 20)]
        private static void ValidateSelection()
        {
            var vehicles = Selection.gameObjects
                .Select(gameObject => gameObject.GetComponentInParent<MidgardDriveVehicle>())
                .Where(chassis => chassis != null)
                .Distinct()
                .ToList();
            if (vehicles.Count == 0)
            {
                Debug.Log("Midgard Drive: select a GameObject with a Midgard Drive Vehicle to validate it.");
                return;
            }

            foreach (var chassis in vehicles)
            {
                var issues = VehicleValidator.ValidateVehicle(chassis);
                if (issues.Count == 0)
                {
                    Debug.Log($"Midgard Drive: '{chassis.name}' has no setup problems.", chassis);
                    continue;
                }

                foreach (var issue in issues)
                {
                    var text = $"Midgard Drive: '{chassis.name}' {issue.Severity} {issue.RuleId}: {issue.Message}";
                    var context = issue.Context != null ? issue.Context : chassis;
                    switch (issue.Severity)
                    {
                        case ValidationSeverity.Error: Debug.LogError(text, context); break;
                        case ValidationSeverity.Warning: Debug.LogWarning(text, context); break;
                        default: Debug.Log(text, context); break;
                    }
                }
            }
        }

        [MenuItem(Root + "Validate Selected Vehicles", true)]
        private static bool CanValidateSelection() => Selection.gameObjects.Length > 0;
    }
}
