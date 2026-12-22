using UnityEditor;
using UnityEngine;

namespace ParfenovGames.WaterCaustics.Editor
{
    /// <summary>Tools > Water Caustics > Setup Check: everything the effect needs, with one-click fixes.</summary>
    sealed class WaterCausticsSetupWindow : EditorWindow
    {
        Vector2 m_Scroll;

        public static void Open()
        {
            var window = GetWindow<WaterCausticsSetupWindow>("Water Caustics Setup");
            window.minSize = new Vector2(420f, 220f);
            window.Show();
        }

        void OnInspectorUpdate() => Repaint();

        void OnGUI()
        {
            var issues = WaterCausticsSetup.Collect();

            EditorGUILayout.Space();
            if (issues.Count == 0)
            {
                EditorGUILayout.HelpBox("Everything is set up.", MessageType.Info);
            }
            else
            {
                bool anyFix = false;
                foreach (var issue in issues)
                    anyFix |= issue.fix != null;

                using (new EditorGUI.DisabledScope(!anyFix))
                {
                    if (GUILayout.Button("Fix All", GUILayout.Height(24f)))
                    {
                        foreach (var issue in issues)
                            issue.fix?.Invoke();
                        GUIUtility.ExitGUI();
                    }
                }
                EditorGUILayout.Space();

                m_Scroll = EditorGUILayout.BeginScrollView(m_Scroll);
                foreach (var issue in issues)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.HelpBox(issue.message, issue.type);
                        using (new EditorGUILayout.VerticalScope(GUILayout.Width(100f)))
                        {
                            if (issue.fix != null && GUILayout.Button(issue.fixLabel))
                            {
                                issue.fix();
                                GUIUtility.ExitGUI();
                            }
                            if (issue.context != null && GUILayout.Button("Select"))
                            {
                                Selection.activeObject = issue.context;
                                EditorGUIUtility.PingObject(issue.context);
                            }
                        }
                    }
                }
                EditorGUILayout.EndScrollView();
            }

            GUILayout.FlexibleSpace();
            EditorGUILayout.LabelField("Checks the URP renderers, the open scenes and every active Water Caustics Volume.", EditorStyles.miniLabel);
        }
    }
}
