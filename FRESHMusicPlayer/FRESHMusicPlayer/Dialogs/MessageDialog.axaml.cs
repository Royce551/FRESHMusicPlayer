using Avalonia.Controls;
using Avalonia.Interactivity;

namespace FRESHMusicPlayer;

public partial class MessageDialog : Window
{

    public bool OK { get; private set; }
    public bool Yes { get; private set; }
    public bool No { get; private set; }
    public bool Cancel { get; private set; }

    public MessageDialog()
    {
        InitializeComponent();
    }

    public MessageDialog(string message, bool showOK = false, bool showYes = false, bool showNo = false, bool showCancel = false,
        DefaultButton? defaultButton = null) : this()
    {
        MessageTextBlock.Text = message;
        OKButton.IsVisible = showOK;
        YesButton.IsVisible = showYes;
        NoButton.IsVisible = showNo;
        CancelButton.IsVisible = showCancel;
        CancelButton.IsCancel = showCancel;

        var button = defaultButton switch
        {
            DefaultButton.OK => OKButton,
            DefaultButton.Yes => YesButton,
            DefaultButton.No => NoButton,
            DefaultButton.Cancel => CancelButton,
            _ => null
        };
        if (button is not null && button.IsVisible)
        {
            button.IsDefault = true;
            button.Classes.Add("controlcolored");
            Opened += (_, _) => button.Focus();
        }
    }

    private void OK_Click(object? sender, RoutedEventArgs e)
    {
        OK = true;
        Close();
    }

    private void Yes_Click(object? sender, RoutedEventArgs e)
    {
        Yes = true;
        Close();
    }

    private void No_Click(object? sender, RoutedEventArgs e)
    {
        No = true;
        Close();
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        Cancel = true;
        Close();
    }
}

public enum DefaultButton
{
    Yes,
    No,
    Cancel,
    OK
}
