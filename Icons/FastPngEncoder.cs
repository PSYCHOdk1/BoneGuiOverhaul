using System;
using System.IO;
using System.IO.Compression;

namespace BoneGuiOverhaul.Icons
{
    /// <summary>
    /// Zero-dependency, thread-safe, lossless RGB24 PNG encoder using .NET 6 ZLibStream (CompressionLevel.Fastest).
    /// Runs completely off the Unity main thread so portrait baking incurs zero main-thread PNG compression stalls
    /// while preserving exact bit-for-bit background color matching.
    /// </summary>
    public static class FastPngEncoder
    {
        private static readonly byte[] PngSignature = { 137, 80, 78, 71, 13, 10, 26, 10 };
        private static readonly byte[] IhdrType = { (byte)'I', (byte)'H', (byte)'D', (byte)'R' };
        private static readonly byte[] IdatType = { (byte)'I', (byte)'D', (byte)'A', (byte)'T' };
        private static readonly byte[] IendChunk = { 0, 0, 0, 0, (byte)'I', (byte)'E', (byte)'N', (byte)'D', 0xAE, 0x42, 0x60, 0x82 };
        private static readonly uint[] CrcTable = BuildCrcTable();

        private static uint[] BuildCrcTable()
        {
            var table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++)
                    c = (c & 1) != 0 ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                table[n] = c;
            }
            return table;
        }

        private static uint ComputeCrc(byte[] type4, byte[] data, int offset, int count)
        {
            uint c = 0xFFFFFFFFu;
            for (int i = 0; i < 4; i++)
                c = CrcTable[(c ^ type4[i]) & 0xFF] ^ (c >> 8);
            int end = offset + count;
            for (int i = offset; i < end; i++)
                c = CrcTable[(c ^ data[i]) & 0xFF] ^ (c >> 8);
            return c ^ 0xFFFFFFFFu;
        }

        private static void WriteBigEndianUInt32(Stream s, uint val)
        {
            s.WriteByte((byte)((val >> 24) & 0xFF));
            s.WriteByte((byte)((val >> 16) & 0xFF));
            s.WriteByte((byte)((val >> 8) & 0xFF));
            s.WriteByte((byte)(val & 0xFF));
        }

        /// <summary>
        /// Encodes Unity bottom-up RGBA32 raw texture bytes into a standard top-down lossless RGB24 PNG.
        /// Safe to call from any background thread.
        /// </summary>
        public static byte[] EncodeRgb24FromBottomUpRgba(byte[] rgba, int width, int height)
        {
            if (rgba == null || width <= 0 || height <= 0 || rgba.Length < width * height * 4)
                return null;

            int rowStride = 1 + width * 3;
            byte[] scanlines = new byte[rowStride * height];

            // Flip bottom-up Unity ReadPixels rows into top-down PNG scanlines and strip alpha (opaque studio backdrop)
            for (int dstY = 0; dstY < height; dstY++)
            {
                int srcY = height - 1 - dstY;
                int srcRow = srcY * width * 4;
                int dstRow = dstY * rowStride;
                scanlines[dstRow] = 0; // PNG Filter type 0 (None)

                int s = srcRow;
                int d = dstRow + 1;
                int sEnd = srcRow + width * 4;
                while (s < sEnd)
                {
                    scanlines[d] = rgba[s];
                    scanlines[d + 1] = rgba[s + 1];
                    scanlines[d + 2] = rgba[s + 2];
                    s += 4;
                    d += 3;
                }
            }

            byte[] compressed;
            using (var zms = new MemoryStream(scanlines.Length / 2))
            {
                using (var zlib = new ZLibStream(zms, CompressionLevel.Fastest, leaveOpen: true))
                {
                    zlib.Write(scanlines, 0, scanlines.Length);
                }
                compressed = zms.ToArray();
            }

            using var outMs = new MemoryStream(64 + compressed.Length);
            outMs.Write(PngSignature, 0, PngSignature.Length);

            // IHDR (13 bytes)
            byte[] ihdr = new byte[13];
            ihdr[0] = (byte)((width >> 24) & 0xFF);
            ihdr[1] = (byte)((width >> 16) & 0xFF);
            ihdr[2] = (byte)((width >> 8) & 0xFF);
            ihdr[3] = (byte)(width & 0xFF);
            ihdr[4] = (byte)((height >> 24) & 0xFF);
            ihdr[5] = (byte)((height >> 16) & 0xFF);
            ihdr[6] = (byte)((height >> 8) & 0xFF);
            ihdr[7] = (byte)(height & 0xFF);
            ihdr[8] = 8; // Bit depth = 8
            ihdr[9] = 2; // Color type = 2 (RGB24)
            ihdr[10] = 0;
            ihdr[11] = 0;
            ihdr[12] = 0;

            WriteBigEndianUInt32(outMs, 13);
            outMs.Write(IhdrType, 0, 4);
            outMs.Write(ihdr, 0, 13);
            WriteBigEndianUInt32(outMs, ComputeCrc(IhdrType, ihdr, 0, 13));

            // IDAT
            WriteBigEndianUInt32(outMs, (uint)compressed.Length);
            outMs.Write(IdatType, 0, 4);
            outMs.Write(compressed, 0, compressed.Length);
            WriteBigEndianUInt32(outMs, ComputeCrc(IdatType, compressed, 0, compressed.Length));

            // IEND
            outMs.Write(IendChunk, 0, IendChunk.Length);
            return outMs.ToArray();
        }
    }
}
