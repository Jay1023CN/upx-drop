// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace UpxDrop {
 public sealed class McpServer {
  // STDIO is LF-delimited UTF-8 JSON-RPC. Limit both input size and pending work.
  const int MaxLine = 64 * 1024, MaxPending = 8;
  const string ModernVersion = "2026-07-28", LatestLegacy = "2025-11-25";
  const string ProtocolKey = "io.modelcontextprotocol/protocolVersion", CapabilitiesKey = "io.modelcontextprotocol/clientCapabilities", ServerInfoKey = "io.modelcontextprotocol/serverInfo";
  static readonly string[] LegacyVersions = { "2024-11-05", "2025-03-26", "2025-06-18", LatestLegacy };
  readonly Func<string, IDictionary<string, object>, CancellationToken, Task<IDictionary<string, object>>> invoke;
  readonly string version;
  public McpServer(Func<string, IDictionary<string, object>, CancellationToken, Task<IDictionary<string, object>>> invoke, string version) {
   if (invoke == null) throw new ArgumentNullException("invoke");
   this.invoke = invoke; this.version = version ?? "unknown";
  }
  static Dictionary<string, object> Obj(params object[] pairs) {
   var result = new Dictionary<string, object>(StringComparer.Ordinal);
   for (int i = 0; i < pairs.Length; i += 2) result.Add((string)pairs[i], pairs[i + 1]);
   return result;
  }
  static object Value(IDictionary<string, object> obj, string key) { object value; return obj != null && obj.TryGetValue(key, out value) ? value : null; }
  static IDictionary<string, object> Dict(IDictionary<string, object> obj, string key) { return Value(obj,key) as IDictionary<string, object>; }
  static string Str(IDictionary<string, object> obj, string key) { return Value(obj,key) as string; }
  static bool IsId(object value) { return value is string || value is int || value is long; }
  static string IdKey(object value) { return value is string ? "s:" + (string)value : "n:" + Convert.ToString(value, CultureInfo.InvariantCulture); }
  static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = 1024 * 1024, RecursionLimit = 32 }; }
  Dictionary<string, object> Info() { return Obj("name","upx-drop","version",version); }
  static Dictionary<string, object> Capabilities() { return Obj("tools", Obj()); }
  const string Instructions = "Works only in the user-selected local workspace. Inspect and plan first; transformations require a distinct new output file and preserve the input. No input is executed. Ask the user before creating files.";
  static IDictionary<string, object> Property(string description, params string[] choices) {
   var p = Obj("type","string","description", description);
   if (choices.Length != 0) p.Add("enum", choices);
   // Match .NET Char.IsWhiteSpace explicitly rather than relying on a
   // client regex engine's different interpretation of \S (e.g. NEL/BOM).
   else { p.Add("minLength", 1); p.Add("pattern", @"[^\u0009-\u000D\u0020\u0085\u00A0\u1680\u2000-\u200A\u2028\u2029\u202F\u205F\u3000]"); }
   return p;
  }
  static Dictionary<string, object> Tool(string name, string description, bool readOnly, IDictionary<string, object> properties, params string[] required) {
   return Obj("name", name, "description",description,
    "inputSchema",Obj("type","object","properties",properties,"required",required,"additionalProperties",false),
    "annotations",Obj("readOnlyHint",readOnly,"destructiveHint",false,"idempotentHint",readOnly,"openWorldHint",false));
  }
  static IDictionary<string, object>[] Tools() {
   const string input = "Explicit Windows EXE or DLL file within the configured workspace, never executed.";
   const string output = "Distinct, nonexistent output EXE or DLL within the configured workspace.";
   var plan = Tool("upx_plan","Check a local operation and output path without writing a file; certificate-bearing inputs may be skipped; compression ratio is not predicted.",true,
     Obj("input",Property(input),"output",Property(output),"operation",Property("Operation to plan.","compress","decompress"),"preset",Property("Compression-only preset (default balanced); omit for decompress.","fast","balanced","best")),"input","output","operation");
   // The advertised contract must reject a compression preset for a decompression plan.
   Dict(plan,"inputSchema")["not"] = Obj("properties",Obj("operation",Obj("enum",new [] {"decompress"})),"required",new [] {"operation","preset"});
   return new IDictionary<string, object>[] {
    Tool("upx_inspect","Read PE format, byte size and certificate-table presence without executing or modifying the input; this is not signature verification.",true,Obj("input",Property(input)),"input"),
    plan,
    Tool("upx_compress","Compress a local PE file to a new file using the built-in official UPX, preserving the original.",false,
      Obj("input",Property(input),"output",Property(output),"preset",Property("Compression preset (default balanced).","fast","balanced","best")),"input","output"),
    Tool("upx_decompress","Decompress a local UPX PE file to a new file, preserving the original.",false,
      Obj("input",Property(input),"output",Property(output)),"input","output")
   };
  }
  static bool KnownTool(string name) { return name == "upx_inspect" || name == "upx_plan" || name == "upx_compress" || name == "upx_decompress"; }
  // Describe invalid inputs without invoking the operation or echoing user data.
  static string ArgumentError(string name, IDictionary<string, object> args) {
   if (string.IsNullOrWhiteSpace(Str(args,"input"))) return "Provide a nonempty input file path.";
   if (name != "upx_inspect" && string.IsNullOrWhiteSpace(Str(args,"output"))) return "Provide a nonempty output file path.";
   if (name == "upx_plan" && Str(args,"operation") != "compress" && Str(args,"operation") != "decompress") return "Operation must be compress or decompress.";
   if (name == "upx_plan" && Str(args,"operation") == "decompress" && args.ContainsKey("preset")) return "Decompression does not take a compression preset. Remove preset.";
   foreach (var pair in args) {
    if (!(pair.Value is string)) return "Tool arguments must be strings.";
    if (pair.Key == "input" || (pair.Key == "output" && name != "upx_inspect") || (pair.Key == "operation" && name == "upx_plan")) continue;
    if (pair.Key == "preset" && (name == "upx_plan" || name == "upx_compress")) {
     string preset = (string)pair.Value;
     if (preset == "fast" || preset == "balanced" || preset == "best") continue;
     return "Preset must be fast, balanced or best.";
    }
    return "Unknown tool argument. Use only arguments in the tool schema.";
   }
   return null;
  }
  Dictionary<string, object> Result(object id, Dictionary<string, object> result, bool modern) {
   if (modern) {
    result["resultType"] = "complete";
    result["_meta"] = Obj(ServerInfoKey, Info());
   }
   return Obj("jsonrpc","2.0","id",id,"result",result);
  }
  static Dictionary<string, object> Error(object id,int code,string message,object data = null) {
   var error = Obj("code",code,"message",message);
   if (data != null) error["data"] = data;
   return Obj("jsonrpc","2.0","id",id,"error",error);
  }
  static void Write(TextWriter output, object response) {
   string text = Json().Serialize(response);
   lock (output) { output.WriteLine(text); output.Flush(); }
  }
  static string SafeError(Exception e) {
   if (e is InvalidDataException) return "The selected file is not a supported PE or UPX file.";
   if (e is UnauthorizedAccessException) return "Access denied. Check the allowed workspace and file permissions.";
   if (e is IOException) return "File operation failed. Check the input and output paths, free space and existing files.";
   if (e is ArgumentException) return "Invalid tool arguments or paths. Inspect and plan the operation first.";
   if (e is OperationCanceledException) return "Operation cancelled or timed out.";
   return "The local operation failed. No successful output is reported.";
  }
  Dictionary<string, object> ToolResult(object id, IDictionary<string, object> value, bool modern, string legacyVersion) {
   bool failed = Equals(Value(value,"ok"),false) || Equals(Value(value,"isError"),true);
   string text = Json().Serialize(value);
   if (text.Length > 128 * 1024) throw new InvalidOperationException("Result too large");
   var response = Obj("content",new [] { Obj("type","text","text",text) },"isError",failed);
   if (modern || string.CompareOrdinal(legacyVersion,"2025-06-18") >= 0) response["structuredContent"] = value;
   return Result(id,response,modern);
  }
  // JavaScriptSerializer accepts some JavaScript object literals too; require JSON grammar first.
  sealed class StrictJson {
   readonly string text; int at;
   public StrictJson(string text) { this.text = text; }
   void Space() { while (at < text.Length && (text[at] == ' ' || text[at] == '\t' || text[at] == '\r' || text[at] == '\n')) at++; }
   bool Take(char ch) { Space(); if (at >= text.Length || text[at] != ch) return false; at++; return true; }
   static bool Digit(char ch) { return ch >= '0' && ch <= '9'; }
   static bool Hex(char ch) { return Digit(ch) || (ch >= 'a' && ch <= 'f') || (ch >= 'A' && ch <= 'F'); }
   bool StringValue() {
    if (!Take('"')) return false;
    while (at < text.Length) {
     char ch = text[at++];
     if (ch == '"') return true;
     if (ch < 0x20) return false;
     if (ch != '\\') continue;
     if (at >= text.Length) return false;
     ch = text[at++];
     if (ch == 'u') { for (int i = 0; i < 4; i++) if (at >= text.Length || !Hex(text[at++])) return false; }
     else if (ch != '"' && ch != '\\' && ch != '/' && ch != 'b' && ch != 'f' && ch != 'n' && ch != 'r' && ch != 't') return false;
    }
    return false;
   }
   bool Literal(string value) {
    if (at + value.Length > text.Length || string.CompareOrdinal(text,at,value,0,value.Length) != 0) return false;
    at += value.Length; return true;
   }
   bool Digits() {
    int start = at; while (at < text.Length && Digit(text[at])) at++;
    return at != start;
   }
   bool Number() {
    if (at < text.Length && text[at] == '-') at++;
    if (at >= text.Length) return false;
    if (text[at] == '0') at++;
    else if (!Digits()) return false;
    if (at < text.Length && text[at] == '.') { at++; if (!Digits()) return false; }
    if (at < text.Length && (text[at] == 'e' || text[at] == 'E')) {
     at++; if (at < text.Length && (text[at] == '+' || text[at] == '-')) at++;
     if (!Digits()) return false;
    }
    return true;
   }
   bool Value(int depth) {
    Space(); if (depth > 32 || at >= text.Length) return false;
    char ch = text[at];
    if (ch == '"') return StringValue();
    if (ch == 't') return Literal("true");
    if (ch == 'f') return Literal("false");
    if (ch == 'n') return Literal("null");
    if (ch == '{') {
     at++; if (Take('}')) return true;
     var names = new HashSet<string>(StringComparer.Ordinal);
     do {
      Space(); int start = at;
      if (!StringValue()) return false;
      string name = Json().Deserialize<string>(text.Substring(start,at-start));
      if (!names.Add(name) || !Take(':') || !Value(depth+1)) return false;
     } while (Take(','));
     return Take('}');
    }
    if (ch == '[') {
     at++; if (Take(']')) return true;
     do { if (!Value(depth+1)) return false; } while (Take(','));
     return Take(']');
    }
    return Number();
   }
   public bool Valid() { if (!Value(0)) return false; Space(); return at == text.Length; }
  }
  sealed class Line {
   public readonly string Text;
   public readonly bool TooLong;
   public Line(string text,bool tooLong) { Text = text; TooLong = tooLong; }
  }
  // Read incrementally and consume oversized lines without retaining their contents.
  sealed class FramingReader {
   readonly TextReader reader;
   readonly char[] buffer = new char[2048];
   int at, count;
   bool firstCharacter = true;
   public FramingReader(TextReader reader) { this.reader = reader; }
   public async Task<Line> NextAsync() {
    var line = new StringBuilder();
    bool tooLong = false, any = false;
    while (true) {
     if (at == count) {
      count = await reader.ReadAsync(buffer,0,buffer.Length).ConfigureAwait(false); at = 0;
      if (count == 0) return any ? new Line(line.ToString(),tooLong) : null;
     }
     char ch = buffer[at++];
     // Some Windows pipe writers prefix UTF-8 with a BOM. Accept it once,
     // at the start of the stream only; never emit one on stdout.
     if (firstCharacter) { firstCharacter = false; if (ch == '\ufeff') continue; }
     if (ch == '\n') return new Line(line.ToString(),tooLong);
     any = true;
     if (tooLong) continue;
     if (line.Length >= MaxLine) { tooLong = true; line.Clear(); } else line.Append(ch);
    }
   }
  }
  sealed class RequestState {
   public readonly CancellationTokenSource Token;
   public RequestState(CancellationToken cancellation) { Token = CancellationTokenSource.CreateLinkedTokenSource(cancellation); }
  }
  public async Task RunAsync(TextReader input, TextWriter output, CancellationToken cancellation) {
   if (input == null || output == null) throw new ArgumentNullException();
   var reader = new FramingReader(input);
   var gate = new object();
   var pending = new Dictionary<string, RequestState>(StringComparer.Ordinal);
   Task tail = Task.FromResult(0);
   string legacyVersion = null;
   bool initialized = false;
   Exception readFailure = null;
   int closing = 0;
   var shutdown = new TaskCompletionSource<bool>();
   var registration = cancellation.Register(delegate { shutdown.TrySetResult(true); });
   try {
    while (!cancellation.IsCancellationRequested) {
     var next = reader.NextAsync();
     if (await Task.WhenAny(next,shutdown.Task).ConfigureAwait(false) != next) break;
     Line line = await next.ConfigureAwait(false);
     if (line == null) break;
     if (line.TooLong) { Write(output, Error(null,-32700,"Message exceeds the maximum line length")); continue; }
     if (string.IsNullOrWhiteSpace(line.Text)) continue;
     IDictionary<string, object> request;
     try {
      if (!new StrictJson(line.Text).Valid()) { Write(output,Error(null,-32700,"Parse error")); continue; }
      request = Json().DeserializeObject(line.Text) as IDictionary<string, object>;
     }
     catch (ArgumentException) { Write(output,Error(null,-32700,"Parse error")); continue; }
     catch (InvalidOperationException) { Write(output,Error(null,-32700,"Parse error")); continue; }
     catch (FormatException) { Write(output,Error(null,-32700,"Parse error")); continue; }
     catch (OverflowException) { Write(output,Error(null,-32700,"Parse error")); continue; }
     if (request == null) { Write(output,Error(null,-32600,"Invalid request")); continue; }
     object id;
     bool hasId = request.TryGetValue("id",out id);
     string method = Str(request,"method");
     // Ignore responses: this server never sends client-directed requests.
     if (method == null && Str(request,"jsonrpc") == "2.0" && hasId && (request.ContainsKey("result") || request.ContainsKey("error"))) continue;
     bool isNotification = !hasId && method != null;
     if (Str(request,"jsonrpc") != "2.0" || string.IsNullOrEmpty(method) || (hasId && !IsId(id))) {
      if (!isNotification) Write(output, Error(null,-32600,"Invalid request"));
      continue;
     }
     var p = Dict(request,"params");
     if (request.ContainsKey("params") && p == null) {
      if (hasId) Write(output,Error(id,-32602,"Invalid params"));
      continue;
     }
     p = p ?? Obj();
     if (!hasId) {
      if (method == "notifications/initialized" && legacyVersion != null) initialized = true;
      else if (method == "notifications/cancelled") {
       object cancelled = Value(p,"requestId");
       if (IsId(cancelled)) {
        lock (gate) { RequestState state; if (pending.TryGetValue(IdKey(cancelled),out state)) state.Token.Cancel(); }
       }
      }
      // Never invoke tools from notifications, including malformed notification-shaped calls.
      continue;
     }
     string key = IdKey(id);
     lock (gate) {
      if (pending.ContainsKey(key)) { Write(output,Error(null,-32600,"Duplicate outstanding request ID")); continue; }
     }
     var nestedMeta = Dict(p,"_meta");
     var topMeta = Dict(request,"_meta");
     bool hasMeta = p.ContainsKey("_meta") || topMeta != null || request.ContainsKey("_meta");
     bool explicitVersion = (nestedMeta != null && (nestedMeta.ContainsKey(ProtocolKey) || nestedMeta.ContainsKey(CapabilitiesKey))) || (topMeta != null && (topMeta.ContainsKey(ProtocolKey) || topMeta.ContainsKey(CapabilitiesKey)));
     bool modern = method == "server/discover" || explicitVersion || (legacyVersion == null && method != "initialize" && hasMeta);
     if (modern) {
      if (p.ContainsKey("_meta") && request.ContainsKey("_meta")) { Write(output,Error(id,-32602,"Use one metadata object")); continue; }
      var meta = nestedMeta ?? topMeta;
      string requested = Str(meta,ProtocolKey);
      if (requested == null || Dict(meta,CapabilitiesKey) == null) { Write(output,Error(id,-32602,"Required MCP protocol metadata is missing")); continue; }
      if (requested != ModernVersion) {
       Write(output,Error(id,-32022,"Unsupported protocol version",Obj("supported",new [] { ModernVersion },"requested",requested))); continue;
      }
     } else if (method == "initialize") {
      if (legacyVersion != null) { Write(output,Error(id,-32600,"Already initialized")); continue; }
      string requested = Str(p,"protocolVersion");
      var clientInfo = Dict(p,"clientInfo");
      if (string.IsNullOrEmpty(requested) || Dict(p,"capabilities") == null || string.IsNullOrWhiteSpace(Str(clientInfo,"name")) || string.IsNullOrWhiteSpace(Str(clientInfo,"version"))) { Write(output,Error(id,-32602,"Invalid initialize params")); continue; }
      legacyVersion = LegacyVersions.Contains(requested) ? requested : LatestLegacy;
      Write(output,Result(id,Obj("protocolVersion",legacyVersion,"capabilities",Capabilities(),"serverInfo",Info(),"instructions",Instructions),false));
      continue;
     }
     if (method == "ping") { Write(output,Result(id,Obj(),modern)); continue; }
     if (modern && method == "server/discover") {
      Write(output,Result(id,Obj("supportedVersions",new [] { ModernVersion },"capabilities",Capabilities(),"instructions",Instructions,"ttlMs",60000,"cacheScope","public"),true)); continue;
     }
     if (!modern && !initialized) { Write(output,Error(id,-32600,"Initialize the MCP connection first")); continue; }
     if (method == "tools/list") {
      if (p.ContainsKey("cursor")) { Write(output,Error(id,-32602,"Invalid pagination cursor")); continue; }
      var list = Obj("tools",Tools());
      if (modern) { list["ttlMs"] = 60000; list["cacheScope"] = "public"; }
      Write(output,Result(id,list,modern)); continue;
     }
     if (method != "tools/call") { Write(output,Error(id,-32601,"Method not found")); continue; }
     string name = Str(p,"name");
     var args = Dict(p,"arguments");
     if (!KnownTool(name)) { Write(output,Error(id,-32602,"Unknown tool")); continue; }
     if (p.ContainsKey("arguments") && args == null) { Write(output,Error(id,-32602,"Tool arguments must be an object")); continue; }
     string argumentError = ArgumentError(name,args ?? Obj());
     if (argumentError != null) {
      // SEP-1303 (2025-11-25) made tool input validation failures recoverable
      // tool errors. Preserve the older protocol-error contract when negotiated.
      if (modern || legacyVersion == LatestLegacy) Write(output,ToolResult(id,Obj("ok",false,"error",argumentError),modern,legacyVersion));
      else Write(output,Error(id,-32602,argumentError));
      continue;
     }
     RequestState work;
     lock (gate) {
      if (pending.Count >= MaxPending) { Write(output,Error(id,-32603,"Too many pending tool requests")); continue; }
      work = new RequestState(cancellation);
      pending.Add(key,work);
     }
     var previous = tail;
     string callVersion = legacyVersion;
     tail = Task.Run(async delegate {
      try {
       await previous.ConfigureAwait(false);
       var token = work.Token.Token;
       token.ThrowIfCancellationRequested();
       if (Volatile.Read(ref closing) != 0) return;
       IDictionary<string,object> data;
       try {
        data = await invoke(name,args,token).ConfigureAwait(false);
        if (data == null) data = Obj("ok",false,"error","No operation result was returned.");
       } catch (Exception e) { data = Obj("ok",false,"error",SafeError(e)); }
       Dictionary<string,object> reply;
       try { reply = ToolResult(id,data,modern,callVersion); }
       catch (ArgumentException) { reply = ToolResult(id,Obj("ok",false,"error","Result is not serializable or is too large."),modern,callVersion); }
       catch (InvalidOperationException) { reply = ToolResult(id,Obj("ok",false,"error","Result is not serializable or is too large."),modern,callVersion); }
       lock (gate) { if (!token.IsCancellationRequested) Write(output,reply); }
      } catch (OperationCanceledException) { }
      finally {
       lock (gate) { pending.Remove(key); work.Token.Dispose(); }
      }
     });
    }
   } catch (Exception e) { readFailure = e; }
   finally {
    Interlocked.Exchange(ref closing,1);
    registration.Dispose();
    lock (gate) {
     // A cancellation callback may synchronously complete a request and remove its entry.
     foreach (string key in pending.Keys.ToArray()) { RequestState state; if (pending.TryGetValue(key,out state)) state.Token.Cancel(); }
    }
   }
   await tail.ConfigureAwait(false);
   if (readFailure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(readFailure).Throw();
  }
 }
}
