// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.IO;
using System.Linq;
using System.Threading;
using UpxDrop;

class HeadlessFailureTests {
 static int passed;
 static void Check(bool ok, string message) { if (!ok) throw new Exception(message); passed++; Console.WriteLine("PASS " + message); }
 static byte[] Pe(bool signed) {
  var data = new byte[1024];
  using (var stream = new MemoryStream(data)) using (var writer = new BinaryWriter(stream)) {
   writer.Write((ushort)0x5a4d); stream.Position = 0x3c; writer.Write(128);
   stream.Position = 128; writer.Write(0x4550); stream.Position = 148; writer.Write((ushort)136);
   stream.Position = 152; writer.Write((ushort)0x10b); stream.Position = 244; writer.Write(16);
   stream.Position = 280; writer.Write(signed ? 512 : 0); writer.Write(signed ? 128 : 0);
  }
  return data;
 }
 static Exception Failure(Action action) {
  try { action(); } catch (Exception ex) { return ex; }
  throw new Exception("Expected failure.");
 }
 static void Run(LocalOperations operations, string source, string output, bool decompress, CancellationToken token) {
  operations.TransformAsync(source, output, decompress, null, token).GetAwaiter().GetResult();
 }
 static void StageError(Exception ex, string message) {
  Check(ex is HeadlessProcessingException && Cli.ExitCode(ex) == 1 && Cli.ErrorMessage(ex) == message, message);
 }
 static void Test(string root) {
  string input = Path.Combine(root, "合成 valid.exe"), invalid = Path.Combine(root, "malformed.exe"),
         signed = Path.Combine(root, "signed.exe"), output = Path.Combine(root, "new.exe"), occupied = Path.Combine(root, "occupied.exe");
  byte[] original = Pe(false); File.WriteAllBytes(input, original);
  File.WriteAllText(invalid, "not a PE"); File.WriteAllBytes(signed, Pe(true)); File.WriteAllText(occupied, "keep me");
  int preparations = 0;
  var broken = new LocalOperations(root, delegate { preparations++; throw new InvalidDataException("private engine diagnostic"); });
  Exception ex = Failure(() => Run(broken, invalid, output, false, CancellationToken.None));
  Check(ex is InvalidDataException && Cli.ExitCode(ex) == 2 && Cli.ErrorMessage(ex) == "Input is not a supported Windows PE file." && preparations == 0, "invalid input remains error 2 before engine");
  ex = Failure(() => Run(broken, input, occupied, false, CancellationToken.None));
  Check(ex is IOException && Cli.ExitCode(ex) == 1 && preparations == 0 && File.ReadAllText(occupied) == "keep me", "existing output remains protected");
  ex = Failure(() => Run(broken, Path.Combine(root, "missing.exe"), output, false, CancellationToken.None));
  Check(ex is FileNotFoundException && Cli.ExitCode(ex) == 2 && preparations == 0, "missing user input remains error 2");
  ex = Failure(() => Run(broken, input, input, false, CancellationToken.None));
  Check(ex is ArgumentException && Cli.ExitCode(ex) == 2 && preparations == 0, "same-path input remains error 2");
  ex = Failure(() => Run(broken, input, output, false, new CancellationToken(true)));
  Check(ex is OperationCanceledException && Cli.ExitCode(ex) == 130 && preparations == 0, "cancellation remains 130");
  var skipped = broken.TransformAsync(signed,output,false,null,CancellationToken.None).GetAwaiter().GetResult();
  Check(Object.Equals(skipped["status"],"skipped") && Object.Equals(skipped["outputCreated"],false) && preparations == 0, "signed input remains skipped before engine");
  StageError(Failure(() => Run(broken, input, output, false, CancellationToken.None)), "UPX engine preparation failed. Check the installation and engine cache.");
  var denied = new LocalOperations(root, delegate { throw new UnauthorizedAccessException("private path"); });
  StageError(Failure(() => Run(denied, input, output, false, CancellationToken.None)), "UPX engine preparation failed. Check the installation and engine cache.");
  Check(Cli.ExitCode(new UnauthorizedAccessException()) == 2 && Cli.ErrorMessage(new UnauthorizedAccessException()) == "Permission denied.", "ordinary path permission classification unchanged");
  var missing = new LocalOperations(root, () => Path.Combine(root, "missing-engine.exe"));
  StageError(Failure(() => Run(missing, input, output, false, CancellationToken.None)), "UPX failed while processing the temporary copy.");
  // This assembly is the only fake engine ever launched; the header fixtures are not executed.
  var fake = new LocalOperations(root, () => System.Reflection.Assembly.GetExecutingAssembly().Location);
  foreach (bool decompress in new[] {false,true})
   StageError(Failure(() => Run(fake, input, output, decompress, CancellationToken.None)), "UPX output validation failed.");
  Check(!File.Exists(output) && File.ReadAllBytes(input).SequenceEqual(original) && !Directory.GetFiles(root).Any(x => Path.GetFileName(x).StartsWith(".upxdrop-",StringComparison.OrdinalIgnoreCase)), "no final/temporary output and original unchanged after failures");
 }
 static int Main(string[] args) {
  if (args.Length > 0) {
   if (args[0] != "-t") File.WriteAllText(args[args.Length-1], "deliberately invalid test output");
   return 0;
  }
  string root = Path.Combine(Path.GetTempPath(), "upx-failure-test-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(root);
  try { Test(root); Console.WriteLine(passed + " headless error checks passed"); return 0; }
  catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
  finally { Directory.Delete(root,true); }
 }
}
