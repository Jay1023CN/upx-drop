// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
namespace UpxDrop {
 public static class EngineDownload {
  public const string Version = "5.2.1";
  public const string Sha256 = "eabc6792a347d45e945be7748423e7868fd01b0d2bcaa2f4b1031fd71ff69bda";
  public const string EngineSha256 = "d20ebe0b7b22b6be968c8c34be61f94ddea12cb11462e2cec27f548ef9574df8";
  static string Hash(Stream stream) {
   using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
  }
  static bool MatchesHash(string path, string expected) {
   if (!File.Exists(path)) return false;
   try {
    using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, FileOptions.SequentialScan))
     return string.Equals(Hash(stream), expected, StringComparison.Ordinal);
   } catch (IOException) { return false; }
   catch (UnauthorizedAccessException) { return false; }
  }
  public static string InstallEmbedded() {
   return InstallEmbedded(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UpxDrop", "engine"));
  }
  public static string InstallEmbedded(string cacheRoot) {
   // Fast path: verify cached upx.exe directly without loading or decompressing the embedded zip.
   string fastPath = Path.Combine(cacheRoot, Version, EngineSha256, "upx.exe");
   if (MatchesHash(fastPath, EngineSha256)) return fastPath;
   using (var resource = typeof(EngineDownload).Assembly.GetManifestResourceStream("upx.zip")) {
    if (resource == null) throw new InvalidDataException("未找到内置 UPX，请重新下载软件。");
    using (var data = new MemoryStream(resource.CanSeek ? (int)resource.Length : 700000)) {
     resource.CopyTo(data, 131072); data.Position = 0;
     if (Hash(data) != Sha256) throw new InvalidDataException("内置 UPX 校验失败，请重新下载软件。");
     data.Position = 0;
     using (var zip = new ZipArchive(data, ZipArchiveMode.Read)) {
      var entry = zip.GetEntry("upx-" + Version + "-win64/upx.exe");
      if (entry == null) throw new InvalidDataException("官方压缩包中缺少 upx.exe。");
      string expected; using (var input = entry.Open()) expected = Hash(input);
      string folder = Path.Combine(cacheRoot, Version, expected);
      Directory.CreateDirectory(folder); string path = Path.Combine(folder, "upx.exe");
      if (MatchesHash(path, expected)) return path;
      string temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
      try {
       entry.ExtractToFile(temp);
       if (!MatchesHash(temp, expected)) throw new InvalidDataException("释放 UPX 后校验失败。");
       if (File.Exists(path)) File.Replace(temp, path, null);
       else {
        try { File.Move(temp, path); }
        catch (IOException) {
         if (!MatchesHash(path, expected)) throw;
        }
       }
      } finally { if (File.Exists(temp)) File.Delete(temp); }
      return path;
     }
    }
   }
  }
 }
}
