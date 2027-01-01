using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WinTempCleaner;

/// <summary>
/// Deltempo's themed replacement for the native (XP-era) <see cref="MessageBox"/>:
/// same call shape and the same <see cref="MessageBoxResult"/> return, so existing
/// call sites only change the type name. Rendered with the app's own brushes,
/// icon chip and pill buttons so a dialog never looks like a foreign window
/// pasted over the shell.
/// </summary>
public partial class AppDialog : Window
{
    private MessageBoxResult _result = MessageBoxResult.None;
    private MessageBoxResult _defaultResult = MessageBoxResult.OK;
    private readonly MessageBoxResult _requestedDefault = MessageBoxResult.None;

    public AppDialog()
    {
        InitializeComponent();
    }

    private AppDialog(string message, string caption, MessageBoxButton buttons, MessageBoxImage icon, MessageBoxResult defaultResult)
        : this()
    {
        _requestedDefault = defaultResult;
        Title = string.IsNullOrWhiteSpace(caption) ? "Deltempo" : caption;
        TitleText.Text = Title;
        MessageText.Text = message;

        (string glyph, string brushKey, bool showChip) = icon switch
        {
            MessageBoxImage.Information => ("\uE946", "ElectricCyanBrush", true),
            MessageBoxImage.Warning => ("\uE7BA", "AmberWarningBrush", true),
            MessageBoxImage.Error => ("\uE783", "RoseErrorBrush", true),
            MessageBoxImage.Question => ("\uE9CE", "ElectricCyanBrush", true),
            _ => ("\uE946", "ElectricCyanBrush", false),
        };

        IconChip.Visibility = showChip ? Visibility.Visible : Visibility.Collapsed;
        if (showChip)
        {
            var brush = (Brush)FindResource(brushKey);
            IconChip.BorderBrush = brush;
            IconGlyph.Text = glyph;
            IconGlyph.Foreground = brush;
        }

        switch (buttons)
        {
            case MessageBoxButton.OK:
                OkBtn.Visibility = Visibility.Visible;
                _defaultResult = MessageBoxResult.OK;
                break;
            case MessageBoxButton.OKCancel:
                OkBtn.Visibility = Visibility.Visible;
                CancelBtn.Visibility = Visibility.Visible;
                _defaultResult = MessageBoxResult.Cancel;
                break;
            case MessageBoxButton.YesNo:
                YesBtn.Visibility = Visibility.Visible;
                NoBtn.Visibility = Visibility.Visible;
                _defaultResult = MessageBoxResult.No;
                break;
            case MessageBoxButton.YesNoCancel:
                YesBtn.Visibility = Visibility.Visible;
                NoBtn.Visibility = Visibility.Visible;
                CancelBtn.Visibility = Visibility.Visible;
                _defaultResult = MessageBoxResult.Cancel;
                break;
        }

        // A caller-specified default (MessageBox's 5th argument) wins over the
        // least-destructive convention.
        if (_requestedDefault != MessageBoxResult.None)
        {
            _defaultResult = _requestedDefault;
        }
    }

    /// <summary>Drop-in replacement for MessageBox.Show(message, caption, buttons, icon).</summary>
    public static MessageBoxResult Show(
        string? message,
        string caption = "",
        MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage icon = MessageBoxImage.None,
        MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        return Show(owner: null, message, caption, buttons, icon, defaultResult);
    }

    /// <summary>Owner-taking overload, mirroring MessageBox.Show(owner, ...).</summary>
    public static MessageBoxResult Show(
        Window? owner,
        string? message,
        string caption = "",
        MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage icon = MessageBoxImage.None,
        MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        var dialog = new AppDialog(message ?? string.Empty, caption, buttons, icon, defaultResult);

        owner ??= Application.Current?.Windows
            .OfType<Window>()
            .FirstOrDefault(w => w.IsActive && w != dialog)
            ?? Application.Current?.MainWindow;
        if (owner != null && owner.IsLoaded)
        {
            dialog.Owner = owner;
        }

        dialog.ShowDialog();
        return dialog._result;
    }

    private void Finish(MessageBoxResult result)
    {
        _result = result;
        Close();
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => Finish(MessageBoxResult.OK);

    private void Yes_Click(object sender, RoutedEventArgs e) => Finish(MessageBoxResult.Yes);

    private void No_Click(object sender, RoutedEventArgs e) => Finish(MessageBoxResult.No);

    private void Cancel_Click(object sender, RoutedEventArgs e) => Finish(MessageBoxResult.Cancel);

    private void Close_Click(object sender, RoutedEventArgs e) => Finish(_defaultResult);

    private void Header_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Finish(_defaultResult);
        }
        else if (e.Key == Key.Enter)
        {
            // Enter follows the focused (least destructive) default: Cancel/No for
            // confirmations, OK for information dialogs.
            Finish(_defaultResult);
        }
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);

        // Focus the caller's specified default when given; otherwise the least
        // destructive button, so a confirmation never invites an accidental Enter
        // into the destructive choice.
        Button? focusTarget = _requestedDefault switch
        {
            MessageBoxResult.Yes => YesBtn,
            MessageBoxResult.No => NoBtn,
            MessageBoxResult.Cancel => CancelBtn,
            MessageBoxResult.OK => OkBtn,
            _ => CancelBtn.Visibility == Visibility.Visible ? CancelBtn
                : NoBtn.Visibility == Visibility.Visible ? NoBtn
                : OkBtn.Visibility == Visibility.Visible ? OkBtn
                : YesBtn
        };
        focusTarget?.Focus();
    }
}
