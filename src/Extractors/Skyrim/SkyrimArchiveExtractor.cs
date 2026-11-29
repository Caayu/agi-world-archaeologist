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
        int workers = Math.Clamp(maxConcurrency, 1, 4);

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
        string role = ClassifyMeshRole(meshPath);
        try
        {
            File.WriteAllBytes(scratchNifPath, payload);
            using var nif = new NifFile();
            if (nif.Load(scratchNifPath) != 0 || !nif.IsValid())
            {
                return new MeshRow(meshPath, archiveName, layer, topFolder, subFolder, payload.Length, "Invalid", 0, 0, role, 0, 0, 0, 0, false, false, "", false, false, false, false, "", 0, 0, 0, 0, 0, sha256);
            }

            var hdr = nif.GetHeader();
            using var ver = hdr.GetVersion();
            string nifVer = ver.String();
            int userVer = (int)ver.User();
            int streamVer = (int)ver.Stream();
            int numBlocks = (int)hdr.GetNumBlocks();

            bool hasCollision = false;
            bool hasLodShape = false;
            bool hasMultiBound = false;
            var colTypes = new HashSet<string>(StringComparer.Ordinal);
            var shaderTypes = new HashSet<string>(StringComparer.Ordinal);

            for (uint b = 0; b < (uint)numBlocks; b++)
            {
                var bt = hdr.GetBlockTypeStringById(b);
                if (string.IsNullOrEmpty(bt)) continue;
                if (bt.StartsWith("bhk", StringComparison.Ordinal))
                {
                    hasCollision = true;
                    if (bt.Contains("Shape", StringComparison.Ordinal) || bt.Contains("CollisionObject", StringComparison.Ordinal))
                        colTypes.Add(bt);
                }
                else if (bt == "BSLODTriShape") hasLodShape = true;
                else if (bt.Contains("MultiBound", StringComparison.Ordinal)) hasMultiBound = true;
                else if (bt.Contains("ShaderProperty", StringComparison.Ordinal)) shaderTypes.Add(bt);
            }

            using var shapes = nif.GetShapes();
            int numShapes = shapes.Count;
            int totalVerts = 0;
            int totalTris = 0;
            bool hasSkin = false;
            bool hasAlpha = false;
            bool hasVCol = false;
            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
            double maxSphereRadM = 0.0;
            var uniqueTex = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var s in shapes)
            {
                totalVerts += s.GetNumVertices();
                totalTris += (int)s.GetNumTriangles();
                if (s.HasSkinInstance() || s.IsSkinned()) hasSkin = true;
                if (s.HasAlphaProperty()) hasAlpha = true;
                if (s.HasVertexColors()) hasVCol = true;

                using (var bs = s.GetBounds())
                {
                    double rM = SkyrimUnits.GuToMeters(bs.radius);
                    if (rM > maxSphereRadM) maxSphereRadM = rM;
                }

                using (var verts = new vectorVector3())
                {
                    if (nif.GetVertsForShape(s, verts) && verts.Count > 0)
                    {
                        for (int vi = 0; vi < verts.Count; vi++)
                        {
                            var v = verts[vi];
                            if (v.x < minX) minX = v.x;
                            if (v.x > maxX) maxX = v.x;
                            if (v.y < minY) minY = v.y;
                            if (v.y > maxY) maxY = v.y;
                            if (v.z < minZ) minZ = v.z;
                            if (v.z > maxZ) maxZ = v.z;
                        }
                    }
                }

                for (uint slot = 0; slot < 9; slot++)
                {
                    var rawTex = nif.GetTexturePathByIndex(s, slot);
                    var normTex = SkyrimUnits.NormalizeAssetPath(rawTex, "textures");
                    if (!string.IsNullOrEmpty(normTex) && uniqueTex.Add(normTex))
                    {
                        deps.Add(new AssetDependencyRow("mesh_to_texture", archiveName, meshPath, normTex, $"Slot{slot}"));
                    }
                }
            }

            double bw = minX <= maxX ? SkyrimUnits.GuToMeters(maxX - minX) : maxSphereRadM * 2.0;
            double bd = minY <= maxY ? SkyrimUnits.GuToMeters(maxY - minY) : maxSphereRadM * 2.0;
            double bh = minZ <= maxZ ? SkyrimUnits.GuToMeters(maxZ - minZ) : maxSphereRadM * 2.0;

            return new MeshRow(
                meshPath,
                archiveName,
                layer,
                topFolder,
                subFolder,
                payload.Length,
                nifVer,
                userVer,
                streamVer,
                role,
                numBlocks,
                numShapes,
                totalVerts,
                totalTris,
                hasSkin,
                hasCollision,
                string.Join(",", colTypes.OrderBy(x => x)),
                hasLodShape,
                hasMultiBound,
                hasAlpha,
                hasVCol,
                string.Join(",", shaderTypes.OrderBy(x => x)),
                Math.Round(bw, 4),
                Math.Round(bd, 4),
                Math.Round(bh, 4),
                Math.Round(maxSphereRadM, 4),
                uniqueTex.Count,
                sha256);
        }
        catch
        {
            return new MeshRow(meshPath, archiveName, layer, topFolder, subFolder, payload.Length, "Error", 0, 0, role, 0, 0, 0, 0, false, false, "", false, false, false, false, "", 0, 0, 0, 0, 0, sha256);
        }
    }

    public static string ClassifyMeshRole(string meshPath)
    {
        if (meshPath.Contains("\\facegendata\\facegeom\\", StringComparison.Ordinal))
            return "facegen";
        if (meshPath.Contains("\\lod\\", StringComparison.Ordinal) || meshPath.EndsWith("_lod.nif", StringComparison.Ordinal) || meshPath.Contains("_lod_", StringComparison.Ordinal) || meshPath.EndsWith("lod.nif", StringComparison.Ordinal) && meshPath.Contains("\\architecture\\", StringComparison.Ordinal))
            return "lod";
        if (meshPath.Contains("1stperson", StringComparison.Ordinal))
            return "first_person";
        if (meshPath.Contains("\\markers\\", StringComparison.Ordinal) || meshPath.Contains("marker", StringComparison.Ordinal) && meshPath.Contains("\\mps\\", StringComparison.Ordinal))
            return "marker";
        if (meshPath.Contains("\\sky\\", StringComparison.Ordinal) || meshPath.Contains("\\effects\\", StringComparison.Ordinal) || meshPath.Contains("\\cameras\\", StringComparison.Ordinal) || meshPath.Contains("\\animobjects\\", StringComparison.Ordinal))
            return "auxiliary";
        return "main";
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
