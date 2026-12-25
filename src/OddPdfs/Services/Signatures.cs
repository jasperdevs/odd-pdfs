using System.IO;
using OddSnap.Services;

namespace OddPdfs.Services;

/// <summary>The signatures that were kept. They are only on this computer, in the folder of the settings.</summary>
internal static class SignatureStore
{
    private static SignatureFolder Folder => new(AppStoragePaths.SignaturesDirectory, (what, problem) => AppDiagnostics.LogWarning(what, problem));

    public static IReadOnlyList<Signature> List() => Folder.List();

    public static void Add(Signature signature)
    {
        try
        {
            Folder.Add(signature);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.LogWarning("signatures.add", ex.GetType().Name);
        }
    }

    public static void Remove(Signature signature)
    {
        try
        {
            File.Delete(signature.File);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppDiagnostics.LogWarning("signatures.remove", ex.GetType().Name);
        }
    }
}
