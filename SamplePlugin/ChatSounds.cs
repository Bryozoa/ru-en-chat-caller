using System;
using System.IO;
using System.Media;
using Dalamud.Plugin.Services;

namespace RuEnChatCaller;

internal sealed class ChatSounds : IDisposable
{
    private sealed class CachedSound : IDisposable
    {
        private readonly MemoryStream _stream;
        private readonly SoundPlayer _player;
        private bool _broken;

        public CachedSound(string path)
        {
            var stream = new MemoryStream(File.ReadAllBytes(path), writable: false);
            SoundPlayer? player = null;

            try
            {
                player = new SoundPlayer(stream);
                player.Load(); // копирует данные потока во внутренний буфер

                _stream = stream;
                _player = player;
            }
            catch
            {
                player?.Dispose();
                stream.Dispose();
                throw;
            }
        }

        public void Play(IPluginLog log, string name)
        {
            if (_broken)
                return;

            try
            {
                _player.Play();
            }
            catch (Exception ex)
            {
                _broken = true; // не долбим лог и Play() каждый кадр при повреждённом/неподдерживаемом WAV
                log.Error(ex, $"RuEnChatCaller: playback failed for '{name}', disabling until reload");
            }
        }

        public void Dispose()
        {
            _player.Dispose();
            _stream.Dispose();
        }
    }

    private readonly CachedSound _russian;
    private readonly CachedSound _english;

    public ChatSounds(string pluginDirectory)
    {
        _russian = new CachedSound(Path.Combine(pluginDirectory, "Sounds", "russian.wav"));
        try
        {
            _english = new CachedSound(Path.Combine(pluginDirectory, "Sounds", "english.wav"));
        }
        catch
        {
            _russian.Dispose(); // иначе при сбое загрузки english.wav russian.wav останется висеть без Dispose
            throw;
        }
    }

    public void PlayRussian(IPluginLog log) => _russian.Play(log, "russian.wav");
    public void PlayEnglish(IPluginLog log) => _english.Play(log, "english.wav");

    public void Dispose()
    {
        _russian.Dispose();
        _english.Dispose();
    }
}
