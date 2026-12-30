// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Data;
using System.Windows.Input;
using Microsoft.Win32;
namespace UpxDrop {
 public partial class Program {
  Window window; ListView files; TextBox details; TextBlock summary, engineLabel;
  TextBlock queueCountText, visibleCountText, totalSizeText, savedLabelText, savedSizeText, doneCountText, emptyTitleText, emptyHintText, progressText, updateStatusText;
  Button start, stop, engineButton, downloadButton, updateButton, retryButton, removeButton, clearButton, exportButton, revealButton, addButton, folderButton, emptyTutorialButton;
  ICollectionView view; TextBox search; ComboBox filter; ProgressBar progress;
  System.Windows.Threading.DispatcherTimer batchRefreshTimer;
  CancellationTokenSource scanCancellation; bool scanning; int batchDone, batchTotal;
  ComboBox preset, mode, overlay, icons; CheckBox auto, backup, allMethods, exports, relocs, force, autoUpdate; FrameworkElement advanced;
  EntryCollection entries = new EntryCollection();
  CancellationTokenSource cancellation; bool busy, closeRequested; string engine, embeddedEngine;
  readonly UpdateSession updates = new UpdateSession();
  // Active parallel batch state (UI-thread confined)
  List<Task> activeWorkers;
  UpxRunner activeRunner;
  PackOptions activeOptions;
  bool activeDecompress;
  int activeSuccess, activeFailed, activeSkipped, maxBatchWorkers, nextWaitingIndex;
  long activeSaved;
  readonly string SettingFile;
  public Program(string settingsPath = null) { SettingFile = string.IsNullOrEmpty(settingsPath) ? System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UpxDrop", "settings.txt") : settingsPath; }
  T Find<T>(string name) where T : class { return window.FindName(name) as T; }
  [STAThread] public static void Main(string[] args) {
   var application = new Application(); var program = new Program(Environment.GetEnvironmentVariable("UPXDROP_SETTINGS_PATH"));
   try { program.Initialize(); } catch (Exception ex) { MessageBox.Show(ex.Message, "UPX Drop 启动失败"); return; }
   program.window.Loaded += async delegate {
    program.window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(Updater.ConfirmHealthyStartup));
    program.Add(args.Where(a => a != "--no-update-check").ToArray());
    if (program.autoUpdate.IsChecked == true && !args.Contains("--no-update-check")) await program.CheckUpdates(false);
   };
   application.Run(program.window);
  }
  void Initialize() {
   using (var stream = typeof(Program).Assembly.GetManifestResourceStream("MainWindow.xaml")) window = (Window)XamlReader.Load(stream);
   LoadBrandIcon();
   files = Find<ListView>("Files"); details = Find<TextBox>("Details"); summary = Find<TextBlock>("Summary"); engineLabel = Find<TextBlock>("EngineLabel");
   queueCountText = Find<TextBlock>("QueueCount"); visibleCountText = Find<TextBlock>("VisibleCount");
   totalSizeText = Find<TextBlock>("TotalSize"); savedLabelText = Find<TextBlock>("SavedLabel");
   savedSizeText = Find<TextBlock>("SavedSize"); doneCountText = Find<TextBlock>("DoneCount");
   emptyTitleText = Find<TextBlock>("EmptyTitle"); emptyHintText = Find<TextBlock>("EmptyHint");
   progressText = Find<TextBlock>("ProgressText"); updateStatusText = Find<TextBlock>("UpdateStatus");
   preset = Find<ComboBox>("Preset"); mode = Find<ComboBox>("Mode"); auto = Find<CheckBox>("AutoStart");
   start = Find<Button>("StartButton"); stop = Find<Button>("StopButton"); engineButton = Find<Button>("EngineButton"); downloadButton = Find<Button>("DownloadButton");
   retryButton = Find<Button>("RetryButton"); removeButton = Find<Button>("RemoveButton"); clearButton = Find<Button>("ClearButton");
   exportButton = Find<Button>("ExportButton"); revealButton = Find<Button>("RevealButton");
   addButton = Find<Button>("AddButton"); folderButton = Find<Button>("FolderButton");
   emptyTutorialButton = Optional<Button>("EmptyTutorialButton");
   advanced = Find<FrameworkElement>("AdvancedOptions"); overlay = Find<ComboBox>("Overlay"); icons = Find<ComboBox>("Icons");
   backup = Find<CheckBox>("Backup"); allMethods = Find<CheckBox>("AllMethods"); exports = Find<CheckBox>("CompressExports"); relocs = Find<CheckBox>("StripRelocs"); force = Find<CheckBox>("Force"); autoUpdate = Find<CheckBox>("AutoUpdate"); updateButton = Find<Button>("UpdateButton");
   CacheAppearanceControls();
   engine = embeddedEngine = EngineDownload.InstallEmbedded();
   if (File.Exists(SettingFile)) {
    try { var settings = File.ReadAllLines(SettingFile); if (settings.Length >= 3) {
     if (File.Exists(settings[0])) engine = settings[0];

     int index; if (int.TryParse(settings[1], out index) && index >= 0 && index <= 2) preset.SelectedIndex = index;
     auto.IsChecked = settings[2] == "True";
     if (settings.Length >= 11) {
      backup.IsChecked = settings[3] == "True"; allMethods.IsChecked = settings[4] == "True";
      exports.IsChecked = settings[5] == "True"; relocs.IsChecked = settings[6] == "True"; force.IsChecked = settings[7] == "True";
      if (int.TryParse(settings[8], out index) && index >= 0 && index <= 2) overlay.SelectedIndex = index;
      if (int.TryParse(settings[9], out index) && index >= 0 && index <= 3) icons.SelectedIndex = index;
      autoUpdate.IsChecked = settings[10] == "True";
     }
    } } catch (IOException) { } catch (UnauthorizedAccessException) { }
   }
   UpdateEngine(); files.ItemsSource = entries; view = CollectionViewSource.GetDefaultView(entries);
   search = Find<TextBox>("SearchBox"); filter = Find<ComboBox>("StatusFilter"); progress = Find<ProgressBar>("QueueProgress");
   view.Filter = item => QueueTools.Matches((Entry)item, search.Text, filter.SelectedIndex);
   search.TextChanged += delegate { RefreshQueue(true); }; filter.SelectionChanged += delegate { RefreshQueue(true); };
   files.SelectionChanged += delegate { ShowDetail(); UpdateActions(); };
   files.SizeChanged += delegate {
    var columns = ((GridView)files.View).Columns;
    double target = Math.Max(190, files.ActualWidth - 396);
    if (Math.Abs(columns[0].Width - target) > 0.5) columns[0].Width = target;
   };
   mode.SelectionChanged += delegate { UpdateMode(); };
   BindModeSelectors();
   folderButton.Click += delegate {
    using (var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = "选择要扫描的文件夹", ShowNewFolderButton = false })
     if (dialog.ShowDialog(new WindowOwner(new System.Windows.Interop.WindowInteropHelper(window).Handle)) == System.Windows.Forms.DialogResult.OK) Add(new[] { dialog.SelectedPath });
   };
   retryButton.Click += async delegate {
    if (busy || scanning) return;
    int retryCount = 0;
    for (int i = 0; i < entries.Count; i++) {
     var entry = entries[i];
     if (entry.CanRetry) { entry.Retry(); retryCount++; }
    }
    filter.SelectedIndex = 0; search.Clear(); RefreshQueue(true);
    summary.Text = "已重新加入 " + retryCount + " 个文件"; await ProcessQueue();
   };
   removeButton.Click += delegate { RemoveSelected(); };
   exportButton.Click += delegate { ExportResults(); };
   revealButton.Click += delegate { RevealSelected(); };
   files.MouseDoubleClick += delegate(object sender, MouseButtonEventArgs e) {
    if (ItemsControl.ContainerFromElement(files, e.OriginalSource as DependencyObject) is ListViewItem) RevealSelected();
   };
   files.PreviewKeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Delete) { RemoveSelected(); e.Handled = true; } };
   window.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
    if (tutorialOpen) { if (e.Key == Key.Escape) { CloseTutorial(); e.Handled = true; } else if (Keyboard.Modifiers == ModifierKeys.Control) e.Handled = true; return; }
    if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control && !scanning) { addButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); e.Handled = true; }
    if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { search.Focus(); search.SelectAll(); e.Handled = true; }
   };
   window.Loaded += delegate { AnimateEntrance(); }; InstallMotion(); InstallEmptyStateLayout(); InstallTutorial(); UpdateMode(); RefreshQueue(false);
   addButton.Click += delegate { var d = new OpenFileDialog { Filter = "Windows 程序 (*.exe;*.dll)|*.exe;*.dll", Multiselect = true }; if (d.ShowDialog(window) == true) Add(d.FileNames); };
   engineButton.Click += delegate { var d = new OpenFileDialog { Filter = "官方 UPX (upx.exe)|upx.exe" }; if (d.ShowDialog(window) == true) { engine = d.FileName; UpdateEngine(); Save(); } };
   downloadButton.Click += delegate {
    try { engine = EngineDownload.InstallEmbedded(); UpdateEngine(); summary.Text = "内置 UPX 已恢复，可以继续处理文件。"; }
    catch (Exception ex) { details.Text = ex.Message; }
   };
   Find<Button>("ProjectButton").Click += delegate { OpenProject(); };
   Find<Button>("LicenseButton").Click += delegate { ShowLicenses(); };
   autoUpdate.Checked += delegate { Save(); };
   autoUpdate.Unchecked += delegate {
    Save();
    if (updates.DisableAutomatic()) {
     updateStatusText.Text = "自动更新已关闭。";
     updateButton.Content = "检查更新";
    }
   };
   updateButton.Click += async delegate {
    if (updates.Pending != null) { if (!busy && !scanning) window.Close(); else summary.Text = "请等待队列完成后关闭软件，更新将在退出后安装。"; }
    else await CheckUpdates(true);
   };
   start.Click += async delegate { await ProcessQueue(); }; stop.Click += delegate { if (cancellation != null) cancellation.Cancel(); if (scanCancellation != null) scanCancellation.Cancel(); };
   clearButton.Click += delegate { if (busy || scanning) return; entries.RemoveCompleted(); ShowDetail(); RefreshQueue(false); };
   window.PreviewDragOver += delegate(object sender, DragEventArgs e) { e.Effects = !tutorialOpen && !scanning && !closeRequested && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; if (e.Effects == DragDropEffects.Copy) HighlightDrop(); e.Handled = true; };
   window.DragLeave += delegate { ResetDrop(); };
   window.PreviewDrop += delegate(object sender, DragEventArgs e) { if (!tutorialOpen && e.Data.GetDataPresent(DataFormats.FileDrop)) Add((string[])e.Data.GetData(DataFormats.FileDrop)); ResetDrop(); e.Handled = true; };
   window.Closing += delegate(object sender, CancelEventArgs e) {
    Save();
    if (busy || updates.Active != null || scanning) {
     e.Cancel = true; closeRequested = true;
     if (cancellation != null) cancellation.Cancel();
     if (scanCancellation != null) scanCancellation.Cancel();
     updates.CancelActive();
     summary.Text = "正在停止并清理临时文件…";
    }
   };
   window.Closed += delegate {
    var pending = updates.ForInstall(autoUpdate.IsChecked == true);
    if (pending != null) { try { Updater.ApplyAfterExit(pending); } catch (Exception ex) { MessageBox.Show(ex.Message, "更新未安装，当前版本保留"); } }
   };
  }
  async Task CheckUpdates(bool manual) {
   if (!manual && autoUpdate.IsChecked != true) return;
   var attempt = updates.Begin(manual);
   if (attempt == null) return;
   updateButton.IsEnabled = false;
   updateStatusText.Text = "正在检查新版本…";
   try {
    var updateProgress = new Progress<string>(message => {
     if (updates.IsCurrent(attempt) && !attempt.Token.IsCancellationRequested && !closeRequested) updateStatusText.Text = message;
    });
    var downloaded = await Updater.DownloadLatestAsync(attempt.Token, updateProgress);
    if (!updates.Accept(attempt, downloaded, autoUpdate.IsChecked == true)) return;
    if (updates.Pending != null) {
     updateButton.Content = "退出并更新";
     updateStatusText.Text = "新版 " + updates.Pending.Version + " 已就绪，退出后安装。";
    } else updateStatusText.Text = "当前 v" + Updater.CurrentVersion + " · 已是最新版本";
   } catch (PreviousUpdateFailedException ex) {
    if (!closeRequested && !attempt.Token.IsCancellationRequested) { updateStatusText.Text = ex.Message; if (manual) details.Text = ex.Message; }
   } catch (Exception ex) { if (!closeRequested && !attempt.Token.IsCancellationRequested) { updateStatusText.Text = "更新不可用，当前版本可继续使用。"; if (manual) details.Text = ex.Message; } }
   finally { updates.Finish(attempt); updateButton.IsEnabled = true; TryClose(); }
  }
  void OpenProject() { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Updater.RepositoryUrl) { UseShellExecute = true }); } catch (Exception ex) { details.Text = Updater.RepositoryUrl + Environment.NewLine + ex.Message; } }
  void ShowLicenses() {
   var text = new System.Text.StringBuilder();
   text.AppendLine("UPX Drop " + Updater.CurrentVersion + "\n" + Updater.RepositoryUrl + "\n\n运行时使用 Windows 自带的 .NET Framework 4.8。官方 UPX 会释放至用户缓存目录。\n");
   foreach (string name in new[] { "THIRD_PARTY_NOTICES.md", "LICENSE", "UPX-LICENSE" }) {
    using (var stream = typeof(Program).Assembly.GetManifestResourceStream(name)) if (stream != null) using (var reader = new StreamReader(stream)) text.AppendLine(reader.ReadToEnd());
   }
   new Window { Title = "关于与开源许可", Owner = window, Width = 720, Height = 560, Content = new TextBox { Text = text.ToString(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(16) }, WindowStartupLocation = WindowStartupLocation.CenterOwner }.ShowDialog();
  }
  void UpdateEngine() { engineLabel.Text = File.Exists(engine) ? (engine == embeddedEngine ? "UPX " + EngineDownload.Version : "外部 UPX") + " · 已就绪" : "请选择官方 upx.exe"; engineLabel.ToolTip = engine; }
  void Save() { try { Directory.CreateDirectory(System.IO.Path.GetDirectoryName(SettingFile)); File.WriteAllLines(SettingFile, new[] { engine, preset.SelectedIndex.ToString(), auto.IsChecked.ToString(), backup.IsChecked.ToString(), allMethods.IsChecked.ToString(), exports.IsChecked.ToString(), relocs.IsChecked.ToString(), force.IsChecked.ToString(), overlay.SelectedIndex.ToString(), icons.SelectedIndex.ToString(), autoUpdate.IsChecked.ToString() }); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
  sealed class WindowOwner : System.Windows.Forms.IWin32Window {
   public IntPtr Handle { get; private set; }
   public WindowOwner(IntPtr handle) { Handle = handle; }
  }
  void TryClose() { if (closeRequested && !busy && !scanning && updates.Active == null) window.Close(); }
  void UpdateMode() {
   bool packing = mode.SelectedIndex == 0;
   preset.IsEnabled = !busy && packing;
   SyncModePresentation(packing);
   start.Content = packing ? "开始压缩" : "开始解压";
  }
  void UpdateActions() {
   bool hasWaiting = false, hasRetry = false, hasComplete = false;
   for (int i = 0; i < entries.Count; i++) {
    var e = entries[i];
    if (!hasWaiting && e.Status == "等待中") hasWaiting = true;
    if (!hasRetry && e.CanRetry) hasRetry = true;
    if (!hasComplete && e.Complete) hasComplete = true;
    if (hasWaiting && hasRetry && hasComplete) break;
   }
   UpdateActionsFromFlags(hasWaiting, hasRetry, hasComplete);
  }
  void UpdateActionsFromFlags(bool hasWaiting, bool hasRetry, bool hasComplete) {
   bool idle = !busy && !scanning;
   start.IsEnabled = idle && hasWaiting;
   stop.IsEnabled = busy || scanning;
   UpdateActivityIndicator();
   retryButton.IsEnabled = idle && hasRetry;
   removeButton.IsEnabled = idle && files.SelectedItems.Count > 0;
   clearButton.IsEnabled = idle && hasComplete;
   exportButton.IsEnabled = idle && entries.Count > 0;
   revealButton.IsEnabled = files.SelectedItem != null;
   addButton.IsEnabled = folderButton.IsEnabled = !scanning && !closeRequested;
  }
  // Worker notifications remain immediate; only the full aggregate/filter scan is coalesced.
  // Direct refreshes (search/filter/import/retry/finalization) always flush pending work.
  void RequestBatchQueueRefresh() {
   if (batchRefreshTimer == null) {
    batchRefreshTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background, window.Dispatcher) { Interval = TimeSpan.FromMilliseconds(100) };
    batchRefreshTimer.Tick += delegate { RefreshQueue(false); };
   }
   if (!batchRefreshTimer.IsEnabled) batchRefreshTimer.Start();
  }
  void RefreshQueue(bool forceViewRefresh = false) {
   if (batchRefreshTimer != null) batchRefreshTimer.Stop();
   string searchText = search.Text;
   int filterIndex = filter.SelectedIndex;
   bool filterActive = filterIndex != 0 || !string.IsNullOrWhiteSpace(searchText);
   if (forceViewRefresh || filterActive) view.Refresh();
   int count = entries.Count;
   if (!busy && !scanning && count == 0) {
    SetProgress(0); progressText.Text = "等待添加文件";
   }
   long totalBefore = 0, saved = 0, input = 0, output = 0;
   int done = 0, visible = 0;
   bool hasWaiting = false, hasRetry = false, hasComplete = false;
   for (int i = 0; i < count; i++) {
    var e = entries[i];
    totalBefore += e.BeforeBytes;
    if (e.AfterBytes.HasValue) {
     long after = e.AfterBytes.Value;
     input += e.BeforeBytes;
     output += after;
     saved += e.BeforeBytes - after;
    }
    if (e.Complete) { done++; hasComplete = true; }
    else if (e.Status == "等待中") hasWaiting = true;
    else if (e.CanRetry) hasRetry = true;
    if (!filterActive || QueueTools.Matches(e, searchText, filterIndex)) visible++;
   }
   queueCountText.Text = count.ToString();
   visibleCountText.Text = "显示 " + visible + " / " + count;
   totalSizeText.Text = QueueTools.Size(totalBefore);
   savedLabelText.Text = saved < 0 ? "净增加" : "净节省";
   savedSizeText.Text = QueueTools.Size(Math.Abs(saved));
   doneCountText.Text = done.ToString();
   emptyTitleText.Text = count == 0 ? "还没有文件" : "没有匹配的文件";
   emptyHintText.Text = count == 0 ? "拖入 EXE、DLL 或整个文件夹" : "换个关键词，或选择全部状态";
   UpdateSizeMeters(input, output);
   if (emptyTutorialButton != null) emptyTutorialButton.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
   UpdateActionsFromFlags(hasWaiting, hasRetry, hasComplete);
  }
  void RemoveSelected() {
   if (busy || scanning) return;
   var targets = new HashSet<Entry>();
   foreach (Entry e in files.SelectedItems) targets.Add(e);
   if (targets.Count == 0) return;
   entries.RemoveBatch(targets);
   ShowDetail(); RefreshQueue(false); summary.Text = "已从队列移除 " + targets.Count + " 项，磁盘文件保留。";
  }
  void RevealSelected() {
   var entry = files.SelectedItem as Entry; if (entry == null) return;
   try {
    if (!File.Exists(entry.Path)) throw new FileNotFoundException("文件已移动或删除。", entry.Path);
    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "/select,\"" + entry.Path + "\"") { UseShellExecute = true });
   } catch (Exception ex) { summary.Text = "无法定位文件：" + ex.Message; }
  }
  void ExportResults() {
   if (busy || scanning || entries.Count == 0) return;
   var dialog = new SaveFileDialog { Filter = "CSV 表格 (*.csv)|*.csv", FileName = "UPX处理结果-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".csv" };
   if (dialog.ShowDialog(window) != true) return;
   try { File.WriteAllText(dialog.FileName, QueueTools.Csv(entries), new System.Text.UTF8Encoding(true)); summary.Text = "已导出全部 " + entries.Count + " 项结果。"; }
   catch (Exception ex) { summary.Text = "导出失败：" + ex.Message; }
  }
  async void Add(string[] paths) {
   if (closeRequested || scanning || paths.Length == 0) return;
   scanning = true; scanCancellation = new CancellationTokenSource(); UpdateActions();
   summary.Text = "正在扫描文件…"; progress.IsIndeterminate = true;
   int added = 0;
   try {
    var existing = new string[entries.Count];
    for (int i = 0; i < entries.Count; i++) existing[i] = entries[i].Path;
    int capacity = 5000 - entries.Count;
    var result = await Task.Run(() => QueueTools.Scan(paths, existing, capacity, scanCancellation.Token));
    scanCancellation.Token.ThrowIfCancellationRequested();
    entries.AddRange(result.Entries); added = result.Entries.Count;
    if (busy) {
     batchTotal += added;
     SetProgress(batchTotal == 0 ? 0 : batchDone * 100.0 / batchTotal);
     if (added > 0) SpawnAvailableWorkers();
    } else {
     int waiting = 0;
     for (int i = 0; i < entries.Count; i++) if (entries[i].Status == "等待中") waiting++;
     SetProgress(0); progressText.Text = "等待处理 " + waiting + " 项";
    }
    summary.Text = result.LimitReached ? "列表已达 5000 个文件，请分批处理。" : added > 0 ? "已加入 " + added + " 个文件" : "没有新的 EXE / DLL 文件";
    if (result.Unreadable > 0) summary.Text += "，另有 " + result.Unreadable + " 项无法读取";
   } catch (OperationCanceledException) { summary.Text = "已停止扫描。"; }
   catch (Exception ex) { summary.Text = "添加失败：" + ex.Message; }
   finally { scanning = false; scanCancellation.Dispose(); scanCancellation = null; progress.IsIndeterminate = false; RefreshQueue(false); TryClose(); }
   if (!closeRequested && auto.IsChecked == true && !busy && added > 0) await ProcessQueue();
  }
  void ShowDetail() { var entry = files.SelectedItem as Entry; details.Text = entry == null ? "选择文件，查看完整路径和处理日志。" : entry.Path + Environment.NewLine + entry.Detail; }
  Entry ClaimNextWaiting() {
   if (cancellation == null || cancellation.IsCancellationRequested) return null;
   var entry = QueueTools.NextWaiting(entries, ref nextWaitingIndex);
   if (entry == null) return null;
   entry.AfterBytes = null;
   entry.Operation = activeDecompress ? "解压" : "压缩";
   entry.Refresh();
   entry.Status = "处理中";
   return entry;
  }
  void SpawnAvailableWorkers() {
   if (activeWorkers == null || cancellation == null || cancellation.IsCancellationRequested) return;
   while (activeWorkers.Count < maxBatchWorkers) {
    var first = ClaimNextWaiting();
    if (first == null) break;
    activeWorkers.Add(RunWorkerAsync(first));
   }
  }
  async Task RunWorkerAsync(Entry current) {
   while (current != null) {
    summary.Text = (activeDecompress ? "正在解压：" : "正在压缩：") + current.Name;
    RequestBatchQueueRefresh();
    try {
     var target = current;
     var runner = activeRunner;
     var options = activeOptions;
     bool decompress = activeDecompress;
     var token = cancellation.Token;
     var result = await Task.Run(() => runner.ProcessAsync(target.Path, options, decompress, token));
     target.BeforeBytes = result.Before; target.AfterBytes = result.After; target.Status = result.Status; target.Detail = result.Detail;
     target.Refresh();
     if (result.Status == "已跳过") activeSkipped++; else { activeSuccess++; activeSaved += result.Before - result.After; }
    } catch (OperationCanceledException) {
     current.Status = "已取消"; current.Detail = "本文件已取消，原文件未修改。";
    } catch (Exception ex) {
     if (ex is InvalidOperationException && (ex.Message.Contains("AlreadyPackedException") || ex.Message.Contains("NotCompressibleException"))) { current.Status = "已跳过"; activeSkipped++; }
     else { current.Status = "失败"; activeFailed++; }
     current.Detail = ex.Message;
    }
    batchDone++;
    SetProgress(batchTotal == 0 ? 0 : batchDone * 100.0 / batchTotal);
    progressText.Text = batchDone + " / " + batchTotal;
    RequestBatchQueueRefresh();
    if (ReferenceEquals(files.SelectedItem, current)) ShowDetail();
    current = ClaimNextWaiting();
   }
  }
  async Task ProcessQueue() {
   if (busy || scanning || closeRequested) return;
   int waiting = 0;
   for (int i = 0; i < entries.Count; i++) if (entries[i].Status == "等待中") waiting++;
   if (waiting == 0) return;
   if (!File.Exists(engine)) { summary.Text = "未找到 UPX，请在“UPX 设置”中恢复或选择 upx.exe。"; return; }
   advanced.IsEnabled = false;
   busy = true; cancellation = new CancellationTokenSource(); start.IsEnabled = false; stop.IsEnabled = true; preset.IsEnabled = mode.IsEnabled = engineButton.IsEnabled = downloadButton.IsEnabled = false;
   activeDecompress = mode.SelectedIndex == 1;
   string level = preset.SelectedIndex == 2 ? "best" : preset.SelectedIndex == 1 ? "fast" : "balanced";
   activeOptions = new PackOptions { Preset = level, Backup = backup.IsChecked == true, AllMethods = allMethods.IsChecked == true, CompressExports = exports.IsChecked == true, StripRelocs = relocs.IsChecked == true, Force = force.IsChecked == true, Overlay = overlay.SelectedIndex == 1 ? "strip" : overlay.SelectedIndex == 2 ? "skip" : "copy", CompressIcons = icons.SelectedIndex };
   activeRunner = new UpxRunner(engine);
   activeSuccess = activeFailed = activeSkipped = nextWaitingIndex = 0; activeSaved = 0;
   maxBatchWorkers = Math.Max(1, Math.Min(Environment.ProcessorCount, 8));
   activeWorkers = new List<Task>(maxBatchWorkers);
   progressText.Text = "正在准备…";
   batchDone = 0; batchTotal = waiting; SetProgress(0); UpdateMode(); UpdateActions();
   try {
    SpawnAvailableWorkers();
    while (activeWorkers.Count > 0) {
     var finished = await Task.WhenAny(activeWorkers);
     activeWorkers.Remove(finished);
     await finished;
     if (!cancellation.IsCancellationRequested) SpawnAvailableWorkers();
    }
    bool cancelled = cancellation.IsCancellationRequested;
    if (cancelled) {
     for (int i = 0; i < entries.Count; i++) {
      var entry = entries[i];
      if (entry.Status == "等待中") { entry.Status = "已取消"; entry.Detail = "尚未处理，点击“重试未完成”即可继续。"; }
     }
    }
    summary.Text = string.Format("{0} · 成功 {1} / 跳过 {2} / 失败 {3}{4}", cancelled ? "已停止" : "处理完成", activeSuccess, activeSkipped, activeFailed, activeSaved > 0 ? " · 节省 " + QueueTools.Size(activeSaved) : "");
    ShowDetail();
   } finally {
    activeWorkers = null; activeRunner = null; activeOptions = null;
    advanced.IsEnabled = true;
    busy = false; cancellation.Dispose(); cancellation = null; start.IsEnabled = true; stop.IsEnabled = false; preset.IsEnabled = mode.IsEnabled = engineButton.IsEnabled = downloadButton.IsEnabled = true; UpdateMode(); RefreshQueue(false); Save(); TryClose();
   }
  }
 }
}
