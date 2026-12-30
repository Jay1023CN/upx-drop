// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.IO;
using System.Threading;
namespace UpxDrop {
 public sealed class PendingUpdate { public string Version, Path, Sha256; }
 // All state transitions are owned by the GUI dispatcher, not the download worker.
 internal sealed class UpdateSession {
  internal sealed class Attempt {
   readonly CancellationTokenSource cancellation = new CancellationTokenSource();
   public bool Manual { get; private set; }
   public CancellationToken Token { get; private set; }
   public Attempt(bool manual) { Manual = manual; Token = cancellation.Token; }
   public void Cancel() { cancellation.Cancel(); }
   public void Dispose() { cancellation.Dispose(); }
  }
  public Attempt Active { get; private set; }
  public PendingUpdate Pending { get; private set; }
  bool pendingManual;
  public Attempt Begin(bool manual) {
   if (Active != null || Pending != null) return null;
   return Active = new Attempt(manual);
  }
  public bool IsCurrent(Attempt attempt) { return attempt != null && object.ReferenceEquals(Active, attempt); }
  public void CancelActive() { if (Active != null) Active.Cancel(); }
  public bool DisableAutomatic() {
   bool changed = false;
   if (Active != null && !Active.Manual) { Active.Cancel(); changed = true; }
   if (Pending != null && !pendingManual) {
    var cancelled = Pending; Pending = null; Discard(cancelled); changed = true;
   }
   return changed;
  }
  // A downloader may complete after cancellation, including a disable/re-enable
  // cycle. Never retain that result or let it replace a newer manual update.
  public bool Accept(Attempt attempt, PendingUpdate update, bool automaticEnabled) {
   if (!IsCurrent(attempt) || attempt.Token.IsCancellationRequested || (!attempt.Manual && !automaticEnabled)) {
    Discard(update); return false;
   }
   Pending = update; pendingManual = attempt.Manual;
   return true;
  }
  public void Finish(Attempt attempt) {
   if (IsCurrent(attempt)) { Active = null; attempt.Dispose(); }
  }
  public PendingUpdate ForInstall(bool automaticEnabled) {
   if (!automaticEnabled) DisableAutomatic();
   return Pending;
  }
  void Discard(PendingUpdate update) {
   if (update == null || string.IsNullOrEmpty(update.Path)) return;
   if (Pending != null && string.Equals(Pending.Path, update.Path, StringComparison.OrdinalIgnoreCase)) return;
   // Best-effort removal of the unique downloaded file; even a locked stage
   // is no longer referenced by the session and cannot be installed later.
   try { File.Delete(update.Path); }
   catch (IOException) { }
   catch (UnauthorizedAccessException) { }
  }
 }
}
