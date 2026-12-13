using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Wsii.Civis.Core;

namespace Csm.CivisMetropolis.Mod.Adapters
{
    /// <summary>
    /// Pure-BCL deterministic binary IKeyedWriter backing CivisWorldState.Save(IKeyedWriter).
    /// Writes a magic header ("CIVISBIN" + format version 1) followed by little-endian UTF-8 keyed values.
    /// </summary>
    public sealed class BinaryKeyedWriter : IKeyedWriter, IDisposable
    {
        public const int FormatVersion = 1;
        internal static readonly byte[] MagicBytes = Encoding.ASCII.GetBytes("CIVISBIN");

        private readonly MemoryStream _stream;
        private readonly BinaryWriter _writer;
        private bool _disposed;

        public BinaryKeyedWriter()
        {
            _stream = new MemoryStream(8192);
            _writer = new BinaryWriter(_stream, Encoding.UTF8, leaveOpen: true);
            _writer.Write(MagicBytes);
            _writer.Write(FormatVersion);
        }

        public void Write(bool value) => _writer.Write(value);
        public void Write(byte value) => _writer.Write(value);
        public void Write(int value) => _writer.Write(value);
        public void Write(uint value) => _writer.Write(value);
        public void Write(long value) => _writer.Write(value);
        public void Write(float value) => _writer.Write(value);

        public void Write(string value)
        {
            _writer.Write(value ?? string.Empty);
        }

        public byte[] ToArray()
        {
            _writer.Flush();
            return _stream.ToArray();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _writer.Dispose();
            _stream.Dispose();
        }
    }

    /// <summary>
    /// Pure-BCL deterministic binary IKeyedReader backing CivisWorldState.Load(IKeyedReader).
    /// </summary>
    public sealed class BinaryKeyedReader : IKeyedReader, IDisposable
    {
        private readonly MemoryStream _stream;
        private readonly BinaryReader _reader;
        private bool _disposed;

        public int ContainerVersion { get; }

        public BinaryKeyedReader(byte[] payload)
        {
            if (payload == null)
            {
                throw new ArgumentNullException(nameof(payload));
            }

            if (payload.Length < BinaryKeyedWriter.MagicBytes.Length + sizeof(int))
            {
                throw new InvalidDataException("Civis binary save payload is truncated.");
            }

            _stream = new MemoryStream(payload, writable: false);
            _reader = new BinaryReader(_stream, Encoding.UTF8, leaveOpen: true);

            byte[] magic = _reader.ReadBytes(BinaryKeyedWriter.MagicBytes.Length);
            for (int i = 0; i < BinaryKeyedWriter.MagicBytes.Length; i++)
            {
                if (magic[i] != BinaryKeyedWriter.MagicBytes[i])
                {
                    throw new InvalidDataException("Invalid Civis binary save magic header.");
                }
            }

            ContainerVersion = _reader.ReadInt32();
            if (ContainerVersion != BinaryKeyedWriter.FormatVersion)
            {
                throw new InvalidDataException("Unsupported Civis binary container version: " + ContainerVersion);
            }
        }

        public void Read(out bool value) => value = _reader.ReadBoolean();
        public void Read(out byte value) => value = _reader.ReadByte();
        public void Read(out int value) => value = _reader.ReadInt32();
        public void Read(out uint value) => value = _reader.ReadUInt32();
        public void Read(out long value) => value = _reader.ReadInt64();
        public void Read(out float value) => value = _reader.ReadSingle();
        public void Read(out string value) => value = _reader.ReadString();

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _reader.Dispose();
            _stream.Dispose();
        }
    }

    /// <summary>
    /// Atomic save/load persistence for CivisWorldState into &lt;save&gt;\core\mods\&lt;mod-id&gt;\civis-world.bin.
    /// Zero Unity references so unit tests exercise the exact production serializer and atomic temp-file-replace path.
    /// </summary>
    public static class CivisWorldPersistence
    {
        public const string DefaultSaveFileName = "civis-world.bin";

        public static byte[] SerializeWorld(CivisWorldState world)
        {
            if (world == null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            using (var writer = new BinaryKeyedWriter())
            {
                world.Save(writer);
                return writer.ToArray();
            }
        }

        public static CivisWorldState DeserializeWorld(byte[] data, bool strictTagCheck = false)
        {
            if (data == null || data.Length == 0)
            {
                throw new InvalidDataException("Civis save buffer is empty.");
            }

            bool prevTag = KeyedCodec.StrictTagMismatch;
            bool prevUnknown = KeyedCodec.StrictUnknownKeys;
            try
            {
                KeyedCodec.StrictTagMismatch = strictTagCheck;
                KeyedCodec.StrictUnknownKeys = strictTagCheck;

                using (var reader = new BinaryKeyedReader(data))
                {
                    return CivisWorldState.Load(reader);
                }
            }
            finally
            {
                KeyedCodec.StrictTagMismatch = prevTag;
                KeyedCodec.StrictUnknownKeys = prevUnknown;
            }
        }

        public static void SaveWorldAtomic(string folder, CivisWorldState world, string fileName = DefaultSaveFileName)
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                throw new ArgumentException("Save folder path is required.", nameof(folder));
            }

            if (string.IsNullOrWhiteSpace(fileName))
            {
                throw new ArgumentException("Save file name is required.", nameof(fileName));
            }

            byte[] bytes = SerializeWorld(world);
            WriteBytesAtomic(folder, fileName, bytes);
        }

        public static CivisWorldState? LoadWorldOrNull(
            string folder,
            string fileName = DefaultSaveFileName,
            bool strictTagCheck = false)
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

            byte[] raw = File.ReadAllBytes(targetPath);
            if (raw.Length == 0)
            {
                return null;
            }

            return DeserializeWorld(raw, strictTagCheck);
        }

        public static void WriteBytesAtomic(string folder, string fileName, byte[] data)
        {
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
    }

    /// <summary>
    /// Host-neutral ITerrainWorldSize scaling dynamically from vanilla 8.192 km (16x16 tiles)
    /// up to Meridian 27.648 km (54x54 tiles) — never hardcoding 8192m extents.
    /// </summary>
    public sealed class DynamicTerrainWorldSize : ITerrainWorldSize
    {
        public const float VanillaWorldMeters = 8192f;
        public const float MeridianWorldMeters = 27648f;
        public const float StandardTileMeters = 512f;

        public float WidthMeters { get; }
        public float DepthMeters { get; }
        public float TileSizeMeters { get; }
        public int Width { get; }
        public int Height { get; }
        public bool IsMeridianScale => WidthMeters > 8200f || DepthMeters > 8200f || Width > 16 || Height > 16;

        public DynamicTerrainWorldSize(float widthMeters, float depthMeters, float tileSizeMeters = StandardTileMeters)
        {
            WidthMeters = widthMeters > 512f ? widthMeters : VanillaWorldMeters;
            DepthMeters = depthMeters > 512f ? depthMeters : VanillaWorldMeters;
            TileSizeMeters = tileSizeMeters > 32f ? tileSizeMeters : StandardTileMeters;

            Width = Math.Max(8, (int)Math.Round(WidthMeters / TileSizeMeters));
            Height = Math.Max(8, (int)Math.Round(DepthMeters / TileSizeMeters));
        }

        public static DynamicTerrainWorldSize Vanilla8Km()
        {
            return new DynamicTerrainWorldSize(VanillaWorldMeters, VanillaWorldMeters, StandardTileMeters);
        }

        public static DynamicTerrainWorldSize Meridian27Km()
        {
            return new DynamicTerrainWorldSize(MeridianWorldMeters, MeridianWorldMeters, StandardTileMeters);
        }

        public WorldGrid CreateWorldGrid()
        {
            return WorldGrid.FromTerrain(this);
        }

        /// <summary>
        /// Configures CivisWorldState world extent and GridDimension to match live map bounds,
        /// relocating the default Player Metropolis HQ cleanly to the map center when fresh.
        /// </summary>
        public void ConfigureWorld(CivisWorldState world, bool recenterPlayerHq)
        {
            if (world == null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            float maxExtent = Math.Max(WidthMeters, DepthMeters);
            int gridDim = Math.Max(Width, Height);

            world.WorldSizeMeters = maxExtent;
            world.GridDimension = gridDim;

            if (recenterPlayerHq && world.Polities.TryGetValue(0, out PolityState? player))
            {
                var centerTile = new TileCoord(gridDim / 2, gridDim / 2);
                TileGrid tileGrid = world.GetTileGrid();
                Vec3 centerWorld = tileGrid.TileToWorldCenter(centerTile, 0f);

                player.OwnedTiles.Clear();
                player.OwnedTiles.Add(centerTile);

                if (world.Sites.TryGetValue(player.HqSiteId, out BaseSiteState? hq))
                {
                    hq.Tile = centerTile;
                    hq.WorldPosition = centerWorld;
                }
            }
        }

        /// <summary>
        /// Deterministic outer-ring tile selector for spawning neutral neighboring Lord polities
        /// safely inside [1, GridDimension - 2] for both 8.192 km and 27.648 km maps.
        /// </summary>
        public TileCoord PickOuterRingTile(int slotIndex)
        {
            int dim = Math.Max(Width, Height);
            int margin = Math.Max(1, dim / 8);
            int low = margin;
            int high = Math.Max(low + 1, dim - 1 - margin);
            int mid = dim / 2;

            TileCoord[] anchors = new TileCoord[]
            {
                new TileCoord(high, high),
                new TileCoord(low, high),
                new TileCoord(low, low),
                new TileCoord(high, low),
                new TileCoord(mid, high),
                new TileCoord(high, mid),
                new TileCoord(mid, low),
                new TileCoord(low, mid)
            };

            return anchors[Math.Abs(slotIndex) % anchors.Length];
        }

        /// <summary>
        /// Validates that every site and owned tile in the world fits inside this dynamic WorldGrid.
        /// </summary>
        public List<PostLoadFinding> ValidateWorldBounds(CivisWorldState world)
        {
            return PostLoadValidation.Validate(world, CreateWorldGrid());
        }
    }
}
