namespace Granary.Tests.Fakes;

/// <summary>Writes a small AC-3 file with a tone, so player tests have a surround format without media files.</summary>
internal static class Ac3File
{
    // One frame of a 440 Hz tone: 48 kHz, mono, 32 kbit/s. Each stands for itself, so a file is as many as its time takes.
    private const string Frame =
        "C3erDABAL4QpAk0Tx/Ild+lfQn0NC+fPnz5LvpOn6Uy/spDe6cb9NY7uhqSeslt6ZIAiQWEL4KMSHvXxX9ybskA05Mmn0j96B9yfjX/NGSAd3O3vWo7u4Na76lN3bJAEEI6f" +
        "jELSIhvkKXESZkgGPHNyKTYnEDyr7jP4KyAARzI=";

    private const double FrameSeconds = 1536.0 / 48000;

    public static string WriteTemp(double seconds)
    {
        string path = Path.Combine(Path.GetTempPath(), "granary-tests", $"{Guid.NewGuid():N}.ac3");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        byte[] frame = Convert.FromBase64String(Frame);
        using var stream = File.Create(path);
        for (double at = 0; at < seconds; at += FrameSeconds)
        {
            stream.Write(frame);
        }
        return path;
    }
}
