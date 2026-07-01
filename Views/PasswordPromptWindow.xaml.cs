using System.Windows;
using System.Windows.Controls;

namespace ExtractNow.Views
{
    public partial class PasswordPromptWindow : Window
    {
        public string? Password { get; private set; }
        public bool PasswordEntered { get; private set; }

        public PasswordPromptWindow()
        {
            InitializeComponent();
            PasswordBox.Focus();
        }

        public void ShowError(string message)
        {
            ErrorText.Text = message;
            ErrorText.Visibility = Visibility.Visible;
            PasswordBox.Clear();
            PasswordBox.Focus();
        }

        private void PasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            OkButton.IsEnabled = PasswordBox.SecurePassword.Length > 0;
        }

        private void OkButton_Click(object sender, RoutedEventArgs e)
        {
            Password = PasswordBox.Password;
            PasswordEntered = true;
            DialogResult = true;
            Close();
        }

        private void PasswordPromptWindow_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Escape)
            {
                e.Handled = true;
                DialogResult = false;
                Close();
            }
        }
    }
}
