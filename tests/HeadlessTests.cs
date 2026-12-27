// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

class HeadlessTests {
 static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
 static int passed;
 static void Check(bool ok, string message) { if (!ok) throw new Exception(message); passed++; Console.WriteLine("PASS " + message); }
 static string Quote(string s) { return "\"" + s.Replace("\"", "\\\"") + "\""; }
 static Process Launch(string cli, string args, bool stdin) {
  return Process.Start(new ProcessStartInfo(cli, args) {
   UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = stdin,
   StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
  });
 }
 static IDictionary<string,object> Dict(object o) { return (IDictionary<string,object>)o; }
 static IDictionary<string,object> Run(string cli, string command, string root, int code, params string[] args) {
  string all = command + " --root " + Quote(root) + " " + String.Join(" ", args.Select(Quote));
  using (var p = Launch(cli, all, false)) {
   var stdout = p.StandardOutput.ReadToEndAsync(); var stderr = p.StandardError.ReadToEndAsync();
   if (!p.WaitForExit(60000)) { p.Kill(); throw new Exception("CLI operation timed out."); }
   string value = stdout.GetAwaiter().GetResult();
   if (stderr.GetAwaiter().GetResult().Length != 0 || p.ExitCode != code) throw new Exception("Unexpected exit code " + p.ExitCode + ": " + value);
   return Dict(Json.DeserializeObject(value));
  }
 }
 static IDictionary<string,object> Exchange(Process p, object message) {
  WriteMessage(p, message);
  var response = p.StandardOutput.ReadLineAsync();
  if (!response.Wait(60000)) { p.Kill(); throw new Exception("MCP response timed out."); }
  return Dict(Json.DeserializeObject(response.Result));
 }
 static void WriteMessage(Process p, object message) {
  var data = new UTF8Encoding(false).GetBytes(Json.Serialize(message) + "\n");
  p.StandardInput.BaseStream.Write(data, 0, data.Length); p.StandardInput.BaseStream.Flush();
 }
 static void Notify(Process p, object message) { WriteMessage(p, message); }
 static bool Same(string file, byte[] expected) { return File.ReadAllBytes(file).SequenceEqual(expected); }
 static bool HasAslr(string path) {
  using (var stream = File.OpenRead(path)) using (var reader = new BinaryReader(stream)) {
   stream.Position = 0x3c; long offset = reader.ReadUInt32(); stream.Position = offset + 24 + 70;
   return (reader.ReadUInt16() & 0x40) != 0;
  }
 }
 static string PsQuote(string value) { return "'" + value.Replace("'", "''") + "'"; }
 static void CheckOutsideAndJunction(string cli, string root, string native) {
  string outside = root + "-outside"; Directory.CreateDirectory(outside);
  string link = Path.Combine(root, "linked");
  bool created = false;
  try {
   string outsideFile = Path.Combine(outside, "outside.exe");
   File.Copy(native, outsideFile);
   Run(cli, "inspect", root, 2, "--input", outsideFile);
   string code = "$ErrorActionPreference='Stop'; New-Item -ItemType Junction -Path " + PsQuote(link) + " -Value " + PsQuote(outside) + " | Out-Null";
   string powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "WindowsPowerShell", "v1.0", "powershell.exe");
   using (var p = Launch(powershell, "-NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(code)), false)) {
    if (!p.WaitForExit(10000)) { p.Kill(); throw new Exception("Junction setup timed out."); }
    if (p.ExitCode != 0) throw new Exception("Junction setup failed: " + p.StandardError.ReadToEnd());
   }
   created = true;
   Run(cli, "inspect", root, 2, "--input", Path.Combine(link, "outside.exe"));
   Run(cli, "plan", root, 2, "--input", "中文 & 原始.exe", "--output", Path.Combine(link, "new.exe"), "--operation", "compress");
   Check(!File.Exists(Path.Combine(outside, "new.exe")), "sibling-root and input/output junction escapes rejected");
  } finally {
   if (created || Directory.Exists(link)) Directory.Delete(link, false); // remove junction, not target
   Directory.Delete(outside, true);
  }
 }
 static string ExecuteNativeFixture(string path) {
  using (var p = Launch(path, "", false)) {
   var output = p.StandardOutput.ReadToEndAsync(); var stderr = p.StandardError.ReadToEndAsync();
   if (!p.WaitForExit(10000)) { p.Kill(); throw new Exception("Native fixture did not exit."); }
   if (p.ExitCode != 0 || stderr.GetAwaiter().GetResult().Length != 0) throw new Exception("Native fixture failed.");
   return output.GetAwaiter().GetResult();
  }
 }
 static void Test(string cli, string native, string folder) {
  string input = Path.Combine(folder, "中文 & 原始.exe"), packed = Path.Combine(folder, "压缩 结果.exe"), decompressed = Path.Combine(folder, "解压 结果.exe");
  File.Copy(native, input);
  byte[] original = File.ReadAllBytes(input);
  CheckOutsideAndJunction(cli, folder, native);
  var result = Run(cli, "inspect", folder, 0, "--input", input);
  Check(Object.Equals(result["format"], "pe") && Convert.ToInt64(result["inputBytes"]) == original.Length && !(bool)result["hasCertificateTable"], "CLI inspects benign PE size without modifying file");
  result = Run(cli, "plan", folder, 0, "--input", input, "--output", packed, "--operation", "compress");
  Check((bool)result["dryRun"] && !File.Exists(packed) && Same(input, original), "dry-run validates explicit output without writing");
  Run(cli, "compress", folder, 2, "--input", input, "--output", input);
  Run(cli, "compress", folder, 2, "--input", input, "--output", packed, "--preset", "unsafe");
  Check(!File.Exists(packed) && Same(input, original), "same input/output and unknown preset rejected");
  Run(cli, "inspect", folder, 2, "--input", "..\\outside.exe");
  Run(cli, "inspect", folder, 2, "--input", "NUL.exe");
  Run(cli, "inspect", folder, 2, "--input", input + ":stream");
  Run(cli, "inspect", folder, 2, "--input", "\\\\server\\share\\file.exe");
  Run(cli, "inspect", folder, 2, "--input", "\\\\?\\C:\\file.exe");
  Check(true, "explicit traversal, device, alternate stream, UNC and device namespace rejected");
  string invalid = Path.Combine(folder, "invalid.exe"); File.WriteAllText(invalid, "not a PE");
  Check(!(bool)Run(cli, "inspect", folder, 2, "--input", invalid)["ok"], "malformed PE fails safely");
  string occupied = Path.Combine(folder, "occupied.exe"); File.WriteAllText(occupied, "do not replace");
  Run(cli, "compress", folder, 1, "--input", input, "--output", occupied);
  Check(File.ReadAllText(occupied) == "do not replace" && Same(input, original), "existing output never overwritten");
  // Synthetic certificate table marker exercises the shared signed-file gate;
  // the test never executes these bytes.
  string signed = Path.Combine(folder, "signed.exe"); byte[] signedBytes = (byte[])original.Clone();
  int pe = BitConverter.ToInt32(signedBytes, 0x3c), optional = pe + 24;
  int table = BitConverter.ToUInt16(signedBytes, optional) == 0x10b ? 96 : 112;
  Array.Copy(BitConverter.GetBytes(16), 0, signedBytes, optional + table - 4, 4);
  Array.Copy(BitConverter.GetBytes(4096), 0, signedBytes, optional + table + 32, 4);
  Array.Copy(BitConverter.GetBytes(256), 0, signedBytes, optional + table + 36, 4);
  File.WriteAllBytes(signed, signedBytes);
  result = Run(cli, "compress", folder, 3, "--input", signed, "--output", packed);
  Check(!(bool)result["outputCreated"] && !File.Exists(packed) && Same(signed, signedBytes), "signed input skipped without output");
  result = Run(cli, "compress", folder, 0, "--input", input, "--output", packed, "--preset", "fast");
  Check((bool)result["outputCreated"] && new FileInfo(packed).Length < original.Length && Same(input, original), "real official UPX compresses separate Unicode output; original bytes unchanged");
  // Only execute the program's known benign native test fixture, never arbitrary CLI inputs.
  Check(ExecuteNativeFixture(packed).Trim() == "UPX Drop native fixture: 6" && HasAslr(input) && HasAslr(packed), "known test fixture retains behavior and ASLR after compression");
  byte[] packedBytes = File.ReadAllBytes(packed);
  result = Run(cli, "decompress", folder, 0, "--input", packed, "--output", decompressed);
  Check((bool)result["outputCreated"] && Same(packed, packedBytes) && Same(input, original) && ExecuteNativeFixture(decompressed).Trim() == "UPX Drop native fixture: 6", "decompression creates separate working fixture and leaves originals unchanged");
  Check(!Directory.GetFiles(folder).Any(n => Path.GetFileName(n).StartsWith(".upxdrop-", StringComparison.OrdinalIgnoreCase)), "temporary files cleaned");
  // End-to-end stdio MCP, with a conventional initialize/initialized client.
  using (var p = Launch(cli, "mcp --root " + Quote(folder), true)) {
   try {
    // Windows Process.StandardInput can write its encoding preamble when
    // AutoFlush is enabled. If it does not, deliberately send one to exercise
    // the real executable\u0027s UTF-8 stream-start compatibility.
    if (p.StandardInput.Encoding.GetPreamble().Length == 0) {
     byte[] bom = new byte[] { 0xef, 0xbb, 0xbf };
     p.StandardInput.BaseStream.Write(bom, 0, bom.Length); p.StandardInput.BaseStream.Flush();
    }
    var response = Exchange(p, new { jsonrpc = "2.0", id = 1, method = "initialize", @params = new { protocolVersion = "2025-11-25", capabilities = new { }, clientInfo = new { name = "headless-test", version = "1" } } });
    Check(Object.Equals(response["id"], 1) && response.ContainsKey("result") && Dict(response["result"]).ContainsKey("capabilities"), "real stdio initialize response: " + Json.Serialize(response));
    Notify(p, new { jsonrpc = "2.0", method = "notifications/initialized" });
    response = Exchange(p, new { jsonrpc = "2.0", id = 2, method = "tools/list" });
    Check(Convert.ToInt32(response["id"]) == 2 && Json.Serialize(response).Contains("upx_compress"), "real stdio tool list, no notification reply");
    response = Exchange(p, new { jsonrpc = "2.0", id = 3, method = "tools/call", @params = new { name = "upx_inspect", arguments = new { input = input } } });
    Check(Json.Serialize(response).Contains("inputBytes") && !Object.Equals(Dict(response["result"])["isError"], true), "real MCP read-only tool succeeds");
    response = Exchange(p, new { jsonrpc = "2.0", id = 4, method = "tools/call", @params = new { name = "upx_compress", arguments = new { input = input, output = occupied, preset = "balanced" } } });
    Check(Object.Equals(Dict(response["result"])["isError"], true) && File.ReadAllText(occupied) == "do not replace", "real MCP never overwrites existing file");
    response = Exchange(p, new { jsonrpc = "2.0", id = 5, method = "tools/call", @params = new { name = "upx_compress", arguments = new { input = input, output = "AI 压缩.exe", preset = "fast" } } });
    Check(!Object.Equals(Dict(response["result"])["isError"], true) && File.Exists(Path.Combine(folder, "AI 压缩.exe")) && Same(input, original), "real MCP creates requested separate compressed file");
    p.StandardInput.Close();
    if (!p.WaitForExit(10000)) throw new Exception("MCP process did not exit at EOF.");
   } finally { if (!p.HasExited) p.Kill(); }
  }
  using (var p = Launch(cli, "mcp --root " + Quote(folder), true)) {
   try {
    var meta = new Dictionary<string, object> {
     {"io.modelcontextprotocol/protocolVersion", "2026-07-28"},
     {"io.modelcontextprotocol/clientCapabilities", new { }},
     {"io.modelcontextprotocol/clientInfo", new { name = "headless-test-modern", version = "1" }}
    };
    var response = Exchange(p, new { jsonrpc = "2.0", id = 6, method = "server/discover", @params = new { _meta = meta } });
    Check(Dict(response["result"]).ContainsKey("capabilities"), "real stateless MCP discovery");
    response = Exchange(p, new { jsonrpc = "2.0", id = 7, method = "tools/call", @params = new { _meta = meta, name = "upx_inspect", arguments = new { input = input } } });
    Check(Dict(response["result"]).ContainsKey("structuredContent") && Json.Serialize(response).Contains("inputBytes"), "real modern stateless MCP tool response");
    p.StandardInput.Close();
    if (!p.WaitForExit(10000)) throw new Exception("Modern MCP did not exit at EOF.");
   } finally { if (!p.HasExited) p.Kill(); }
  }
 }
 static int Main(string[] args) {
  string folder = Path.Combine(Path.GetTempPath(), "upx-headless-" + Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(folder);
  try { Test(args[0], args[1], folder); Console.WriteLine(passed + " headless checks passed"); return 0; }
  catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
  finally { Directory.Delete(folder,true); }
 }
}
