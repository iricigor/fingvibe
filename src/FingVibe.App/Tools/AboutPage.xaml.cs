using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace FingVibe.App;

public sealed partial class AboutPage : UserControl
{
    public event EventHandler? BackRequested;

    public AboutPage()
    {
        InitializeComponent();
        var build = BuildIdentity.Current;
        VersionText.Text = build.Version;
        BuildKindText.Text = build.Label;
        BuildTimestampText.Text = build.TimestampText;
        CommitText.Text = build.CommitText;
        PullRequestLink.NavigateUri = build.PullRequestUri;
        PullRequestLink.Visibility = build.PullRequestUri is null ? Visibility.Collapsed : Visibility.Visible;
        BuildLink.NavigateUri = build.BuildUri;
        BuildLink.Visibility = build.BuildUri is null ? Visibility.Collapsed : Visibility.Visible;
    }

    public void FocusHeading() => PageHeading.Focus(FocusState.Programmatic);

    private void CopyBuildInformation_Click(object sender, RoutedEventArgs e)
    {
        var build = BuildIdentity.Current;
        var lines = new List<string> { $"FingVibe {build.Summary}", build.TimestampText, build.CommitText };
        if (build.PullRequestUri is { } pullRequest) lines.Add(pullRequest.AbsoluteUri);
        if (build.BuildUri is { } buildRun) lines.Add(buildRun.AbsoluteUri);
        try
        {
            var data = new DataPackage();
            data.SetText(string.Join(Environment.NewLine, lines));
            Clipboard.SetContent(data);
            Clipboard.Flush();
            BuildCopyStatus.Text = "Build information copied.";
        }
        catch (Exception exception) when (exception is System.Runtime.InteropServices.COMException
            or UnauthorizedAccessException or InvalidOperationException)
        {
            BuildCopyStatus.Text = $"Could not copy build information: {exception.Message} Try again.";
        }
    }

    private void Back_Click(object sender, RoutedEventArgs e) => BackRequested?.Invoke(this, EventArgs.Empty);
}
