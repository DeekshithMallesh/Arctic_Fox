using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace ArcticFoxHub;

public partial class MainWindow
{
    private readonly DispatcherTimer _holdTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    // Dash units are multiples of stroke width. Diameter at stroke center is 18 DIPs.
    private const double RingLength = 18 * Math.PI / 2;
    private readonly Stopwatch _hold = new();
    private int _confirmedIndex = 2;
    private Button? _returnTo;
    private bool _panelOpen;
    private int _transition;

    private void InitializeDpi()
    {
        LayoutRoot.SizeChanged += (_, _) =>
        {
            if (Panel.IsVisible) MoveStudio(false);
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || BossActionCombo.IsDropDownOpen || VariantCombo.IsDropDownOpen) return;
            if (ThemeToggle.IsChecked == true)
            {
                ThemeToggle.IsChecked = false;
                ThemeToggle.Focus();
                e.Handled = true;
            }
            else if (_panelOpen)
            {
                ClosePanel(this, e);
                e.Handled = true;
            }
        };
        HoldArc.StrokeDashArray = new DoubleCollection { RingLength, RingLength };
        var pressed = DependencyPropertyDescriptor.FromProperty(ButtonBase.IsPressedProperty, typeof(Button));
        pressed.AddValueChanged(Confirm, HoldChanged);
        Closed += (_, _) => pressed.RemoveValueChanged(Confirm, HoldChanged);
        Deactivated += (_, _) => CancelHold();
        _holdTimer.Tick += HoldTick;
        SyncWindowsSpeedCheck.Checked += ResetConfirmation;
        SyncWindowsSpeedCheck.Unchecked += ResetConfirmation;
        UpdatePreview();
    }

    private void PositionCallout(object sender, SizeChangedEventArgs e)
    {
        // The two switches share the centerline of the 602 x 900 product photos.
        double scale = e.NewSize.Height / 900;
        var arrows = new GeometryGroup();
        void Position(Button button, double photoY, int direction)
        {
            double x = 20 * scale * direction;
            double y = (photoY - 450) * scale;
            double bend = 240 * scale * direction;
            double wing = x + 8 * direction;
            arrows.Children.Add(Geometry.Parse(FormattableString.Invariant(
                $"M{wing},{y-5} L{x},{y} {wing},{y+5} M{x},{y} H{bend} l{38*direction},-38 h{50*direction}")));
            double edge = bend + 86 * direction;
            Canvas.SetLeft(button, direction < 0 ? edge - button.Width : edge);
            Canvas.SetTop(button, y - button.Height / 2 - 38);
        }

        Position(BossButton, 320, -1);
        Position(DpiButton, 380, 1);
        Leader.Data = LeaderHalo.Data = arrows;
    }

    private void OpenBossKey(object sender, RoutedEventArgs e)
    {
        ShowPanel(false);
        _returnTo = BossButton;
        BossActionCombo.Focus();
        BossActionCombo.BringIntoView();
    }

    private void OpenDpi(object sender, RoutedEventArgs e) => ShowPanel(true);
    private void OpenSettings(object sender, RoutedEventArgs e) => ShowPanel(false);

    private void ShowPanel(bool dpi)
    {
        CancelHold();
        bool opening = !_panelOpen;
        _panelOpen = true;
        if (opening) _returnTo = dpi ? DpiButton : SettingsButton;
        Callout.IsEnabled = SettingsButton.IsEnabled = false;
        Panel.IsEnabled = true;
        Panel.Visibility = Visibility.Visible;
        SettingsTabs.SelectedItem = dpi ? DpiTab : DeviceTab;
        SettingsTabs.UpdateLayout();
        PositionTabIndicator(false);
        if (opening) MoveStudio(true);
        if (dpi) DpiSlider.Focus();
        else DeviceTab.Focus();
    }

    private void SettingsTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.OriginalSource != sender || !IsLoaded) return;
        CancelHold();
        PositionTabIndicator(true);
    }

    private void TabStripResized(object sender, SizeChangedEventArgs e) => PositionTabIndicator(false);

    private void PositionTabIndicator(bool animate)
    {
        if (SettingsTabs.SelectedItem is not TabItem selected || selected.ActualWidth <= 0 ||
            VisualTreeHelper.GetParent(selected) is not TabPanel strip) return;

        var target = new Rect(selected.TranslatePoint(new Point(), strip), selected.RenderSize);
        foreach (TabItem tab in SettingsTabs.Items)
        {
            if (tab.Template?.FindName("Pill", tab) is not Grid pill) continue;
            var end = target;
            end.Offset(-tab.TranslatePoint(new Point(), strip).X, 0);
            var start = (pill.Clip as RectangleGeometry)?.Rect ?? Rect.Empty;
            double radius = end.Height / 2;
            var clip = new RectangleGeometry(end, radius, radius);
            pill.Clip = clip;
            if (!animate || !SystemParameters.ClientAreaAnimation || start.Width <= 0 || start == end) continue;

            // Lead with the near edge, then let the trailing edge catch up.
            // Start from the displayed position even when a tap reverses an active glide.
            var middle = Rect.Union(start, end);
            middle.Inflate(-Math.Abs(end.X - start.X) * 0.14, 0);
            var glide = new RectAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            glide.KeyFrames.Add(new LinearRectKeyFrame(start, TimeSpan.Zero));
            glide.KeyFrames.Add(new SplineRectKeyFrame(middle, TimeSpan.FromMilliseconds(110),
                new KeySpline(0.35, 0, 0.55, 1)));
            glide.KeyFrames.Add(new SplineRectKeyFrame(end, TimeSpan.FromMilliseconds(265),
                new KeySpline(0.22, 0.7, 0.28, 1)));
            clip.BeginAnimation(RectangleGeometry.RectProperty, glide);
        }
    }

    private void MoveStudio(bool animate)
    {
        int transition = ++_transition;
        double width = LayoutRoot.ActualWidth - LeftSpace.ActualWidth;
        double target = _panelOpen ? 1 : 0;
        double start = Math.Clamp(-2 * MouseOffset.X / Math.Max(1, width), 0, 1);
        bool moving = animate && SystemParameters.ClientAreaAnimation && Math.Abs(start - target) > 0.001;

        void Finish()
        {
            if (transition != _transition) return;
            if (_panelOpen)
            {
                Callout.Visibility = SettingsButton.Visibility = Visibility.Hidden;
            }
            else
            {
                Panel.Visibility = Visibility.Collapsed;
                Callout.IsEnabled = SettingsButton.IsEnabled = true;
                _returnTo?.Focus();
            }
        }

        // The mouse travels half the panel distance, staying centered in the exposed area.
        double duration = 560 * Math.Sqrt(Math.Abs(start - target));
        void Slide(TranslateTransform offset, double from, double to, bool complete)
        {
            offset.BeginAnimation(TranslateTransform.XProperty, null);
            offset.X = to;
            if (!moving) return;
            var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(duration))
            {
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                FillBehavior = FillBehavior.Stop
            };
            if (complete) animation.Completed += (_, _) => Finish();
            offset.BeginAnimation(TranslateTransform.XProperty, animation);
        }

        Callout.Visibility = SettingsButton.Visibility = Visibility.Visible;
        foreach (UIElement element in new UIElement[] { Callout, SettingsButton })
        {
            double opacity = element.Opacity;
            element.BeginAnimation(OpacityProperty, null);
            element.Opacity = 1 - target;
            if (!moving) continue;
            var fade = new DoubleAnimation(opacity, element.Opacity, TimeSpan.FromMilliseconds(duration * .28))
            {
                BeginTime = TimeSpan.FromMilliseconds(_panelOpen ? 0 : duration * .72),
                FillBehavior = FillBehavior.Stop
            };
            if (!_panelOpen)
            {
                element.Opacity = 0;
                fade.FillBehavior = FillBehavior.HoldEnd;
            }
            element.BeginAnimation(OpacityProperty, fade);
        }
        Slide(MouseOffset, -width * start / 2, -width * target / 2, false);
        Slide(PanelOffset, width * (1 - start), width * (1 - target), true);
        if (!moving) Finish();
    }

    private void ClosePanel(object sender, RoutedEventArgs e)
    {
        CancelHold();
        DpiSlider.Value = _confirmedIndex;
        _panelOpen = false;
        Panel.IsEnabled = false;
        MoveStudio(true);
    }

    private void Level_Click(object sender, RoutedEventArgs e) =>
        DpiSlider.Value = Levels.Children.IndexOf((Button)sender);

    private void PreviewDpi(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (Levels != null) UpdatePreview();
    }

    private void UpdatePreview()
    {
        int index = (int)DpiSlider.Value;
        DpiValueText.Text = ((Button)Levels.Children[index]).Content.ToString();
        System.Windows.Automation.AutomationProperties.SetItemStatus(DpiSlider, DpiValueText.Text + " DPI");
        for (int i = 0; i < Levels.Children.Count; ++i)
        {
            DpiTicks.Children[i].Visibility = i == index ? Visibility.Hidden : Visibility.Visible;
            var level = (Button)Levels.Children[i];
            level.SetResourceReference(ForegroundProperty, i == index ? "AccentBrush" : "TextMuted");
            if (i == index) level.SetResourceReference(BackgroundProperty, "ControlHoverBg");
            else level.ClearValue(BackgroundProperty);
        }
        ResetConfirmation(this, new RoutedEventArgs());
    }

    private void ResetConfirmation(object sender, RoutedEventArgs e)
    {
        CancelHold();
        ConfirmText.Text = "Hold to confirm " + DpiValueText.Text + " DPI";
    }

    private void HoldChanged(object? sender, EventArgs e)
    {
        if (!Confirm.IsPressed || !DpiView.IsVisible)
        {
            CancelHold();
            return;
        }
        ConfirmText.Text = $"Confirming {DpiValueText.Text} DPI";
        HoldRing.Visibility = Visibility.Visible;
        HoldArc.StrokeDashOffset = RingLength;
        _hold.Restart();
        _holdTimer.Start();
    }

    private void CancelHold()
    {
        if (!_hold.IsRunning) return;
        _holdTimer.Stop();
        _hold.Reset();
        HoldRing.Visibility = Visibility.Collapsed;
        ConfirmText.Text = "Hold to confirm " + DpiValueText.Text + " DPI";
    }

    private void HoldTick(object? sender, EventArgs e)
    {
        if (!Confirm.IsPressed || !IsActive || !DpiView.IsVisible)
        {
            CancelHold();
            return;
        }
        double progress = Math.Min(1, _hold.Elapsed.TotalSeconds);
        HoldArc.StrokeDashOffset = RingLength * (1 - progress);
        if (progress < 1) return;
        CancelHold();
        int index = (int)DpiSlider.Value;
        int[] speeds = [6, 8, 10, 13];
        if (SyncWindowsSpeedCheck.IsChecked == true &&
            !SystemParametersInfo(SPI_SETMOUSESPEED, 0, new IntPtr(speeds[index]), SPIF_SENDCHANGE))
        {
            ConfirmText.Text = "Windows speed unchanged. Hold to retry.";
            return;
        }
        _confirmedIndex = index;
        ConfirmText.Text = DpiValueText.Text + " DPI preset confirmed";
    }
}


