using Microsoft.UI.Xaml.Controls;

namespace XrealScreen.App.Pages;

public sealed partial class AboutPage : Page
{
    public string VersionText { get; } = $"Version {typeof(App).Assembly.GetName().Version?.ToString(3)}";

    public AboutPage()
    {
        InitializeComponent();
    }
}
