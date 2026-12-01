using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Threading.Channels;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Archives;
using Noggog;
using nifly;
using WorldArchaeologist.Core;
using WorldArchaeologist.Normalization;
using WorldArchaeologist.Storage;

namespace WorldArchaeologist.Extractors.Skyrim;

public sealed class SkyrimArchiveExtractor
{
    private readonly AnalyticalDatabase _db;

    public SkyrimArchiveExtractor(AnalyticalDatabase db)
    {
        _db = db;
    }

    public async Task ExtractArchivesAsync(
        string dataPath,
        IReadOnlyList<string> archiveNames,
        int maxConcurrency,
        bool reuseCache,
        CancellationToken ct = default)
    {
        int workers = Math.Clamp(maxConcurrency, 1, 2);

        foreach (var archiveName in archiveNames)
        {
            ct.ThrowIfCancellationRequested();
            var bsaPath = Path.Combine(dataPath, archiveName);
            if (!File.Exists(bsaPath)) continue;

            var fi = new FileInfo(bsaPath);
            var stamp = $"{fi.Length}:{fi.LastWriteTimeUtc.Ticks}";
            var checkpointKey = $"bsa:{archiveName.ToLowerInvariant()}";
            var slug = SkyrimPluginExtractor.SanitizeSlug(archiveName);
            var sentinelFile = Path.Combine(_db.ParquetRootDir, "archive_files", $"{slug}.parquet");

            if (reuseCache && _db.HasValidCheckpoint(checkpointKey, stamp) && File.Exists(sentinelFile))
            {
                Console.WriteLine($"  [cache-hit] {archiveName} ({fi.Length / (1024.0 * 1024.0):F1} MiB) reused.");
                continue;
            }

            Console.WriteLine($"  [extracting-bsa] {archiveName} ({fi.Length / (1024.0 * 1024.0):F1} MiB, workers={workers})...");
            var sw = Stopwatch.StartNew();

            var layer = ContentScopeResolver.ClassifyFileContentLayer(archiveName);
            var reader = Archive.CreateReader(GameRelease.SkyrimSE, new FilePath(bsaPath));
            var allFiles = reader.Files.ToList();
            // niflysharp 2.0.4 exposes a native std::istream pointer but no
            // managed in-memory stream constructor. The old temporary .nif
            // export violated the repository rule. Preserve cached geometry;
            // fail BEFORE writing any partial archive output on a cold cache.
            if (allFiles.Any(f => Path.GetExtension(f.Path).Equals(".nif", StringComparison.OrdinalIgnoreCase)))
                throw new NotSupportedException("Uncached NIF inspection is unavailable without an in-memory nifly binding. Reuse the preserved Parquet cache; exporting temporary proprietary NIFs is forbidden.");

            var archiveFiles = new ConcurrentBag<ArchiveFileRow>();
            var meshes = new ConcurrentBag<MeshRow>();
            var textures = new ConcurrentBag<TextureRow>();
            var meshDeps = new ConcurrentBag<AssetDependencyRow>();

            long totalUncompressed = 0;

            // Bounded channel keeps RAM strictly controlled (< 64 MB in-flight) while reading BSA sequentially
            var channel = Channel.CreateBounded<(string RelPath, string Ext, string Domain, uint Size, byte[]? Payload)>(
                new BoundedChannelOptions(8)
                {
                    SingleWriter = true,
                    SingleReader = false,
                    FullMode = BoundedChannelFullMode.Wait
                });

            var producer = Task.Run(async () =>
            {
                try
                {
                    foreach (var af in allFiles)
                    {
                        ct.ThrowIfCancellationRequested();
                        var rel = af.Path.Replace('/', '\\').TrimStart('\\').ToLowerInvariant();
                        var ext = Path.GetExtension(rel).ToLowerInvariant();
                        var domain = ClassifyAssetDomain(rel, ext);
                        uint sz = af.Size;
                        Interlocked.Add(ref totalUncompressed, sz);

                        // Extract bytes in memory only for NIFs and DDS textures; for audio/voice/animations, record full file inventory & sizes without decoding media streams
                        byte[]? payload = null;
                        if ((ext == ".nif" || ext == ".dds") && sz > 0)
                        {
                            try
                            {
                                payload = af.GetBytes();
                            }
                            catch
                            {
                                payload = null;
                            }
                        }

                        await channel.Writer.WriteAsync((rel, ext, domain, sz, payload), ct);
                    }
                }
                finally
                {
                    channel.Writer.Complete();
                }
            }, ct);

            var consumerTasks = Enumerable.Range(0, workers).Select(workerIdx => Task.Run(async () =>
            {
                var scratchNifPath = Path.Combine(Path.GetTempPath(), $"wa_nif_{Environment.ProcessId}_{workerIdx}.nif");
                try
                {
                    await foreach (var item in channel.Reader.ReadAllAsync(ct))
                    {
                        var (topFolder, subFolder) = SkyrimUnits.SplitAssetFolders(item.RelPath);
                        string? sha256 = null;

                        if (item.Payload != null)
                        {
                            sha256 = Convert.ToHexString(SHA256.HashData(item.Payload)).ToLowerInvariant();

                            if (item.Ext == ".dds")
                            {
                                var hdr = DdsHeaderParser.Parse(item.Payload);
                                var chan = DdsHeaderParser.ClassifyFunctionalChannel(item.RelPath);
                                var tier = DdsHeaderParser.ClassifyResolutionTier(hdr.Width, hdr.Height);
                                textures.Add(new TextureRow(
                                    item.RelPath,
                                    archiveName,
                                    layer,
                                    topFolder,
                                    subFolder,
                                    item.Size,
                                    hdr.Width,
                                    hdr.Height,
                                    hdr.MipCount,
                                    hdr.CompressionFormat,
                                    hdr.DxgiFormat,
                                    hdr.BitsPerPixel,
                                    hdr.IsCubemap,
                                    chan,
                                    tier,
                                    sha256));
                            }
                            else if (item.Ext == ".nif")
                            {
                                var meshRow = InspectNifPayload(
                                    item.RelPath,
                                    archiveName,
                                    layer,
                                    topFolder,
                                    subFolder,
                                    item.Payload,
                                    sha256,
                                    scratchNifPath,
                                    meshDeps);
                                meshes.Add(meshRow);
                            }
                        }

                        bool hasLoose = File.Exists(Path.Combine(dataPath, item.RelPath));
                        archiveFiles.Add(new ArchiveFileRow(
                            archiveName,
                            layer,
                            item.RelPath,
                            topFolder,
                            subFolder,
                            item.Ext,
                            item.Domain,
                            item.Size,
                            sha256,
                            hasLoose));
                    }
                }
                finally
                {
                    if (File.Exists(scratchNifPath))
                    {
                        try { File.Delete(scratchNifPath); } catch { }
                    }
                }
            }, ct)).ToArray();

            await Task.WhenAll([producer, .. consumerTasks]);

            var archiveSummary = new List<ArchiveRow>
            {
                new(archiveName, layer, fi.Length, allFiles.Count, totalUncompressed)
            };

            string P(string table) => Path.Combine(_db.ParquetRootDir, table, $"{slug}.parquet");
            await ParquetDatasetWriter.WriteAsync(archiveSummary, P("archives"), ct);
            await ParquetDatasetWriter.WriteAsync(archiveFiles.ToList(), P("archive_files"), ct);
            if (!meshes.IsEmpty)
                await ParquetDatasetWriter.WriteAsync(meshes.ToList(), P("meshes"), ct);
            if (!textures.IsEmpty)
                await ParquetDatasetWriter.WriteAsync(textures.ToList(), P("textures"), ct);
            if (!meshDeps.IsEmpty)
                await ParquetDatasetWriter.WriteAsync(meshDeps.ToList(), P("asset_dependencies"), ct);

            sw.Stop();
            _db.SaveCheckpoint(checkpointKey, stamp, _db.ParquetRootDir, allFiles.Count, sw.ElapsedMilliseconds);
            Console.WriteLine($"  [done-bsa] {archiveName} -> files={allFiles.Count:N0}, NIFs={meshes.Count:N0}, DDS={textures.Count:N0} in {sw.ElapsedMilliseconds:N0} ms.");
        }
    }

    private static MeshRow InspectNifPayload(
        string meshPath,
        string archiveName,
        string layer,
        string topFolder,
        string subFolder,
        byte[] payload,
        string sha256,
        string scratchNifPath,
        ConcurrentBag<AssetDependencyRow> deps)
    {
        throw new NotSupportedException("NIF inspection requires an in-memory native stream binding; temporary asset export is forbidden.");
    }

    private static string ClassifyAssetDomain(string relPath, string ext) =>
        ext switch
        {
            ".nif" => "mesh_nif",
            ".btr" => "terrain_lod_btr",
            ".bto" => "object_lod_bto",
            ".btt" => "tree_lod_btt",
            ".tri" => "morph_tri",
            ".hkx" => "animation_hkx",
            ".dds" => "texture_dds",
            ".tga" or ".png" or ".bmp" => "image_aux",
            ".fuz" => "voice_fuz",
            ".xwm" => "audio_xwm",
            ".wav" => "audio_wav",
            ".pex" => "script_pex",
            ".swf" or ".gfx" => "interface_swf",
            ".seq" => "quest_seq",
            ".fxp" => "shader_fxp",
            ".strings" or ".dlstrings" or ".ilstrings" => "localization_strings",
            _ => "misc_other"
        };
}
