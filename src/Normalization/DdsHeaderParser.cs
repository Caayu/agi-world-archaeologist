using System.Buffers.Binary;
using System.Text;

namespace WorldArchaeologist.Normalization;

public readonly record struct DdsHeaderInfo(
    bool IsValid,
    int Width,
    int Height,
    int MipCount,
    string CompressionFormat,
    string DxgiFormat,
    int BitsPerPixel,
    bool IsCubemap
);

/// <summary>
/// Reads standard Microsoft DirectDraw Surface (DDS_HEADER + DDS_HEADER_DXT10) 128/148-byte headers without disk extraction.
/// </summary>
public static class DdsHeaderParser
{
    public static DdsHeaderInfo Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < 128)
            return new DdsHeaderInfo(false, 0, 0, 0, "Invalid", "Unknown", 0, false);

        if (data[0] != (byte)'D' || data[1] != (byte)'D' || data[2] != (byte)'S' || data[3] != (byte)' ')
            return new DdsHeaderInfo(false, 0, 0, 0, "InvalidMagic", "Unknown", 0, false);

        uint headerSize = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4, 4));
        if (headerSize != 124)
            return new DdsHeaderInfo(false, 0, 0, 0, "InvalidHeader", "Unknown", 0, false);

        int height = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(12, 4));
        int width = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(16, 4));
        int mipCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(28, 4));
        if (mipCount <= 0) mipCount = 1;

        uint pfFlags = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(80, 4));
        string fourCc = Encoding.ASCII.GetString(data.Slice(84, 4)).Trim('\0');
        int rgbBitCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(88, 4));
        uint caps2 = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(112, 4));
        bool isCubemap = (caps2 & 0x00000200u) != 0;

        if ((pfFlags & 0x4u) != 0) // DDPF_FOURCC
        {
            if (fourCc == "DX10" && data.Length >= 148)
            {
                uint dxgi = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(128, 4));
                uint miscFlag = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(136, 4));
                if ((miscFlag & 0x4u) != 0) isCubemap = true;
                var (comp, dxgiName, bpp) = MapDxgiFormat(dxgi);
                return new DdsHeaderInfo(true, width, height, mipCount, comp, dxgiName, bpp, isCubemap);
            }

            return fourCc switch
            {
                "DXT1" => new DdsHeaderInfo(true, width, height, mipCount, "BC1/DXT1", "BC1_UNORM", 4, isCubemap),
                "DXT2" or "DXT3" => new DdsHeaderInfo(true, width, height, mipCount, "BC2/DXT3", "BC2_UNORM", 8, isCubemap),
                "DXT4" or "DXT5" => new DdsHeaderInfo(true, width, height, mipCount, "BC3/DXT5", "BC3_UNORM", 8, isCubemap),
                "ATI1" or "BC4U" or "BC4S" => new DdsHeaderInfo(true, width, height, mipCount, "BC4/ATI1", "BC4_UNORM", 4, isCubemap),
                "ATI2" or "BC5U" or "BC5S" => new DdsHeaderInfo(true, width, height, mipCount, "BC5/ATI2", "BC5_UNORM", 8, isCubemap),
                _ => new DdsHeaderInfo(true, width, height, mipCount, string.IsNullOrWhiteSpace(fourCc) ? "FourCC_Other" : fourCc, fourCc, rgbBitCount > 0 ? rgbBitCount : 8, isCubemap)
            };
        }

        string uncompFmt = rgbBitCount switch
        {
            32 => "Uncompressed_RGBA8",
            24 => "Uncompressed_RGB8",
            16 => "Uncompressed_16bpp",
            8 => "Uncompressed_L8_A8",
            _ => $"Uncompressed_{rgbBitCount}bpp"
        };
        return new DdsHeaderInfo(true, width, height, mipCount, "Uncompressed", uncompFmt, rgbBitCount, isCubemap);
    }

    private static (string Comp, string Name, int Bpp) MapDxgiFormat(uint dxgi) =>
        dxgi switch
        {
            28 or 29 => ("Uncompressed", dxgi == 29 ? "R8G8B8A8_UNORM_SRGB" : "R8G8B8A8_UNORM", 32),
            61 => ("Uncompressed", "R8_UNORM", 8),
            71 or 72 => ("BC1/DXT1", dxgi == 72 ? "BC1_UNORM_SRGB" : "BC1_UNORM", 4),
            74 or 75 => ("BC2/DXT3", dxgi == 75 ? "BC2_UNORM_SRGB" : "BC2_UNORM", 8),
            77 or 78 => ("BC3/DXT5", dxgi == 78 ? "BC3_UNORM_SRGB" : "BC3_UNORM", 8),
            80 or 81 => ("BC4/ATI1", "BC4_UNORM", 4),
            83 or 84 => ("BC5/ATI2", "BC5_UNORM", 8),
            87 or 91 => ("Uncompressed", "B8G8R8A8_UNORM", 32),
            95 or 96 => ("BC6H", "BC6H_UF16", 8),
            98 or 99 => ("BC7", dxgi == 99 ? "BC7_UNORM_SRGB" : "BC7_UNORM", 8),
            _ => ("DX10_Other", $"DXGI_{dxgi}", 8)
        };

    public static string ClassifyFunctionalChannel(string normalizedPath)
    {
        var fileName = Path.GetFileNameWithoutExtension(normalizedPath);
        if (normalizedPath.Contains("\\cubemaps\\", StringComparison.Ordinal))
            return "Cubemap";
        if (normalizedPath.Contains("\\interface\\", StringComparison.Ordinal))
            return "Interface";
        if (normalizedPath.Contains("\\tintmasks\\", StringComparison.Ordinal) || normalizedPath.Contains("\\facetint\\", StringComparison.Ordinal))
            return "TintMask_FaceGen";
        if (fileName.EndsWith("_msn", StringComparison.Ordinal))
            return "ModelSpaceNormal";
        if (fileName.EndsWith("_n", StringComparison.Ordinal))
            return "Normal_Gloss";
        if (fileName.EndsWith("_g", StringComparison.Ordinal))
            return "Glow_Emissive";
        if (fileName.EndsWith("_p", StringComparison.Ordinal))
            return "Parallax_Inner";
        if (fileName.EndsWith("_m", StringComparison.Ordinal) || fileName.EndsWith("_em", StringComparison.Ordinal))
            return "EnvironmentMask";
        if (fileName.EndsWith("_s", StringComparison.Ordinal) || fileName.EndsWith("_sk", StringComparison.Ordinal))
            return "Subsurface_Specular";
        return "Diffuse_Albedo";
    }

    public static string ClassifyResolutionTier(int width, int height)
    {
        int maxDim = Math.Max(width, height);
        return maxDim switch
        {
            >= 4096 => "4K+",
            >= 2048 => "2K",
            >= 1024 => "1K",
            >= 512 => "512",
            >= 256 => "256",
            > 0 => "<256",
            _ => "Unknown"
        };
    }
}
