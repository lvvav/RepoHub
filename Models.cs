using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;

namespace RepoHub
{
    // Один разрешённый репозиторий из списка пользователя.
    public class RepoEntry
    {
        public string Owner { get; set; } = "";
        public string Repo { get; set; } = "";
        public string FullName => Owner + "/" + Repo;
    }

    public class HubConfig
    {
        public List<RepoEntry> Repos { get; set; } = new List<RepoEntry>();

        // Встроенные репозитории добавляются один раз, чтобы их можно было убрать из списка.
        public bool BuiltInsAdded { get; set; }
    }

    public class ReleaseAsset
    {
        public string Name { get; set; } = "";
        public string Url { get; set; } = "";
        public long Size { get; set; }
    }

    // Карточка репозитория: данные с GitHub и состояние установки на этом ПК.
    public class RepoCard
    {
        public RepoEntry Entry { get; set; }
        public string Description { get; set; } = "";
        public int Stars { get; set; }
        public string LatestTag { get; set; } = "";
        public DateTime? PublishedAt { get; set; }
        public ReleaseAsset Asset { get; set; }
        public string InstalledTag { get; set; } = "";
        public string ExePath { get; set; } = "";
        public string Error { get; set; } = "";

        public string Title => Entry.Repo;
        public string HtmlUrl => "https://github.com/" + Entry.FullName;
        public bool Installed => !string.IsNullOrEmpty(ExePath) && File.Exists(ExePath);
        public bool HasUpdate => Asset != null && InstalledTag != LatestTag;
        public bool CanDownload => Asset != null && (!Installed || HasUpdate);

        public string ActionText => !Installed ? "Скачать" : HasUpdate ? "Обновить" : "Актуально";

        public string Status
        {
            get
            {
                if (Error != "") return "Ошибка";
                if (Asset == null) return "Нет релиза";
                if (!Installed) return "Не установлено";
                return HasUpdate ? "Есть обновление" : "Актуально";
            }
        }

        public Brush StatusBrush
        {
            get
            {
                Color c;
                if (Error != "" || Asset == null) c = Color.FromRgb(0xFF, 0x7A, 0x7A);
                else if (!Installed) c = Color.FromRgb(0x7A, 0xB8, 0xFF);
                else if (HasUpdate) c = Color.FromRgb(0xFF, 0xD2, 0x7A);
                else c = Color.FromRgb(0x7A, 0xFF, 0xC4);

                var brush = new SolidColorBrush(c);
                brush.Freeze();
                return brush;
            }
        }

        public string Meta
        {
            get
            {
                string tag = LatestTag == "" ? "нет релиза" : LatestTag;
                string date = PublishedAt.HasValue ? PublishedAt.Value.ToString("dd.MM.yyyy") : "";
                string inst = InstalledTag == "" ? "не установлено" : "установлено " + InstalledTag;
                return $"★ {Stars}   ·   {tag} {date}   ·   {inst}";
            }
        }
    }
}
