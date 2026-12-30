// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.IO;
using UpxDrop;
class UpdateFixture {
 static int Main(string[] args) {
  try {
   if(args.Length==2) {
    Updater.ApplyAfterExit(new PendingUpdate { Path=args[0], Sha256=args[1], Version="2027.0101.1" });
   } else {
#if UPDATED
    Updater.ConfirmHealthyStartup();
    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"updated.marker"),System.Diagnostics.Process.GetCurrentProcess().Id.ToString());
    System.Threading.Thread.Sleep(3000);
#elif BROKEN_STARTUP
    return 1;
#else
    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"old.marker"),"old version started");
#endif
   }
   return 0;
  } catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
 }
}
