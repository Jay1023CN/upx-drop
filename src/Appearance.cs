// SPDX-License-Identifier: GPL-2.0-or-later
// Optional presentation hooks. Keep queue operations in App.cs and Queue.cs.
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
namespace UpxDrop {
 public partial class Program {
  [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
  static readonly SolidColorBrush AppleBlueBrush = CreateFrozenBrush(0, 122, 255);
  static readonly SolidColorBrush AppleGreenBrush = CreateFrozenBrush(48, 184, 80);
  static readonly SolidColorBrush AppleDropBgBrush = CreateFrozenBrush(237, 245, 255);
  static readonly Color AppleTitaniumColor = Color.FromRgb(142, 142, 147);
  static readonly Color AppleBlueColor = Color.FromRgb(0, 122, 255);
  static readonly Color AppleTrackColor = Color.FromRgb(229, 229, 234);
  static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b) {
   var brush = new SolidColorBrush(Color.FromRgb(r, g, b)); brush.Freeze(); return brush;
  }
  // Cached appearance elements to avoid repeated FindName lookups on hot paths
  Ellipse runIndicator;
  Border dropSurface;
  Rectangle dropDash;
  TextBlock meterBeforeText, meterAfterText, modeHintText, dropTitleText;
  UniformGrid inputMeter, outputMeter;
  FrameworkElement presetSelector, modeSelector, compressionOptions;
  RadioButton packModeRadio, unpackModeRadio, fastPresetRadio, balancedPresetRadio, bestPresetRadio;
  int lastInputLit = -1, lastOutputLit = -1;
  bool? lastIndicatorActive;
  void CacheAppearanceControls() {
   runIndicator = Optional<Ellipse>("RunIndicator");
   dropSurface = Optional<Border>("DropSurface");
   dropDash = Optional<Rectangle>("DropDash");
   meterBeforeText = Optional<TextBlock>("MeterBefore");
   meterAfterText = Optional<TextBlock>("MeterAfter");
   modeHintText = Optional<TextBlock>("ModeHint");
   dropTitleText = Optional<TextBlock>("DropTitle");
   inputMeter = Optional<UniformGrid>("InputMeter");
   outputMeter = Optional<UniformGrid>("OutputMeter");
   presetSelector = Optional<FrameworkElement>("PresetSelector");
   modeSelector = Optional<FrameworkElement>("ModeSelector");
   compressionOptions = Optional<FrameworkElement>("CompressionOptions");
   packModeRadio = Optional<RadioButton>("PackMode");
   unpackModeRadio = Optional<RadioButton>("UnpackMode");
   fastPresetRadio = Optional<RadioButton>("FastPreset");
   balancedPresetRadio = Optional<RadioButton>("BalancedPreset");
   bestPresetRadio = Optional<RadioButton>("BestPreset");
  }
  void ApplyNativeChrome() {
   try {
    var hwnd = new WindowInteropHelper(window).Handle;
    if (hwnd == IntPtr.Zero) return;
    int caption = 0x00FFFFFF; // #FFFFFF in COLORREF (0x00BBGGRR)
    int text = 0x001F1D1D;    // #1D1D1F Apple LabelPrimary
    int border = 0x00EAE5E5;  // #E5E5EA Apple Separator
    DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int));
    DwmSetWindowAttribute(hwnd, 36, ref text, sizeof(int));
    DwmSetWindowAttribute(hwnd, 34, ref border, sizeof(int));
   } catch { }
  }
  void LoadBrandIcon() {
   window.SourceInitialized += delegate { ApplyNativeChrome(); };
   using (var stream = typeof(Program).Assembly.GetManifestResourceStream("AppIcon.xaml")) {
    var icon = (DrawingImage)System.Windows.Markup.XamlReader.Load(stream);
    icon.Freeze(); window.Icon = icon;
    var brand = Optional<Image>("BrandIcon"); if (brand != null) brand.Source = icon;
   }
  }
  T Optional<T>(string name) where T : class { return window.FindName(name) as T; }
  static T VisualChild<T>(DependencyObject parent) where T : DependencyObject {
   for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) {
    var child = VisualTreeHelper.GetChild(parent, i); var match = child as T;
    if (match != null) return match;
    match = VisualChild<T>(child); if (match != null) return match;
   }
   return null;
  }
  void InstallEmptyStateLayout() {
   var host = Optional<Grid>("EmptyStateHost"); var icon = Optional<Border>("EmptyIcon"); var hint = Optional<TextBlock>("EmptyHint");
   if (host == null || icon == null || hint == null) return;
   GridViewHeaderRowPresenter cachedHeader = null;
   double lastHostHeight = -1;
   files.LayoutUpdated += delegate {
    if (files.Items.Count != 0) return;
    if (cachedHeader == null) cachedHeader = VisualChild<GridViewHeaderRowPresenter>(files);
    if (cachedHeader != null && cachedHeader.ActualHeight > 0) {
     double top = Math.Ceiling(cachedHeader.TranslatePoint(new Point(0, cachedHeader.ActualHeight), files).Y);
     if (Math.Abs(host.Margin.Top - top) > 0.1) host.Margin = new Thickness(0, top, 0, 0);
    }
    double h = host.ActualHeight;
    if (Math.Abs(h - lastHostHeight) > 0.5) {
     lastHostHeight = h;
     icon.Visibility = h < 164 ? Visibility.Collapsed : Visibility.Visible;
     hint.Visibility = h < 120 ? Visibility.Collapsed : Visibility.Visible;
    }
   };
  }
  void BindModeSelectors() {
   SetText("AppVersion", "v" + Updater.CurrentVersion);
   BindSelector("PackMode", mode, 0); BindSelector("UnpackMode", mode, 1);
   BindSelector("BalancedPreset", preset, 0); BindSelector("FastPreset", preset, 1); BindSelector("BestPreset", preset, 2);
   preset.SelectionChanged += delegate { UpdateMode(); };
  }
  void BindSelector(string name, ComboBox selector, int index) {
   var radio = Optional<RadioButton>(name); if (radio != null) radio.Checked += delegate { selector.SelectedIndex = index; };
  }
  void SetText(string name, string value) { var control = Optional<TextBlock>(name); if (control != null) control.Text = value; }
  void SyncModePresentation(bool packing) {
   if (presetSelector != null) presetSelector.IsEnabled = !busy && packing;
   if (modeSelector != null) modeSelector.IsEnabled = !busy;
   if (packModeRadio != null) packModeRadio.IsChecked = packing;
   if (unpackModeRadio != null) unpackModeRadio.IsChecked = !packing;
   if (balancedPresetRadio != null) balancedPresetRadio.IsChecked = preset.SelectedIndex == 0;
   if (fastPresetRadio != null) fastPresetRadio.IsChecked = preset.SelectedIndex == 1;
   if (bestPresetRadio != null) bestPresetRadio.IsChecked = preset.SelectedIndex == 2;
   if (compressionOptions != null) compressionOptions.IsEnabled = !busy && packing;
   if (modeHintText != null) modeHintText.Text = packing ? new[] { "兼顾处理速度和文件大小。", "优先处理速度。", "尝试更充分的压缩，耗时较长。" }[preset.SelectedIndex] : "还原 UPX 压缩过的文件，体积会增大。";
   if (dropTitleText != null) dropTitleText.Text = packing ? "拖入文件" : "拖入待解压文件";
  }
  void UpdateActivityIndicator() {
   bool active = busy || scanning;
   if (runIndicator != null && lastIndicatorActive != active) {
    lastIndicatorActive = active;
    runIndicator.Fill = active ? AppleBlueBrush : AppleGreenBrush;
   }
  }
  void UpdateSizeMeters(long input, long output) {
   if (meterBeforeText != null) meterBeforeText.Text = QueueTools.Size(input);
   if (meterAfterText != null) meterAfterText.Text = input == 0 ? "—" : QueueTools.Size(output);
   long peak = Math.Max(input, output);
   UpdateMeter(inputMeter, peak == 0 ? 0 : input * 1.0 / peak, false, ref lastInputLit);
   UpdateMeter(outputMeter, peak == 0 ? 0 : output * 1.0 / peak, true, ref lastOutputLit);
  }
  Brush normalDropBorder;
  Brush normalDropBackground;
  Brush normalDropDash;
  bool dropHighlighted;
  void HighlightDrop() {
   if (dropSurface == null || dropHighlighted) return;
   dropHighlighted = true;
   if (normalDropBorder == null) normalDropBorder = dropSurface.BorderBrush;
   normalDropBackground = dropSurface.Background;
   dropSurface.Background = AppleDropBgBrush;
   if (dropDash != null) {
    if (normalDropDash == null) normalDropDash = dropDash.Stroke;
    dropDash.Stroke = AppleBlueBrush;
   } else {
    dropSurface.BorderBrush = AppleBlueBrush;
   }
   if (dropTitleText != null) dropTitleText.Text = "松开鼠标，加入队列";
  }
  void ResetDrop() {
   if (dropSurface == null || !dropHighlighted) return;
   dropHighlighted = false;
   dropSurface.BorderBrush = normalDropBorder;
   dropSurface.Background = normalDropBackground;
   if (dropDash != null && normalDropDash != null) dropDash.Stroke = normalDropDash;
   if (dropTitleText != null) dropTitleText.Text = mode.SelectedIndex == 0 ? "拖入文件" : "拖入待解压文件";
  }
  void AnimateEntrance() {
   if (!SystemParameters.ClientAreaAnimation) return;
   var target = Optional<FrameworkElement>("Workspace"); if (target == null) return;
   target.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
   var translate = new TranslateTransform(); target.RenderTransform = translate;
   translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(4, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
  }
  void InstallMotion() {
   InstallSelectionMotion("ModeSelector", "ModePill");
   InstallSelectionMotion("PresetSelector", "PresetPill");
   if (!SystemParameters.ClientAreaAnimation) return;
   foreach (string name in new[] { "AddButton", "FolderButton", "StartButton", "StopButton", "RetryButton", "ExportButton" }) {
    var button = Optional<Button>(name); if (button == null) continue; var scale = new ScaleTransform(1, 1);
    button.RenderTransform = scale; button.RenderTransformOrigin = new Point(0.5, 0.5);
    button.MouseLeave += delegate { AnimateScale(scale, 1); };
    button.PreviewMouseLeftButtonDown += delegate { AnimateScale(scale, 0.985); };
    button.PreviewMouseLeftButtonUp += delegate { AnimateScale(scale, 1); };
   }
   foreach (string name in new[] { "AdvancedExpander", "DetailsExpander", "EngineExpander" }) {
    var expander = Optional<Expander>(name); if (expander == null) continue; var content = expander.Content as FrameworkElement; if (content == null) continue;
    expander.Expanded += delegate {
     content.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
     var shift = new TranslateTransform(0, -4); content.RenderTransform = shift;
     shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(200)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
    };
   }
  }
  void InstallSelectionMotion(string selectorName, string pillName) {
   var selector = Optional<UniformGrid>(selectorName); var pill = Optional<Border>(pillName);
   if (selector == null || pill == null) return;
   var slide = new TranslateTransform(); pill.RenderTransform = slide;
   Action<bool> position = animate => {
    if (selector.ActualWidth <= 0 || selector.Children.Count == 0) return;
    double width = selector.ActualWidth / selector.Children.Count; int selected = 0;
    for (int i = 0; i < selector.Children.Count; i++) if (((RadioButton)selector.Children[i]).IsChecked == true) selected = i;
    double previous = slide.X, target = width * selected; pill.Width = width;
    slide.BeginAnimation(TranslateTransform.XProperty, null); slide.X = target;
    if (animate && SystemParameters.ClientAreaAnimation) slide.BeginAnimation(TranslateTransform.XProperty,
     new DoubleAnimation(previous, target, TimeSpan.FromMilliseconds(190)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
   };
   selector.SizeChanged += delegate { position(false); };
   selector.IsEnabledChanged += delegate { pill.Opacity = selector.IsEnabled ? 1 : 0.45; };
   foreach (RadioButton radio in selector.Children) radio.Checked += delegate { position(true); };
  }
  static void AnimateScale(ScaleTransform transform, double value) {
   var animation = new DoubleAnimation(value, TimeSpan.FromMilliseconds(120)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
   transform.BeginAnimation(ScaleTransform.ScaleXProperty, animation); transform.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
  }
  void SetProgress(double value) {
   double previous = progress.Value;
   if (Math.Abs(previous - value) < 0.01) return;
   progress.BeginAnimation(RangeBase.ValueProperty, null);
   progress.Value = value;
   if (SystemParameters.ClientAreaAnimation && value > previous) progress.BeginAnimation(RangeBase.ValueProperty,
    new DoubleAnimation(previous, value, TimeSpan.FromMilliseconds(180)) { FillBehavior = FillBehavior.Stop });
  }
  static void UpdateMeter(UniformGrid meter, double ratio, bool output, ref int lastLit) {
   if (meter == null) return;
   int lit = (int)Math.Ceiling(ratio * 24);
   if (meter.Children.Count == 0) {
    for (int i = 0; i < 24; i++) meter.Children.Add(new Border { Margin = new Thickness(0, 0, 2, 0), CornerRadius = new CornerRadius(2) });
    lastLit = -1;
   }
   if (lastLit == lit) return;
   lastLit = lit;
   Color active = output ? AppleBlueColor : AppleTitaniumColor;
   for (int i = 0; i < 24; i++) {
    var bar = (Border)meter.Children[i];
    Color color = i < lit ? active : AppleTrackColor;
    var brush = bar.Background as SolidColorBrush;
    if (brush == null) bar.Background = new SolidColorBrush(color);
    else if (brush.Color == color) continue;
    else if (SystemParameters.ClientAreaAnimation) brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(color, TimeSpan.FromMilliseconds(180)));
    else brush.Color = color;
   }
  }
 }
}
