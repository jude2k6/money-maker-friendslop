using System;
using System.IO;
using System.Runtime.InteropServices;
using Downhill.Rules.Garage;

namespace Downhill.Rules.Run
{
    /// <summary>
    /// The one saved run on this machine, and a copy of the one before it in case the file is ever damaged. Nothing
    /// here throws. A file that can't be read is never written over: it is moved aside, as it may be from a newer
    /// version. The files hold the players' tokens, so only their owner may read them.
    /// </summary>
    public sealed class RunSaveFile
    {
        /// <summary>What was found.</summary>
        public sealed class Found
        {
            /// <summary>The run to go on with, or null.</summary>
            public SavedRun saved;
            /// <summary>What is wrong with the newest file, as a sentence for the player, or empty.</summary>
            public string problem = "";
            /// <summary>There is something here that a new run would replace, whether or not it can be read.</summary>
            public bool Any => saved != null || problem.Length > 0;
        }

        readonly GarageConfig prices;

        public RunSaveFile(string path, GarageConfig prices = null)
        {
            Path = path;
            this.prices = prices;
        }

        public string Path { get; }
        /// <summary>The save before the last.</summary>
        public string BackupPath => Path + ".bak";
        /// <summary>Where a file that couldn't be read goes when there is a new one to save.</summary>
        public string AsidePath => Path + ".unreadable";
        string TempPath => Path + ".tmp";

        /// <summary>Reads the save, or its backup if there is something wrong with it. Changes nothing.</summary>
        public Found Look()
        {
            var found = new Found();
            string problem = Read(Path, out found.saved);
            if (problem == null || found.saved != null) // none, or a good one
            {
                // Moving the old one out of the way and the new one in is two steps, and it may have stopped between them.
                if (problem == null) Read(BackupPath, out found.saved);
                return found;
            }
            Read(BackupPath, out found.saved);
            found.problem = $"The saved run {problem} The file has been left as it is. "
                + (found.saved != null ? "There is a copy of the save before it, which you can go on with instead." : "There is no older copy that can be used.");
            return found;
        }

        /// <summary>Null if there is no such file, empty if it is fine, or else what is wrong with it.</summary>
        string Read(string path, out SavedRun saved)
        {
            saved = null;
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists) return Directory.Exists(path) ? "can't be opened." : null;
                if (file.Length > RunSave.MostBytes) return RunSave.Problem(RunSave.Result.Damaged);
                return RunSave.Problem(RunSave.Read(File.ReadAllBytes(path), out saved, prices: prices));
            }
            catch (Exception e) when (IsFileTrouble(e)) { return "can't be opened."; }
        }

        /// <summary>
        /// Saves beside the old file and then swaps it in, so there is a whole one at every moment. The old one becomes the backup.
        /// </summary>
        /// <returns>What went wrong, or null.</returns>
        public string Write(byte[] file)
        {
            // Better to keep the last good one than to replace it with something that won't load.
            if (RunSave.Read(file, out _, prices: prices) != RunSave.Result.Ok) return "it wouldn't load again";
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
                using (var stream = new FileStream(TempPath, FileMode.Create, FileAccess.Write))
                {
                    KeepPrivate(TempPath); // while it is still empty
                    stream.Write(file, 0, file.Length);
                    stream.Flush(true);
                }
                string old = Read(Path, out var before);
                if (before != null) File.Replace(TempPath, Path, BackupPath);
                else
                {
                    if (old != null)
                    {
                        // Not into the backup, which may be the only good one.
                        if (File.Exists(AsidePath)) File.Delete(AsidePath);
                        File.Move(Path, AsidePath);
                    }
                    File.Move(TempPath, Path);
                }
                return null;
            }
            catch (Exception e) when (IsFileTrouble(e)) { return e.Message; }
        }

        /// <summary>The run is over, so there is nothing left to go on with. What was moved aside stays.</summary>
        /// <returns>What went wrong, or null.</returns>
        public string Delete()
        {
            try
            {
                // The newest last, or stopping between them would bring an older one back.
                foreach (string path in new[] { TempPath, BackupPath, Path }) if (File.Exists(path)) File.Delete(path);
                return null;
            }
            catch (Exception e) when (IsFileTrouble(e)) { return e.Message; }
        }

        static bool IsFileTrouble(Exception e) =>
            e is IOException || e is UnauthorizedAccessException || e is NotSupportedException || e is System.Security.SecurityException;

        /// <summary>Only for whoever runs the game. Windows already keeps the folder to them.</summary>
        static void KeepPrivate(string path)
        {
            if (System.IO.Path.DirectorySeparatorChar != '/') return;
            try { chmod(path, 0x180); } // 0600
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException) { }
        }

        [DllImport("libc.so.6", SetLastError = true)] // as in Evdev, plain "libc" may be a linker script
        static extern int chmod([MarshalAs(UnmanagedType.LPStr)] string path, uint mode);
    }
}
