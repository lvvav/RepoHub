using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RepoHub
{
    public static class Paths
    {
        public static string DataDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RepoHub");

        public static string ConfigFile => Path.Combine(DataDir, "repos.json");
        public static string TokenFile => Path.Combine(DataDir, "token.bin");

        public static string InstallRoot => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RepoHub", "apps");
    }

    // Список разрешённых репозиториев. Программа качает только то, что здесь записано.
    public static class ConfigStore
    {
        // Репозитории, которые появятся в списке сразу после первого запуска.
        private static readonly RepoEntry[] DefaultRepos =
        {
            new RepoEntry { Owner = "lvvav", Repo = "CornerRound" },
        };

        public static HubConfig Load()
        {
            HubConfig config = null;
            try
            {
                if (File.Exists(Paths.ConfigFile))
                    config = JsonSerializer.Deserialize<HubConfig>(File.ReadAllText(Paths.ConfigFile));
            }
            catch
            {
                // Повреждённый файл: начинаем с пустого списка.
            }
            config ??= new HubConfig();

            if (!config.DefaultsApplied)
            {
                foreach (var d in DefaultRepos)
                {
                    if (!config.Repos.Exists(r => r.FullName.Equals(d.FullName, StringComparison.OrdinalIgnoreCase)))
                        config.Repos.Add(new RepoEntry { Owner = d.Owner, Repo = d.Repo });
                }
                config.DefaultsApplied = true;
                Save(config);
            }
            return config;
        }

        public static void Save(HubConfig config)
        {
            try
            {
                Directory.CreateDirectory(Paths.DataDir);
                File.WriteAllText(Paths.ConfigFile,
                    JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch
            {
                // Не получилось сохранить: не падаем.
            }
        }
    }

    // Токен для приватных репозиториев шифруется DPAPI и привязан к учётной записи Windows.
    public static class TokenStore
    {
        public static string Load()
        {
            try
            {
                if (!File.Exists(Paths.TokenFile)) return null;
                byte[] raw = ProtectedData.Unprotect(File.ReadAllBytes(Paths.TokenFile), null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(raw);
            }
            catch
            {
                return null;
            }
        }

        public static void Save(string token)
        {
            Directory.CreateDirectory(Paths.DataDir);
            byte[] protectedBytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(Paths.TokenFile, protectedBytes);
        }

        public static void Clear()
        {
            try { File.Delete(Paths.TokenFile); } catch { }
        }
    }
}
