// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using UpxDrop;
class UpdaterTests {
 static int passed;
 static void Check(bool condition,string message) { if(!condition) throw new Exception(message); passed++; Console.WriteLine("PASS "+message); }
 static string Json(string tag, bool prerelease, string url, string digest, bool checksum, long size) {
  var assets=new List<object>();
  assets.Add(new { name="UpxDrop.exe", browser_download_url=url, digest=digest, size=size });
  if(checksum) assets.Add(new { name="UpxDrop.exe.sha256", browser_download_url="https://github.com/Jay1023CN/upx-drop/releases/download/"+tag+"/UpxDrop.exe.sha256" });
  return new JavaScriptSerializer().Serialize(new { tag_name=tag, prerelease=prerelease, draft=false, assets=assets });
 }
 static void Rejected(string json,string message) { bool rejected=false; try { Updater.ParseRelease(json); } catch(Exception) { rejected=true; } Check(rejected,message); }
 static int Main() {
  string path=Path.GetTempFileName();
  try {
   string url="https://github.com/Jay1023CN/upx-drop/releases/download/v2027.0101.1/UpxDrop.exe";
   string digest="sha256:"+new string('a',64);
   var asset=Updater.ParseRelease(Json("v2027.0101.1",false,url,digest,false,2048));
   Check(asset.Version=="2027.0101.1" && asset.Digest==new string('a',64),"calendar release preserves leading zero, exact EXE and GitHub digest");
   Check(Updater.ParseRelease(Json("v"+Updater.CurrentVersion,false,url,digest,false,2048))==null,"equal version does not update");
   Check(Updater.ParseRelease(Json("v1.0.0",false,url,digest,false,2048))==null,"older version does not downgrade");
   Check(Updater.ParseRelease(Json("v1.5.1",false,url,digest,false,2048))==null,"last legacy stable release cannot downgrade calendar release");
   Check(Updater.ParseRelease(Json("v2026.1229.9",false,url,digest,false,2048))==null,"previous date cannot downgrade");
   Check(Updater.ParseRelease(Json("v2026.1230.2",false,url.Replace("v2027.0101.1","v2026.1230.2"),digest,false,2048)).Version=="2026.1230.2","same-day next revision accepted");
   Check(Updater.ParseRelease(Json("v2028.0229.1",false,url.Replace("v2027.0101.1","v2028.0229.1"),digest,false,2048)).Version=="2028.0229.1","valid leap day accepted");
   foreach (string invalidDateTag in new[] { "v2027.101.1", "v2027.0229.1", "v2027.1301.1", "v2027.0100.1", "v2027.0101.0", "v2027.0101.01", "v2027.0101.65535", "v10000.0101.1" })
    Rejected(Json(invalidDateTag,false,url,digest,false,2048),"invalid date release rejected: "+invalidDateTag);
   Check(Updater.ParseRelease(Json("v2027.0101.2",true,url,digest,false,2048))==null,"prereleases ignored");
   Check(Updater.ParseRelease(Json("v2027.0101.1",false,url,null,true,2048)).ChecksumUrl!=null,"checksum asset supported when API digest absent");
   Rejected(Json("v2027.0101.1",false,url,null,false,2048),"missing checksum rejected");
   Rejected(Json("v2027.0101.1",false,"https://example.com/UpxDrop.exe",digest,false,2048),"foreign download host rejected");
   Rejected(Json("v2027.0101.1",false,url.Replace("https:","http:"),digest,false,2048),"unencrypted download URL rejected");
   Rejected(Json("v2027.0101.1",false,url.Replace("v2027.0101.1","v2027.0101.2"),digest,false,2048),"different release tag asset rejected");
   Rejected(Json("v2027.0101.1",false,url+"?wrong=1",digest,false,2048),"unexpected download query rejected");
   Rejected(Json("v2027.0101.1",false,url.Replace("Jay1023CN/upx-drop","other/project"),digest,false,2048),"different repository download rejected");
   Rejected(Json("v2027.0101.1",false,url,digest,false,128*1024*1024),"oversized update rejected");
   Rejected(Json("main",false,url,digest,false,2048),"non-version tag rejected");
   foreach (string malformed in new[] { "99.0", "v99.0", "V99.0.0", "vv2027.0101.1", "v2027.0101.1.9", "99.0.0" })
    Rejected(Json(malformed,false,url,digest,false,2048),"noncanonical version rejected: " + malformed);
   var actualAssembly=System.Reflection.Assembly.GetEntryAssembly();
   string testVersion=actualAssembly.GetName().Version.ToString(3);
   Updater.VerifyExecutableVersion(actualAssembly.Location,testVersion);
   Check(true,"valid executable file and assembly versions match");
   bool wrongVersion=false; try { Updater.VerifyExecutableVersion(actualAssembly.Location,"2027.0101.1"); } catch(InvalidDataException) { wrongVersion=true; }
   Check(wrongVersion,"actual executable version mismatch rejected");
   File.WriteAllText(path,"abc");
   Check(Updater.HashFile(path)=="ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad","SHA-256 verified against known vector");
   bool tampered=false; try { Updater.ApplyAfterExit(new PendingUpdate { Path=path,Sha256=new string('0',64) }); } catch(InvalidDataException) { tampered=true; }
   Check(tampered,"tampered staged executable rejected before installation");
   Console.WriteLine(passed+" checks passed"); return 0;
  } catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
  finally { File.Delete(path); }
 }
}
