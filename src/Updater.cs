// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
namespace UpxDrop {
 public sealed class PreviousUpdateFailedException : IOException { public PreviousUpdateFailedException(string version) : base("新版 v" + version + " 上次安装失败，已停止重试，等待更高版本。") {} }
 public sealed class ReleaseAsset { public string Version, Url, ChecksumUrl, Digest; public long Size; }
 public static class Updater {
  public const string RepositoryUrl = "https://github.com/Jay1023CN/upx-drop";
  public const string CurrentVersion = "2026.1230.1";
  const string AssetName = "UpxDrop.exe";
  sealed class Client : WebClient {
   public Client() { Headers["User-Agent"] = "UpxDrop/" + CurrentVersion; Headers["Accept"] = "application/vnd.github+json"; }
   protected override WebRequest GetWebRequest(Uri address) { var request = base.GetWebRequest(address); request.Timeout = 20000; var http = request as HttpWebRequest; if (http != null) http.ReadWriteTimeout = 20000; return request; }
  }
  static string StringValue(IDictionary<string, object> value, string key) { object item; return value.TryGetValue(key, out item) ? item as string : null; }
  static string AssetUrl(string value, string tag, string name) {
   Uri uri;
   if (!Uri.TryCreate(value, UriKind.Absolute, out uri) || uri.Scheme != "https" || uri.Host != "github.com" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 || !string.Equals(uri.AbsolutePath, "/Jay1023CN/upx-drop/releases/download/" + tag + "/" + name, StringComparison.Ordinal)) throw new InvalidDataException("更新下载地址不属于项目的 GitHub Releases。");
   return value;
  }
  public static ReleaseAsset ParseRelease(string json) {
   var release = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
   if (release == null) throw new InvalidDataException("无效的 GitHub Release 信息。");
   object flag;
   if ((release.TryGetValue("draft", out flag) && object.Equals(flag, true)) || (release.TryGetValue("prerelease", out flag) && object.Equals(flag, true))) return null;
   string tag = StringValue(release, "tag_name"); Version latest;
   if (string.IsNullOrEmpty(tag) || !Regex.IsMatch(tag, @"\Av[0-9]+\.[0-9]+\.[0-9]+\z") || !Version.TryParse(tag.Substring(1), out latest)) throw new InvalidDataException("Release 标签必须使用规范的三段版本号。");
   if (latest.Major >= 2026) {
    // Date releases keep the canonical yyyy.MMdd.N tag for display and assets;
    // Version is used only for numeric comparisons (it drops a leading zero).
    string[] parts = tag.Substring(1).Split('.');
    DateTime day;
    if (!Regex.IsMatch(tag, @"\Av[0-9]{4}\.[0-9]{4}\.[1-9][0-9]*\z")
        || !DateTime.TryParseExact(parts[0] + parts[1], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day)
        || latest.Build > 65534)
     throw new InvalidDataException("日期版本标签必须使用 v2026.1230.1 这样的有效日期与修订号。");
   }
   if (latest <= new Version(CurrentVersion)) return null;
   object raw;
   if (!release.TryGetValue("assets", out raw) || !(raw is IEnumerable)) throw new InvalidDataException("Release 缺少更新附件。");
   var result = new ReleaseAsset { Version = tag.Substring(1) };
   foreach (var value in (IEnumerable)raw) {
    var asset = value as IDictionary<string, object>; if (asset == null) continue;
    string name = StringValue(asset, "name");
    if (name == AssetName) {
     result.Url = AssetUrl(StringValue(asset, "browser_download_url"), tag, name);
     object size; if (!asset.TryGetValue("size", out size)) throw new InvalidDataException("缺少更新包大小。");
     result.Size = Convert.ToInt64(size);
     if (result.Size < 2 || result.Size > 64 * 1024 * 1024) throw new InvalidDataException("更新包大小异常。");
     string digest = StringValue(asset, "digest");
     if (digest != null && Regex.IsMatch(digest, "^sha256:[a-fA-F0-9]{64}$")) result.Digest = digest.Substring(7).ToLowerInvariant();
    } else if (name == AssetName + ".sha256") result.ChecksumUrl = AssetUrl(StringValue(asset, "browser_download_url"), tag, name);
   }
   if (result.Url == null || (result.Digest == null && result.ChecksumUrl == null)) throw new InvalidDataException("最新版缺少 UpxDrop.exe 或 SHA-256 校验信息。");
   return result;
  }
  internal static void VerifyExecutableVersion(string path, string version) {
   var expected = new Version(version + ".0");
   var info = FileVersionInfo.GetVersionInfo(path);
   var actual = new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
   var assembly = System.Reflection.AssemblyName.GetAssemblyName(path).Version;
   if (actual != expected || assembly != expected) throw new InvalidDataException("更新包版本与 Release 标签不一致，已取消更新。");
  }
  public static string HashFile(string path) { using (var input = File.OpenRead(path)) using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant(); }
  static async Task WithTimeout(Client client, Task task, int milliseconds) {
   if (await Task.WhenAny(task, Task.Delay(milliseconds)) != task) {
    client.CancelAsync(); try { await task; } catch { }
    throw new TimeoutException("GitHub 更新请求超时，当前版本未改变。");
   }
   await task;
  }
  static async Task<T> WithTimeout<T>(Client client, Task<T> task, int milliseconds) {
   await WithTimeout(client, (Task)task, milliseconds); return await task;
  }
  static string FailedVersionPath(string folder, string version) {
   if (string.IsNullOrEmpty(version) || !Regex.IsMatch(version, @"\A[0-9]+\.[0-9]+\.[0-9]+\z"))
    throw new InvalidDataException("无效的更新版本号。");
   return Path.Combine(folder, "failed-v" + version + ".txt");
  }
  internal static bool HasFailedVersion(string folder, string version) { return File.Exists(FailedVersionPath(folder, version)); }
  const string HealthEnvironment = "UPXDROP_UPDATE_HEALTH_FILE";
  // The replacement reports readiness only after the real GUI has reached its
  // dispatcher, not merely after Windows created a process.
  public static void ConfirmHealthyStartup() {
   string marker = Environment.GetEnvironmentVariable(HealthEnvironment);
   if (string.IsNullOrEmpty(marker)) return;
   Environment.SetEnvironmentVariable(HealthEnvironment, null);
   try {
    Guid id;
    if (!System.IO.Path.IsPathRooted(marker) || System.IO.Path.GetExtension(marker) != ".ready" || !Guid.TryParseExact(System.IO.Path.GetFileNameWithoutExtension(marker), "N", out id)) return;
    using (var stream = new FileStream(marker, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
    using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
     writer.Write(Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture));
   } catch (IOException) { } catch (UnauthorizedAccessException) { }
  }
  public static async Task<PendingUpdate> DownloadLatestAsync(CancellationToken token = default(CancellationToken), IProgress<string> progress = null) {
   ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
   using (var client = new Client()) using (token.Register(client.CancelAsync)) {
    token.ThrowIfCancellationRequested();
    if (progress != null) progress.Report("正在检查新版本…");
    string json;
    try { json = await WithTimeout(client, client.DownloadStringTaskAsync("https://api.github.com/repos/Jay1023CN/upx-drop/releases/latest"), 30000); }
    catch (WebException ex) { var response = ex.Response as HttpWebResponse; if (response != null && response.StatusCode == HttpStatusCode.NotFound) { response.Dispose(); return null; } throw; }
    token.ThrowIfCancellationRequested();
    var asset = ParseRelease(json);
    if (asset == null) return null;
    string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UpxDrop", "updates");
    if (HasFailedVersion(folder, asset.Version)) throw new PreviousUpdateFailedException(asset.Version);
    string expected = asset.Digest;
    if (expected == null) {
     token.ThrowIfCancellationRequested();
     if (progress != null) progress.Report("正在读取更新校验信息…");
     string checksum = await WithTimeout(client, client.DownloadStringTaskAsync(asset.ChecksumUrl), 30000);
     token.ThrowIfCancellationRequested();
     var match = Regex.Match(checksum.Trim(), "^([a-fA-F0-9]{64})[ \\t]+\\*?UpxDrop\\.exe$");
     if (!match.Success) throw new InvalidDataException("更新校验文件格式无效。");
     expected = match.Groups[1].Value.ToLowerInvariant();
    }
    Directory.CreateDirectory(folder); string path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".exe");
    try {
     token.ThrowIfCancellationRequested();
     if (progress != null) {
      progress.Report("正在下载 v" + asset.Version + "…");
      int lastPercent = -1;
      client.DownloadProgressChanged += delegate(object sender, DownloadProgressChangedEventArgs e) {
       int percent = e.ProgressPercentage;
       if (percent == lastPercent) return;
       lastPercent = percent;
       progress.Report("正在下载 v" + asset.Version + " · " + percent + "%");
      };
     }
     await WithTimeout(client, client.DownloadFileTaskAsync(asset.Url, path), 120000);
     token.ThrowIfCancellationRequested();
     if (progress != null) progress.Report("正在校验 v" + asset.Version + "…");
     if (new FileInfo(path).Length != asset.Size || HashFile(path) != expected) throw new InvalidDataException("更新包的大小或 SHA-256 校验失败，已取消更新。");
     using (var input = File.OpenRead(path)) if (input.ReadByte() != 'M' || input.ReadByte() != 'Z') throw new InvalidDataException("更新包不是 Windows EXE。");
     VerifyExecutableVersion(path, asset.Version);
     token.ThrowIfCancellationRequested();
     return new PendingUpdate { Version = asset.Version, Path = path, Sha256 = expected };
    } catch { if (File.Exists(path)) File.Delete(path); throw; }
   }
  }
  static string Quote(string value) { return "'" + value.Replace("'", "''") + "'"; }
  public static void ApplyAfterExit(PendingUpdate update) {
   if (HashFile(update.Path) != update.Sha256) throw new InvalidDataException("待安装的更新已改变，取消更新。");
   string target = System.Reflection.Assembly.GetEntryAssembly().Location;
   string replacement = target + "." + Guid.NewGuid().ToString("N") + ".new";
   string backup = replacement + ".bak";
   string folder = Path.GetDirectoryName(update.Path);
   string log = Path.Combine(folder, "last-update.log");
   string health = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".ready");
   string failureMarker = FailedVersionPath(folder, update.Version);
   string rejected = replacement + ".rejected";
   string previousHash = HashFile(target);
   File.Copy(update.Path, replacement, false);
   try {
    if (HashFile(replacement) != update.Sha256) throw new InvalidDataException("更新副本校验失败。");
    string script = "$ErrorActionPreference='Stop'; $target=" + Quote(target) + "; $new=" + Quote(replacement) + "; $backup=" + Quote(backup)
     + "; $stage=" + Quote(update.Path) + "; $health=" + Quote(health) + "; $failureMarker=" + Quote(failureMarker) + "; $rejected=" + Quote(rejected)
     + "; $previousHash=" + Quote(previousHash) + "; $replaced=$false; $launched=$null; try { "
     + "Wait-Process -Id " + Process.GetCurrentProcess().Id + " -Timeout 120 -ErrorAction SilentlyContinue; "
     + "if (Get-Process -Id " + Process.GetCurrentProcess().Id + " -ErrorAction SilentlyContinue) { throw 'Application did not exit' }; "
     + "if ((Get-FileHash -LiteralPath $new -Algorithm SHA256).Hash.ToLowerInvariant() -ne " + Quote(update.Sha256) + ") { throw 'SHA-256 mismatch' }; "
     + "if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant() -ne $previousHash) { throw 'Application changed during update' }; "
     + "[IO.File]::Replace($new,$target,$backup); $replaced=$true; "
     + "$env:UPXDROP_UPDATE_HEALTH_FILE=$health; try { $launched=Start-Process -FilePath $target -WorkingDirectory ([IO.Path]::GetDirectoryName($target)) -PassThru } finally { Remove-Item Env:UPXDROP_UPDATE_HEALTH_FILE -ErrorAction SilentlyContinue }; "
     + "$deadline=[DateTime]::UtcNow.AddSeconds(25); $ready=$false; do { $launched.Refresh(); if ($launched.HasExited) { throw 'Updated application exited before ready' }; "
     + "if (Test-Path -LiteralPath $health) { try { $ack=[IO.File]::ReadAllText($health); if ($ack -eq [string]$launched.Id) { $ready=$true; break } } catch [IO.IOException] {} }; Start-Sleep -Milliseconds 100 } while ([DateTime]::UtcNow -lt $deadline); "
     + "if (!$ready) { throw 'Updated application did not report readiness' }; Start-Sleep -Milliseconds 300; $launched.Refresh(); if ($launched.HasExited) { throw 'Updated application exited after readiness' }; "
     + "Remove-Item -LiteralPath $backup,$stage -Force -ErrorAction SilentlyContinue "
     + "} catch { $reason=$_ | Out-String; if ($replaced) { try { "
     + "if ($launched) { $launched.Refresh(); if (!$launched.HasExited) { $launched.Kill(); if (!$launched.WaitForExit(5000)) { throw 'Failed application did not stop' } } }; "
     + "if ((Get-FileHash -LiteralPath $backup -Algorithm SHA256).Hash.ToLowerInvariant() -ne $previousHash) { throw 'Rollback backup hash mismatch' }; "
     + "[IO.File]::Replace($backup,$target,$rejected); if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant() -ne $previousHash) { throw 'Restored executable hash mismatch' }; "
     + "Remove-Item -LiteralPath $rejected,$stage -Force -ErrorAction SilentlyContinue; "
     + "$reason | Set-Content -LiteralPath $failureMarker -ErrorAction SilentlyContinue; "
     + "Start-Process -FilePath $target -WorkingDirectory ([IO.Path]::GetDirectoryName($target)) -ArgumentList '--no-update-check' "
     + "} catch { $reason += ('Rollback error: ' + ($_ | Out-String)); $reason | Set-Content -LiteralPath $failureMarker -ErrorAction SilentlyContinue } }; "
     + "$reason | Set-Content -LiteralPath " + Quote(log) + "; "
     + "} finally { Remove-Item -LiteralPath $new,$health -Force -ErrorAction SilentlyContinue }";
    string powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "WindowsPowerShell", "v1.0", "powershell.exe");
    var helper = new ProcessStartInfo(powershell, "-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script))) { UseShellExecute = false, CreateNoWindow = true };
    // Windows PowerShell cannot import PowerShell 7 modules inherited from a terminal.
    helper.EnvironmentVariables["PSModulePath"] = Path.Combine(Path.GetDirectoryName(powershell), "Modules");
    Process.Start(helper);
   } catch { if (File.Exists(replacement)) File.Delete(replacement); throw; }
  }
 }
}
