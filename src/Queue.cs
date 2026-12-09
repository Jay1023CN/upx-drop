// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
namespace UpxDrop {
 public sealed class EntryCollection : ObservableCollection<Entry> {
  public void AddRange(IEnumerable<Entry> entries) {
   CheckReentrancy();
   foreach (var entry in entries) Items.Add(entry);
   OnPropertyChanged(new PropertyChangedEventArgs("Count"));
   OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
   OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
  }
  public void RemoveCompleted() {
   CheckReentrancy();
   int removed = 0;
   for (int i = Items.Count - 1; i >= 0; i--) {
    if (Items[i].Complete) { Items.RemoveAt(i); removed++; }
   }
   if (removed == 0) return;
   OnPropertyChanged(new PropertyChangedEventArgs("Count"));
   OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
   OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
  }
  public void RemoveBatch(HashSet<Entry> targets) {
   CheckReentrancy();
   int removed = 0;
   for (int i = Items.Count - 1; i >= 0; i--) {
    if (targets.Contains(Items[i])) { Items.RemoveAt(i); removed++; }
   }
   if (removed == 0) return;
   OnPropertyChanged(new PropertyChangedEventArgs("Count"));
   OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
   OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
  }
 }
 public sealed class Entry : INotifyPropertyChanged {
  static readonly PropertyChangedEventArgs StatusChanged = new PropertyChangedEventArgs("Status");
  static readonly PropertyChangedEventArgs BeforeChanged = new PropertyChangedEventArgs("Before");
  static readonly PropertyChangedEventArgs AfterChanged = new PropertyChangedEventArgs("After");
  static readonly PropertyChangedEventArgs SavingChanged = new PropertyChangedEventArgs("Saving");
  string path, name, folder;
  string cachedBefore, cachedAfter = "—", cachedSaving = "—";
  long cachedBeforeBytes = -1;
  long? cachedAfterBytes;
  public string Path {
   get { return path; }
   set {
    path = value;
    name = value != null ? System.IO.Path.GetFileName(value) : "";
    folder = value != null ? System.IO.Path.GetDirectoryName(value) : "";
   }
  }
  public string Name { get { return name; } }
  public string Folder { get { return folder; } }
  string status = "等待中";
  public string Detail = "", Operation = "—";
  public long BeforeBytes;
  public long? AfterBytes;
  public string Status { get { return status; } set { if (status == value) return; status = value; Changed(StatusChanged); } }
  public string Before {
   get {
    if (cachedBeforeBytes != BeforeBytes) { cachedBeforeBytes = BeforeBytes; cachedBefore = QueueTools.Size(BeforeBytes); }
    return cachedBefore;
   }
  }
  public string After {
   get {
    if (cachedAfterBytes != AfterBytes) {
     cachedAfterBytes = AfterBytes;
     cachedAfter = AfterBytes.HasValue ? QueueTools.Size(AfterBytes.Value) : "—";
     cachedSaving = !AfterBytes.HasValue || BeforeBytes == 0 ? "—" : ((BeforeBytes - AfterBytes.Value) * 100.0 / BeforeBytes).ToString("0.0") + "%";
    }
    return cachedAfter;
   }
  }
  public string Saving {
   get {
    if (cachedAfterBytes != AfterBytes || cachedBeforeBytes != BeforeBytes) {
     if (cachedBeforeBytes != BeforeBytes) { cachedBeforeBytes = BeforeBytes; cachedBefore = QueueTools.Size(BeforeBytes); }
     cachedAfterBytes = AfterBytes;
     cachedAfter = AfterBytes.HasValue ? QueueTools.Size(AfterBytes.Value) : "—";
     cachedSaving = !AfterBytes.HasValue || BeforeBytes == 0 ? "—" : ((BeforeBytes - AfterBytes.Value) * 100.0 / BeforeBytes).ToString("0.0") + "%";
    }
    return cachedSaving;
   }
  }
  public bool CanRetry { get { return Status == "失败" || Status == "已取消"; } }
  public bool Complete { get { return Status == "已压缩" || Status == "已解压" || Status == "已跳过"; } }
  public void Refresh() {
   cachedBeforeBytes = -1; cachedAfterBytes = null;
   Changed(BeforeChanged); Changed(AfterChanged); Changed(SavingChanged);
  }
  public void Retry() { if (!CanRetry) return; Detail = ""; AfterBytes = null; Operation = "—"; Status = "等待中"; Refresh(); }
  public event PropertyChangedEventHandler PropertyChanged;
  void Changed(PropertyChangedEventArgs args) { var handler = PropertyChanged; if (handler != null) handler(this, args); }
 }
 public sealed class ScanResult {
  public readonly List<Entry> Entries = new List<Entry>();
  public int Unreadable;
  public bool LimitReached;
 }
 public static class QueueTools {
  public static string Size(long bytes) {
   if (bytes >= 1073741824) return (bytes / 1073741824.0).ToString("0.00") + " GB";
   if (bytes >= 1048576) return (bytes / 1048576.0).ToString("0.00") + " MB";
   return bytes < 1024 ? bytes + " B" : (bytes / 1024.0).ToString("0.0") + " KB";
  }
  public static bool Matches(Entry entry, string search, int filter) {
   bool status = filter == 0 || (filter == 1 && (entry.Status == "等待中" || entry.Status == "处理中")) || (filter == 2 && entry.Complete) || (filter == 3 && entry.CanRetry);
   return status && (string.IsNullOrWhiteSpace(search) || entry.Path.IndexOf(search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0);
  }
  static bool IsSupportedPeFile(string fileName) {
   if (fileName.Length <= 4) return false;
   if (fileName.StartsWith(".upxdrop-", StringComparison.OrdinalIgnoreCase)) return false;
   return fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
  }
  public static ScanResult Scan(IEnumerable<string> paths, IEnumerable<string> existing, int capacity, CancellationToken token) {
   var result = new ScanResult(); var known = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
   var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   var dirs = new Stack<DirectoryInfo>();
   var initial = new List<string>(paths);
   for (int i = 0; i < initial.Count; i++) {
    token.ThrowIfCancellationRequested();
    string raw = initial[i];
    try {
     string full = System.IO.Path.GetFullPath(raw);
     var attributes = File.GetAttributes(full);
     if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
     if ((attributes & FileAttributes.Directory) != 0) {
      if (visited.Add(full)) dirs.Push(new DirectoryInfo(full));
      continue;
     }
     string fileName = System.IO.Path.GetFileName(full);
     if (!IsSupportedPeFile(fileName) || !known.Add(full)) continue;
     if (result.Entries.Count >= capacity) { result.LimitReached = true; return result; }
     result.Entries.Add(new Entry { Path = full, BeforeBytes = new FileInfo(full).Length });
    } catch (IOException) { result.Unreadable++; }
    catch (UnauthorizedAccessException) { result.Unreadable++; }
    catch (ArgumentException) { result.Unreadable++; }
    catch (NotSupportedException) { result.Unreadable++; }
   }
   // Single-syscall directory traversal using WIN32_FIND_DATA (Attributes + Length included)
   while (dirs.Count > 0) {
    token.ThrowIfCancellationRequested();
    var dir = dirs.Pop();
    try {
     foreach (var info in dir.EnumerateFileSystemInfos()) {
      token.ThrowIfCancellationRequested();
      var attributes = info.Attributes;
      if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
      var subDir = info as DirectoryInfo;
      if (subDir != null) {
       string subPath = subDir.FullName;
       if (visited.Add(subPath)) dirs.Push(subDir);
       continue;
      }
      var fileInfo = info as FileInfo;
      if (fileInfo == null || !IsSupportedPeFile(fileInfo.Name)) continue;
      string filePath = fileInfo.FullName;
      if (!known.Add(filePath)) continue;
      if (result.Entries.Count >= capacity) { result.LimitReached = true; return result; }
      result.Entries.Add(new Entry { Path = filePath, BeforeBytes = fileInfo.Length });
     }
    } catch (IOException) { result.Unreadable++; }
    catch (UnauthorizedAccessException) { result.Unreadable++; }
    catch (ArgumentException) { result.Unreadable++; }
    catch (NotSupportedException) { result.Unreadable++; }
   }
   return result;
  }
  static string Cell(string value) {
   value = value ?? "";
   // Keep file names and engine output as text when opened by a spreadsheet.
   string trimmed = value.TrimStart();
   if (trimmed.Length > 0 && "=+-@".IndexOf(trimmed[0]) >= 0) value = "'" + value;
   return "\"" + value.Replace("\"", "\"\"") + "\"";
  }
  public static string Csv(IEnumerable<Entry> entries) {
   var list = entries as ICollection<Entry>;
   var output = new StringBuilder(list != null ? Math.Max(256, list.Count * 128) : 1024);
   output.Append("文件名称,完整路径,操作,状态,原大小（字节）,处理后（字节）,体积变化,详情\r\n");
   foreach (var e in entries) {
    output.Append(Cell(e.Name)).Append(',')
          .Append(Cell(e.Path)).Append(',')
          .Append(Cell(e.Operation)).Append(',')
          .Append(Cell(e.Status)).Append(',')
          .Append(e.BeforeBytes.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(',')
          .Append(e.AfterBytes.HasValue ? e.AfterBytes.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "").Append(',')
          .Append(Cell(e.Saving)).Append(',')
          .Append(Cell(e.Detail)).Append("\r\n");
   }
   return output.ToString();
  }
 }
}
