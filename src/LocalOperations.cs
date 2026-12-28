// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace UpxDrop {
 // A verified input can still fail in engine preparation or transformation.
 // Keep this separate from caller argument/PE validation errors.
 internal sealed class HeadlessProcessingException : IOException {
  internal HeadlessProcessingException(string message, Exception inner) : base(message, inner) { }
 }

 public sealed class LocalOperations {
  const long InputLimit = 512L * 1024 * 1024;
  readonly string root, boundary;
  readonly Func<string> getEngine;
  public LocalOperations(string directory) : this(directory, EngineDownload.InstallEmbedded) { }
  internal LocalOperations(string directory, Func<string> engine) {
   root = Absolute(directory, null).TrimEnd(Path.DirectorySeparatorChar);
   if (root.Length <= 3) throw new ArgumentException("Choose a dedicated local work folder, not a drive root.");
   RejectLinks(root, true);
   boundary = root + Path.DirectorySeparatorChar;
   getEngine = engine;
  }
  // Only normal local Windows paths. Disallow device/UNC paths, ADS, aliases
  // with trailing dots/spaces, and explicit dot segments before normalization.
  static string Absolute(string value, string relativeTo) {
   if (String.IsNullOrWhiteSpace(value) || value.IndexOf('\0') >= 0) throw new ArgumentException("A local file or folder path is required.");
   value = value.Replace('/', '\\');
   bool absolute = value.Length >= 3 && Char.IsLetter(value[0]) && value[1] == ':' && value[2] == '\\';
   if (!absolute && (relativeTo == null || Path.IsPathRooted(value) || value.Contains(":"))) throw new ArgumentException("Use a local drive path or a path relative to the work folder.");
   string tail = absolute ? value.Substring(3) : value;
   foreach (string part in tail.Split('\\')) {
    if (part.Length == 0) continue;
    if (part == "." || part == ".." || part.EndsWith(".") || part.EndsWith(" ") || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
     throw new ArgumentException("Invalid or ambiguous path component.");
    string name = part.Split('.')[0].ToUpperInvariant();
    if (name == "CON" || name == "PRN" || name == "AUX" || name == "NUL" || name == "CONIN$" || name == "CONOUT$" ||
     (name.Length == 4 && (name.StartsWith("COM", StringComparison.Ordinal) || name.StartsWith("LPT", StringComparison.Ordinal)) && "0123456789¹²³".IndexOf(name[3]) >= 0))
     throw new ArgumentException("Device paths are not supported.");
   }
   string path = Path.GetFullPath(absolute ? value : Path.Combine(relativeTo, value));
   var drive = new DriveInfo(Path.GetPathRoot(path));
   if (drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable && drive.DriveType != DriveType.Ram)
    throw new ArgumentException("Only local drives are supported.");
   return path;
  }
  static void RejectLinks(string path, bool expectDirectory) {
   string volume = Path.GetPathRoot(path);
   string current = volume;
   string suffix = path.Substring(volume.Length).TrimEnd('\\');
   string[] parts = suffix.Split(new[] {'\\'}, StringSplitOptions.RemoveEmptyEntries);
   for (int i = 0; i < parts.Length; i++) {
    current = Path.Combine(current, parts[i]);
    var attributes = File.GetAttributes(current);
    if ((attributes & FileAttributes.ReparsePoint) != 0) throw new ArgumentException("Symbolic links and junctions are not allowed.");
    bool directory = (attributes & FileAttributes.Directory) != 0;
    if (directory != (i < parts.Length - 1 || expectDirectory)) throw new ArgumentException("Unexpected file or directory type.");
   }
  }
  string Within(string value) {
   string path = Absolute(value, root);
   if (!path.StartsWith(boundary, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Path is outside the configured work folder.");
   string extension = Path.GetExtension(path);
   if (!extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) && !extension.Equals(".dll", StringComparison.OrdinalIgnoreCase))
    throw new ArgumentException("Only .exe and .dll files are supported.");
   return path;
  }
  string Input(string value) {
   string path = Within(value);
   RejectLinks(path, false);
   return path;
  }
  string Output(string value, string input) {
   string path = Within(value);
   if (String.Equals(path, input, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Output must be different from input.");
   if (!String.Equals(Path.GetExtension(path), Path.GetExtension(input), StringComparison.OrdinalIgnoreCase))
    throw new ArgumentException("Output must preserve the input file extension.");
   RejectLinks(Path.GetDirectoryName(path), true);
   try { File.GetAttributes(path); } catch (FileNotFoundException) { return path; }
   throw new IOException("Output already exists; choose a new filename.");
  }
  static string Preset(string value, bool decompress) {
   if (decompress && value != null) throw new ArgumentException("Decompression does not take a compression preset.");
   value = value ?? "balanced";
   if (value != "fast" && value != "balanced" && value != "best") throw new ArgumentException("Preset must be fast, balanced or best.");
   return value;
  }
  static Dictionary<string, object> InspectStream(FileStream input) {
   if (input.Length > InputLimit) throw new ArgumentException("Input exceeds the 512 MiB headless limit.");
   bool signed = UpxRunner.IsSignedPE(input);
   return new Dictionary<string, object> { {"ok", true}, {"status", "ready"}, {"format", "pe"}, {"inputBytes", input.Length}, {"hasCertificateTable", signed} };
  }
  public IDictionary<string, object> Inspect(string value) {
   string path = Input(value);
   using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) {
    RejectLinks(path, false);
    var result = InspectStream(stream); result["operation"] = "inspect"; result["input"] = path;
    return result;
   }
  }
  public IDictionary<string, object> Plan(string source, string destination, bool decompress, string preset) {
   string input = Input(source);
   string output = Output(destination, input);
   string level = Preset(preset, decompress);
   using (var stream = new FileStream(input, FileMode.Open, FileAccess.Read, FileShare.Read)) {
    RejectLinks(input, false);
    var result = InspectStream(stream);
    result["operation"] = decompress ? "decompress" : "compress";
    result["input"] = input; result["output"] = output;
    if (!decompress) result["preset"] = level;
    result["dryRun"] = true;
    if ((bool)result["hasCertificateTable"]) { result["status"] = "skipped"; result["message"] = "Signed file is not processed."; }
    return result;
   }
  }
  public async Task<IDictionary<string, object>> TransformAsync(string source, string destination, bool decompress, string preset, CancellationToken token) {
   string input = Input(source);
   string output = Output(destination, input);
   string level = Preset(preset, decompress);
   string stage = null;
   var result = new Dictionary<string, object> { {"ok", true}, {"operation", decompress ? "decompress" : "compress"}, {"input",input}, {"output",output} };
   try {
    token.ThrowIfCancellationRequested();
    using (var stream = new FileStream(input, FileMode.Open, FileAccess.Read, FileShare.Read, 262144, FileOptions.SequentialScan)) {
     RejectLinks(input, false);
     var info = InspectStream(stream); long original = (long)info["inputBytes"];
     result["inputBytes"] = original; result["hasCertificateTable"] = info["hasCertificateTable"];
     if ((bool)info["hasCertificateTable"]) { result["status"] = "skipped"; result["outputCreated"] = false; result["message"] = "Signed file is not processed."; return result; }
     // Exclusive temporary sibling of the requested output; never pass the
     // original input to UPX. The existing runner keeps all PE/UPX checks.
     RejectLinks(Path.GetDirectoryName(output), true);
     string candidate = Path.Combine(Path.GetDirectoryName(output), ".upxdrop-cli-" + Guid.NewGuid().ToString("N") + Path.GetExtension(output));
     using (var copy = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None, 262144, FileOptions.SequentialScan)) {
      stage = candidate; stream.Position = 0;
      await stream.CopyToAsync(copy, 262144, token).ConfigureAwait(false);
     }
     token.ThrowIfCancellationRequested();
     string engine;
     try { engine = getEngine(); }
     catch (Exception ex) {
      if (!(ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException)) throw;
      throw new HeadlessProcessingException("UPX engine preparation failed. Check the installation and engine cache.", ex);
     }
     PackResult packed;
     try {
      var runner = new UpxRunner(engine);
      packed = await runner.ProcessAsync(stage, new PackOptions { Preset = level }, decompress, token).ConfigureAwait(false);
     } catch (Exception ex) {
      if (!(ex is InvalidDataException || ex is FileNotFoundException || ex is DirectoryNotFoundException || ex is UnauthorizedAccessException)) throw;
      throw new HeadlessProcessingException("UPX failed while processing the temporary copy.", ex);
     }
     token.ThrowIfCancellationRequested();
     if (packed.Status == "已跳过") { result["status"] = "skipped"; result["outputCreated"] = false; result["message"] = "No transformed file was created."; return result; }
     string expected = decompress ? "已解压" : "已压缩";
     if (packed.Status != expected) throw new IOException("UPX did not return a successful result.");
     try {
      RejectLinks(stage, false);
      using (var finished = new FileStream(stage, FileMode.Open, FileAccess.Read, FileShare.Read)) {
       if (UpxRunner.IsSignedPE(finished)) throw new IOException("Unexpected signed result.");
       result["outputBytes"] = finished.Length; result["savedBytes"] = original - finished.Length;
      }
     } catch (Exception ex) {
      if (!(ex is InvalidDataException || ex is FileNotFoundException || ex is DirectoryNotFoundException || ex is UnauthorizedAccessException)) throw;
      throw new HeadlessProcessingException("UPX output validation failed.", ex);
     }
     Output(destination, input);   // Revalidate close to publication.
     token.ThrowIfCancellationRequested();
     File.Move(stage, output);     // No overwrite, even if a competing file appeared.
     stage = null;
     result["status"] = decompress ? "decompressed" : "compressed"; result["outputCreated"] = true;
     return result;
    }
   } finally { if (stage != null) try { File.Delete(stage); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
  }
  static void Keys(IDictionary<string, object> args, params string[] allowed) {
   if (args == null) throw new ArgumentException("Tool arguments must be an object.");
   if (args.Keys.Any(k => !allowed.Contains(k))) throw new ArgumentException("Unknown tool argument.");
  }
  static string Value(IDictionary<string, object> args, string key, bool optional=false) {
   object value;
   if (!args.TryGetValue(key, out value)) { if (optional) return null; throw new ArgumentException("Missing argument: " + key); }
   string text = value as string;
   if (String.IsNullOrWhiteSpace(text)) throw new ArgumentException("Expected a nonempty string: " + key);
   return text;
  }
  public async Task<IDictionary<string, object>> InvokeAsync(string tool, IDictionary<string,object> args, CancellationToken token) {
   switch (tool) {
    case "upx_inspect": Keys(args, "input"); return Inspect(Value(args, "input"));
    case "upx_plan":
     Keys(args, "input", "output", "operation", "preset");
     string op = Value(args, "operation");
     if (op != "compress" && op != "decompress") throw new ArgumentException("Operation must be compress or decompress.");
     return Plan(Value(args, "input"), Value(args, "output"), op == "decompress", Value(args, "preset", true));
    case "upx_compress":
     Keys(args, "input", "output", "preset");
     return await TransformAsync(Value(args, "input"), Value(args, "output"), false, Value(args, "preset", true), token).ConfigureAwait(false);
    case "upx_decompress":
     Keys(args, "input", "output");
     return await TransformAsync(Value(args, "input"), Value(args, "output"), true, null, token).ConfigureAwait(false);
    default: throw new ArgumentException("Unknown tool.");
   }
  }
 }
}
