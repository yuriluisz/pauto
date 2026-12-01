using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Pauto
{
    public sealed class AppConfig
    {
        public const int DefaultCustomAppDebounceMs = 1500;
        public const int MinCustomAppDebounceMs = 350;
        public const int MaxCustomAppDebounceMs = 10000;

        public List<string> CustomApps { get; private set; }
        public bool AutoResumeForCustomApps { get; set; }
        public int CustomAppDebounceMs { get; set; }

        public AppConfig()
        {
            CustomApps = new List<string>();
            AutoResumeForCustomApps = true;
            CustomAppDebounceMs = DefaultCustomAppDebounceMs;
        }

        public static string GetConfigPath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(Path.Combine(appData, "pauto"), "config.txt");
        }

        public static AppConfig CreateDefault()
        {
            var config = new AppConfig();
            config.CustomApps.Add("Resolve");
            config.AutoResumeForCustomApps = true;
            config.CustomAppDebounceMs = DefaultCustomAppDebounceMs;
            return config;
        }

        public static AppConfig Load()
        {
            string path = GetConfigPath();
            if (!File.Exists(path))
            {
                AppConfig defaults = CreateDefault();
                defaults.Save();
                return defaults;
            }

            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                return Parse(lines);
            }
            catch (Exception)
            {
                return CreateDefault();
            }
        }

        public static AppConfig Parse(string[] lines)
        {
            var config = new AppConfig();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (lines == null)
            {
                return config;
            }

            for (int i = 0; i < lines.Length; i++)
            {
                string raw = lines[i];
                if (string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                string line = raw.Trim();
                if (line.StartsWith("#"))
                {
                    continue;
                }

                int eq = line.IndexOf('=');
                if (eq <= 0)
                {
                    continue;
                }

                string key = line.Substring(0, eq).Trim();
                string value = line.Substring(eq + 1).Trim();

                if (string.Equals(key, "auto_resume_custom", StringComparison.OrdinalIgnoreCase))
                {
                    bool parsedBool;
                    if (bool.TryParse(value, out parsedBool))
                    {
                        config.AutoResumeForCustomApps = parsedBool;
                    }
                }
                else if (string.Equals(key, "custom_debounce_ms", StringComparison.OrdinalIgnoreCase))
                {
                    int parsedInt;
                    if (int.TryParse(value, out parsedInt))
                    {
                        config.CustomAppDebounceMs = ClampDebounce(parsedInt);
                    }
                }
                else if (string.Equals(key, "app", StringComparison.OrdinalIgnoreCase))
                {
                    string normalized = SessionClassifier.NormalizeProcessName(value);
                    if (!string.IsNullOrEmpty(normalized) && seen.Add(normalized))
                    {
                        config.CustomApps.Add(normalized);
                    }
                }
            }

            return config;
        }

        public bool Save()
        {
            try
            {
                string path = GetConfigPath();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var sb = new StringBuilder();
                sb.AppendLine("# Configuracao do pauto");
                sb.AppendLine("# Adicione um programa por linha no formato: app=NomeDoProcesso");
                sb.AppendLine("auto_resume_custom=" + (AutoResumeForCustomApps ? "true" : "false"));
                sb.AppendLine("custom_debounce_ms=" + ClampDebounce(CustomAppDebounceMs));

                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < CustomApps.Count; i++)
                {
                    string normalized = SessionClassifier.NormalizeProcessName(CustomApps[i]);
                    if (!string.IsNullOrEmpty(normalized) && seen.Add(normalized))
                    {
                        sb.AppendLine("app=" + normalized);
                    }
                }

                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static int ClampDebounce(int ms)
        {
            if (ms < MinCustomAppDebounceMs)
            {
                return MinCustomAppDebounceMs;
            }

            if (ms > MaxCustomAppDebounceMs)
            {
                return MaxCustomAppDebounceMs;
            }

            return ms;
        }
    }
}
