using Granary.Core.Texts;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.SpeechSynthesis;

namespace Granary.App.Views;

public sealed partial class ReaderPage
{
    private string _voice = "";
    private double _rate = 1;
    private SpeechSynthesizer? _speaker;
    private MediaPlayer? _player;
    private SpeechSynthesisStream? _speech;
    private MediaSource? _source;
    private string _remainingText = "";
    private bool _paused;
    private Button? _speakButton;
    private Button? _stopButton;

    private void DrawVoice()
    {
        PanelBody.Children.Add(Label(T("settings.readAloud"), bold: true));
        List<(string, string)> voices = [("", T("settings.voiceDefault"))];
        try
        {
            voices.AddRange(SpeechSynthesizer.AllVoices.Select(v => (v.Id, v.DisplayName)));
        }
        catch (Exception)
        {
            PanelBody.Children.Add(Label(AppText.Get("granary.reader.speechFailed"), muted: true));
            return;
        }
        Choice(T("settings.voice"), _voice, voices, id =>
        {
            StopAudio();
            _voice = id;
        });
        Range(T("settings.speechRate"), _rate, .5, 2, .1, "×", n =>
        {
            _rate = n;
            if (_player is not null)
            {
                _player.PlaybackSession.PlaybackRate = n;
            }
        });
        _speakButton = ActionButton(T("settings.speak"), Speak, outline: true);
        _stopButton = ActionButton(T("settings.stopSpeech"), StopAudio, "\uE71A", outline: true);
        PanelBody.Children.Add(Line(_speakButton, _stopButton));
        SpeechButtons();
    }

    private void SpeechButtons()
    {
        if (_speakButton is null || _stopButton is null)
        {
            return;
        }
        string label = T(_speaker is null ? "settings.speak" : _paused ? "settings.resumeSpeech" : "settings.pauseSpeech");
        _speakButton.Content = label;
        LabelControl(_speakButton, label);
        _stopButton.IsEnabled = _speaker is not null;
    }

    private void Speak()
    {
        try
        {
            if (_player is not null)
            {
                _paused = !_paused;
                if (_paused)
                {
                    _player.Pause();
                }
                else
                {
                    _player.Play();
                }
                SpeechButtons();
                return;
            }
            if (_vm.Book is not { IsText: true } book || !_vm.Ready)
            {
                return;
            }
            string text = book.Chapters[_chapter].Text;
            _remainingText = _selection is { } range ? text.Substring(range.Start, range.Length)
                : text[(int)(book.Locate(_vm.Progress).Offset * text.Length)..];
            _speaker = new SpeechSynthesizer();
            if (SpeechSynthesizer.AllVoices.FirstOrDefault(v => v.Id == _voice) is { } voice)
            {
                _speaker.Voice = voice;
            }
            _player = new MediaPlayer { AutoPlay = false };
            _player.CommandManager.IsEnabled = false;
            _player.MediaEnded += Spoken;
            _player.MediaFailed += SpeechFailed;
            _paused = false;
            SpeechButtons();
            _ = SpeakNextAsync();
        }
        catch (Exception)
        {
            SpeechError();
        }
    }

    private void Spoken(MediaPlayer sender, object args) => DispatcherQueue.TryEnqueue(() =>
    {
        if (ReferenceEquals(_player, sender))
        {
            _ = SpeakNextAsync();
        }
    });

    private void SpeechFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args) => DispatcherQueue.TryEnqueue(() =>
    {
        if (ReferenceEquals(_player, sender))
        {
            SpeechError();
        }
    });

    private async Task SpeakNextAsync()
    {
        if (_speaker is not { } speaker || _player is not { } player)
        {
            return;
        }
        try
        {
            if (string.IsNullOrWhiteSpace(_remainingText))
            {
                StopAudio();
                return;
            }
            // Synthesize one short passage at a time. A long chapter must not allocate its entire audio recording.
            int end = Math.Min(3000, _remainingText.Length);
            if (end != _remainingText.Length)
            {
                int space = _remainingText.LastIndexOfAny([' ', '\n', '\t', '。'], end - 1);
                if (space > 1500)
                {
                    end = space + 1;
                }
                if (char.IsHighSurrogate(_remainingText[end - 1]))
                {
                    end--;
                }
            }
            string passage = _remainingText[..end];
            _remainingText = _remainingText[end..];
            var stream = await speaker.SynthesizeTextToStreamAsync(passage);
            if (!ReferenceEquals(_speaker, speaker))
            {
                stream.Dispose();
                return;
            }
            player.Source = null;
            _source?.Dispose();
            _speech?.Dispose();
            _speech = stream;
            _source = MediaSource.CreateFromStream(stream, stream.ContentType);
            player.Source = _source;
            player.PlaybackSession.PlaybackRate = _rate;
            if (!_paused)
            {
                player.Play();
            }
        }
        catch (Exception)
        {
            if (ReferenceEquals(_speaker, speaker))
            {
                SpeechError();
            }
        }
    }

    private void SpeechError()
    {
        StopAudio();
        Warn(AppText.Get("granary.reader.speechFailed"));
    }

    private void StopAudio()
    {
        var speaker = _speaker;
        _speaker = null;
        _remainingText = "";
        if (_player is { } player)
        {
            _player = null;
            player.MediaEnded -= Spoken;
            player.MediaFailed -= SpeechFailed;
            player.Dispose();
        }
        _source?.Dispose();
        _source = null;
        _speech?.Dispose();
        _speech = null;
        speaker?.Dispose();
        SpeechButtons();
    }
}
