using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LocalAchievements.Services.NonSteam
{
    internal sealed class FileBatch
    {
        private static readonly object Gate = new object();
        private readonly Dictionary<string, byte[]> before = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, byte[]> changes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        internal string BackupFirst { get; set; }
        internal IEnumerable<string> Paths => changes.Keys;

        private static byte[] Load(string path)
        {
            try { return File.ReadAllBytes(path); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        internal byte[] Read(string path)
        {
            if (!before.ContainsKey(path)) before.Add(path, Load(path));
            return before[path];
        }

        private static bool Same(byte[] a, byte[] b) => a == null ? b == null : b != null && a.SequenceEqual(b);

        internal void Put(string path, byte[] bytes)
        {
            if (Same(Read(path), bytes)) changes.Remove(path);
            else changes[path] = bytes;
        }

        internal void Refresh(string path, Func<byte[], byte[], byte[]> merge)
        {
            if (!before.TryGetValue(path, out var original)) return;
            var current = Load(path);
            if (Same(original, current)) return;
            var updated = merge(original, current);
            before[path] = current;
            changes.Remove(path);
            Put(path, updated);
        }

        private static void CheckPath(string path)
        {
            for (string p = Path.GetFullPath(path); p != null; p = Path.GetDirectoryName(p))
                if ((Directory.Exists(p) || File.Exists(p)) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException(Messages.T("Changed"));
        }

        internal void Commit(Action validate, Action verify, Action update)
        {
            lock (Gate)
            {
                validate();
                foreach (var item in before)
                    Messages.Require(Same(item.Value, Load(item.Key)), "Changed");

                var undo = new Stack<Action>();
                string suffix = ".la-" + Guid.NewGuid().ToString("N") + ".bak";
                try
                {
                    foreach (var item in changes.OrderByDescending(pair => pair.Key == BackupFirst))
                    {
                        string path = item.Key;
                        CheckPath(path);
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        string temp = path + suffix + ".tmp";
                        string backup = path + suffix;
                        bool exists = before[path] != null;
                        try
                        {
                            if (item.Value != null)
                            {
                                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                                {
                                    stream.Write(item.Value, 0, item.Value.Length);
                                    stream.Flush(true);
                                }
                                Messages.Require(Same(item.Value, Load(temp)), "Changed");
                            }
                            validate();
                            Messages.Require(Same(before[path], Load(path)), "Changed");
                            if (item.Value == null) File.Move(path, backup);
                            else if (exists) File.Replace(temp, path, backup);
                            else File.Move(temp, path);
                            undo.Push(() =>
                            {
                                if (!Same(item.Value, Load(path))) throw new IOException();
                                if (!exists) File.Delete(path);
                                else if (item.Value == null) File.Move(backup, path);
                                else File.Replace(backup, path, null);
                            });
                            Messages.Require(Same(item.Value, Load(path)), "Changed");
                        }
                        finally { if (File.Exists(temp)) File.Delete(temp); }
                    }
                    validate();
                    verify();
                    update();
                }
                catch
                {
                    bool failed = false;
                    while (undo.Count > 0)
                    {
                        try { undo.Pop()(); }
                        catch (Exception) { failed = true; }
                    }
                    if (failed) throw new IOException(Messages.T("Rollback"));
                    throw;
                }
            }
        }
    }
}
