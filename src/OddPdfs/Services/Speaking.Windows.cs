using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.SpeechSynthesis;

namespace OddPdfs.Services;

/// <summary>Reads out loud with the voices of Windows, which work without the internet.</summary>
internal static class Speaking
{
    public static string Missing => "Windows has no voice. Add one in its settings, under Time and language, Speech.";

    public static IReadOnlyList<string> Voices()
    {
        string usual = SpeechSynthesizer.DefaultVoice?.DisplayName ?? "";
        return [.. SpeechSynthesizer.AllVoices.Select(voice => voice.DisplayName).OrderBy(name => name != usual)];
    }

    /// <summary>Done once it was said, or stopped.</summary>
    /// <param name="speed">1 is the usual one.</param>
    public static async Task SayAsync(string text, string voice, double speed, CancellationToken stop)
    {
        using var speaker = new SpeechSynthesizer();
        if (SpeechSynthesizer.AllVoices.FirstOrDefault(one => one.DisplayName == voice) is { } wanted)
            speaker.Voice = wanted;
        speaker.Options.SpeakingRate = Math.Clamp(speed, 0.5, 6);
        using var sound = await speaker.SynthesizeTextToStreamAsync(text).AsTask(stop).ConfigureAwait(false);
        using var source = MediaSource.CreateFromStream(sound, sound.ContentType);
        using var player = new MediaPlayer { Source = source };
        // The keys for music belong to whoever plays music.
        player.CommandManager.IsEnabled = false;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        player.MediaEnded += (_, _) => done.TrySetResult();
        player.MediaFailed += (_, e) => done.TrySetException(new System.IO.IOException(e.ErrorMessage));
        using var _ = stop.Register(() => done.TrySetCanceled(stop));
        player.Play();
        try
        {
            await done.Task.ConfigureAwait(false);
        }
        finally
        {
            player.Pause();
        }
    }
}
