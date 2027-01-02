// Lustre editor setup: no game, package, integration, or player assembly is needed to show this window.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Lustre.Editor.Setup
{
    [InitializeOnLoad]
    public sealed class LustreSetupWindow : EditorWindow
    {
        Dictionary<string, string> values;
        string pythonEnvironment = "", wheelhouse = "", windowsPython = "";
        string error = "", notice = "";
        Vector2 scroll;

        static string ActiveProject => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        static string Project => SetupConfiguration.ResolveTargetProject(ActiveProject);
        static string ConfigPath => Path.GetFullPath(Environment.GetEnvironmentVariable("BDSP_SETUP_CONFIG")
            ?? Path.Combine(Project, "SetupWork", "config.json"));
        static string SessionKey => "Lustre.Setup.Shown:" + ActiveProject;
        static string PreferenceKey(string name) => "Lustre.Setup:" + Project + ":" + name;

        static LustreSetupWindow()
        {
            // Merely opening a checkout never starts a process, downloads a tool, or closes the editor.
            EditorApplication.delayCall += OfferFirstSetup;
        }

        static void OfferFirstSetup()
        {
            if (Application.isBatchMode || SessionState.GetBool(SessionKey, false)) return;
            try
            {
                if (Project == ActiveProject && Directory.Exists(Path.Combine(Project, "Assets", "Scripts", "Game")) && File.Exists(ConfigPath)) return;
            }
            catch { /* OnEnable displays the invalid target/configuration instead of hiding the setup window. */ }
            ShowSetup();
        }

        [MenuItem("Lustre/Setup...")]
        public static void ShowSetup()
        {
            SessionState.SetBool(SessionKey, true);
            var window = GetWindow<LustreSetupWindow>();
            window.titleContent = new GUIContent("Lustre Setup");
            window.minSize = new Vector2(640, 540);
            window.Show();
        }

        void OnEnable()
        {
            try
            {
                values = SetupConfiguration.Load(ConfigPath);
                foreach (string key in SetupConfiguration.Keys)
                    if (!values.ContainsKey(key)) values[key] = "";
                if (string.IsNullOrEmpty(values["unity"])) values["unity"] = EditorApplication.applicationPath;
                if (string.IsNullOrEmpty(values["work"])) values["work"] = Path.Combine(Project, "SetupWork");
                pythonEnvironment = EditorPrefs.GetString(PreferenceKey("python-env"), "");
                wheelhouse = EditorPrefs.GetString(PreferenceKey("wheelhouse"), "");
                windowsPython = EditorPrefs.GetString(PreferenceKey("python"), "");
            }
            catch (Exception ex) { values = null; error = "Cannot read setup settings: " + ex.Message; }
        }

        static string PathField(string label, string value, bool folder, string extension = "")
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                value = EditorGUILayout.TextField(label, value);
                if (GUILayout.Button("Browse", GUILayout.Width(72)))
                {
                    string picked = folder ? EditorUtility.OpenFolderPanel(label, value, "")
                        : EditorUtility.OpenFilePanel(label, Path.GetDirectoryName(value) ?? "", extension);
                    if (!string.IsNullOrEmpty(picked)) value = picked;
                }
            }
            return value;
        }

        void OnGUI()
        {
            if (values == null)
            {
                if (string.IsNullOrEmpty(error)) OnEnable();
                if (values == null) { EditorGUILayout.HelpBox(error, MessageType.Error); return; }
            }
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("Prepare this checkout", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(Project, EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.HelpBox("Choose your local inputs. Run setup after closing this editor, or copy the command for a terminal. "
                + "Opening this window never launches setup or downloads tools.", MessageType.Info);
            values["dump"] = PathField("Game dump folder", values["dump"], true);
            values["wwise"] = PathField("Wwise integration project", values["wwise"], true);
            values["assetripper"] = PathField("AssetRipper executable", values["assetripper"], false);
            values["dotween_pro"] = PathField("Purchased DOTween Pro", values["dotween_pro"], false, "unitypackage");
            values["dotween"] = PathField("Or the free DOTween", values["dotween"], false, "zip");
            values["unity"] = PathField("Unity editor executable", values["unity"], false);
            values["work"] = PathField("Setup work folder", values["work"], true);
            bool windows = Application.platform == RuntimePlatform.WindowsEditor;
            if (windows)
            {
                windowsPython = PathField("Local Python executable", windowsPython, false, "exe");
                EditorGUILayout.HelpBox("Use Python with setup/requirements.lock already installed. This command uses the existing "
                    + "Python directly; setup.cmd's interactive downloader is not started by this window.", MessageType.Info);
            }
            else
            {
                pythonEnvironment = PathField("Existing Python venv (optional)", pythonEnvironment, true);
                wheelhouse = PathField("Local wheels (optional)", wheelhouse, true);
                EditorGUILayout.HelpBox("Linux: select an existing isolated venv, or a directory of wheels for setup/requirements.lock. "
                    + "The launcher checks exact versions. It never downloads Python packages.", MessageType.Info);
            }
            if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Error);
            if (!string.IsNullOrEmpty(notice)) EditorGUILayout.HelpBox(notice, MessageType.Info);
            if (GUILayout.Button("Save local settings")) SaveSettings();
            if (Project != ActiveProject && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LUSTRE_SETUP_HANDOFF_SESSION")))
            {
                EditorGUILayout.HelpBox("Run setup saves these settings and closes this setup Editor. Setup then runs in the original "
                    + "launcher and may download its pinned source inputs. Progress and failures are recorded in its setup log.", MessageType.Info);
                if (GUILayout.Button("Save, close this setup Editor and run setup") && PrepareHandoff())
                    EditorApplication.Exit(0);
            }
            EditorGUILayout.LabelField("Run after closing this editor", EditorStyles.boldLabel);
            string command = SetupConfiguration.Command(Project, values, windows, pythonEnvironment, wheelhouse, windowsPython);
            EditorGUILayout.TextArea(command, GUILayout.MinHeight(88));
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Copy command")) { EditorGUIUtility.systemCopyBuffer = command; notice = "Command copied. Close the editor before running it."; }
                if (GUILayout.Button("Open project folder")) EditorUtility.RevealInFinder(Project);
            }
            EditorGUILayout.LabelField("Local config: " + ConfigPath, EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.EndScrollView();
        }

        bool PrepareHandoff()
        {
            try
            {
                SaveSettings();
                if (!string.IsNullOrEmpty(error)) return false;
                SetupConfiguration.RequestHandoff(Project, ConfigPath, values, pythonEnvironment, wheelhouse, windowsPython);
                return true;
            }
            catch (Exception ex) { error = "Setup was not started: " + ex.Message; return false; }
        }

        void SaveSettings()
        {
            try
            {
                SetupConfiguration.Save(ConfigPath, values);
                EditorPrefs.SetString(PreferenceKey("python-env"), pythonEnvironment);
                EditorPrefs.SetString(PreferenceKey("wheelhouse"), wheelhouse);
                EditorPrefs.SetString(PreferenceKey("python"), windowsPython);
                error = "";
                notice = "Settings saved. Copy the command, close this editor, then run it in a terminal. "
                    + "The setup stages may download pinned source inputs; no process has been started here.";
            }
            catch (Exception ex) { error = "Settings were not saved: " + ex.Message; }
        }
    }
}
