using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;

namespace KillerShot.Controls
{
    /// <summary>What a prompt asks for.</summary>
    internal enum PromptKind { Text, Password, NewPassword }

    /// <summary>
    /// Themed prompt with one text box (Text), one password box (Password) or a password and its
    /// confirmation (NewPassword). DialogResult is true on OK. A new password must be typed the
    /// same twice before OK closes the dialog.
    /// </summary>
    internal partial class PromptDialog : Window
    {
        private readonly PromptKind _kind;

        public string Text => InputText.Text ?? "";
        public string Password => PwBox.Password;

        /// <summary>For a field that takes a size such as 1280 x 720, which reads left to right in every language.</summary>
        internal bool TakesNumbers { init { if (value) InputText.FlowDirection = FlowDirection.LeftToRight; } }

        internal PromptDialog(string heading, string detail, string confirmText, string initialText = "", PromptKind kind = PromptKind.Text)
        {
            InitializeComponent();
            _kind = kind;
            HeadingText.Text = heading;
            DetailText.Text = detail;
            DetailText.Visibility = string.IsNullOrEmpty(detail) ? Visibility.Collapsed : Visibility.Visible;
            OkButton.Content = confirmText;

            UIElement first;
            if (kind == PromptKind.Text)
            {
                InputText.Visibility = Visibility.Visible;
                InputText.Text = initialText;
                AutomationProperties.SetName(InputText, heading);
                first = InputText;
            }
            else
            {
                PwBox.Visibility = Visibility.Visible;
                AutomationProperties.SetName(PwBox, heading);
                if (kind == PromptKind.NewPassword) ConfirmLabel.Visibility = PwConfirmBox.Visibility = Visibility.Visible;
                first = PwBox;
            }
            Loaded += (_, _) =>
            {
                Anim.FadeIn(RootBorder);
                first.Focus();
                if (first == InputText) InputText.SelectAll();
            };
            Closing += (_, e) => { if (!e.Cancel && Anim.FadeOutAndClose(this, ref _leaving)) e.Cancel = true; };
        }

        /// <summary>Shows it at the app's size, which it takes from the window it opens over.</summary>
        public new bool? ShowDialog()
        {
            KillerFamily.Windowing.DialogScale.Apply(this);
            return base.ShowDialog();
        }

        // The prompt is answered and fading out. A second key or click in that time doesn't change the answer.
        private bool _leaving;

        private void OK_Click(object sender, RoutedEventArgs e)
        {
            if (_leaving) return;
            if (_kind == PromptKind.NewPassword && PwBox.Password != PwConfirmBox.Password)
            {
                ErrorText.Text = (string)FindResource("Str_Lib_PasswordsDiffer");
                ErrorText.Visibility = Visibility.Visible;
                PwConfirmBox.Clear();
                PwConfirmBox.Focus();
                return;
            }
            if (_kind != PromptKind.Text && PwBox.Password.Length == 0)
            {
                PwBox.Focus();
                return;
            }
            DialogResult = true;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            if (!_leaving) DialogResult = false;
        }

        private void Input_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            OK_Click(sender, e);
        }
    }
}
