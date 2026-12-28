// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace UpxDrop {
 public static class Cli {
  static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 1024 * 1024, RecursionLimit = 32 };
  static int Main(string[] args) {

   using (var cancellation = new CancellationTokenSource()) {
    Console.CancelKeyPress += delegate(object sender, ConsoleCancelEventArgs e) { e.Cancel = true; cancellation.Cancel(); };
    string command = args.Length == 0 ? "help" : args[0];
    bool mcp = command == "mcp";
    try {
     if (command == "help" || command == "--help" || command == "-h") {
      if (args.Length > 1) throw new ArgumentException("Unexpected help arguments.");
      Print(new { ok = true, version = Updater.CurrentVersion, commands = new[] {
       "version", "license", "inspect --root FOLDER --input FILE", "plan --root FOLDER --operation compress|decompress --input FILE --output NEW_FILE [--preset fast|balanced|best]",
       "compress --root FOLDER --input FILE --output NEW_FILE [--preset fast|balanced|best]", "decompress --root FOLDER --input FILE --output NEW_FILE",
       "mcp --root FOLDER" }, exits = new { success = 0, error = 1, invalid = 2, skipped = 3, cancelled = 130 } });
      return 0;
     }
     if (command == "version" || command == "--version") {
      if (args.Length > 1) throw new ArgumentException("Unexpected version arguments.");
      Print(new { ok = true, version = Updater.CurrentVersion, engine = EngineDownload.Version }); return 0;
     }
     if (command == "license") {
      if (args.Length > 1) throw new ArgumentException("Unexpected license arguments.");
      var notices = new Dictionary<string, string>();
      foreach (string name in new[] { "LICENSE", "THIRD_PARTY_NOTICES.md", "UPX-LICENSE" }) {
       using (var stream = typeof(Cli).Assembly.GetManifestResourceStream(name)) {
        if (stream == null) throw new InvalidDataException("Missing license resource.");
        using (var reader = new StreamReader(stream, Encoding.UTF8)) notices.Add(name, reader.ReadToEnd());
       }
      }
      Print(new { ok = true, licenses = notices }); return 0;
     }
     if (command != "inspect" && command != "plan" && command != "compress" && command != "decompress" && !mcp)
      throw new ArgumentException("Unknown command. Use help.");
     var options = new Dictionary<string, object>(StringComparer.Ordinal);
     string root = null;
     for (int i = 1; i < args.Length; i += 2) {
      string flag = args[i];
      if (i + 1 >= args.Length || !flag.StartsWith("--", StringComparison.Ordinal) || flag.Length <= 2) throw new ArgumentException("Expected --option value.");
      string key = flag.Substring(2);
      if (key == "root") { if (root != null) throw new ArgumentException("Duplicate --root."); root = args[i + 1]; }
      else { if (options.ContainsKey(key)) throw new ArgumentException("Duplicate option."); options.Add(key, args[i + 1]); }
     }
     if (mcp && options.Count != 0) throw new ArgumentException("MCP only accepts --root.");
     var operations = new LocalOperations(root);
     if (mcp) {
      using (var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false, true), false, 4096, true))
      using (var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false), 4096, true)) {
       output.AutoFlush = true;
       new McpServer(operations.InvokeAsync, Updater.CurrentVersion).RunAsync(input, output, cancellation.Token).GetAwaiter().GetResult();
      }
      return 0;
     }
     var result = operations.InvokeAsync("upx_" + command, options, cancellation.Token).GetAwaiter().GetResult();
     Print(result);
     return Object.Equals(result["status"], "skipped") ? 3 : 0;
    } catch (Exception ex) {
     int exit = ExitCode(ex);
     string error = ErrorMessage(ex);
     var failure = new { ok = false, status = "error", operation = command, error = error, exitCode = exit };
     if (mcp) Write(Console.OpenStandardError(), Json.Serialize(failure)); else Print(failure);
     return exit;
    }
   }
  }
  internal static int ExitCode(Exception ex) {
   return ex is OperationCanceledException ? 130 : ex is ArgumentException || ex is UnauthorizedAccessException || ex is InvalidDataException || ex is FileNotFoundException || ex is DirectoryNotFoundException ? 2 : 1;
  }
  internal static string ErrorMessage(Exception ex) {
   return ex is HeadlessProcessingException || ex is ArgumentException ? ex.Message : ex is InvalidDataException ? "Input is not a supported Windows PE file." :
    ex is OperationCanceledException ? "Cancelled." : ex is UnauthorizedAccessException ? "Permission denied." :
    ex is FileNotFoundException || ex is DirectoryNotFoundException ? "A requested file or folder does not exist." :
    ex is TimeoutException ? "UPX timed out." : ex is IOException ? "File processing failed or output already exists." : "UPX operation failed.";
  }
  static void Print(object message) { Write(Console.OpenStandardOutput(), Json.Serialize(message)); }
  static void Write(Stream stream, string message) {
   byte[] bytes = new UTF8Encoding(false).GetBytes(message + "\n");
   stream.Write(bytes, 0, bytes.Length); stream.Flush();
  }
 }
}
