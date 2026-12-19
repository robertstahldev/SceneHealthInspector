
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEditor.Toolbars;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SceneHealthInspector
{
    public enum FindingSeverity
    {
        Error,
        Warning
    }

    public class InspectionFinding
    {
        public GameObject GameObject;
        public Component Component;
        public string FieldName;
        public string PropertyPath;
        public string Rule;
        public string Description;
        public FindingSeverity Severity;
        public string Id;

        public InspectionFinding(
            GameObject gameObject,
            Component component,
            string fieldName,
            string propertyPath,
            string rule,
            string description,
            FindingSeverity severity)
        {
            GameObject = gameObject;
            Component = component;
            FieldName = fieldName;
            PropertyPath = propertyPath;
            Rule = rule;
            Description = description;
            Severity = severity;

            //Create a stable identifier for persistent findings.
            UnityEngine.Object owner = component != null
                ? component
                : gameObject;

            if (!string.IsNullOrEmpty(gameObject.scene.path))
            {
                Id = GlobalObjectId
                    .GetGlobalObjectIdSlow(owner)
                    .ToString();
            }
            else
            {
                //Temporary identity for an unsaved scene.
                Id = $"Temporary:{owner.GetEntityId()}";
            }

            Id += $"|{rule}|{propertyPath}";
        }
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    public class InspectSceneButton : EditorToolbarButton
    {
        public const string Id = "SceneHealthInspector/InspectScene";

        public InspectSceneButton()
        {
            icon = AssetDatabase.LoadAssetAtPath<Texture2D>(
                "Assets/Editor/SceneHealthInspectorIcon.png");

            //Display text only when the icon is unavailable.
            text = icon == null ? "Inspect Scene" : "";

            tooltip = "Open Scene Health Inspector";

            clicked += () =>
                SceneHealthInspectorWindow.ShowWindow();
        }
    }


    [Overlay(typeof(SceneView), "Scene Health Inspector", true)]
    public class SceneHealthInspectorOverlay : ToolbarOverlay
    {
        public SceneHealthInspectorOverlay()
            : base(InspectSceneButton.Id)
        {
        }
    }

    public class SceneHealthInspectorWindow : EditorWindow
    {
        private const string PrefPrefix = "SceneHealthInspector.";

        [Serializable]
        private class IgnoreData
        {
            public List<string> ids = new();
        }

        private readonly List<InspectionFinding> findings = new();
        private readonly HashSet<string> ignoredIds = new();
        private readonly Dictionary<string, bool> expanded = new();

        private Vector2 scrollPosition;

        private bool hasScanned;
        private bool resultsOutdated;
        private bool showValidationOptions = true;

        private bool scanMissingScripts = true;
        private bool scanProjectReferences = true;
        private bool scanPackageReferences;

        private bool lastMissingScripts;
        private bool lastProjectReferences;
        private bool lastPackageReferences;

        private string IgnoreStorageKey =>
            PrefPrefix + "Ignored." +
            Hash128.Compute(Application.dataPath);

        public static void ShowWindow()
        {
            var window = GetWindow<SceneHealthInspectorWindow>();

            window.titleContent =
                new GUIContent("Scene Health Inspector");

            window.minSize = new Vector2(450, 350);
            window.Show();
        }

        private void OnEnable()
        {
            scanMissingScripts = EditorPrefs.GetBool(
                PrefPrefix + "MissingScripts", true);

            scanProjectReferences = EditorPrefs.GetBool(
                PrefPrefix + "ProjectReferences", true);

            scanPackageReferences = EditorPrefs.GetBool(
                PrefPrefix + "PackageReferences", false);

            LoadIgnoredFindings();
        }

        private void OnGUI()
        {
            GUILayout.Label(
                "Scene Health Inspector",
                EditorStyles.boldLabel);

            EditorGUILayout.Space(10);

            DrawToolbar();

            EditorGUILayout.Space(10);

            DrawValidationOptions();

            EditorGUILayout.Space(10);

            DrawResults();
        }

        private void DrawToolbar()
        {
            EditorGUILayout.BeginHorizontal();

            if (GUILayout.Button(
                "Scan Scene",
                GUILayout.Height(30)))
            {
                ScanScene();
            }

            EditorGUI.BeginDisabledGroup(!hasScanned);

            if (GUILayout.Button(
                "Copy Results",
                GUILayout.Height(30)))
            {
                CopyResults();
            }

            if (GUILayout.Button(
                "Clear Results",
                GUILayout.Height(30)))
            {
                ClearResults();
            }

            EditorGUI.EndDisabledGroup();

            EditorGUILayout.EndHorizontal();
        }

        private void DrawValidationOptions()
        {
            showValidationOptions = EditorGUILayout.Foldout(
                showValidationOptions,
                "Validation Options",
                true);

            if (!showValidationOptions)
                return;

            EditorGUI.indentLevel++;

            EditorGUI.BeginChangeCheck();

            scanMissingScripts = EditorGUILayout.ToggleLeft(
                "Missing scripts",
                scanMissingScripts);

            scanProjectReferences = EditorGUILayout.ToggleLeft(
                "Unassigned references - project scripts",
                scanProjectReferences);

            scanPackageReferences = EditorGUILayout.ToggleLeft(
                "Unassigned references - built-in/package components",
                scanPackageReferences);

            if (EditorGUI.EndChangeCheck())
            {
                SaveValidationOptions();

                //Keep existing findings visible until rescanned.
                resultsOutdated = hasScanned &&
                    (scanMissingScripts != lastMissingScripts ||
                     scanProjectReferences != lastProjectReferences ||
                     scanPackageReferences != lastPackageReferences);
            }

            EditorGUI.indentLevel--;
        }

        private void SaveValidationOptions()
        {
            EditorPrefs.SetBool(
                PrefPrefix + "MissingScripts",
                scanMissingScripts);

            EditorPrefs.SetBool(
                PrefPrefix + "ProjectReferences",
                scanProjectReferences);

            EditorPrefs.SetBool(
                PrefPrefix + "PackageReferences",
                scanPackageReferences);
        }


        private void DrawResults()
        {
            if (!hasScanned)
            {
                EditorGUILayout.HelpBox(
                    "Choose validation options and click Scan Scene.",
                    MessageType.Info);
                return;
            }

            if (resultsOutdated)
            {
                EditorGUILayout.HelpBox(
                    "Validation settings changed. Rescan to update results.",
                    MessageType.Info);
            }

            //Separate active and ignored findings.
            List<InspectionFinding> activeFindings = findings
                .Where(f => !ignoredIds.Contains(f.Id))
                .ToList();

            List<InspectionFinding> ignoredFindings = findings
                .Where(f => ignoredIds.Contains(f.Id))
                .ToList();

            EditorGUILayout.LabelField(
                $"Results: {activeFindings.Count} active, " +
                $"{ignoredFindings.Count} ignored",
                EditorStyles.boldLabel);

            if (findings.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "No findings from the enabled validation checks.",
                    MessageType.Info);
                return;
            }

            scrollPosition =
                EditorGUILayout.BeginScrollView(scrollPosition);

            void DrawSection(
                string sectionKey,
                string sectionTitle,
                List<InspectionFinding> sectionFindings,
                bool defaultExpanded)
            {
                bool showSection = DrawFoldout(
                    sectionKey,
                    $"{sectionTitle} ({sectionFindings.Count})",
                    defaultExpanded);

                if (!showSection)
                    return;

                EditorGUI.indentLevel++;

                if (sectionFindings.Count == 0)
                {
                    EditorGUILayout.LabelField(
                        "No findings.",
                        EditorStyles.miniLabel);
                }

                foreach (var objectGroup in sectionFindings.GroupBy(
                    f => f.GameObject))
                {
                    GameObject obj = objectGroup.Key;

                    if (obj == null)
                        continue;

                    string objectKey =
                        $"{sectionKey}:Object:{obj.GetEntityId()}";

                    EditorGUILayout.BeginVertical(
                        EditorStyles.helpBox);

                    bool showObject = DrawFoldout(
                        objectKey,
                        $"{obj.name} ({objectGroup.Count()} findings)",
                        true);

                    if (showObject)
                    {
                        EditorGUI.indentLevel++;

                        foreach (var componentGroup in
                            objectGroup.GroupBy(f => f.Component))
                        {
                            Component component = componentGroup.Key;

                            string componentName = component != null
                                ? component.GetType().Name
                                : "Missing Script";

                            string componentKey = component != null
                                ? $"{sectionKey}:Component:{component.GetEntityId()}"
                                : $"{objectKey}:MissingScript";

                            bool showComponent = DrawFoldout(
                                componentKey,
                                $"{componentName} ({componentGroup.Count()})",
                                true);

                            if (!showComponent)
                                continue;

                            EditorGUI.indentLevel++;

                            foreach (InspectionFinding finding
                                in componentGroup)
                            {
                                DrawFinding(finding);
                            }

                            EditorGUI.indentLevel--;
                        }

                        EditorGUI.indentLevel--;
                    }

                    EditorGUILayout.EndVertical();
                }

                EditorGUI.indentLevel--;
                EditorGUILayout.Space(8);
            }

            DrawSection(
                "ActiveSection",
                "Active Findings",
                activeFindings,
                true);

            DrawSection(
                "IgnoredSection",
                "Ignored Findings",
                ignoredFindings,
                false);

            EditorGUILayout.EndScrollView();
        }


        private bool DrawFoldout(
            string key,
            string label,
            bool defaultExpanded)
        {
            if (!expanded.TryGetValue(key, out bool isExpanded))
                isExpanded = defaultExpanded;

            isExpanded = EditorGUILayout.Foldout(
                isExpanded,
                label,
                true);

            expanded[key] = isExpanded;

            return isExpanded;
        }

        private void DrawFinding(InspectionFinding finding)
        {
            bool ignored = ignoredIds.Contains(finding.Id);

            EditorGUILayout.BeginVertical(
                EditorStyles.helpBox);

            bool showField = DrawFoldout(
                $"Field:{finding.Id}",
                $"{finding.FieldName} - {finding.Rule}",
                false);

            if (showField)
            {
                EditorGUI.indentLevel++;

                //Grey out ignored information without disabling ignore checkbox.
                Color previousColor = GUI.contentColor;

                if (ignored)
                    GUI.contentColor = Color.gray;

                EditorGUILayout.LabelField(
                    $"Severity: {finding.Severity}");

                if (ignored)
                {
                    EditorGUILayout.LabelField(
                        "IGNORED",
                        EditorStyles.miniLabel);
                }

                EditorGUILayout.LabelField(
                    finding.Description,
                    EditorStyles.wordWrappedLabel);

                GUI.contentColor = previousColor;

                bool newIgnoreState = EditorGUILayout.ToggleLeft(
                    "Ignore this finding",
                    ignored);

                if (newIgnoreState != ignored)
                    SetIgnored(finding.Id, newIgnoreState);

                if (GUILayout.Button("Locate Object"))
                {
                    Selection.activeGameObject = finding.GameObject;

                    EditorGUIUtility.PingObject(
                        finding.GameObject);
                }

                EditorGUI.indentLevel--;
            }

            EditorGUILayout.EndVertical();
        }

        private void SetIgnored(string id, bool ignore)
        {
            if (ignore)
                ignoredIds.Add(id);
            else
                ignoredIds.Remove(id);

            SaveIgnoredFindings();
            Repaint();
        }

        private void LoadIgnoredFindings()
        {
            ignoredIds.Clear();

            string json = EditorPrefs.GetString(
                IgnoreStorageKey, "");

            if (string.IsNullOrEmpty(json))
                return;

            IgnoreData data = JsonUtility.FromJson<IgnoreData>(json);

            if (data?.ids == null)
                return;

            foreach (string id in data.ids)
            {
                if (!string.IsNullOrEmpty(id))
                    ignoredIds.Add(id);
            }
        }

        private void SaveIgnoredFindings()
        {
            IgnoreData data = new()
            {
                ids = ignoredIds.ToList()
            };

            string json = JsonUtility.ToJson(data);

            EditorPrefs.SetString(
                IgnoreStorageKey,
                json);
        }


        private void ReconcileIgnoredFindings(Scene scannedScene)
        {
            if (ignoredIds.Count == 0)
                return;

            HashSet<string> currentIds = new(
                findings.Select(f => f.Id));

            List<string> resolvedIds = new();

            foreach (string id in ignoredIds)
            {
                if (currentIds.Contains(id))
                    continue;

                string[] parts = id.Split('|');

                if (parts.Length < 3)
                    continue;

                if (!GlobalObjectId.TryParse(
                    parts[0], out GlobalObjectId globalId))
                    continue;

                UnityEngine.Object owner =
                    GlobalObjectId.GlobalObjectIdentifierToObjectSlow(
                        globalId);

                if (owner == null)
                    continue;

                GameObject obj = owner is GameObject gameObject
                    ? gameObject
                    : owner is Component component
                        ? component.gameObject
                        : null;

                //Only reconcile objects in the scanned scene.
                if (obj == null || obj.scene != scannedScene)
                    continue;

                string rule = parts[1];
                bool ruleWasChecked = false;

                if (rule == "Missing Script")
                {
                    ruleWasChecked = scanMissingScripts;
                }
                else if (rule == "Unassigned Reference" ||
                         rule == "Missing Reference")
                {
                    if (owner is MonoBehaviour script)
                    {
                        MonoScript monoScript =
                            MonoScript.FromMonoBehaviour(script);

                        string scriptPath = monoScript != null
                            ? AssetDatabase.GetAssetPath(monoScript)
                            : "";

                        bool isProjectScript =
                            scriptPath.StartsWith("Assets/");

                        ruleWasChecked = isProjectScript
                            ? scanProjectReferences
                            : scanPackageReferences;
                    }
                }

                //Remove resolved findings only when their validation rule was enabled.
                if (ruleWasChecked)
                    resolvedIds.Add(id);
            }

            if (resolvedIds.Count == 0)
                return;

            foreach (string id in resolvedIds)
                ignoredIds.Remove(id);

            SaveIgnoredFindings();
        }


        private void ClearResults()
        {
            findings.Clear();
            expanded.Clear();

            hasScanned = false;
            resultsOutdated = false;
            scrollPosition = Vector2.zero;

            //Ignored preferences are deliberately preserved.
            Repaint();
        }

        private void ScanScene()
        {
            findings.Clear();
            expanded.Clear();

            hasScanned = false;

            Scene scene = SceneManager.GetActiveScene();

            if (!scene.IsValid() || !scene.isLoaded)
            {
                Debug.LogWarning(
                    "Scene Health Inspector: No loaded active scene.");

                Repaint();
                return;
            }

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                Transform[] transforms =
                    root.GetComponentsInChildren<Transform>(true);

                foreach (Transform current in transforms)
                {
                    GameObject obj = current.gameObject;

                    if (scanMissingScripts)
                        CheckMissingScripts(obj);

                    if (scanProjectReferences ||
                        scanPackageReferences)
                    {
                        CheckReferences(obj);
                    }
                }
            }

            lastMissingScripts = scanMissingScripts;
            lastProjectReferences = scanProjectReferences;
            lastPackageReferences = scanPackageReferences;

            ReconcileIgnoredFindings(scene);

            resultsOutdated = false;
            hasScanned = true;

            Repaint();
        }

        private void CheckMissingScripts(GameObject obj)
        {
            int missingCount =
                GameObjectUtility
                    .GetMonoBehavioursWithMissingScriptCount(obj);

            if (missingCount == 0)
                return;

            findings.Add(new InspectionFinding(
                obj,
                null,
                "Component",
                "",
                "Missing Script",
                $"{missingCount} missing script component(s) detected.",
                FindingSeverity.Error));
        }

        private void CheckReferences(GameObject obj)
        {
            MonoBehaviour[] scripts =
                obj.GetComponents<MonoBehaviour>();

            foreach (MonoBehaviour script in scripts)
            {
                if (script == null)
                    continue;

                MonoScript monoScript =
                    MonoScript.FromMonoBehaviour(script);

                string scriptPath = monoScript != null
                    ? AssetDatabase.GetAssetPath(monoScript)
                    : "";

                bool isProjectScript =
                    scriptPath.StartsWith("Assets/");

                if (isProjectScript && !scanProjectReferences)
                    continue;

                if (!isProjectScript && !scanPackageReferences)
                    continue;

                using SerializedObject serializedObject = new(script);

                SerializedProperty property =
                    serializedObject.GetIterator();

                while (property.NextVisible(true))
                {
                    if (property.propertyType !=
                        SerializedPropertyType.ObjectReference)
                        continue;

                    if (property.propertyPath == "m_Script")
                        continue;

                    if (property.objectReferenceValue != null)
                        continue;

                    EntityId referenceId =
                        property.objectReferenceEntityIdValue;

                    bool appearsMissing = referenceId.IsValid();

                    findings.Add(new InspectionFinding(
                        obj,
                        script,
                        property.displayName,
                        property.propertyPath,
                        appearsMissing
                            ? "Missing Reference"
                            : "Unassigned Reference",
                        appearsMissing
                            ? "This reference appears to point to an object or asset that is no longer available."
                            : "This reference is empty. It may be intentional or assigned through code.",
                        appearsMissing
                            ? FindingSeverity.Error
                            : FindingSeverity.Warning));
                }
            }
        }

        private void CopyResults()
        {
            StringBuilder report = new();

            report.AppendLine("SCENE HEALTH INSPECTOR");
            report.AppendLine("======================");
            report.AppendLine();

            report.AppendLine(
                $"Scene: {SceneManager.GetActiveScene().name}");

            report.AppendLine(
                $"Total Findings: {findings.Count}");

            report.AppendLine(
                $"Ignored Findings: {findings.Count(f => ignoredIds.Contains(f.Id))}");

            if (resultsOutdated)
            {
                report.AppendLine(
                    "NOTE: Validation settings changed since last scan.");
            }

            report.AppendLine();

            for (int i = 0; i < findings.Count; i++)
            {
                InspectionFinding finding = findings[i];

                string componentName = finding.Component != null
                    ? finding.Component.GetType().Name
                    : "Missing Script";

                report.AppendLine($"Finding #{i + 1}");
                report.AppendLine("----------------------");
                report.AppendLine($"Severity: {finding.Severity}");

                report.AppendLine(
                    $"GameObject: {(finding.GameObject != null ? finding.GameObject.name : "Missing Object")}");

                report.AppendLine($"Component: {componentName}");
                report.AppendLine($"Field: {finding.FieldName}");
                report.AppendLine($"Property Path: {finding.PropertyPath}");
                report.AppendLine($"Validation: {finding.Rule}");
                report.AppendLine($"Description: {finding.Description}");

                report.AppendLine(
                    $"Ignored: {ignoredIds.Contains(finding.Id)}");

                report.AppendLine();
            }

            EditorGUIUtility.systemCopyBuffer =
                report.ToString();

            ShowNotification(
                new GUIContent("Results copied to clipboard!"));
        }
    }
}
