using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RepoHub
{
    public partial class MainWindow : Window
    {
        private HubConfig _config;
        private List<RepoCard> _cards = new List<RepoCard>();
        private int _sort;          // 0 имя, 1 новые релизы, 2 обновления, 3 установленные
        private bool _busy;

        public MainWindow()
        {
            InitializeComponent();
            _config = ConfigStore.Load();
            UpdateSortButtons();
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            await RefreshAsync();
        }

        // ----- Загрузка данных -----

        private async Task RefreshAsync()
        {
            if (_busy) return;
            _busy = true;
            try
            {
                if (_config.Repos.Count == 0)
                {
                    _cards = new List<RepoCard>();
                    ApplyFilterSort();
                    SetStatus("Добавьте репозитории кнопкой «+ Репозиторий»");
                    return;
                }

                SetStatus("Загружаю…");
                var client = new GitHubClient(TokenStore.Load());
                var results = await Task.WhenAll(_config.Repos.Select(r => client.LoadCardAsync(r)));
                _cards = results.ToList();
                ApplyFilterSort();
                SetStatus($"Обновлено в {DateTime.Now:HH:mm}  ·  репозиториев: {_cards.Count}");
            }
            finally
            {
                _busy = false;
            }
        }

        // ----- Поиск и сортировка -----

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (SearchHint == null) return;
            SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            ApplyFilterSort();
        }

        private void Sort_Click(object sender, RoutedEventArgs e)
        {
            _sort = int.Parse((string)((Button)sender).Tag);
            UpdateSortButtons();
            ApplyFilterSort();
        }

        private void UpdateSortButtons()
        {
            if (SortPanel == null) return;
            foreach (Button b in SortPanel.Children)
            {
                bool active = int.Parse((string)b.Tag) == _sort;
                b.Background = active ? (Brush)FindResource("Accent") : new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
                b.Foreground = active ? new SolidColorBrush(Color.FromRgb(0x0A, 0x0A, 0x0C)) : new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE));
            }
        }

        private void ApplyFilterSort()
        {
            if (List == null) return;

            string q = SearchBox.Text.Trim();
            IEnumerable<RepoCard> items = _cards.Where(c =>
                q.Length == 0 ||
                c.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                c.Description.Contains(q, StringComparison.OrdinalIgnoreCase));

            items = _sort switch
            {
                0 => items.OrderBy(c => c.Title, StringComparer.OrdinalIgnoreCase),
                1 => items.OrderByDescending(c => c.PublishedAt ?? DateTime.MinValue),
                2 => items.OrderByDescending(c => c.HasUpdate).ThenBy(c => c.Title, StringComparer.OrdinalIgnoreCase),
                _ => items.OrderByDescending(c => c.Installed).ThenBy(c => c.Title, StringComparer.OrdinalIgnoreCase),
            };

            var list = items.ToList();
            List.ItemsSource = list;

            EmptyText.Text = _config.Repos.Count == 0
                ? "Репозиториев пока нет. Нажмите «+ Репозиторий»."
                : "Ничего не найдено.";
            EmptyText.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // ----- Действия с карточками -----

        private async void Download_Click(object sender, RoutedEventArgs e)
        {
            var card = (RepoCard)((FrameworkElement)sender).DataContext;
            if (_busy || !card.CanDownload) return;

            _busy = true;
            DownloadBar.Value = 0;
            DownloadBar.Visibility = Visibility.Visible;
            SetStatus($"Скачиваю {card.Title} {card.LatestTag}…");
            try
            {
                var client = new GitHubClient(TokenStore.Load());
                await client.DownloadAsync(card, new Progress<double>(p => DownloadBar.Value = p * 100));
                SetStatus($"Готово: {card.Title} {card.LatestTag}");
            }
            catch (Exception ex)
            {
                SetStatus("Ошибка: " + ex.Message);
                MessageBox.Show(ex.Message, "RepoHub");
            }
            finally
            {
                DownloadBar.Visibility = Visibility.Collapsed;
                _busy = false;
                ApplyFilterSort();
            }
        }

        private void Run_Click(object sender, RoutedEventArgs e)
        {
            var card = (RepoCard)((FrameworkElement)sender).DataContext;
            if (!card.Installed) return;

            try
            {
                Process.Start(new ProcessStartInfo(card.ExePath)
                {
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(card.ExePath)
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось запустить: " + ex.Message, "RepoHub");
            }
        }

        private void Open_Click(object sender, RoutedEventArgs e)
        {
            var card = (RepoCard)((FrameworkElement)sender).DataContext;
            Process.Start(new ProcessStartInfo(card.HtmlUrl) { UseShellExecute = true });
        }

        private void Remove_Click(object sender, RoutedEventArgs e)
        {
            var card = (RepoCard)((FrameworkElement)sender).DataContext;
            _config.Repos.RemoveAll(r => r.FullName == card.Entry.FullName);
            ConfigStore.Save(_config);
            _cards.Remove(card);
            ApplyFilterSort();
            SetStatus($"Убран из списка: {card.Entry.FullName}");
        }

        // ----- Окна ввода: репозитории и токен -----

        private async void AddRepo_Click(object sender, RoutedEventArgs e)
        {
            var prompt = new PromptWindow("Добавить репозиторий",
                "Введите владельца и название через слэш, например: lvvav/IslandPlayer", false) { Owner = this };
            if (prompt.ShowDialog() != true) return;

            var parts = prompt.Value.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length != 2)
            {
                MessageBox.Show("Формат: владелец/репозиторий", "RepoHub");
                return;
            }

            string full = parts[0] + "/" + parts[1];
            if (_config.Repos.Any(r => r.FullName.Equals(full, StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show("Этот репозиторий уже в списке.", "RepoHub");
                return;
            }

            _config.Repos.Add(new RepoEntry { Owner = parts[0], Repo = parts[1] });
            ConfigStore.Save(_config);
            await RefreshAsync();
        }

        private async void Token_Click(object sender, RoutedEventArgs e)
        {
            var prompt = new PromptWindow("Токен GitHub",
                "Нужен только для приватных репозиториев. Оставьте поле пустым, чтобы удалить токен.", true) { Owner = this };
            if (prompt.ShowDialog() != true) return;

            if (string.IsNullOrEmpty(prompt.Value)) TokenStore.Clear();
            else TokenStore.Save(prompt.Value);

            await RefreshAsync();
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e)
        {
            await RefreshAsync();
        }

        // ----- Окно -----

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void SetStatus(string text)
        {
            if (StatusText != null) StatusText.Text = text;
        }
    }
}
