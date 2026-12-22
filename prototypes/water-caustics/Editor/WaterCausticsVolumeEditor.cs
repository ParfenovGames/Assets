using UnityEditor;
using UnityEngine;

namespace ParfenovGames.WaterCaustics.Editor
{
    [CustomEditor(typeof(WaterCausticsVolume)), CanEditMultipleObjects]
    sealed class WaterCausticsVolumeEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var volume = (WaterCausticsVolume)target;
            bool inScene = !EditorUtility.IsPersistent(volume);

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!inScene))
                {
                    if (GUILayout.Button(new GUIContent("Fit to Water", "Size the box to the Water Area (or the nearest water in the scene).")))
                    {
                        foreach (var t in targets)
                        {
                            var v = (WaterCausticsVolume)t;
                            var water = v.waterArea != null ? v.waterArea : WaterCausticsSetup.FindWater(v.gameObject.scene, v.transform.position);
                            if (water != null)
                                WaterCausticsSetup.FitToWater(v, water);
                            else
                                Debug.LogWarning($"Water Caustics: '{v.name}': no water found. Set Water Area first.", v);
                        }
                    }
                }

                if (EditorGUILayout.DropdownButton(new GUIContent("Preset"), FocusType.Passive))
                {
                    var menu = new GenericMenu();
                    foreach (WaterCausticsSetup.Preset preset in System.Enum.GetValues(typeof(WaterCausticsSetup.Preset)))
                    {
                        var p = preset;
                        menu.AddItem(new GUIContent(WaterCausticsSetup.PresetName(p)), false, () =>
                        {
                            foreach (var t in targets)
                                WaterCausticsSetup.ApplyPreset((WaterCausticsVolume)t, p);
                        });
                    }
                    menu.ShowAsContext();
                }

                if (GUILayout.Button("Setup Check"))
                    WaterCausticsSetupWindow.Open();
            }

            if (inScene && targets.Length == 1)
            {
                foreach (var issue in WaterCausticsSetup.Collect(volume))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.HelpBox(issue.message, issue.type);
                        if (issue.fix != null && GUILayout.Button(issue.fixLabel, GUILayout.Width(100f), GUILayout.ExpandHeight(true)))
                        {
                            issue.fix();
                            GUIUtility.ExitGUI();
                        }
                    }
                }
            }

            EditorGUILayout.Space();
            DrawDefaultInspector();
        }
    }

    [CustomEditor(typeof(WaterCausticsGenerator))]
    sealed class WaterCausticsGeneratorEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var generator = (WaterCausticsGenerator)target;
            var active = WaterCausticsGenerator.Active;
            if (active != null && active != generator && !EditorUtility.IsPersistent(generator))
            {
                EditorGUILayout.HelpBox($"'{active.name}' is the active generator: this one is idle and its settings are not used. " +
                                        "Keep one generator per scene.", MessageType.Info);
                if (GUILayout.Button("Select Active Generator"))
                    Selection.activeObject = active;
                EditorGUILayout.Space();
            }
            DrawDefaultInspector();
        }
    }
}
