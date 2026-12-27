// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.IO;
using System.Linq;
using System.Threading;
using UpxDrop;
class QueueTests {
 static int passed;
 static void Check(bool ok, string message) { if (!ok) throw new Exception(message); passed++; Console.WriteLine("PASS " + message); }
 static void CheckQueueStateProperties() {
  var failure = new Entry { BeforeBytes = 100, AfterBytes = 50, Status = "失败" };
  Check(failure.After == "50 B" && failure.Saving == (50.0).ToString("0.0") + "%", "initial outcome display");
  failure.Retry();
  Check(failure.After == "—" && failure.Saving == "—", "retry clears cached result and percentage");
  var changed = new Entry { BeforeBytes = 100, AfterBytes = 50 };
  string initialSaving = changed.Saving;
  changed.BeforeBytes = 200;
  string updatedBefore = changed.Before;
  Check(updatedBefore == "200 B" && changed.Saving == (75.0).ToString("0.0") + "%" && initialSaving != changed.Saving, "reading Before does not leave a stale percentage");
  var random = new Random(123);
  var entry = new Entry();
  for (int i = 0; i < 10000; i++) {
   entry.BeforeBytes = random.Next(0, 99999);
   entry.AfterBytes = random.Next(3) == 0 ? (long?)null : random.Next(0, 99999);
   if (i % 2 == 0) entry.Refresh();
   var order = Enumerable.Range(0, 3).OrderBy(n => random.Next()).ToArray();
   foreach (var property in order) {
    bool same = property == 0 ? entry.Before == QueueTools.Size(entry.BeforeBytes)
     : property == 1 ? entry.After == (entry.AfterBytes.HasValue ? QueueTools.Size(entry.AfterBytes.Value) : "—")
     : entry.Saving == (!entry.AfterBytes.HasValue || entry.BeforeBytes == 0 ? "—" : ((entry.BeforeBytes - entry.AfterBytes.Value) * 100.0 / entry.BeforeBytes).ToString("0.0") + "%");
    if (!same) throw new Exception("cached display differs from current byte counts at property " + property + ", case " + i);
   }
  }
  Check(true, "30000 generated display checks are independent of read order");
  random = new Random(20261227);
  for (int trial = 0; trial < 1000; trial++) {
   var collection = new EntryCollection(); int cursor = 0;
   for (int block = 0; block < 10; block++) {
    collection.AddRange(Enumerable.Range(0, random.Next(0, 50)).Select(i => new Entry { Status = random.Next(4) == 0 ? "已压缩" : "等待中" }));
    for (int take = random.Next(0, 50); take > 0; take--) {
     var expected = collection.FirstOrDefault(e => e.Status == "等待中");
     var actual = QueueTools.NextWaiting(collection, ref cursor);
     if (!Object.ReferenceEquals(expected, actual)) throw new Exception("cursor skipped or revisited an item");
     if (actual == null) break;
     actual.Status = "处理中";
    }
   }
   while (true) {
    var expected = collection.FirstOrDefault(e => e.Status == "等待中");
    var actual = QueueTools.NextWaiting(collection, ref cursor);
    if (!Object.ReferenceEquals(expected, actual)) throw new Exception("cursor differs from first waiting while draining");
    if (actual == null) break;
    actual.Status = "处理中";
   }
   var items = Enumerable.Range(0, random.Next(5, 300)).Select(i => new Entry { Status = random.Next(2) == 0 ? "已压缩" : "等待中" }).ToArray();
   var removable = new EntryCollection(); removable.AddRange(items);
   int events = 0;
   removable.CollectionChanged += delegate { events++; };
   removable.RemoveCompleted();
   var survivors = items.Where(e => !e.Complete).ToArray();
   if (!removable.SequenceEqual(survivors) || events != (survivors.Length == items.Length ? 0 : 1)) throw new Exception("completed removal changed survivor order or notification count");
   var targets = new System.Collections.Generic.HashSet<Entry>(survivors.Where(e => random.Next(2) == 0));
   events = 0; removable.RemoveBatch(targets);
   if (!removable.SequenceEqual(survivors.Where(e => !targets.Contains(e))) || events != (targets.Count == 0 ? 0 : 1)) throw new Exception("batch removal changed survivor order or notification count");
  }
  Check(true, "1000 generated queue sequences preserve selection order after appends and removals");
 }
 static int Main() {
  string root = Path.Combine(Path.GetTempPath(), "upx-queue-" + Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(root);
  try {
   string sub = Path.Combine(root, "中文 子目录"); Directory.CreateDirectory(sub);
   string first = Path.Combine(root, "sample.exe"); File.WriteAllText(first, "sample");
   File.WriteAllText(Path.Combine(sub, "helper.DLL"), "dll"); File.WriteAllText(Path.Combine(root, "ignore.txt"), "text");
   File.WriteAllText(Path.Combine(root, ".upxdrop-temp.exe"), "temp");
   var result = QueueTools.Scan(new[] { root, sub, first }, new string[0], 5000, CancellationToken.None);
   Check(result.Entries.Count == 2, "recursive scan deduplicates overlapping folders and ignores temporary/non-PE extensions");
   result = QueueTools.Scan(new[] { root }, new[] { first.ToUpperInvariant() }, 5000, CancellationToken.None);
   Check(result.Entries.Count == 1, "existing paths deduplicate without case sensitivity");
   result = QueueTools.Scan(new[] { root }, new string[0], 1, CancellationToken.None);
   Check(result.Entries.Count == 1 && result.LimitReached, "capacity limits imported files");
   result = QueueTools.Scan(new[] { Path.Combine(root, "gone.exe"), first }, new string[0], 5, CancellationToken.None);
   Check(result.Entries.Count == 1 && result.Unreadable == 1, "missing item does not discard subsequent files");
   using (var cancel = new CancellationTokenSource()) { cancel.Cancel(); bool cancelled = false; try { QueueTools.Scan(new[] { root }, new string[0], 5, cancel.Token); } catch (OperationCanceledException) { cancelled = true; } Check(cancelled, "scan observes cancellation"); }
   var e = new Entry { Path = first, BeforeBytes = 8192, AfterBytes = 1024, Status = "失败", Detail = "old", Operation = "压缩" };
   Check(QueueTools.Matches(e, "SAMPLE", 3) && !QueueTools.Matches(e, "missing", 3) && !QueueTools.Matches(e, "", 2), "search and status filters combine");
   e.Retry(); Check(e.Status == "等待中" && e.AfterBytes == null && e.Detail == "" && e.Operation == "—", "retry clears stale outcome and preserves original size");
   e.Status = "已压缩"; e.AfterBytes = 1024; e.Retry(); Check(e.Status == "已压缩" && e.AfterBytes == 1024, "retry excludes completed files");
   e.Path = Path.Combine(root, "=formula,.exe"); e.Detail = " =SUM(1,2)\r\nline \"two\"";
   var csv = QueueTools.Csv(new[] { e });
   Check(csv.Contains("\"'=formula,.exe\"") && csv.Contains("\"' =SUM(1,2)\r\nline \"\"two\"\"\""), "CSV quotes commas/newlines/quotes and neutralizes spreadsheet formulas");
   Check(csv.Contains(",8192,1024,"), "CSV exports exact byte counts");
   CheckQueueStateProperties();
   Console.WriteLine(passed + " queue checks passed"); return 0;
  } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
  finally { Directory.Delete(root, true); }
 }
}
