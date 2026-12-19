using System.Formats.Tar;
using System.IO.Compression;

namespace CursorChanger.Core.Parsing;

public static class SafeArchiveExtractor
{
    private const long MaxTotalExtractedBytes = 96 * 1024 * 1024; // 96 MB cap
    private const int MaxExtractedFiles = 1200;

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cur", ".ani", ".inf", ".crs", ".ini", ".txt", ".md", ".json",
        ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".ico", ".theme"
    };

    /// <summary>
    /// Auto-detects archive/file format by magic bytes:
    /// - ZIP (PK..)
    /// - GZIP / TAR.GZ (1F 8B)
    /// - Uncompressed TAR (ustar at offset 257)
    /// - Direct .ani (RIFF..ACON), .cur (00 00 02 00), or Linux Xcur
    /// </summary>
    public static void ExtractArchiveAuto(Stream inputStream, string destinationDirectory, string? hintFileName = null)
    {
        Directory.CreateDirectory(destinationDirectory);

        using var buffered = new MemoryStream();
        inputStream.CopyTo(buffered);
        if (buffered.Length < 4)
            throw new InvalidDataException("Downloaded cursor file was empty.");

        var bytes = buffered.ToArray();
        var span = bytes.AsSpan();

        // Reject HTML error / anti-bot pages cleanly
        if (LooksLikeHtml(span))
        {
            throw new InvalidDataException(
                "The remote website returned an HTML web page instead of a cursor file or archive. Open the source page in your browser to download it manually, then drop the file into My Library.");
        }

        // 1. ZIP archive (PK\x03\x04 or PK\x05\x06)
        if (span[0] == 0x50 && span[1] == 0x4B)
        {
            buffered.Position = 0;
            ExtractZipSafely(buffered, destinationDirectory);
            ConvertAnyXcursorsAndNestedZips(destinationDirectory);
            return;
        }

        // 2. GZIP (.tar.gz / .tgz)
        if (span[0] == 0x1F && span[1] == 0x8B)
        {
            buffered.Position = 0;
            using var gz = new GZipStream(buffered, CompressionMode.Decompress, leaveOpen: true);
            ExtractTarSafely(gz, destinationDirectory);
            ConvertAnyXcursorsAndNestedZips(destinationDirectory);
            return;
        }

        // 3. Direct RIFF ACON (.ani)
        if (span.Length >= 12 &&
            span[0] == (byte)'R' && span[1] == (byte)'I' && span[2] == (byte)'F' && span[3] == (byte)'F' &&
            span[8] == (byte)'A' && span[9] == (byte)'C' && span[10] == (byte)'O' && span[11] == (byte)'N')
        {
            var name = !string.IsNullOrWhiteSpace(hintFileName) && hintFileName.EndsWith(".ani", StringComparison.OrdinalIgnoreCase)
                ? Path.GetFileName(hintFileName)
                : "arrow.ani";
            File.WriteAllBytes(Path.Combine(destinationDirectory, name), bytes);
            return;
        }

        // 4. Direct .cur
        if (span[0] == 0 && span[1] == 0 && (span[2] == 2 || span[2] == 1) && span[3] == 0)
        {
            var name = !string.IsNullOrWhiteSpace(hintFileName) && hintFileName.EndsWith(".cur", StringComparison.OrdinalIgnoreCase)
                ? Path.GetFileName(hintFileName)
                : "arrow.cur";
            File.WriteAllBytes(Path.Combine(destinationDirectory, name), bytes);
            return;
        }

        // 5. Direct Linux Xcursor ("Xcur")
        if (XcursorConverter.IsXcursorBytes(span))
        {
            var converted = XcursorConverter.ConvertXcursorBytes(span);
            if (converted is not null)
            {
                var ext = converted.Value.IsAnimated ? ".ani" : ".cur";
                File.WriteAllBytes(Path.Combine(destinationDirectory, $"arrow{ext}"), converted.Value.FileBytes);
                return;
            }
        }

        // 6. Uncompressed TAR archive ("ustar" at offset 257 or try TarReader)
        if (span.Length >= 265 &&
            span[257] == (byte)'u' && span[258] == (byte)'s' && span[259] == (byte)'t' && span[260] == (byte)'a' && span[261] == (byte)'r')
        {
            buffered.Position = 0;
            ExtractTarSafely(buffered, destinationDirectory);
            ConvertAnyXcursorsAndNestedZips(destinationDirectory);
            return;
        }

        throw new InvalidDataException(
            "Unsupported archive format (expected .zip, .tar.gz, .tar, .cur, .ani, or Linux Xcursor). If this is a .rar/.7z pack, extract it first and drop the folder into My Library.");
    }

    public static void ExtractZipSafely(Stream zipStream, string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);
        var fullDestRoot = Path.GetFullPath(destinationDirectory);
        if (!fullDestRoot.EndsWith(Path.DirectorySeparatorChar))
            fullDestRoot += Path.DirectorySeparatorChar;

        using var archive = new ZipArchive(zipStream, ZipArchiveMode.Read, leaveOpen: true);
        long totalBytes = 0;
        int fileCount = 0;

        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
                continue;

            var ext = Path.GetExtension(entry.Name);
            bool isExtensionless = string.IsNullOrEmpty(ext);
            bool isNestedZip = ext.Equals(".zip", StringComparison.OrdinalIgnoreCase);

            if (!AllowedExtensions.Contains(ext) && !isExtensionless && !isNestedZip)
                continue;

            var sanitizedRelative = entry.FullName
                .Replace('/', Path.DirectorySeparatorChar)
                .Replace('\\', Path.DirectorySeparatorChar)
                .TrimStart(Path.DirectorySeparatorChar);

            var targetPath = Path.GetFullPath(Path.Combine(destinationDirectory, sanitizedRelative));
            if (!targetPath.StartsWith(fullDestRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Archive entry '{entry.FullName}' attempted path traversal outside pack directory.");
            }

            using var entryStream = entry.Open();

            // If extensionless, ONLY extract if it starts with "Xcur" magic bytes (Linux Xcursor)!
            byte[]? first4 = null;
            if (isExtensionless)
            {
                first4 = new byte[4];
                int hdrRead = entryStream.Read(first4, 0, 4);
                if (hdrRead < 4 || first4[0] != (byte)'X' || first4[1] != (byte)'c' || first4[2] != (byte)'u' || first4[3] != (byte)'r')
                    continue;
            }

            fileCount++;
            if (fileCount > MaxExtractedFiles)
                throw new InvalidDataException("Archive exceeds maximum allowed file count.");

            var targetDir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(targetDir))
                Directory.CreateDirectory(targetDir);

            using var outStream = File.Create(targetPath);
            if (first4 is not null)
            {
                outStream.Write(first4, 0, 4);
                totalBytes += 4;
            }

            var buffer = new byte[16384];
            int read;
            while ((read = entryStream.Read(buffer, 0, buffer.Length)) > 0)
            {
                totalBytes += read;
                if (totalBytes > MaxTotalExtractedBytes)
                    throw new InvalidDataException("Archive exceeds maximum allowed uncompressed size.");
                outStream.Write(buffer, 0, read);
            }
        }
    }

    private static void ExtractTarSafely(Stream tarStream, string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);
        var fullDestRoot = Path.GetFullPath(destinationDirectory);
        if (!fullDestRoot.EndsWith(Path.DirectorySeparatorChar))
            fullDestRoot += Path.DirectorySeparatorChar;

        using var reader = new TarReader(tarStream, leaveOpen: true);
        long totalBytes = 0;
        int fileCount = 0;
        var deferredLinks = new List<(string DestPath, string LinkTarget)>();

        TarEntry? entry;
        while ((entry = reader.GetNextEntry()) is not null)
        {
            if (entry.EntryType is TarEntryType.Directory or TarEntryType.GlobalExtendedAttributes or TarEntryType.ExtendedAttributes)
                continue;

            var sanitizedRelative = entry.Name
                .Replace('/', Path.DirectorySeparatorChar)
                .Replace('\\', Path.DirectorySeparatorChar)
                .TrimStart('.', Path.DirectorySeparatorChar);

            if (string.IsNullOrWhiteSpace(sanitizedRelative))
                continue;

            var targetPath = Path.GetFullPath(Path.Combine(destinationDirectory, sanitizedRelative));
            if (!targetPath.StartsWith(fullDestRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"TAR entry '{entry.Name}' attempted path traversal.");

            if (entry.EntryType is TarEntryType.SymbolicLink or TarEntryType.HardLink)
            {
                if (!string.IsNullOrWhiteSpace(entry.LinkName))
                    deferredLinks.Add((targetPath, entry.LinkName));
                continue;
            }

            if (entry.DataStream is null)
                continue;

            var ext = Path.GetExtension(targetPath);
            bool isExtensionless = string.IsNullOrEmpty(ext);
            if (!AllowedExtensions.Contains(ext) && !isExtensionless)
                continue;

            byte[]? first4 = null;
            if (isExtensionless)
            {
                first4 = new byte[4];
                int hdrRead = entry.DataStream.Read(first4, 0, 4);
                if (hdrRead < 4 || first4[0] != (byte)'X' || first4[1] != (byte)'c' || first4[2] != (byte)'u' || first4[3] != (byte)'r')
                    continue;
            }

            fileCount++;
            if (fileCount > MaxExtractedFiles)
                break;

            var targetDir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(targetDir))
                Directory.CreateDirectory(targetDir);

            using var outStream = File.Create(targetPath);
            if (first4 is not null)
            {
                outStream.Write(first4, 0, 4);
                totalBytes += 4;
            }

            var buffer = new byte[16384];
            int read;
            while ((read = entry.DataStream.Read(buffer, 0, buffer.Length)) > 0)
            {
                totalBytes += read;
                if (totalBytes > MaxTotalExtractedBytes)
                    throw new InvalidDataException("TAR archive exceeds maximum allowed uncompressed size.");
                outStream.Write(buffer, 0, read);
            }
        }

        // Resolve relative symlinks inside Xcursor folders (e.g. left_ptr -> default) safely by copying target file
        foreach (var (destPath, linkTarget) in deferredLinks)
        {
            try
            {
                var baseDir = Path.GetDirectoryName(destPath);
                if (string.IsNullOrEmpty(baseDir)) continue;
                var resolved = Path.GetFullPath(Path.Combine(baseDir, linkTarget));
                if (resolved.StartsWith(fullDestRoot, StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(resolved) &&
                    !File.Exists(destPath) &&
                    XcursorConverter.IsXcursorFile(resolved))
                {
                    Directory.CreateDirectory(baseDir);
                    File.Copy(resolved, destPath, overwrite: false);
                }
            }
            catch
            {
                // Ignore broken symlink
            }
        }
    }

    private static void ConvertAnyXcursorsAndNestedZips(string rootDir)
    {
        // Unpack any nested .zip if no .cur/.ani exist yet
        if (!HasAnyWindowsCursorsRecursive(rootDir))
        {
            foreach (var nestedZip in Directory.EnumerateFiles(rootDir, "*.zip", SearchOption.AllDirectories).Take(4).ToList())
            {
                try
                {
                    var sub = Path.Combine(Path.GetDirectoryName(nestedZip)!, Path.GetFileNameWithoutExtension(nestedZip));
                    using var fs = File.OpenRead(nestedZip);
                    ExtractZipSafely(fs, sub);
                }
                catch
                {
                    // Ignore bad nested zip
                }
            }
        }

        // If still no Windows .cur/.ani, auto-convert any Linux Xcursor ("Xcur") directories into native .cur/.ani!
        if (!HasAnyWindowsCursorsRecursive(rootDir))
        {
            var dirs = new List<string> { rootDir };
            dirs.AddRange(Directory.GetDirectories(rootDir, "*", SearchOption.AllDirectories));
            foreach (var dir in dirs)
            {
                XcursorConverter.ConvertDirectoryXcursorsInPlace(dir);
            }
        }
    }

    private static bool HasAnyWindowsCursorsRecursive(string dir) =>
        Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories)
            .Any(f => f.EndsWith(".cur", StringComparison.OrdinalIgnoreCase) ||
                      f.EndsWith(".ani", StringComparison.OrdinalIgnoreCase));

    private static bool LooksLikeHtml(ReadOnlySpan<byte> span)
    {
        int i = 0;
        while (i < span.Length && i < 64 && (span[i] == ' ' || span[i] == '\t' || span[i] == '\r' || span[i] == '\n'))
            i++;
        if (i + 5 >= span.Length) return false;
        return span[i] == (byte)'<' && (span[i + 1] == (byte)'!' || span[i + 1] == (byte)'h' || span[i + 1] == (byte)'H');
    }

    public static IReadOnlyList<string> FindCursorPackDirectories(string rootDir)
    {
        if (!Directory.Exists(rootDir))
            return [];

        var results = new List<string>();
        CollectPackDirectories(rootDir, results);

        if (results.Count == 0 && HasCursorFiles(rootDir))
            results.Add(rootDir);

        return results;
    }

    private static void CollectPackDirectories(string currentDir, List<string> results)
    {
        if (HasCursorFiles(currentDir))
        {
            results.Add(currentDir);
            return;
        }

        foreach (var subDir in Directory.GetDirectories(currentDir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(subDir);
            if (name.StartsWith('.') || name.Equals("__MACOSX", StringComparison.OrdinalIgnoreCase))
                continue;

            CollectPackDirectories(subDir, results);
        }
    }

    private static bool HasCursorFiles(string dir)
    {
        return Directory.EnumerateFiles(dir)
            .Any(f => f.EndsWith(".cur", StringComparison.OrdinalIgnoreCase) ||
                      f.EndsWith(".ani", StringComparison.OrdinalIgnoreCase));
    }
}
