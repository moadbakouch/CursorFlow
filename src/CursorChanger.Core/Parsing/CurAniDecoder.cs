using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using CursorChanger.Core.Models;

namespace CursorChanger.Core.Parsing;

/// <summary>
/// Pure managed binary decoder for Windows .cur (static) and .ani (RIFF ACON animated) cursor files.
/// Outputs base64 PNG data URLs and frame durations in milliseconds for smooth UI rendering.
/// </summary>
public static class CurAniDecoder
{
    private static readonly uint[] CrcTable = BuildCrc32Table();

    public static CursorPreviewData? DecodeFile(string filePath, CursorRole role)
    {
        if (!File.Exists(filePath))
            return null;

        var bytes = File.ReadAllBytes(filePath);
        return DecodeBytes(bytes, Path.GetFileName(filePath), role);
    }

    public static CursorPreviewData? DecodeBytes(ReadOnlySpan<byte> data, string fileName, CursorRole role)
    {
        if (data.Length < 12)
            return null;

        // Check for RIFF .... ACON (.ani animated cursor)
        if (data[0] == (byte)'R' && data[1] == (byte)'I' && data[2] == (byte)'F' && data[3] == (byte)'F' &&
            data[8] == (byte)'A' && data[9] == (byte)'C' && data[10] == (byte)'O' && data[11] == (byte)'N')
        {
            return DecodeAni(data, fileName, role);
        }

        // Otherwise decode as .cur / .ico
        var single = DecodeCurIcon(data);
        if (single is null)
            return null;

        return new CursorPreviewData(
            Role: role,
            FileName: fileName,
            IsAnimated: false,
            Width: single.Value.Width,
            Height: single.Value.Height,
            HotspotX: single.Value.HotspotX,
            HotspotY: single.Value.HotspotY,
            Frames: [new CursorFrameData(single.Value.DataUrl, 1000)]
        );
    }

    private readonly record struct DecodedIconFrame(
        int Width,
        int Height,
        int HotspotX,
        int HotspotY,
        string DataUrl);

    private static CursorPreviewData? DecodeAni(ReadOnlySpan<byte> data, string fileName, CursorRole role)
    {
        int defaultJiffies = 6; // 6/60s = 100ms fallback
        int[]? rates = null;
        int[]? seq = null;
        var rawFrames = new List<DecodedIconFrame>();

        ParseRiffChunks(data.Slice(12), ref defaultJiffies, ref rates, ref seq, rawFrames);

        if (rawFrames.Count == 0)
            return null;

        int stepCount = seq?.Length ?? rawFrames.Count;
        // Cap absurdly huge step counts while preserving smooth loops
        stepCount = Math.Min(stepCount, 120);

        var outputFrames = new List<CursorFrameData>(stepCount);
        for (int step = 0; step < stepCount; step++)
        {
            int frameIdx = seq is not null && step < seq.Length ? seq[step] : step;
            if (frameIdx < 0 || frameIdx >= rawFrames.Count)
                frameIdx = step % rawFrames.Count;

            int jiffies = rates is not null && step < rates.Length ? rates[step] : defaultJiffies;
            if (jiffies <= 0)
                jiffies = 4;

            int durationMs = Math.Clamp((int)Math.Round(jiffies * 1000.0 / 60.0), 16, 2000);
            outputFrames.Add(new CursorFrameData(rawFrames[frameIdx].DataUrl, durationMs));
        }

        var first = rawFrames[0];
        return new CursorPreviewData(
            Role: role,
            FileName: fileName,
            IsAnimated: outputFrames.Count > 1,
            Width: first.Width,
            Height: first.Height,
            HotspotX: first.HotspotX,
            HotspotY: first.HotspotY,
            Frames: outputFrames
        );
    }

    private static void ParseRiffChunks(
        ReadOnlySpan<byte> span,
        ref int defaultJiffies,
        ref int[]? rates,
        ref int[]? seq,
        List<DecodedIconFrame> rawFrames)
    {
        int offset = 0;
        while (offset + 8 <= span.Length)
        {
            var tag = Encoding.ASCII.GetString(span.Slice(offset, 4));
            uint chunkSize = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(offset + 4, 4));
            offset += 8;

            if (chunkSize > (uint)(span.Length - offset))
                chunkSize = (uint)(span.Length - offset);

            var payload = span.Slice(offset, (int)chunkSize);

            if (tag == "anih" && payload.Length >= 32)
            {
                // ANIHEADER: cbSize(0), cFrames(4), cSteps(8), cx(12), cy(16), cBitCount(20), cPlanes(24), jifRate(28), flags(32)
                uint jifRate = BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(28, 4));
                if (jifRate > 0)
                    defaultJiffies = (int)jifRate;
            }
            else if (tag == "rate" && payload.Length >= 4)
            {
                int count = payload.Length / 4;
                rates = new int[count];
                for (int i = 0; i < count; i++)
                    rates[i] = BinaryPrimitives.ReadInt32LittleEndian(payload.Slice(i * 4, 4));
            }
            else if (tag == "seq " && payload.Length >= 4)
            {
                int count = payload.Length / 4;
                seq = new int[count];
                for (int i = 0; i < count; i++)
                    seq[i] = BinaryPrimitives.ReadInt32LittleEndian(payload.Slice(i * 4, 4));
            }
            else if (tag == "LIST" && payload.Length >= 4)
            {
                ParseRiffChunks(payload.Slice(4), ref defaultJiffies, ref rates, ref seq, rawFrames);
            }
            else if (tag == "icon")
            {
                var decoded = DecodeCurIcon(payload);
                if (decoded is not null)
                    rawFrames.Add(decoded.Value);
            }

            offset += (int)chunkSize;
            if ((chunkSize & 1) == 1 && offset < span.Length)
                offset += 1; // RIFF word alignment padding
        }
    }

    private static DecodedIconFrame? DecodeCurIcon(ReadOnlySpan<byte> data)
    {
        if (data.Length < 6)
            return null;

        ushort reserved = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(0, 2));
        ushort type = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(2, 2));
        ushort count = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(4, 2));

        // type 2 = CUR, type 1 = ICO
        if (reserved != 0 || (type != 1 && type != 2) || count == 0)
            return null;

        // Pick best directory entry: prefer size closest to 32-64px with highest bit depth
        int bestOffset = -1;
        int bestLength = 0;
        int bestScore = -1;
        int bestHotX = 0;
        int bestHotY = 0;
        int bestEntryW = 32;
        int bestEntryH = 32;

        for (int i = 0; i < count; i++)
        {
            int entryPos = 6 + i * 16;
            if (entryPos + 16 > data.Length)
                break;

            int w = data[entryPos] == 0 ? 256 : data[entryPos];
            int h = data[entryPos + 1] == 0 ? 256 : data[entryPos + 1];
            int colorCount = data[entryPos + 2];
            ushort p1 = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(entryPos + 4, 2));
            ushort p2 = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(entryPos + 6, 2));
            uint bytesInRes = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(entryPos + 8, 4));
            uint imageOffset = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(entryPos + 12, 4));

            if (imageOffset >= (uint)data.Length || bytesInRes == 0)
                continue;

            int actualLen = (int)Math.Min(bytesInRes, (uint)(data.Length - (int)imageOffset));
            var imgSlice = data.Slice((int)imageOffset, actualLen);

            int bpp = 32;
            bool isPng = IsPngSignature(imgSlice);
            if (!isPng && imgSlice.Length >= 16)
            {
                bpp = BinaryPrimitives.ReadUInt16LittleEndian(imgSlice.Slice(14, 2));
                if (bpp == 0)
                    bpp = colorCount == 0 ? 32 : 8;
            }

            // Prefer 32..64px for crisp previews, high bpp
            int sizeScore = (w >= 32 && w <= 64) ? 500 + w : (w > 64 ? 400 : w * 10);
            int score = sizeScore + bpp * 20 + (isPng ? 50 : 0);

            if (score > bestScore)
            {
                bestScore = score;
                bestOffset = (int)imageOffset;
                bestLength = actualLen;
                bestHotX = type == 2 ? p1 : w / 2;
                bestHotY = type == 2 ? p2 : h / 2;
                bestEntryW = w;
                bestEntryH = h;
            }
        }

        if (bestOffset < 0)
            return null;

        var selectedSlice = data.Slice(bestOffset, bestLength);

        // Case A: Embedded PNG
        if (IsPngSignature(selectedSlice))
        {
            int pngW = bestEntryW;
            int pngH = bestEntryH;
            if (selectedSlice.Length >= 24)
            {
                pngW = (int)BinaryPrimitives.ReadUInt32BigEndian(selectedSlice.Slice(16, 4));
                pngH = (int)BinaryPrimitives.ReadUInt32BigEndian(selectedSlice.Slice(20, 4));
            }
            var b64 = Convert.ToBase64String(selectedSlice);
            return new DecodedIconFrame(pngW, pngH, bestHotX, bestHotY, $"data:image/png;base64,{b64}");
        }

        // Case B: DIB / BITMAPINFOHEADER
        var rgba = DecodeDibToRgba(selectedSlice, out int dibW, out int dibH);
        if (rgba is null)
            return null;

        var pngBytes = EncodeRgbaToPng(rgba, dibW, dibH);
        var pngBase64 = Convert.ToBase64String(pngBytes);
        return new DecodedIconFrame(dibW, dibH, bestHotX, bestHotY, $"data:image/png;base64,{pngBase64}");
    }

    private static bool IsPngSignature(ReadOnlySpan<byte> slice) =>
        slice.Length >= 8 &&
        slice[0] == 0x89 && slice[1] == 0x50 && slice[2] == 0x4E && slice[3] == 0x47 &&
        slice[4] == 0x0D && slice[5] == 0x0A && slice[6] == 0x1A && slice[7] == 0x0A;

    private static byte[]? DecodeDibToRgba(ReadOnlySpan<byte> dib, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (dib.Length < 40)
            return null;

        uint headerSize = BinaryPrimitives.ReadUInt32LittleEndian(dib.Slice(0, 4));
        if (headerSize < 40 || headerSize > (uint)dib.Length)
            return null;

        int rawW = BinaryPrimitives.ReadInt32LittleEndian(dib.Slice(4, 4));
        int rawH = BinaryPrimitives.ReadInt32LittleEndian(dib.Slice(8, 4));
        ushort bitCount = BinaryPrimitives.ReadUInt16LittleEndian(dib.Slice(14, 2));
        uint clrUsed = BinaryPrimitives.ReadUInt32LittleEndian(dib.Slice(32, 4));

        // In ICO/CUR DIBs, biHeight is doubled (XOR bitmap + AND mask)
        bool bottomUp = rawH > 0;
        width = Math.Abs(rawW);
        height = Math.Abs(rawH) / 2;

        if (width <= 0 || height <= 0 || width > 512 || height > 512)
            return null;

        int paletteEntries = bitCount <= 8
            ? (clrUsed > 0 ? (int)clrUsed : 1 << bitCount)
            : 0;

        int paletteOffset = (int)headerSize;
        int xorOffset = paletteOffset + paletteEntries * 4;
        if (xorOffset > dib.Length)
            return null;

        int xorStride = ((width * bitCount + 31) / 32) * 4;
        int xorTotalBytes = xorStride * height;
        int andOffset = xorOffset + xorTotalBytes;
        int andStride = ((width + 31) / 32) * 4;

        if (xorOffset + xorTotalBytes > dib.Length)
            return null;

        var rgba = new byte[width * height * 4];
        bool anyExplicitAlpha = false;

        for (int row = 0; row < height; row++)
        {
            int srcRow = bottomUp ? (height - 1 - row) : row;
            int xorRowStart = xorOffset + srcRow * xorStride;
            int andRowStart = andOffset + srcRow * andStride;

            for (int col = 0; col < width; col++)
            {
                int dstIdx = (row * width + col) * 4;
                bool andBit = false;
                if (andRowStart + (col >> 3) < dib.Length)
                {
                    andBit = ((dib[andRowStart + (col >> 3)] >> (7 - (col & 7))) & 1) != 0;
                }

                byte r = 0, g = 0, b = 0, a = 255;

                switch (bitCount)
                {
                    case 32:
                    {
                        int px = xorRowStart + col * 4;
                        b = dib[px];
                        g = dib[px + 1];
                        r = dib[px + 2];
                        a = dib[px + 3];
                        if (a != 0)
                            anyExplicitAlpha = true;
                        break;
                    }
                    case 24:
                    {
                        int px = xorRowStart + col * 3;
                        b = dib[px];
                        g = dib[px + 1];
                        r = dib[px + 2];
                        a = andBit ? (byte)0 : (byte)255;
                        break;
                    }
                    case 8:
                    {
                        int idx = dib[xorRowStart + col];
                        if (idx < paletteEntries)
                        {
                            int p = paletteOffset + idx * 4;
                            b = dib[p];
                            g = dib[p + 1];
                            r = dib[p + 2];
                        }
                        a = andBit ? (byte)0 : (byte)255;
                        break;
                    }
                    case 4:
                    {
                        byte packed = dib[xorRowStart + (col >> 1)];
                        int idx = (col & 1) == 0 ? (packed >> 4) & 0x0F : packed & 0x0F;
                        if (idx < paletteEntries)
                        {
                            int p = paletteOffset + idx * 4;
                            b = dib[p];
                            g = dib[p + 1];
                            r = dib[p + 2];
                        }
                        a = andBit ? (byte)0 : (byte)255;
                        break;
                    }
                    case 1:
                    {
                        bool xorBit = ((dib[xorRowStart + (col >> 3)] >> (7 - (col & 7))) & 1) != 0;
                        if (andBit && !xorBit)
                        {
                            // Transparent pixel
                            r = g = b = a = 0;
                        }
                        else if (andBit && xorBit)
                        {
                            // Inverted screen pixel (classic IBeam/Crosshair): render crisp cyan-white highlight
                            r = 226;
                            g = 232;
                            b = 240;
                            a = 235;
                        }
                        else
                        {
                            int idx = xorBit ? 1 : 0;
                            if (idx < paletteEntries)
                            {
                                int p = paletteOffset + idx * 4;
                                b = dib[p];
                                g = dib[p + 1];
                                r = dib[p + 2];
                            }
                            else
                            {
                                r = g = b = xorBit ? (byte)255 : (byte)0;
                            }
                            a = 255;
                        }
                        break;
                    }
                    default:
                        return null;
                }

                rgba[dstIdx] = r;
                rgba[dstIdx + 1] = g;
                rgba[dstIdx + 2] = b;
                rgba[dstIdx + 3] = a;
            }
        }

        // Legacy 32-bit CUR quirk: some older tools wrote 32-bit BGR0 with alpha=0 everywhere and used the AND mask!
        if (bitCount == 32 && !anyExplicitAlpha)
        {
            for (int row = 0; row < height; row++)
            {
                int srcRow = bottomUp ? (height - 1 - row) : row;
                int andRowStart = andOffset + srcRow * andStride;
                for (int col = 0; col < width; col++)
                {
                    bool andBit = false;
                    if (andRowStart + (col >> 3) < dib.Length)
                        andBit = ((dib[andRowStart + (col >> 3)] >> (7 - (col & 7))) & 1) != 0;
                    rgba[(row * width + col) * 4 + 3] = andBit ? (byte)0 : (byte)255;
                }
            }
        }

        return rgba;
    }

    public static byte[] EncodeRgbaToPng(byte[] rgba, int width, int height)
    {
        using var ms = new MemoryStream();
        // PNG Signature
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        // IHDR chunk (13 bytes)
        Span<byte> ihdr = stackalloc byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.Slice(0, 4), (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.Slice(4, 4), (uint)height);
        ihdr[8] = 8;  // Bit depth = 8
        ihdr[9] = 6;  // Color type = 6 (RGBA)
        ihdr[10] = 0; // Compression
        ihdr[11] = 0; // Filter
        ihdr[12] = 0; // Interlace
        WritePngChunk(ms, "IHDR"u8, ihdr);

        // IDAT chunk (zlib-compressed scanlines with filter byte 0 per row)
        byte[] compressedData;
        using (var idatMem = new MemoryStream())
        {
            using (var zlib = new ZLibStream(idatMem, CompressionLevel.Fastest, leaveOpen: true))
            {
                int stride = width * 4;
                for (int y = 0; y < height; y++)
                {
                    zlib.WriteByte(0); // Filter type 0 (None)
                    zlib.Write(rgba, y * stride, stride);
                }
            }
            compressedData = idatMem.ToArray();
        }
        WritePngChunk(ms, "IDAT"u8, compressedData);

        // IEND chunk
        WritePngChunk(ms, "IEND"u8, ReadOnlySpan<byte>.Empty);

        return ms.ToArray();
    }

    private static void WritePngChunk(Stream stream, ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload)
    {
        Span<byte> lenBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(lenBytes, (uint)payload.Length);
        stream.Write(lenBytes);
        stream.Write(type);
        if (!payload.IsEmpty)
            stream.Write(payload);

        uint crc = 0xFFFFFFFF;
        crc = UpdateCrc32(crc, type);
        crc = UpdateCrc32(crc, payload);
        crc ^= 0xFFFFFFFF;

        Span<byte> crcBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBytes, crc);
        stream.Write(crcBytes);
    }

    private static uint[] BuildCrc32Table()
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

    private static uint UpdateCrc32(uint crc, ReadOnlySpan<byte> buf)
    {
        foreach (byte b in buf)
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc;
    }
}
