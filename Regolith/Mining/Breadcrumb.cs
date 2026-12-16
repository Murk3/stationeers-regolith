using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Murk.Regolith.Mining
{
    /// <summary>
    /// After a native crash the BepInEx log stops a few seconds short and says nothing about what the mod was doing. With verbose
    /// logging on, this keeps the last few things the mod did around terrain and physics in BepInEx/RegolithBreadcrumb.txt, written
    /// immediately, so a crash report can say where it happened.
    /// </summary>
    internal static class Breadcrumb
    {
        private static readonly Queue<string> Recent = new Queue<string>();
        private static string _path;

        public static void Mark(string what)
        {
            if (!Settings.VerboseMachineLogging.Value) return;
            try
            {
                lock (Recent)
                {
                    Recent.Enqueue($"{DateTime.Now:HH:mm:ss.fff} [thread {Thread.CurrentThread.ManagedThreadId}] {what}");
                    while (Recent.Count > 40) Recent.Dequeue();
                    _path = _path ?? Path.Combine(BepInEx.Paths.BepInExRootPath, "RegolithBreadcrumb.txt");
                    File.WriteAllLines(_path, Recent);
                }
            }
            catch { /* a breadcrumb must never cause a problem of its own */ }
        }
    }
}
