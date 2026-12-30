// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using UpxDrop;
class UiFlowTests {
 static int passed;
 const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
 static object Call(Program p, string name, params object[] args) { return typeof(Program).GetMethod(name, Private).Invoke(p, args); }
 static T Field<T>(Program p, string name) { return (T)typeof(Program).GetField(name, Private).GetValue(p); }
 static T Control<T>(Program p, string name) where T : class { return Field<Window>(p, "window").FindName(name) as T; }
 static void Check(bool ok, string message) { if (!ok) throw new Exception(message); passed++; Console.WriteLine("PASS " + message); }
 static void PumpUntil(Func<bool> done) {
  var watch = Stopwatch.StartNew();
  while (!done()) {
   if (watch.Elapsed.TotalSeconds > 30) throw new TimeoutException("UI operation timed out");
   var frame = new DispatcherFrame();
   Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
   Dispatcher.PushFrame(frame); Thread.Sleep(10);
  }
 }
 static void Click(Program p, string name) { Control<Button>(p, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
 static void Idle(Program p) { PumpUntil(() => !Field<bool>(p, "scanning") && !Field<bool>(p, "busy")); }
 static Program Init(string settings) {
  var p = new Program(settings); Call(p, "Initialize");
  Control<CheckBox>(p, "AutoStart").IsChecked = false; Control<CheckBox>(p, "AutoUpdate").IsChecked = false;
  return p;
 }
 static byte[] Pe(byte behavior) {
  var data = new byte[8192];
  using (var stream = new MemoryStream(data)) using (var writer = new BinaryWriter(stream)) {
   writer.Write((ushort)0x5a4d); stream.Position = 0x3c; writer.Write(128); stream.Position = 128; writer.Write(0x4550);
   stream.Position = 148; writer.Write((ushort)240); stream.Position = 152; writer.Write((ushort)0x20b); stream.Position = 260; writer.Write(16);
  }
  data[700] = behavior; return data;
 }
 static Border Host(Program p, int width, int height) {
  var window = Field<Window>(p, "window");
  var host = window.Content as Border;
  if (host == null) { var content = (UIElement)window.Content; window.Content = null; host = new Border { Background = window.Background, Child = content }; window.Content = host; }
  host.Measure(new Size(width, height)); host.Arrange(new Rect(0, 0, width, height)); host.UpdateLayout(); host.UpdateLayout();
  return host;
 }
 static T Descendant<T>(DependencyObject root) where T : DependencyObject {
  for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) {
   var child = VisualTreeHelper.GetChild(root, i); var result = child as T ?? Descendant<T>(child);
   if (result != null) return result;
  }
  return null;
 }
 static void Capture(Program p, string path, int width, int height) {
  var host = Host(p, width, height);
  foreach (string name in new[] { "Files", "StartButton", "ExportButton", "RetryButton", "PackMode", "PresetSelector", "QueueProgress", "UpdateButton" }) {
   var e = Control<FrameworkElement>(p, name); var bounds = e.TransformToAncestor(host).TransformBounds(new Rect(e.RenderSize));
   Check(bounds.Left >= 0 && bounds.Top >= 0 && bounds.Right <= width && bounds.Bottom <= height, "layout contains " + name + " at " + width);
  }
  var drop = Control<Border>(p, "DropSurface");
  foreach (var name in new[] { "AddButton", "FolderButton" }) {
   var button = Control<Button>(p, name);
   var bounds = button.TransformToAncestor(drop).TransformBounds(new Rect(button.RenderSize));
   Check(bounds.Top >= 0 && bounds.Bottom <= drop.ActualHeight, name + " stays inside the drop area at " + width);
  }
  if (Control<ListView>(p, "Files").Items.Count == 0 && Control<Grid>(p, "TutorialOverlay").Visibility == Visibility.Collapsed) {
   var list = Control<ListView>(p, "Files"); var empty = Control<StackPanel>(p, "EmptyState");
   var header = Descendant<GridViewHeaderRowPresenter>(list);
   var emptyBounds = empty.TransformToVisual(list).TransformBounds(new Rect(empty.RenderSize));
   double headerBottom = header.TranslatePoint(new Point(0, header.ActualHeight), list).Y;
   Check(emptyBounds.Top >= headerBottom - 1 && emptyBounds.Bottom <= list.ActualHeight + 1, "empty state stays below headers and inside the list at " + width + " (top=" + emptyBounds.Top + ", bottom=" + emptyBounds.Bottom + ", header=" + headerBottom + ", list=" + list.ActualHeight + ")");
   var icon = Control<Border>(p, "EmptyIcon"); var glyph = Control<System.Windows.Shapes.Path>(p, "EmptyFileGlyph");
   if (icon.IsVisible || icon.Visibility == Visibility.Visible) {
    var shapeBounds = glyph.TransformToAncestor(icon).TransformBounds(glyph.RenderedGeometry.Bounds);
    Check(Math.Abs((shapeBounds.Left + shapeBounds.Right) / 2 - icon.ActualWidth / 2) <= 1 && Math.Abs((shapeBounds.Top + shapeBounds.Bottom) / 2 - icon.ActualHeight / 2) <= 1, "file glyph is centered in its circle");
   }
  }
  var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(host);
  var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
  using (var output = File.Create(path)) encoder.Save(output);
 }
 static void CheckAutoUpdateToggle(Program p, string root) {
  var checkbox = Control<CheckBox>(p, "AutoUpdate");
  var session = Field<UpdateSession>(p, "updates");
  var button = Control<Button>(p, "UpdateButton");
  var status = Control<TextBlock>(p, "UpdateStatus");
  checkbox.IsChecked = true;
  var attempt = session.Begin(false);
  var stage = new PendingUpdate { Version = "9.0.0", Path = Path.Combine(root, "auto-update-test.exe") };
  File.WriteAllBytes(stage.Path, new byte[] { 77, 90 });
  Check(session.Accept(attempt, stage, true), "automatic update fixture becomes ready");
  session.Finish(attempt);
  button.Content = "退出并更新";
  checkbox.IsChecked = false;
  Check(session.Pending == null && !File.Exists(stage.Path), "unchecking auto-update discards downloaded automatic stage");
  Check((string)button.Content == "检查更新" && status.Text == "自动更新已关闭。", "unchecking returns update controls to manual check");
  checkbox.IsChecked = true;
  attempt = session.Begin(false);
  checkbox.IsChecked = false;
  Check(attempt.Token.IsCancellationRequested, "unchecking cancels automatic update in flight");
  session.Finish(attempt);
  checkbox.IsChecked = true;
  var manual = session.Begin(true);
  checkbox.IsChecked = false;
  Check(!manual.Token.IsCancellationRequested, "unchecking does not cancel manual update in flight");
  session.Finish(manual);
 }
 static void CheckBatchRefresh(Program p, string root) {
  var entries = Field<EntryCollection>(p, "entries");
  var a = new Entry { Path = Path.Combine(root, "aggregate-a.exe"), BeforeBytes = 100 };
  var b = new Entry { Path = Path.Combine(root, "aggregate-b.exe"), BeforeBytes = 100 };
  entries.AddRange(new[] { a, b });
  Control<ComboBox>(p, "StatusFilter").SelectedIndex = 2;
  a.Status = "已压缩"; a.AfterBytes = 50; a.Refresh();
  Call(p, "RequestBatchQueueRefresh"); Call(p, "RequestBatchQueueRefresh");
  var timer = Field<DispatcherTimer>(p, "batchRefreshTimer");
  Check(timer.IsEnabled, "burst completion schedules an aggregate refresh");
  PumpUntil(() => !timer.IsEnabled);
  Check(Control<ListView>(p, "Files").Items.Count == 1 && Control<TextBlock>(p, "SavedSize").Text == "50 B", "coalesced refresh updates active filter and saved bytes");
  Control<ListView>(p, "Files").SelectedItem = a; a.Detail = "updated"; Call(p, "ShowDetail");
  Check(Control<TextBox>(p, "Details").Text.Contains("updated"), "selected detail can refresh independently of the aggregate");
  b.Status = "已压缩"; b.AfterBytes = 25; b.Refresh(); Call(p, "RequestBatchQueueRefresh");
  Control<TextBox>(p, "SearchBox").Text = "aggregate-b.exe";
  Check(!timer.IsEnabled && Control<ListView>(p, "Files").Items.Count == 1 && Control<TextBlock>(p, "SavedSize").Text == "125 B", "user search flushes pending aggregate refresh immediately");
  Control<TextBox>(p, "SearchBox").Clear();
  Control<ComboBox>(p, "StatusFilter").SelectedIndex = 0;
  Check(Control<ListView>(p, "Files").Items.Count == 2, "resetting filters reveals the entire queue");
  Click(p, "ClearButton");
  Check(entries.Count == 0 && !timer.IsEnabled, "clear queue leaves no pending refresh");
 }

 [STAThread] static int Main(string[] args) {
  string root = Path.Combine(Path.GetTempPath(), "upx-ui-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
  try {
   var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
   SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
   var p = Init(Path.Combine(root, "settings.txt"));
   int originalPreset = Control<ComboBox>(p, "Preset").SelectedIndex;
   Click(p, "TutorialButton");
   Check(Control<Grid>(p, "TutorialOverlay").Visibility == Visibility.Visible && !Control<FrameworkElement>(p, "Workspace").IsEnabled, "tutorial opens with background interaction blocked");
   Check(Control<Button>(p, "TutorialNext").IsEnabled && Field<Window>(p, "window").FindName("TutorialAction") == null, "tutorial allows immediate navigation without sample tasks");
   Capture(p, Path.Combine(Path.GetDirectoryName(args[0]), "preview-tutorial-start.png"), 1060, 700);
   var tutorialCard = Control<Border>(p, "TutorialCard"); var tutorialHost = Host(p, 1060, 700);
   var tutorialBounds = tutorialCard.TransformToAncestor(tutorialHost).TransformBounds(new Rect(tutorialCard.RenderSize));
   Check(tutorialBounds.Top >= 0 && tutorialBounds.Bottom <= 700 && tutorialBounds.Left >= 0 && tutorialBounds.Right <= 1060, "tutorial fits compact window");
   Click(p, "TutorialNext");
   Check(Control<TextBlock>(p, "TutorialStepLabel").Text == "2 / 3" && Control<Button>(p, "TutorialNext").IsEnabled, "compression preview never blocks next page");
   PumpUntil(() => Control<TextBlock>(p, "TutorialFileStatus").Text.Contains("2.4 MB"));
   Check(Control<TextBlock>(p, "TutorialFileStatus").Text.Contains("2.4 MB"), "compression preview plays automatically");
   Click(p, "TutorialNext");
   Capture(p, Path.Combine(Path.GetDirectoryName(args[0]), "preview-tutorial-result.png"), 1060, 700);
   Check(Control<Button>(p, "TutorialNext").Content.ToString() == "开始使用", "tutorial reaches result page");
   Click(p, "TutorialBack"); Click(p, "TutorialNext"); Click(p, "TutorialNext");
   Check(Control<Grid>(p, "TutorialOverlay").Visibility == Visibility.Collapsed && Control<FrameworkElement>(p, "Workspace").IsEnabled, "finishing tutorial restores workspace");
   Check(Field<ObservableCollection<Entry>>(p, "entries").Count == 0 && Control<ComboBox>(p, "Preset").SelectedIndex == originalPreset, "tutorial leaves live queue and presets unchanged");
   Click(p, "TutorialButton"); Click(p, "TutorialNext");
   Click(p, "TutorialClose"); Click(p, "TutorialButton");
   var settling = Stopwatch.StartNew(); PumpUntil(() => settling.ElapsedMilliseconds > 850);
   Check(Control<TextBlock>(p, "TutorialStepLabel").Text == "1 / 3" && !Control<TextBlock>(p, "TutorialFileStatus").Text.Contains("2.4 MB") && Control<Button>(p, "TutorialNext").IsEnabled, "closing and reopening discards previous preview results");
   Click(p, "TutorialClose");
   Capture(p, Path.Combine(Path.GetDirectoryName(args[0]), "preview-empty.png"), 1180, 780);
   Capture(p, Path.Combine(Path.GetDirectoryName(args[0]), "preview-empty-compact.png"), 1060, 700);
   typeof(Program).GetField("engine", Private).SetValue(p, Path.GetFullPath(args[0]));
   var entries = Field<ObservableCollection<Entry>>(p, "entries");
   string folder = Path.Combine(root, "queue"); Directory.CreateDirectory(folder);
   string a = Path.Combine(folder, "alpha.exe"), b = Path.Combine(folder, "beta.dll"), bad = Path.Combine(folder, "invalid.dll");
   File.WriteAllBytes(a, Pe(3)); File.WriteAllBytes(b, Pe(0)); File.WriteAllText(bad, "invalid PE");
   Call(p, "Add", (object)new[] { folder, a }); Idle(p);
   Check(entries.Count == 3 && Control<Button>(p, "StartButton").IsEnabled, "folder import deduplicates and enables manual start: " + Control<TextBlock>(p, "Summary").Text);
   Control<TextBox>(p, "SearchBox").Text = "alpha";
   Check(Control<ListView>(p, "Files").Items.Count == 1, "search updates actual WPF view");
   Control<TextBox>(p, "SearchBox").Clear();
   Control<RadioButton>(p, "UnpackMode").IsChecked = true;
   Check(Control<Button>(p, "StartButton").Content.ToString() == "开始解压" && !Control<FrameworkElement>(p, "PresetSelector").IsEnabled, "mode segments update action and disable compression presets");
   Control<RadioButton>(p, "PackMode").IsChecked = true;
   var run = (Task)Call(p, "ProcessQueue");
   Check(!Control<Button>(p, "RemoveButton").IsEnabled && !Control<FrameworkElement>(p, "ModeSelector").IsEnabled, "running queue locks removal and mode changes");
   Click(p, "StopButton"); PumpUntil(() => run.IsCompleted); run.GetAwaiter().GetResult();
   Check(entries.Any(e => e.CanRetry) && !entries.Any(e => e.Status == "等待中"), "stop marks pending work retryable");
   Check(!Field<DispatcherTimer>(p, "batchRefreshTimer").IsEnabled, "cancellation flushes pending aggregate refresh");
   File.WriteAllBytes(a, Pe(0));
   Control<ComboBox>(p, "StatusFilter").SelectedIndex = 3; Control<TextBox>(p, "SearchBox").Text = "alpha";
   Click(p, "RetryButton"); Idle(p);
   Check(entries.Count(e => e.Status == "已压缩") == 2 && entries.Count(e => e.Status == "失败") == 1, "retry processes cancelled work and surfaces invalid PE failure");
   Check(Control<ComboBox>(p, "StatusFilter").SelectedIndex == 0 && Control<TextBox>(p, "SearchBox").Text == "", "retry reveals queue hidden by earlier filters");
   Check(Control<TextBlock>(p, "SavedSize").Text == QueueTools.Size(14336), "aggregate saved size matches completed results");
   Check(!Field<DispatcherTimer>(p, "batchRefreshTimer").IsEnabled, "queue completion flushes pending aggregate refresh");
   File.WriteAllBytes(bad, Pe(0)); Click(p, "RetryButton"); Idle(p);
   Check(entries.All(e => e.Status == "已压缩") && new FileInfo(bad).Length == 1024, "failed file can be fixed and retried without reimporting");
   Control<ListView>(p, "Files").SelectedItem = entries[0]; string removed = entries[0].Path; Click(p, "RemoveButton");
   Check(entries.Count == 2 && File.Exists(removed), "remove selection preserves disk file");
   Click(p, "ClearButton"); Check(entries.Count == 0 && !Control<Button>(p, "StartButton").IsEnabled && Control<ProgressBar>(p, "QueueProgress").Value == 0, "clear completed resets queue actions and progress");
   string slow = Path.Combine(root, "slow.exe"), extra = Path.Combine(root, "extra.exe");
   File.WriteAllBytes(slow, Pe(3)); File.WriteAllBytes(extra, Pe(0));
   Call(p, "Add", (object)new[] { slow }); Idle(p);
   var dynamicRun = (Task)Call(p, "ProcessQueue");
   Call(p, "Add", (object)new[] { extra }); Idle(p); dynamicRun.GetAwaiter().GetResult();
   Check(entries.Count == 2 && entries.All(e => e.Status == "已压缩") && Field<int>(p, "batchTotal") == 2, "files added during processing join the active batch and progress total");
   Click(p, "ClearButton");
   Call(p, "Add", (object)new[] { folder }); Click(p, "StopButton"); Idle(p);
   Check(entries.Count == 0 && !Control<ProgressBar>(p, "QueueProgress").IsIndeterminate, "stopping an import cancels results and resets scan progress");
   CheckAutoUpdateToggle(p, root);
   CheckBatchRefresh(p, root);
   Capture(p, Path.Combine(Path.GetDirectoryName(args[0]), "preview-instrument.png"), 1180, 780);
   Capture(p, Path.Combine(Path.GetDirectoryName(args[0]), "preview-instrument-compact.png"), 1060, 700);
   if (args.Length > 1) {
    var demo = Init(Path.Combine(root, "demo-settings.txt"));
    string samples = Path.Combine(root, "native-fixtures"); Directory.CreateDirectory(samples);
    foreach (var name in new[] { "sample-x64.exe", "sample-copy.exe", "backup-test.exe" }) File.Copy(args[1], Path.Combine(samples, name));
    Control<CheckBox>(demo, "Backup").IsChecked = true;
    Call(demo, "Add", (object)new[] { samples }); Idle(demo);
    var work = (Task)Call(demo, "ProcessQueue"); PumpUntil(() => work.IsCompleted); work.GetAwaiter().GetResult();
    Check(Field<ObservableCollection<Entry>>(demo, "entries").All(e => e.Status == "已压缩"), "native engine completes the displayed UI queue");
    // Let the meter animation settle before the final product screenshot.
    var watch = Stopwatch.StartNew(); PumpUntil(() => watch.ElapsedMilliseconds > 250);
    string output = args.Length > 2 ? args[2] : Path.GetDirectoryName(args[0]); Directory.CreateDirectory(output);
    Capture(demo, Path.Combine(output, "workspace.png"), 1180, 780);
    Control<Expander>(demo, "AdvancedExpander").IsExpanded = true;
    Capture(demo, Path.Combine(output, "workspace-advanced.png"), 1180, 780);
    Capture(demo, Path.Combine(output, "workspace-compact.png"), 1060, 700);
   }
   Console.WriteLine(passed + " UI flow checks passed"); return 0;
  } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
  finally { Directory.Delete(root, true); }
 }
}
