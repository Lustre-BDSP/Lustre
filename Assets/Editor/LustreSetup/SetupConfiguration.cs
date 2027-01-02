// Lustre editor setup: local paths and command preparation, independent of the game's assemblies.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Lustre.Editor.Setup
{
    public static class SetupConfiguration
    {
        public static readonly string[] Keys = { "dump", "unity", "wwise", "assetripper", "dotween_pro", "dotween", "work" };

        public static string ResolveTargetProject(string activeProject)
        {
            string active = Path.GetFullPath(activeProject);
            string marker = Path.Combine(active, ".lustre-setup-editor.json");
            if (!File.Exists(marker)) return active;
            using var document = JsonDocument.Parse(File.ReadAllText(marker));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("Format", out var format) ||
                format.ValueKind != JsonValueKind.Number || !format.TryGetInt32(out int version) || version != 1 ||
                !root.TryGetProperty("ProjectRoot", out var target) || target.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(target.GetString()) || !Path.IsPathFullyQualified(target.GetString()))
                throw new InvalidDataException("Unrecognized setup editor project marker.");
            string project = Path.GetFullPath(target.GetString());
            if (!File.Exists(Path.Combine(project, "setup", "setup.py")) ||
                !File.Exists(Path.Combine(project, "Assets", "Editor", "LustreSetup", "LustreSetupWindow.cs")))
                throw new InvalidDataException("The setup editor's target checkout is missing.");
            return project;
        }

        public static Dictionary<string, string> Load(string path)
        {
            var values = Keys.ToDictionary(key => key, _ => "");
            if (!File.Exists(path)) return values;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Setup configuration must be a JSON object.");
            foreach (string key in Keys)
                if (doc.RootElement.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String)
                    values[key] = value.GetString() ?? "";
            return values;
        }

        public static void RequestHandoff(string project, string config, IReadOnlyDictionary<string, string> values,
            string pythonEnvironment, string wheelhouse, string windowsPython)
        {
            string session = Environment.GetEnvironmentVariable("LUSTRE_SETUP_HANDOFF_SESSION");
            string request = Environment.GetEnvironmentVariable("LUSTRE_SETUP_HANDOFF_PATH");
            if (string.IsNullOrWhiteSpace(session) || string.IsNullOrWhiteSpace(request) || !Path.IsPathFullyQualified(request))
                throw new InvalidOperationException("Open setup with setup/editor.py to use the automatic handoff.");
            foreach (string key in Keys)
            {
                if (!values.TryGetValue(key, out string value) || value == null || (value.Length > 0 && !Path.IsPathFullyQualified(value)))
                    throw new InvalidDataException("Choose an absolute local path for " + key + ".");
                if ((key == "dump" || key == "wwise") && !Directory.Exists(value))
                    throw new InvalidDataException("Choose the existing local " + key + " folder.");
                if ((key == "unity" || key == "assetripper" || ((key == "dotween_pro" || key == "dotween") && value.Length > 0)) && !File.Exists(value))
                    throw new InvalidDataException("Choose the existing local " + key + " file.");
            }
            foreach (string folder in new[] { pythonEnvironment, wheelhouse })
                if (!string.IsNullOrEmpty(folder) && (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder)))
                    throw new InvalidDataException("The selected Python environment or wheel folder is missing.");
            if (!string.IsNullOrEmpty(windowsPython) && (!Path.IsPathFullyQualified(windowsPython) || !File.Exists(windowsPython)))
                throw new InvalidDataException("Choose an existing local Python executable.");
            var record = new { Format = 1, Session = session, ProjectRoot = Path.GetFullPath(project),
                ConfigPath = Path.GetFullPath(config), Values = values, PythonEnvironment = pythonEnvironment,
                Wheelhouse = wheelhouse, WindowsPython = windowsPython };
            // The request appears only once complete: a failed write leaves no partial request behind to block a retry. The
            // non-overwriting move still refuses a repeated click; the parent launcher owns this fresh per-launch destination.
            string temporary = request + ".partial";
            try
            {
                using (var output = new FileStream(temporary, FileMode.Create, FileAccess.Write))
                    JsonSerializer.Serialize(output, record);
                File.Move(temporary, request, false);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        public static void Save(string path, IReadOnlyDictionary<string, string> values)
        {
            // Keep unrelated setup options (including nested values) when editing the local input paths.
            using var previous = File.Exists(path) ? JsonDocument.Parse(File.ReadAllText(path)) : null;
            if (previous != null && previous.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Setup configuration must be a JSON object.");
            using var data = new MemoryStream();
            using (var json = new Utf8JsonWriter(data, new JsonWriterOptions { Indented = true }))
            {
                json.WriteStartObject();
                if (previous != null)
                    foreach (var property in previous.RootElement.EnumerateObject())
                        if (!Keys.Contains(property.Name)) property.WriteTo(json);
                foreach (string key in Keys)
                    if (values.TryGetValue(key, out string value) && !string.IsNullOrWhiteSpace(value))
                        json.WriteString(key, value);
                json.WriteEndObject();
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temporary = path + ".lustre-setup.tmp";
            File.WriteAllBytes(temporary, data.ToArray());
            File.Move(temporary, path, true);
        }

        public static string Quote(string value, bool powershell) => powershell
            ? "'" + value.Replace("'", "''") + "'"
            : "'" + value.Replace("'", "'\"'\"'") + "'";

        public static string Command(string project, IReadOnlyDictionary<string, string> values, bool windows,
            string pythonEnvironment, string wheelhouse, string windowsPython)
        {
            var parts = new List<string>();
            if (windows)
            {
                // The Windows downloader is interactive. Prepare a command for an already provisioned local Python instead.
                parts.Add("& " + Quote(string.IsNullOrWhiteSpace(windowsPython) ? "python" : windowsPython, true));
                parts.Add("-I " + Quote(Path.Combine(project, "setup", "setup.py"), true));
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(pythonEnvironment))
                    parts.Add("LUSTRE_PYTHON=" + Quote(Path.Combine(pythonEnvironment, "bin", "python"), false));
                parts.Add(Quote(Path.Combine(project, "setup.sh"), false));
                if (!string.IsNullOrWhiteSpace(pythonEnvironment))
                    parts.Add("--python-env " + Quote(pythonEnvironment, false));
                if (!string.IsNullOrWhiteSpace(wheelhouse)) parts.Add("--wheelhouse " + Quote(wheelhouse, false));
            }
            foreach (string key in Keys)
                if (values.TryGetValue(key, out string value) && !string.IsNullOrWhiteSpace(value))
                    parts.Add("--" + key.Replace('_', '-') + " " + Quote(value, windows));
            return string.Join(" ", parts);
        }
    }
}
