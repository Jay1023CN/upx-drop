// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using UpxDrop;

class McpProtocolTests {
 static int passed;
 static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
 static void Check(bool condition,string label) { if (!condition) throw new Exception("FAILED: " + label); passed++; Console.WriteLine("PASS "+label); }
 static IDictionary<string,object> O(params object[] values) {
  var result = new Dictionary<string,object>();
  for (int i=0;i<values.Length;i+=2) result.Add((string)values[i],values[i+1]);
  return result;
 }
 static object V(IDictionary<string,object> d,string key) { object o; return d != null && d.TryGetValue(key,out o) ? o : null; }
 static IDictionary<string,object> D(IDictionary<string,object> d,string key) { return V(d,key) as IDictionary<string,object>; }
 static IDictionary<string,object> Req(object id,string method,IDictionary<string,object> p = null) {
  var request = O("jsonrpc","2.0","id",id,"method",method);
  if(p!=null) request["params"]=p;
  return request;
 }
 static IDictionary<string,object> Note(string method,IDictionary<string,object> p = null) {
  var request = O("jsonrpc","2.0","method",method);
  if(p!=null) request["params"]=p;
  return request;
 }
 static IDictionary<string,object> Meta(string version = "2026-07-28",bool caps=true) {
  var meta=O("io.modelcontextprotocol/protocolVersion",version);
  if(caps) meta["io.modelcontextprotocol/clientCapabilities"]=O();
  return meta;
 }
 static IDictionary<string,object> Call(object id,string name,IDictionary<string,object> args) { return Req(id,"tools/call",O("name",name,"arguments",args)); }
 sealed class FeedReader : TextReader {
  readonly BlockingCollection<string> lines = new BlockingCollection<string>();
  string current; int at;
  public void Feed(string line) { lines.Add(line+"\n"); }
  public void End() { lines.CompleteAdding(); }
  public override Task<int> ReadAsync(char[] buffer,int index,int count) {
   return Task.Run(delegate {
    if (current==null || at==current.Length) {
     try { current=lines.Take(); at=0; } catch(InvalidOperationException) { return 0; }
    }
    int n=Math.Min(count,current.Length-at);
    current.CopyTo(at,buffer,index,n); at+=n; return n;
   });
  }
 }
 sealed class CaptureWriter : StringWriter {
  public readonly BlockingCollection<string> Lines = new BlockingCollection<string>();
  public override void WriteLine(string value) { Lines.Add(value); }
  public override void Flush() { }
 }
 sealed class Harness : IDisposable {
  readonly FeedReader reader=new FeedReader();
  readonly CaptureWriter writer=new CaptureWriter();
  readonly CancellationTokenSource cancellation=new CancellationTokenSource();
  readonly Task server;
  public readonly ManualResetEventSlim SlowStarted=new ManualResetEventSlim(false), SlowCancelled=new ManualResetEventSlim(false);
  public int Invocations;
  public Harness() {
   var mcp=new McpServer(InvokeAsync,"1.5.0");
   server=Task.Run(() => mcp.RunAsync(reader,writer,cancellation.Token));
  }
  async Task<IDictionary<string,object>> InvokeAsync(string name,IDictionary<string,object> args,CancellationToken token) {
   Interlocked.Increment(ref Invocations);
   string path=(string)args["input"];
   if(path=="slow") {
    SlowStarted.Set();
    try { await Task.Delay(Timeout.Infinite,token); }
    finally { SlowCancelled.Set(); }
   }
   if(path=="throw") throw new IOException("private-path-must-not-escape");
   if(path=="failure") return O("ok",false,"error","Operation rejected");
   return O("ok",true,"tool",name,"input",path,"createdOutput",false);
  }
  public void Send(IDictionary<string,object> request) { SendRaw(Json.Serialize(request)); }
  public void SendRaw(string line) { reader.Feed(line); }
  public IDictionary<string,object> Read() {
   string line;
   if(!writer.Lines.TryTake(out line,5000)) throw new Exception("Timed out waiting for MCP JSON-RPC response.");
   return Json.DeserializeObject(line) as IDictionary<string,object>;
  }
  public bool NoResponse() { string line; if(writer.Lines.TryTake(out line,150)) throw new Exception("Unexpected output: "+line); return true; }
  public void Dispose() {
   reader.End();
   if(!server.Wait(5000)) { cancellation.Cancel(); throw new Exception("Server failed to exit after EOF"); }
   cancellation.Dispose();
  }
 }
 static void IsError(IDictionary<string,object> response,int code,string label) {
  var error=D(response,"error");
  Check(error!=null && Convert.ToInt32(V(error,"code"))==code,label);
 }
 static void IsToolError(IDictionary<string,object> response,object id,string message,bool structured,bool modern,string label) {
  var result=D(response,"result");
  var content=V(result,"content") as object[];
  var text=content == null || content.Length != 1 ? null : V(content[0] as IDictionary<string,object>,"text") as string;
  var data=text == null ? null : Json.DeserializeObject(text) as IDictionary<string,object>;
  Check(Equals(V(response,"id"),id) && !response.ContainsKey("error") && Equals(V(result,"isError"),true) &&
    Equals(V(data,"ok"),false) && Equals(V(data,"error"),message) &&
    (structured ? Equals(V(D(result,"structuredContent"),"error"),message) : !result.ContainsKey("structuredContent")) &&
    (!modern || (Equals(V(result,"resultType"),"complete") && D(D(result,"_meta"),"io.modelcontextprotocol/serverInfo")!=null)),label);
 }
 static void IsArgumentError(IDictionary<string,object> response,object id,string message,string version,string label) {
  bool modern=version=="2026-07-28";
  if(modern || version=="2025-11-25") IsToolError(response,id,message,true,modern,label);
  else {
   var error=D(response,"error");
   Check(Equals(V(response,"id"),id) && !response.ContainsKey("result") &&
     error!=null && Convert.ToInt32(V(error,"code"))==-32602 && Equals(V(error,"message"),message),label);
  }
 }
 static void Init(Harness h,string version) {
  h.Send(Req(1,"initialize",O("protocolVersion",version,"capabilities",O(),"clientInfo",O("name","test","version","1"))));
  var result=D(h.Read(),"result");
  Check((string)V(result,"protocolVersion")==version && D(result,"capabilities").ContainsKey("tools"),"legacy initialize "+version);
  h.Send(Note("notifications/initialized"));
 }
 static void Legacy() {
  using(var h=new Harness()) {
   h.Send(Call(0,"upx_inspect",O("input","hello.exe"))); IsError(h.Read(),-32600,"tool call before initialize is rejected");
   Init(h,"2025-11-25");
   h.Send(Req(2,"tools/list"));
   var tools=V(D(h.Read(),"result"),"tools") as object[];
   Check(tools!=null && tools.Length==4,"four tool definitions");
   foreach(var tool in tools.Cast<IDictionary<string,object>>()) {
    Check(Equals(V(D(tool,"inputSchema"),"additionalProperties"),false),"closed input schema for "+V(tool,"name"));
   }
   h.Send(Call("c","upx_plan",O("input","folder\\例子.exe","output","out.exe","operation","compress","preset","fast")));
   var response=h.Read();
   Check(Equals(V(response,"id"),"c") && Equals(V(D(D(response,"result"),"structuredContent"),"input"),"folder\\例子.exe"),"Unicode and string ID round-trip");
   Check(Equals(V(D(response,"result"),"isError"),false),"successful tool result");
   int before=h.Invocations;
   h.Send(Note("tools/call",O("name","upx_inspect","arguments",O("input","not-called"))));
   h.Send(Req(3,"ping")); Check(D(h.Read(),"result")!=null && h.Invocations==before,"notifications never invoke tools or reply");
   h.Send(Call(4,"upx_inspect",O("input","test.exe","extra",true))); IsToolError(h.Read(),4,"Tool arguments must be strings.",true,false,"unknown non-string tool argument rejected as tool error");
   h.Send(Call(5,"shell_exec",O("input","test"))); IsError(h.Read(),-32602,"unknown tool rejected");
   h.Send(Call(6,"upx_plan",O("input","test.exe","output","out.exe","operation","decompress","preset","best"))); IsToolError(h.Read(),6,"Decompression does not take a compression preset. Remove preset.",true,false,"decompression plan rejects compression preset as tool error");
   Check(h.Invocations==before,"malformed and unknown tools never invoked");
   h.Send(Call(7,"upx_inspect",O("input","throw")));
   response=h.Read(); Check(Equals(V(D(response,"result"),"isError"),true) && !Json.Serialize(response).Contains("private-path"),"tool failure is sanitized");
   h.Send(Call(8,"upx_inspect",O("input","failure")));
   Check(Equals(V(D(h.Read(),"result"),"isError"),true),"structured operation failure is an MCP tool error");
   h.SendRaw("{"); IsError(h.Read(),-32700,"malformed JSON parse error");
   h.SendRaw("\ufeff"+Json.Serialize(Req(9,"ping"))); IsError(h.Read(),-32700,"BOM within stream rejected");
   h.SendRaw("{'jsonrpc':'2.0','id':9,'method':'ping'}"); IsError(h.Read(),-32700,"non-JSON literal syntax rejected");
   h.SendRaw("{\"jsonrpc\":\"2.0\",\"id\":9,\"method\":\"ping\",\"method\":\"tools/call\"}"); IsError(h.Read(),-32700,"duplicate member rejected");
   h.SendRaw(new string('x',66000)); IsError(h.Read(),-32700,"oversized line rejected");
   h.SendRaw("[]"); IsError(h.Read(),-32600,"JSON-RPC batch unsupported");
   h.Send(Req(1.5,"ping")); IsError(h.Read(),-32600,"non-integer request ID rejected");
   h.Send(Req(11,"ping")); Check(Equals(V(h.Read(),"id"),11),"server recovers after malformed and oversized input");
   h.Send(Call(12,"upx_inspect",O("input","slow")));
   Check(h.SlowStarted.Wait(3000),"slow call starts");
   h.Send(Call(12,"upx_inspect",O("input","duplicate"))); IsError(h.Read(),-32600,"duplicate outstanding ID rejected");
   h.Send(Note("notifications/cancelled",O("requestId",12)));
   Check(h.SlowCancelled.Wait(3000),"cancellation interrupts running tool");
   h.Send(Req(13,"ping")); Check(Equals(V(h.Read(),"id"),13) && h.NoResponse(),"cancelled request produces no response");
   h.Send(Call(14,"upx_inspect",O("input","recover")));
   Check(Equals(V(D(h.Read(),"result"),"isError"),false),"calls continue after cancellation");
  }
  using(var h=new Harness()) {
   Init(h,"2024-11-05");
   h.Send(Call(20,"upx_inspect",O("input","test.exe")));
   var result=D(h.Read(),"result");
   Check(!result.ContainsKey("structuredContent") && V(result,"content")!=null,"legacy text-only compatibility");
   h.Send(Call(21,"upx_inspect",O("input","slow"))); Check(h.SlowStarted.Wait(3000),"EOF test starts call");
  }
 }
 static void Modern() {
  using(var h=new Harness()) {
   h.Send(Req(1,"server/discover",O("_meta",Meta())));
   var result=D(h.Read(),"result");
   Check(Equals(V(result,"resultType"),"complete") && ((object[])V(result,"supportedVersions")).Cast<string>().Contains("2026-07-28") && D(result,"capabilities").ContainsKey("tools") && V(result,"ttlMs")!=null && V(result,"cacheScope")!=null,"modern discovery without initialize");
   Check(D(D(result,"_meta"),"io.modelcontextprotocol/serverInfo").ContainsKey("version"),"modern response identifies server");
   h.Send(Req(2,"tools/list",O("_meta",Meta("1900-01-01")))); IsError(h.Read(),-32022,"unknown modern version");
   h.Send(Req(3,"server/discover",O("_meta",Meta("2026-07-28",false)))); IsError(h.Read(),-32602,"missing required metadata");
   var ambiguous=Req("ambiguous","server/discover",O("_meta",false)); ambiguous["_meta"]=Meta(); h.Send(ambiguous); IsError(h.Read(),-32602,"ambiguous metadata locations rejected");
   h.Send(Req(4,"tools/list",O("_meta",Meta())));
   result=D(h.Read(),"result"); Check(((object[])V(result,"tools")).Length==4 && V(result,"ttlMs")!=null && V(result,"cacheScope")!=null,"modern tool list metadata");
   h.Send(Req("cursor","tools/list",O("_meta",Meta(),"cursor","unknown"))); IsError(h.Read(),-32602,"unknown pagination cursor rejected");
   var call=Call("modern","upx_inspect",O("input","file.dll"));
   call["_meta"]=Meta();
   h.Send(call); result=D(h.Read(),"result");
   Check(Equals(V(result,"resultType"),"complete") && Equals(V(result,"isError"),false) && Equals(V(D(result,"structuredContent"),"input"),"file.dll"),"modern tool call stateless and structured");
   h.Send(Req(5,"no/such/method",O("_meta",Meta()))); IsError(h.Read(),-32601,"unknown modern method");
   h.Send(Note("tools/call",O("name","upx_inspect","arguments",O("input","not-called"),"_meta",Meta())));
   h.Send(Req(6,"ping",O("_meta",Meta()))); Check(Equals(V(h.Read(),"id"),6) && h.Invocations==1,"modern tool notification never invokes");
  }
 }
 static void InputValidation() {
  foreach(string version in new [] {"2024-11-05","2025-03-26","2025-06-18","2025-11-25","2026-07-28"}) {
   using(var h=new Harness()) {
    bool modern=version=="2026-07-28";
    if(!modern) Init(h,version);
    Func<IDictionary<string,object>,IDictionary<string,object>> send = request => {
     if(modern) request["_meta"]=Meta();
     h.Send(request); return h.Read();
    };
    var tools=(object[])V(D(send(Req("list","tools/list")),"result"),"tools");
    var plan=tools.Cast<IDictionary<string,object>>().Single(t => Equals(V(t,"name"),"upx_plan"));
    var schema=D(plan,"inputSchema");
    var not=D(schema,"not");
    Check(((object[])V(not,"required")).Cast<string>().SequenceEqual(new [] {"operation","preset"}) &&
      ((object[])V(D(D(not,"properties"),"operation"),"enum")).Cast<string>().SequenceEqual(new [] {"decompress"}),
      "plan schema disallows decompress+preset "+version);
    var pattern=V(D(D(schema,"properties"),"input"),"pattern") as string;
    var pathRegex=new Regex(pattern);
    // Compare every BMP code unit against the runtime definition. This also
    // catches NEL/BOM differences between ECMAScript and other regex engines.
    Check(Enumerable.Range(0,65536).All(i => pathRegex.IsMatch(new string((char)i,1)) == !Char.IsWhiteSpace((char)i)),
      "path schema matches runtime whitespace definition "+version);
    IsArgumentError(send(Call("empty","upx_inspect",O("input","  "))),"empty","Provide a nonempty input file path.",version,"missing/blank input "+version);
    IsArgumentError(send(Call("nel","upx_inspect",O("input","\u0085"))),"nel","Provide a nonempty input file path.",version,"NEL-only input rejected "+version);
    IsArgumentError(send(Call("unicode-blank","upx_compress",O("input","test.exe","output","\u00A0\u2003\u3000"))),"unicode-blank","Provide a nonempty output file path.",version,"Unicode-space-only output rejected "+version);
    // BOM-like code point isn't whitespace to .NET. It is valid at this
    // validation layer, not a guarantee the real local path will exist.
    var bomResult=D(send(Call("bom","upx_inspect",O("input","\uFEFF"))),"result");
    Check(Equals(V(bomResult,"isError"),false) && h.Invocations==1,"BOM-like input reaches delegate "+version);
    IsArgumentError(send(Call("extra","upx_inspect",O("input","test.exe","extra","x"))),"extra","Unknown tool argument. Use only arguments in the tool schema.",version,"unknown argument "+version);
    IsArgumentError(send(Call("missing","upx_compress",O("input","test.exe"))),"missing","Provide a nonempty output file path.",version,"missing output "+version);
    IsArgumentError(send(Call("operation","upx_plan",O("input","test.exe","output","out.exe","operation","test"))),"operation","Operation must be compress or decompress.",version,"wrong operation "+version);
    IsArgumentError(send(Call("preset","upx_compress",O("input","test.exe","output","out.exe","preset","ultra"))),"preset","Preset must be fast, balanced or best.",version,"bad preset "+version);
    IsArgumentError(send(Call("decomp","upx_plan",O("input","test.exe","output","out.exe","operation","decompress","preset","best"))),"decomp","Decompression does not take a compression preset. Remove preset.",version,"decompress preset "+version);
    IsArgumentError(send(Req("omitted","tools/call",O("name","upx_inspect"))),"omitted","Provide a nonempty input file path.",version,"optional arguments omitted "+version);
    IsError(send(Req("array","tools/call",O("name","upx_inspect","arguments",new object[] {}))),-32602,"invalid arguments envelope "+version);
    IsError(send(Call("unknown","upx_unknown",O("input","test.exe"))),-32602,"unknown tool protocol error "+version);
    Check(h.Invocations==1,"invalid tools never execute "+version);
    // Correct just the rejected parameter and retry; exactly one operation executes.
    var result=D(send(Call("retry","upx_plan",O("input","test.exe","output","out.exe","operation","decompress"))),"result");
    Check(Equals(V(result,"isError"),false) && h.Invocations==2 &&
      (modern || string.CompareOrdinal(version,"2025-06-18")>=0 ? D(result,"structuredContent")!=null : !result.ContainsKey("structuredContent")),
      "corrected retry works "+version);
   }
  }
  using(var h=new Harness()) {
   h.Send(Req("fallback","initialize",O("protocolVersion","1900-01-01","capabilities",O(),"clientInfo",O("name","test","version","1"))));
   Check(Equals(V(D(h.Read(),"result"),"protocolVersion"),"2025-11-25"),"unknown version negotiates latest legacy");
   h.Send(Note("notifications/initialized"));
   h.Send(Call("fallback-invalid","upx_inspect",O("input"," ")));
   IsArgumentError(h.Read(),"fallback-invalid","Provide a nonempty input file path.","2025-11-25","negotiated legacy version determines validation reply");
   Check(h.Invocations==0,"fallback invalid tool never invokes");
  }
  using(var h=new Harness()) {
   Init(h,"2024-11-05");
   var modernCall=Call("modern-invalid","upx_inspect",O("input"," "));
   modernCall["_meta"]=Meta();
   h.Send(modernCall); IsArgumentError(h.Read(),"modern-invalid","Provide a nonempty input file path.","2026-07-28","explicit modern metadata determines validation reply");
   h.Send(Call("old-invalid","upx_inspect",O("input"," ")));
   IsArgumentError(h.Read(),"old-invalid","Provide a nonempty input file path.","2024-11-05","negotiated legacy behavior unchanged after modern request");
   Check(h.Invocations==0,"mixed validation never invokes");
  }
 }
 static void Capacity() {
  var h = new Harness();
  using(h) {
   Init(h,"2025-11-25");
   h.Send(Call("hold","upx_inspect",O("input","slow"))); Check(h.SlowStarted.Wait(3000),"capacity test active tool");
   for(int i=0;i<7;i++) h.Send(Call("queued"+i,"upx_inspect",O("input","queued"+i)));
   h.Send(Call("overflow","upx_inspect",O("input","overflow")));
   var response=h.Read();
   Check(Equals(V(response,"id"),"overflow") && D(response,"error")!=null,"pending tool requests bounded");
   Check(h.Invocations==1,"tool work is serialized");
  }
  Check(h.Invocations==1 && h.SlowCancelled.IsSet,"EOF cancels pending work without executing queued tools");
 }
 static int Main() {
  try { Legacy(); Modern(); Capacity(); InputValidation(); Console.WriteLine(passed+" MCP protocol checks passed"); return 0; }
  catch(Exception e) { Console.Error.WriteLine(e); return 1; }
 }
}
