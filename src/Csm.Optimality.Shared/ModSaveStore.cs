using System;
using System.IO;
using Csm.Optimality.Core.Persistence;

namespace Csm.Optimality.Shared
{
    /// <summary>
    /// Atomic temp-file-replace persistence helper for &lt;save&gt;\core\mods\&lt;mod-id&gt;\.
    /// </summary>
    public static class ModSaveStore
    {
        public static void WriteBytesAtomic(string folder, string fileName, byte[] data)
        {
            if (string.IsNullOrWhiteSpace(folder)) throw new ArgumentException("Folder required.", nameof(folder));
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentException("File name required.", nameof(fileName));
            if (data == null) throw new ArgumentNullException(nameof(data));

            Directory.CreateDirectory(folder);
            string targetPath = Path.Combine(folder, fileName);
            string tempPath = targetPath + ".tmp." + Guid.NewGuid().ToString("N");

            try
            {
                using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(data, 0, data.Length);
                    fs.Flush(true);
                }

                if (File.Exists(targetPath))
                {
                    try
                    {
                        File.Replace(tempPath, targetPath, null);
                    }
                    catch (PlatformNotSupportedException)
                    {
                        File.Copy(tempPath, targetPath, overwrite: true);
                        File.Delete(tempPath);
                    }
                    catch (IOException)
                    {
                        File.Copy(tempPath, targetPath, overwrite: true);
                        File.Delete(tempPath);
                    }
                }
                else
                {
                    File.Move(tempPath, targetPath);
                }
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try
                    {
                        File.Delete(tempPath);
                    }
                    catch
                    {
                        // Best-effort cleanup of temp file.
                    }
                }
            }
        }

        public static byte[]? ReadBytesOrNull(string folder, string fileName)
        {
            if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(fileName))
            {
                return null;
            }

            string targetPath = Path.Combine(folder, fileName);
            if (!File.Exists(targetPath))
            {
                return null;
            }

            return File.ReadAllBytes(targetPath);
        }

        public static void WriteSaveBlockAtomic(string folder, string fileName, KeyedSaveBlock block)
        {
            if (block == null) throw new ArgumentNullException(nameof(block));
            byte[] encoded = KeyedSaveCodec.Encode(block);
            WriteBytesAtomic(folder, fileName, encoded);
        }

        public static KeyedSaveBlock? ReadSaveBlockOrNull(
            string folder,
            string fileName,
            SaveReadMode mode = SaveReadMode.LenientProduction)
        {
            byte[]? raw = ReadBytesOrNull(folder, fileName);
            if (raw == null || raw.Length == 0)
            {
                return null;
            }

            return KeyedSaveCodec.Decode(raw, mode);
        }
    }
}
