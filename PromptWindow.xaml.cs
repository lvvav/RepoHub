using System.Windows;
using System.Windows.Input;

namespace RepoHub
{
    public partial class PromptWindow : Window
    {
        private readonly bool _secret;

        public string Value { get; private set; } = "";

        public PromptWindow(string title, string hint, bool secret)
        {
            InitializeComponent();
            _secret = secret;

            TitleText.Text = title;
            HintText.Text = hint;

            if (secret)
            {
                SecretBox.Visibility = Visibility.Visible;
                PlainBox.Visibility = Visibility.Collapsed;
            }

            Loaded += (s, e) => (secret ? (UIElement)SecretBox : PlainBox).Focus();
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            Value = (_secret ? SecretBox.Password : PlainBox.Text).Trim();
            DialogResult = true;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void Box_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) DialogResult = false;
        }
    }
}
