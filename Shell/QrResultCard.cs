using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KillerShot.Controls;
using KillerShot.Services;
using KillerTools.Qr;
#if WINDOWS
using QrCard = System.Windows.Controls.ToolTip;
using TextClipboard = System.Windows.Clipboard;
#else
// Avalonia's tooltip only opens on hover, so the card is a popup that carries the tooltip's face.
using QrCard = KillerFamily.Compat.Popup;
// Inside a window, a bare Clipboard is Avalonia's own TopLevel.Clipboard property.
using TextClipboard = KillerFamily.Compat.Clipboard;
#endif

namespace KillerShot.Shell;

public partial class MainWindow
{
    private QrCard? _qrResultCard;

    private void ShowQrCard(QrResult result, Button anchor)
        => ShowPayloadCard(result.Text, anchor, "QR");

    /// <summary>The text a code holds. It reads the way it starts, whatever the app's language is, so an address keeps its
    /// slash at the end and a phone number its + in front.</summary>
    private static TextBox PayloadBox(string payload) => new()
    {
        Text = payload, IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
        BorderThickness = new Thickness(0), Background = Brushes.Transparent,
        MaxHeight = 180, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        Margin = new Thickness(0, 0, 0, 8),
        FlowDirection = BidiText.ReadsRightToLeft(payload) == true ? FlowDirection.RightToLeft : FlowDirection.LeftToRight
    };

    private void ShowPayloadCard(string payload, FrameworkElement anchor, string title)
    {
        if (_qrResultCard != null) _qrResultCard.IsOpen = false;
        var content = new StackPanel { Width = 340 };
        KeyboardNavigation.SetTabNavigation(content, KeyboardNavigationMode.Cycle);
        var heading = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 8) };
        content.Children.Add(heading);
        var text = PayloadBox(payload);
        text.SetResourceReference(ForegroundProperty, "TextBrush");
        AutomationProperties.SetName(text, title);
        content.Children.Add(text);
        var link = QrLink.Check(payload);
        if (link.Disposition != QrLinkDisposition.DisplayOnly)
        {
            string state = link.Disposition switch
            {
                QrLinkDisposition.Allowed => "Clear",
                QrLinkDisposition.Warning => "Review",
                _ => "Blocked"
            };
            var verdict = new TextBlock { Text = LocaleManager.Loc("Str_QrScan_" + state), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 5) };
            verdict.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            content.Children.Add(verdict);
            if (link.Url != null)
            {
                var host = new TextBlock { Text = link.Url.IdnHost, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 5) };
                host.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                content.Children.Add(host);
            }
            var limits = new TextBlock { Text = LocaleManager.Loc("Str_QrScan_Local"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            limits.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            content.Children.Add(limits);
        }
        foreach (string warning in link.Warnings)
        {
            var label = new TextBlock { Text = LocaleManager.Loc("Str_QrWarn_" + warning), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 5) };
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            content.Children.Add(label);
        }
        var actions = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
        Button Action(string key, string id, Action click)
        {
            var button = new Button { Content = LocaleManager.Loc(key), Margin = new Thickness(0, 0, 6, 0) };
            button.SetResourceReference(StyleProperty, "OutlineButton");
            AutomationProperties.SetAutomationId(button, id);
            button.Click += (_, _) => click();
            actions.Children.Add(button);
            return button;
        }
        var copy = Action("Str_Btn_Copy", "QrCopy", () =>
        {
            try { TextClipboard.SetText(payload); }
            catch (Exception error) { StatusText.Text = error.Message; }
        });
        if (QrPayload.WifiPassword(payload) is { Length: > 0 } password)
            Action("Str_Qr_CopyPassword", "QrCopyPassword", () =>
            {
                try { TextClipboard.SetText(password); }
                catch (Exception error) { StatusText.Text = error.Message; }
            });
        if (link.Disposition is QrLinkDisposition.Allowed or QrLinkDisposition.Warning)
            Action("Str_Btn_Open", "QrOpen", () =>
            {
                if (_qrResultCard != null) _qrResultCard.IsOpen = false;
                var checkedLink = QrLink.Check(payload);
                if (checkedLink.Url == null || checkedLink.Disposition is not (QrLinkDisposition.Allowed or QrLinkDisposition.Warning)) return;
                if (checkedLink.Disposition == QrLinkDisposition.Warning)
                {
                    string warnings = string.Join('\n', checkedLink.Warnings.Select(w => LocaleManager.Loc("Str_QrWarn_" + w)));
                    var confirm = new ConfirmDialog(LocaleManager.Loc("Str_Btn_Open"), warnings + "\n\n" + BidiText.LeftToRight(checkedLink.Url.AbsoluteUri),
                        LocaleManager.Loc("Str_Btn_Open"), LocaleManager.Loc("Str_Btn_Cancel")) { Owner = this };
                    confirm.ShowDialog();
                    if (!confirm.Confirmed) return;
                }
                WebLink.Open(checkedLink.Url.AbsoluteUri);
            });
        content.Children.Add(actions);
#if WINDOWS
        var tooltip = new ToolTip
        {
            Content = content, PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            StaysOpen = true, Focusable = true, Style = (Style)FindResource(typeof(ToolTip))
        };
#else
        // Below the anchor, left edges lined up, as WPF's Bottom placement puts it.
        var tooltip = new QrCard
        {
            Child = new ToolTip { Content = content, Focusable = true }, PlacementTarget = anchor,
            Placement = Avalonia.Controls.PlacementMode.Bottom,
            PlacementAnchor = Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.BottomLeft,
            PlacementGravity = Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.BottomRight,
            StaysOpen = true,
        };
#endif
        _qrResultCard = tooltip;
        if (this.FindName("QrResultCard") != null) this.UnregisterName("QrResultCard");
        this.RegisterName("QrResultCard", tooltip);
        content.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            tooltip.IsOpen = false;
            if (IsActive) anchor.Focus();
        };
        // An inactive window can prepare its card without displaying a popup over another app.
        if (IsActive)
        {
            tooltip.IsOpen = true;
            Dispatcher.BeginInvoke(() => copy.Focus());
        }
    }
}
