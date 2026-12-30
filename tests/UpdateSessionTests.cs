// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.IO;
using System.Threading.Tasks;
using UpxDrop;
class UpdateSessionTests {
 static int passed;
 static void Check(bool ok, string name) { if (!ok) throw new Exception(name); passed++; Console.WriteLine("PASS " + name); }
 static PendingUpdate Stage(string root) {
  string p = Path.Combine(root, Guid.NewGuid().ToString("N") + ".exe");
  File.WriteAllBytes(p, new byte[] { 77, 90 });
  return new PendingUpdate { Version = "9.0.0", Path = p };
 }
 // Simulates the worst case: a download completes despite having been
 // cancelled. The actual GUI must authorize its result again after await.
 static async Task<bool> ReturnLate(UpdateSession session, UpdateSession.Attempt attempt, Task<PendingUpdate> task) {
  var result = await task;
  return session.Accept(attempt, result, true);
 }
 static void TestLateAutomatic(string root) {
  var session = new UpdateSession();
  var attempt = session.Begin(false);
  var completion = new TaskCompletionSource<PendingUpdate>();
  Task<bool> returned = ReturnLate(session, attempt, completion.Task);
  Check(session.Begin(true) == null, "single in-flight request");
  Check(session.DisableAutomatic() && attempt.Token.IsCancellationRequested, "disable cancels an active automatic attempt");
  var stage = Stage(root);
  completion.SetResult(stage); // even if auto-update is toggled back on
  Check(!returned.GetAwaiter().GetResult(), "cancelled asynchronous result rejected after re-enable");
  Check(!File.Exists(stage.Path), "late automatic stage deleted");
  Check(session.ForInstall(true) == null, "cancelled automatic update never installs");
  session.Finish(attempt);
  Check(session.Active == null, "cancelled attempt finishes without leaking state");
 }
 static void TestStagedAutomatic(string root) {
  var session = new UpdateSession();
  var attempt = session.Begin(false);
  var stage = Stage(root);
  Check(session.Accept(attempt, stage, true), "enabled automatic result accepted");
  session.Finish(attempt);
  Check(session.ForInstall(true) == stage && File.Exists(stage.Path), "enabled automatic update would install");
  Check(session.DisableAutomatic(), "disable drops an already staged automatic update");
  Check(session.Pending == null && !File.Exists(stage.Path), "automatic stage removed immediately");
  Check(session.ForInstall(true) == null, "re-enable does not resurrect staged update");
 }
 static void TestManual(string root) {
  var session = new UpdateSession();
  var attempt = session.Begin(true);
  var stage = Stage(root);
  Check(!session.DisableAutomatic() && !attempt.Token.IsCancellationRequested, "automatic setting does not cancel manual download");
  Check(session.Accept(attempt, stage, false), "manual result accepted while automatic updates off");
  session.Finish(attempt);
  Check(!session.DisableAutomatic(), "automatic setting does not discard manual stage");
  Check(session.ForInstall(false) == stage && File.Exists(stage.Path), "manual update remains available for explicit update");
  Check(session.Begin(false) == null, "manual stage prevents redundant second download");
 }
 static void TestStaleAndExit(string root) {
  var session = new UpdateSession();
  var first = session.Begin(false);
  session.CancelActive(); session.Finish(first);
  var manual = session.Begin(true);
  var manualStage = Stage(root);
  Check(session.Accept(manual, manualStage, false), "new manual request accepted after cancelling prior attempt");
  var staleStage = Stage(root);
  Check(!session.Accept(first, staleStage, true) && !File.Exists(staleStage.Path), "stale completed attempt cannot replace manual stage");
  Check(!session.Accept(first, manualStage, true) && File.Exists(manualStage.Path), "rejecting stale result cannot delete held manual stage");
  session.Finish(first);
  Check(session.IsCurrent(manual), "stale completion cannot finish active manual request");
  session.Finish(manual);
  Check(session.ForInstall(false) == manualStage, "manual stage survives stale completion");
  var automatic = new UpdateSession();
  var autoAttempt = automatic.Begin(false); var autoStage = Stage(root);
  Check(automatic.Accept(autoAttempt, autoStage, true), "automatic update staged for exit check");
  automatic.Finish(autoAttempt);
  Check(automatic.ForInstall(false) == null && !File.Exists(autoStage.Path), "exit-time guard discards automatic result with checkbox off");
  var closing = new UpdateSession();
  var closeAttempt = closing.Begin(true); closing.CancelActive();
  var late = Stage(root);
  Check(!closing.Accept(closeAttempt, late, false) && !File.Exists(late.Path), "closing cancels active manual request too");
  closing.Finish(closeAttempt);
  Check(closing.ForInstall(false) == null, "late result cannot install after close cancellation");
 }
 static int Main() {
  string root = Path.Combine(Path.GetTempPath(), "upx-update-session-" + Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(root);
  try {
   TestLateAutomatic(root); TestStagedAutomatic(root); TestManual(root); TestStaleAndExit(root);
   Console.WriteLine(passed + " update session assertions passed");
   return 0;
  } finally { Directory.Delete(root, true); }
 }
}
