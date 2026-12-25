using System.Diagnostics;
using OddPdfs.Engine.Editing;
using SkiaSharp;

namespace OddPdfs.Services;

/// <summary>Pictures that the engine can't open itself: WebP, and on a Mac also HEIC and TIFF.</summary>
internal static class PictureKinds
{
    public static void Register() => Pictures.OtherKinds = Read;

    internal static Pictures.Raw? Read(byte[] picture) => Decode(picture) ?? (OperatingSystem.IsMacOS() ? Convert(picture) : null);

    private static Pictures.Raw? Decode(byte[] picture)
    {
        using var data = SKData.CreateCopy(picture);
        using var codec = SKCodec.Create(data);
        if (codec is null)
            return null;
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var pixels = new byte[info.BytesSize];
        unsafe
        {
            fixed (byte* start = pixels)
                return codec.GetPixels(info, (nint)start) is SKCodecResult.Success or SKCodecResult.IncompleteInput ? new Pictures.Raw(info.Width, info.Height, pixels) : null;
        }
    }

    /// <summary>With sips, which every Mac has.</summary>
    private static Pictures.Raw? Convert(byte[] picture)
    {
        string from = Path.Combine(Path.GetTempPath(), $"oddpdfs-{Guid.NewGuid():N}"), to = from + ".png";
        try
        {
            File.WriteAllBytes(from, picture);
            var start = new ProcessStartInfo("/usr/bin/sips") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, ArgumentList = { "-s", "format", "png", from, "--out", to } };
            using var process = Process.Start(start)!;
            _ = process.StandardError.ReadToEndAsync();
            process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return process.ExitCode == 0 && File.Exists(to) ? Decode(File.ReadAllBytes(to)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
        finally
        {
            File.Delete(from);
            File.Delete(to);
        }
    }
}
