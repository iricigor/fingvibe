using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace FingVibe.App;

public sealed partial class SpeedGauge : UserControl
{
    private readonly SpeedGaugeMotion _motion = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Stopwatch _clock = new();
    private readonly Windows.UI.ViewManagement.UISettings _uiSettings = new();
    private SpeedDirection _direction = SpeedDirection.Download;
    private bool _hasSample;
    private bool _isPrimary;
    private bool _valueBeside;

    public SpeedGauge()
    {
        InitializeComponent();
        _timer.Tick += OnTick;
        Unloaded += (_, _) => Stop();
        ApplyDirection();
        ApplyLayout();
    }

    public string Direction
    {
        get => TitleText.Text;
        set
        {
            TitleText.Text = value;
            _direction = value == "Upload" ? SpeedDirection.Upload : SpeedDirection.Download;
            ApplyDirection();
        }
    }

    // The primary gauge uses a larger dial and value; the secondary one stays compact.
    public bool IsPrimary
    {
        get => _isPrimary;
        set
        {
            _isPrimary = value;
            ApplyLayout();
        }
    }

    // Beside places the value to the right of the dial; otherwise it sits below the dial.
    public bool ValueBeside
    {
        get => _valueBeside;
        set
        {
            if (_valueBeside == value)
            {
                return;
            }

            _valueBeside = value;
            ApplyLayout();
        }
    }

    // Page-owned content shown under the value, such as the run status.
    public object? Footer
    {
        get => FooterPresenter.Content;
        set => FooterPresenter.Content = value;
    }

    public void SetMeasuring(bool measuring)
    {
        if (!measuring && !_hasSample)
        {
            StateText.Visibility = Visibility.Collapsed;
            return;
        }

        StateText.Text = measuring ? "Measuring - provisional" : "Latest estimate - provisional";
        StateText.Visibility = Visibility.Visible;
    }

    public void ShowSample(double bps)
    {
        _hasSample = true;
        var rating = ShowValue(bps);
        AutomationProperties.SetName(ValueText, $"{Direction} provisional speed: {ValueText.Text} Mbps, {rating}");
    }

    // Final results replace the provisional value in place and the needle stays at the final value.
    public void ShowResult(double bps)
    {
        _hasSample = true;
        var rating = ShowValue(bps);
        StateText.Visibility = Visibility.Collapsed;
        AutomationProperties.SetName(ValueText, $"{Direction} speed: {ValueText.Text} Mbps, {rating}");
    }

    public void Reset()
    {
        Stop();
        _hasSample = false;
        _motion.Reset();
        Needle.Angle = _motion.Angle;
        ValueText.Text = "--";
        RatingText.Text = string.Empty;
        RatingText.Visibility = Visibility.Collapsed;
        StateText.Visibility = Visibility.Collapsed;
        AutomationProperties.SetName(ValueText, $"{Direction} provisional speed: no sample");
    }

    internal static Style SpeedRatingStyle(SpeedRatingLevel level) =>
        (Style)Application.Current.Resources[level switch
        {
            SpeedRatingLevel.Good => "SpeedRatingGoodTextStyle",
            SpeedRatingLevel.Fair => "SpeedRatingFairTextStyle",
            _ => "SpeedRatingSlowTextStyle"
        }];

    private string ShowValue(double bps)
    {
        _motion.SetBandwidth(bps);
        var mbps = SpeedRating.DisplayMbps(bps);
        var level = SpeedRating.Rate(_direction, mbps);
        var rating = SpeedRating.Label(level);
        ValueText.Text = SpeedRating.FormatMbps(mbps);
        RatingText.Text = rating;
        RatingText.Style = SpeedRatingStyle(level);
        RatingText.Visibility = Visibility.Visible;
        if (!_uiSettings.AnimationsEnabled)
        {
            _motion.Advance(0, false);
            Needle.Angle = _motion.Angle;
            Stop();
        }
        else if (!_timer.IsEnabled)
        {
            _clock.Restart();
            _timer.Start();
        }

        return rating;
    }

    private void ApplyDirection()
    {
        DirectionIcon.Glyph = _direction == SpeedDirection.Upload ? "\uE898" : "\uE896";
        var (slow, middle, good) = SpeedRating.GradientFractions(_direction);
        SlowStop.Offset = SpeedGaugeMotion.ArcHorizontalOffset(slow);
        FairStop.Offset = SpeedGaugeMotion.ArcHorizontalOffset(middle);
        GoodStop.Offset = SpeedGaugeMotion.ArcHorizontalOffset(good);
        AutomationProperties.SetAutomationId(TitleText, $"{_direction}GaugeTitle");
        AutomationProperties.SetAutomationId(ValueText, $"{_direction}GaugeValue");
        if (!_hasSample)
        {
            AutomationProperties.SetName(ValueText, $"{Direction} provisional speed: no sample");
        }
    }

    private void ApplyLayout()
    {
        Dial.MaxWidth = _isPrimary ? 400 : 280;
        ValueText.FontSize = _isPrimary ? 56 : 36;
        LayoutRoot.ColumnSpacing = _valueBeside ? 32 : 0;
        Grid.SetRow(ValuePanel, _valueBeside ? 1 : 2);
        Grid.SetColumn(ValuePanel, _valueBeside ? 1 : 0);
        ValuePanel.MinWidth = _valueBeside ? 200 : 0;
    }

    private void OnTick(object? sender, object e)
    {
        var seconds = _clock.Elapsed.TotalSeconds;
        _clock.Restart();
        var moving = _motion.Advance(seconds, _uiSettings.AnimationsEnabled);
        Needle.Angle = _motion.Angle;
        if (!moving)
        {
            Stop();
        }
    }

    private void Stop()
    {
        _timer.Stop();
        _clock.Stop();
    }
}
