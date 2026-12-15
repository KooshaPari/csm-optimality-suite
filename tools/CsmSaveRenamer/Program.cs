using System;
using System.IO;
using System.Linq;
using MemoryPack;
namespace Csm.SaveRenamer
{
    /// <summary>
    /// Wire-exact MemoryPack schema mirror of Assembly-CSharp.dll's global::SaveInfo
    /// (verified against Citystate Metropolis Early Access v1.1: 9 fields in declaration order).
    /// </summary>
    [MemoryPackable]
    public partial class SaveInfoRecord
    {
        public string? cityName;
        public string? saveName;
        public long saveUtcTicks;
        public int population;
        public bool isAutoSave;
        public double gdpPerCapita;
        public int saveVersion;
        public string[]? mods;
        public int totalMonths;
    }
    internal static class Program
    {
        public static int Main(string[] args)
        {
            if (args.Length == 0)
            {
                PrintUsage();
                return 2;
            }
            string cmd = args[0];
            try
            {
                if (string.Equals(cmd, "--inspect", StringComparison.OrdinalIgnoreCase))
                {
                    if (args.Length < 2)
                    {
                        Console.Error.WriteLine("Missing path for --inspect.");
                        return 2;
                    }
                    return RunInspect(args[1], verifyRoundtrip: false);
                }
                if (string.Equals(cmd, "--verify-roundtrip", StringComparison.OrdinalIgnoreCase))
                {
                    if (args.Length < 2)
                    {
                        Console.Error.WriteLine("Missing path for --verify-roundtrip.");
                        return 2;
                    }
                    return RunInspect(args[1], verifyRoundtrip: true);
                }
                if (string.Equals(cmd, "--rename", StringComparison.OrdinalIgnoreCase))
                {
                    if (args.Length < 3)
                    {
                        Console.Error.WriteLine("Missing <saveInfoPath> <newCityName> for --rename.");
                        return 2;
                    }
                    return RunRename(args[1], args[2]);
                }
                if (args.Length >= 2 && !cmd.StartsWith("-", StringComparison.Ordinal))
                {
                    return RunRename(args[0], args[1]);
                }
                PrintUsage();
                return 2;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("ERROR: " + ex);
                return 1;
            }
        }
        private static int RunInspect(string path, bool verifyRoundtrip)
        {
            if (!File.Exists(path))
            {
                Console.Error.WriteLine("File not found: " + path);
                return 3;
            }
            byte[] originalBytes = File.ReadAllBytes(path);
            SaveInfoRecord? info = MemoryPackSerializer.Deserialize<SaveInfoRecord>(originalBytes);
            if (info == null)
            {
                Console.Error.WriteLine("Deserialized null SaveInfo from: " + path);
                return 4;
            }
            string roundtripTag = string.Empty;
            if (verifyRoundtrip)
            {
                byte[] reserialized = MemoryPackSerializer.Serialize(info);
                bool exactMatch = originalBytes.AsSpan().SequenceEqual(reserialized);
                if (!exactMatch)
                {
                    Console.Error.WriteLine(
                        $"ROUNDTRIP MISMATCH for {path}: original={originalBytes.Length}B, reserialized={reserialized.Length}B");
                    return 7;
                }
                roundtripTag = " | roundtrip=BYTE_EXACT";
            }
            int modCount = info.mods?.Length ?? 0;
            Console.WriteLine(
                $"INSPECT: {path} | cityName='{info.cityName}' | saveName='{info.saveName}'"
                + $" | pop={info.population} | auto={info.isAutoSave} | gdp={info.gdpPerCapita:F2}"
                + $" | saveVer={info.saveVersion} | months={info.totalMonths} | mods={modCount}"
                + $" | bytes={originalBytes.Length}{roundtripTag}");
            return 0;
        }
        private static int RunRename(string path, string newCityName)
        {
            if (string.IsNullOrWhiteSpace(newCityName))
            {
                Console.Error.WriteLine("Target cityName must not be empty.");
                return 2;
            }
            if (!File.Exists(path))
            {
                Console.Error.WriteLine("File not found: " + path);
                return 3;
            }
            byte[] originalBytes = File.ReadAllBytes(path);
            SaveInfoRecord? original = MemoryPackSerializer.Deserialize<SaveInfoRecord>(originalBytes);
            if (original == null)
            {
                Console.Error.WriteLine("Deserialized null SaveInfo from: " + path);
                return 4;
            }
            // Sanity-verify lossless roundtrip before mutating cityName
            byte[] baselineRoundtrip = MemoryPackSerializer.Serialize(original);
            if (!originalBytes.AsSpan().SequenceEqual(baselineRoundtrip))
            {
                Console.Error.WriteLine(
                    $"Refusing to rewrite {path}: baseline MemoryPack roundtrip was not byte-exact ({originalBytes.Length}B vs {baselineRoundtrip.Length}B).");
                return 7;
            }
            string oldCityName = original.cityName ?? string.Empty;
            string expectedSaveName = original.saveName ?? string.Empty;
            long expectedUtcTicks = original.saveUtcTicks;
            int expectedPop = original.population;
            bool expectedAuto = original.isAutoSave;
            double expectedGdp = original.gdpPerCapita;
            int expectedVersion = original.saveVersion;
            int expectedMonths = original.totalMonths;
            string[]? expectedMods = original.mods?.ToArray();
            original.cityName = newCityName;
            byte[] updatedBytes = MemoryPackSerializer.Serialize(original);
            string tempPath = path + ".tmp." + Guid.NewGuid().ToString("N");
            File.WriteAllBytes(tempPath, updatedBytes);
            File.Move(tempPath, path, overwrite: true);
            // Re-read from disk to confirm lossless rename
            byte[] verifyBytes = File.ReadAllBytes(path);
            SaveInfoRecord? verified = MemoryPackSerializer.Deserialize<SaveInfoRecord>(verifyBytes);
            if (verified == null)
            {
                Console.Error.WriteLine("Verification failed: deserialized null after write.");
                return 5;
            }
            bool modsEqual = (expectedMods == null && verified.mods == null)
                || (expectedMods != null && verified.mods != null && expectedMods.SequenceEqual(verified.mods));
            if (!string.Equals(verified.cityName, newCityName, StringComparison.Ordinal)
                || !string.Equals(verified.saveName ?? string.Empty, expectedSaveName, StringComparison.Ordinal)
                || verified.saveUtcTicks != expectedUtcTicks
                || verified.population != expectedPop
                || verified.isAutoSave != expectedAuto
                || BitConverter.DoubleToInt64Bits(verified.gdpPerCapita) != BitConverter.DoubleToInt64Bits(expectedGdp)
                || verified.saveVersion != expectedVersion
                || verified.totalMonths != expectedMonths
                || !modsEqual)
            {
                Console.Error.WriteLine("Verification mismatch after roundtrip for: " + path);
                return 6;
            }
            Console.WriteLine(
                $"RENAMED: {path} | cityName: '{oldCityName}' -> '{verified.cityName}'"
                + $" | saveName='{verified.saveName}' | pop={verified.population}"
                + $" | months={verified.totalMonths} | saveVer={verified.saveVersion}"
                + $" | mods={verified.mods?.Length ?? 0} | bytes={originalBytes.Length}->{verifyBytes.Length}");
            return 0;
        }
        private static void PrintUsage()
        {
            Console.WriteLine("Usage:");
            Console.WriteLine("  CsmSaveRenamer --inspect <saveInfo.csm>");
            Console.WriteLine("  CsmSaveRenamer --verify-roundtrip <saveInfo.csm>");
            Console.WriteLine("  CsmSaveRenamer --rename <saveInfo.csm> <newCityName>");
        }
    }
}
